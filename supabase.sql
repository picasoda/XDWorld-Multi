-- XDWorld-Multi room storage: run in Supabase Dashboard > SQL Editor (safe to run again).
-- One row per room. The shared state is a string of single characters ([0-9a-z], "." = empty).
-- The server only knows "position N = character". What each position means is decided by the page,
-- so adding features to the page needs no change here.
-- Clients cannot touch the table directly, only the functions below.

-- old pixel-paint storage (no longer used)
drop function if exists public.paint_create(text, text, text);
drop function if exists public.paint_create(text, text, text, text);
drop function if exists public.paint_get(text);
drop function if exists public.paint_apply(text, jsonb, boolean);
drop function if exists public.paint_alive(text, int, boolean);
drop function if exists public.paint_list();
drop table if exists public.paint_rooms;

create table if not exists public.rooms (
  code  text primary key check (code ~ '^[A-Z2-9]{5}$'),
  v     text not null,
  state text not null default '' check (length(state) <= 65536 and state ~ '^[0-9a-z.]*$'),
  rev   bigint not null default 0,
  name  text not null default '' check (length(name) <= 30)
);

alter table public.rooms enable row level security;
revoke all on table public.rooms from anon, authenticated;

-- returns false when the code is already taken
create or replace function public.room_create(p_code text, p_v text, p_state text, p_name text)
returns boolean
language plpgsql security definer set search_path = ''
as $$
begin
  insert into public.rooms (code, v, state, name) values (p_code, p_v, p_state, left(btrim(p_name), 30))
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

-- applies changes ({"3":[1,2],".":[5]} = character: positions) or clears, then broadcasts them to the room
create or replace function public.room_apply(p_code text, p_changes jsonb, p_clear boolean)
returns bigint
language plpgsql security definer set search_path = ''
as $$
declare
  s text;
  chars text[];
  n int;
  k text;
  val jsonb;
  i int;
  r bigint;
begin
  select t.state into s from public.rooms t where t.code = p_code for update;
  if not found then
    raise exception 'room not found';
  end if;

  if p_clear then
    s := '';
  else
    chars := coalesce(string_to_array(nullif(s, ''), null), '{}'::text[]);
    for k, val in select key, value from jsonb_each(p_changes) loop
      if k !~ '^[0-9a-z.]$' or jsonb_typeof(val) <> 'array' or jsonb_array_length(val) > 65536 then
        raise exception 'bad changes';
      end if;
      for i in select value::int from jsonb_array_elements_text(val) loop
        if i < 0 or i >= 65536 then
          raise exception 'bad position';
        end if;
        n := coalesce(array_length(chars, 1), 0);
        if i >= n then
          chars := chars || array_fill('.'::text, array[i + 1 - n]);   -- grows when a new feature uses later positions
        end if;
        chars[i + 1] := k;
      end loop;
    end loop;
    s := array_to_string(chars, '');
  end if;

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

grant execute on function public.room_create(text, text, text, text) to anon, authenticated;
grant execute on function public.room_get(text) to anon, authenticated;
grant execute on function public.room_apply(text, jsonb, boolean) to anon, authenticated;
