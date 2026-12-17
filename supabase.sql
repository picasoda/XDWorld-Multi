-- XDWorld-Multi room storage: run in Supabase Dashboard > SQL Editor (safe to run again).
-- One row per room and one row per key. The shared state is key = value: key [0-9a-z_:-]{1,40}, value [0-9a-z.:_-]{0,2000}.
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
    drop table public.rooms cascade;   -- earlier positional format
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

-- One row per key, so a save writes only the changed keys (rooms keeps just rev and the name).
create table if not exists public.room_cells (
  code  text not null references public.rooms (code) on delete cascade,
  key   text not null,
  value text not null,
  primary key (code, key)
);

alter table public.room_cells enable row level security;
revoke all on table public.room_cells from anon, authenticated;

-- move rooms saved in the earlier format (whole state in rooms.state). The old column is kept as state_backup.
do $$
begin
  if exists (select 1 from information_schema.columns
             where table_schema = 'public' and table_name = 'rooms' and column_name = 'state') then
    lock table public.rooms in access exclusive mode;
    insert into public.room_cells (code, key, value)
      select t.code, e.key, e.value from public.rooms t, jsonb_each_text(t.state) e
      on conflict do nothing;
    alter table public.rooms rename column state to state_backup;
  end if;
end;
$$;

drop function if exists public.room_merge(jsonb, jsonb);

-- key = value pairs checked the same way for create and apply ("" value = delete)
create or replace function public.room_put(p_code text, p_changes jsonb)
returns void
language plpgsql set search_path = ''
as $$
begin
  if jsonb_typeof(p_changes) <> 'object' then
    raise exception 'bad changes';
  end if;
  if exists (select 1 from jsonb_each(p_changes) e
             where e.key !~ '^[0-9a-z_:-]{1,40}$'
                or jsonb_typeof(e.value) <> 'string'
                or (e.value #>> '{}') !~ '^[0-9a-z.:_-]{0,2000}$') then
    raise exception 'bad changes';
  end if;
  delete from public.room_cells c
    using jsonb_each_text(p_changes) e
    where c.code = p_code and c.key = e.key and e.value = '';
  insert into public.room_cells (code, key, value)
    select p_code, e.key, e.value from jsonb_each_text(p_changes) e where e.value <> ''
    on conflict (code, key) do update set value = excluded.value;
  if (select count(*) from public.room_cells c where c.code = p_code) > 20000 then
    raise exception 'room full';
  end if;
end;
$$;

-- returns false when the code is already taken
create or replace function public.room_create(p_code text, p_v text, p_state jsonb, p_name text)
returns boolean
language plpgsql security definer set search_path = ''
as $$
begin
  insert into public.rooms (code, v, name)
  values (p_code, p_v, left(btrim(p_name), 30))
  on conflict (code) do nothing;
  if not found then
    return false;
  end if;
  perform public.room_put(p_code, coalesce(p_state, '{}'::jsonb));
  return true;
end;
$$;

-- returns null when the room does not exist
create or replace function public.room_get(p_code text)
returns jsonb
language sql security definer set search_path = ''
as $$
  select jsonb_build_object('v', t.v, 'rev', t.rev, 'name', t.name,
    'state', coalesce((select jsonb_object_agg(c.key, c.value) from public.room_cells c where c.code = t.code), '{}'::jsonb))
  from public.rooms t where t.code = p_code;
$$;

-- applies changes ({"key":"value", "gone":""}) or clears, then broadcasts them to the room
create or replace function public.room_apply(p_code text, p_changes jsonb, p_clear boolean)
returns bigint
language plpgsql security definer set search_path = ''
as $$
declare
  r bigint;
begin
  -- the row lock taken here keeps changes to one room in order
  update public.rooms t set rev = t.rev + 1
  where t.code = p_code returning t.rev into r;
  if not found then
    raise exception 'room not found';
  end if;

  if p_clear then
    delete from public.room_cells c where c.code = p_code;
  else
    perform public.room_put(p_code, p_changes);
  end if;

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

revoke execute on function public.room_put(text, jsonb) from public, anon, authenticated;
grant execute on function public.room_create(text, text, jsonb, text) to anon, authenticated;
grant execute on function public.room_get(text) to anon, authenticated;
grant execute on function public.room_apply(text, jsonb, boolean) to anon, authenticated;
