-- XDWorld-Multi room storage: run in Supabase Dashboard > SQL Editor (safe to run again).
-- One row per room. The shared state is a key-value object: key [0-9a-z_:-]{1,40}, value [0-9a-z.:_-]{0,200}.
-- The server only stores and relays key = value. What keys and values mean is decided by the page,
-- so adding features to the page needs no change here.
-- Clients cannot touch the table directly, only the functions below.

-- old storage (no longer used)
drop function if exists public.paint_create(text, text, text);
drop function if exists public.paint_create(text, text, text, text);
drop function if exists public.paint_get(text);
drop function if exists public.paint_apply(text, jsonb, boolean);
drop function if exists public.paint_alive(text, int, boolean);
drop function if exists public.paint_list();
drop table if exists public.paint_rooms;
drop function if exists public.room_create(text, text, text, text);
do $$
begin
  if exists (select 1 from information_schema.columns
             where table_schema = 'public' and table_name = 'rooms' and column_name = 'state' and data_type = 'text') then
    drop table public.rooms;   -- earlier positional format
  end if;
end;
$$;

create table if not exists public.rooms (
  code  text primary key check (code ~ '^[A-Z2-9]{5}$'),
  v     text not null,
  state jsonb not null default '{}' check (jsonb_typeof(state) = 'object'),
  rev   bigint not null default 0,
  name  text not null default '' check (length(name) <= 30)
);

alter table public.rooms enable row level security;
revoke all on table public.rooms from anon, authenticated;

-- key = value pairs checked the same way for create and apply ("" value = delete)
create or replace function public.room_merge(s jsonb, p_changes jsonb)
returns jsonb
language plpgsql immutable set search_path = ''
as $$
declare
  k text;
  val jsonb;
begin
  if jsonb_typeof(p_changes) <> 'object' then
    raise exception 'bad changes';
  end if;
  for k, val in select key, value from jsonb_each(p_changes) loop
    if k !~ '^[0-9a-z_:-]{1,40}$' or jsonb_typeof(val) <> 'string' or (val #>> '{}') !~ '^[0-9a-z.:_-]{0,200}$' then
      raise exception 'bad changes';
    end if;
    if (val #>> '{}') = '' then
      s := s - k;
    else
      s := s || jsonb_build_object(k, val);
    end if;
  end loop;
  if (select count(*) from jsonb_object_keys(s)) > 20000 then
    raise exception 'room full';
  end if;
  return s;
end;
$$;

-- returns false when the code is already taken
create or replace function public.room_create(p_code text, p_v text, p_state jsonb, p_name text)
returns boolean
language plpgsql security definer set search_path = ''
as $$
begin
  insert into public.rooms (code, v, state, name)
  values (p_code, p_v, public.room_merge('{}'::jsonb, coalesce(p_state, '{}'::jsonb)), left(btrim(p_name), 30))
  on conflict (code) do nothing;
  return found;
end;
$$;

-- returns null when the room does not exist
create or replace function public.room_get(p_code text)
returns jsonb
language sql security definer set search_path = ''
as $$
  select jsonb_build_object('v', v, 'state', state, 'rev', rev, 'name', name)
  from public.rooms where code = p_code;
$$;

-- applies changes ({"key":"value", "gone":""}) or clears, then broadcasts them to the room
create or replace function public.room_apply(p_code text, p_changes jsonb, p_clear boolean)
returns bigint
language plpgsql security definer set search_path = ''
as $$
declare
  s jsonb;
  r bigint;
begin
  select t.state into s from public.rooms t where t.code = p_code for update;
  if not found then
    raise exception 'room not found';
  end if;

  s := case when p_clear then '{}'::jsonb else public.room_merge(s, p_changes) end;

  update public.rooms t set state = s, rev = t.rev + 1
  where t.code = p_code returning t.rev into r;

  perform realtime.send(
    payload => case when p_clear
      then jsonb_build_object('rev', r, 'clear', true)
      else jsonb_build_object('rev', r, 'c', p_changes) end,
    event   => 'change',
    topic   => 'room:' || p_code,
    private => false
  );
  return r;
end;
$$;

revoke execute on function public.room_merge(jsonb, jsonb) from public, anon, authenticated;
grant execute on function public.room_create(text, text, jsonb, text) to anon, authenticated;
grant execute on function public.room_get(text) to anon, authenticated;
grant execute on function public.room_apply(text, jsonb, boolean) to anon, authenticated;
