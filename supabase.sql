-- XDWorld-Multi pixel paint: run in Supabase Dashboard > SQL Editor (safe to run again).
-- One row per room. Clients cannot touch the table directly, only the functions below.

create table if not exists public.paint_rooms (
  code  text primary key check (code ~ '^[A-Z2-9]{5}$'),
  v     text not null,
  cells text not null check (length(cells) = 4096 and cells !~ '[^0-7.]'),
  rev   bigint not null default 0
);

-- room name, and "host has it open" signal for the room list (host refreshes alive_at every 60s)
alter table public.paint_rooms add column if not exists name text not null default '' check (length(name) <= 30);
alter table public.paint_rooms add column if not exists alive_at timestamptz;
alter table public.paint_rooms add column if not exists people int not null default 0;

alter table public.paint_rooms enable row level security;
revoke all on table public.paint_rooms from anon, authenticated;

-- returns false when the code is already taken
drop function if exists public.paint_create(text, text, text);
create or replace function public.paint_create(p_code text, p_v text, p_cells text, p_name text)
returns boolean
language plpgsql security definer set search_path = ''
as $$
begin
  insert into public.paint_rooms (code, v, cells, name) values (p_code, p_v, p_cells, left(btrim(p_name), 30))
  on conflict (code) do nothing;
  return found;
end;
$$;

-- returns null when the room does not exist
create or replace function public.paint_get(p_code text)
returns jsonb
language sql security definer set search_path = ''
as $$
  select jsonb_build_object('v', v, 'cells', cells, 'rev', rev, 'name', name)
  from public.paint_rooms where code = p_code;
$$;

-- host: "still open, N people" (p_open = false when the host leaves)
create or replace function public.paint_alive(p_code text, p_people int, p_open boolean)
returns void
language sql security definer set search_path = ''
as $$
  update public.paint_rooms
  set alive_at = case when p_open then now() end, people = greatest(0, least(p_people, 999))
  where code = p_code;
$$;

-- open rooms: host signal within the last 150 s (two missed beats)
create or replace function public.paint_list()
returns jsonb
language sql security definer set search_path = ''
as $$
  select coalesce(jsonb_agg(jsonb_build_object('code', code, 'name', name, 'people', people) order by alive_at desc), '[]'::jsonb)
  from (select code, name, people, alive_at from public.paint_rooms
        where alive_at > now() - interval '150 seconds' order by alive_at desc limit 100) t;
$$;

-- applies changes ({"2":[1,2],"-":[5]}) or clears, then broadcasts them to the room
create or replace function public.paint_apply(p_code text, p_changes jsonb, p_clear boolean)
returns bigint
language plpgsql security definer set search_path = ''
as $$
declare
  s text;
  chars text[];
  k text;
  val jsonb;
  i int;
  r bigint;
begin
  select t.cells into s from public.paint_rooms t where t.code = p_code for update;
  if not found then
    raise exception 'room not found';
  end if;

  if p_clear then
    s := repeat('.', 4096);
  else
    chars := string_to_array(s, null);
    for k, val in select key, value from jsonb_each(p_changes) loop
      if k !~ '^[0-7-]$' or jsonb_typeof(val) <> 'array' or jsonb_array_length(val) > 4096 then
        raise exception 'bad changes';
      end if;
      for i in select value::int from jsonb_array_elements_text(val) loop
        if i < 0 or i > 4095 then
          raise exception 'bad cell';
        end if;
        chars[i + 1] := case when k = '-' then '.' else k end;
      end loop;
    end loop;
    s := array_to_string(chars, '');
  end if;

  update public.paint_rooms t set cells = s, rev = t.rev + 1
  where t.code = p_code returning t.rev into r;

  perform realtime.send(
    payload => case when p_clear
      then jsonb_build_object('rev', r, 'clear', true)
      else jsonb_build_object('rev', r, 'c', p_changes) end,
    event   => 'paint',
    topic   => 'paint:' || p_code,
    private => false
  );
  return r;
end;
$$;

grant execute on function public.paint_create(text, text, text, text) to anon, authenticated;
grant execute on function public.paint_alive(text, int, boolean) to anon, authenticated;
grant execute on function public.paint_list() to anon, authenticated;
grant execute on function public.paint_get(text) to anon, authenticated;
grant execute on function public.paint_apply(text, jsonb, boolean) to anon, authenticated;
