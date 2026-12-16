-- XDWorld-Multi pixel paint: run in Supabase Dashboard > SQL Editor (safe to run again).
-- One row per room. Clients cannot touch the table directly, only the functions below.

create table if not exists public.paint_rooms (
  code  text primary key check (code ~ '^[A-Z2-9]{5}$'),
  v     text not null,
  cells text not null check (length(cells) in (4096, 8192) and cells !~ '[^0-7.]'),
  rev   bigint not null default 0
);

-- room name
alter table public.paint_rooms add column if not exists name text not null default '' check (length(name) <= 30);

-- removed: open-room list (rooms are joined by code only)
drop function if exists public.paint_alive(text, int, boolean);
drop function if exists public.paint_list();
alter table public.paint_rooms drop column if exists alive_at;
alter table public.paint_rooms drop column if exists people;

-- cells = 4096 colors + 4096 dig levels ('.' = 0). Old rooms (4096) get the dig part on next change
alter table public.paint_rooms drop constraint if exists paint_rooms_cells_check;
alter table public.paint_rooms add constraint paint_rooms_cells_check check (length(cells) in (4096, 8192) and cells !~ '[^0-7.]');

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
    s := repeat('.', 8192);
  else
    if length(s) = 4096 then
      s := s || repeat('.', 4096);
    end if;
    chars := string_to_array(s, null);
    for k, val in select key, value from jsonb_each(p_changes) loop
      if k !~ '^([0-7-]|d[0-5])$' or jsonb_typeof(val) <> 'array' or jsonb_array_length(val) > 4096 then
        raise exception 'bad changes';
      end if;
      for i in select value::int from jsonb_array_elements_text(val) loop
        if i < 0 or i > 4095 then
          raise exception 'bad cell';
        end if;
        if k like 'd%' then
          chars[4096 + i + 1] := case when k = 'd0' then '.' else right(k, 1) end;
        else
          chars[i + 1] := case when k = '-' then '.' else k end;
        end if;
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
grant execute on function public.paint_get(text) to anon, authenticated;
grant execute on function public.paint_apply(text, jsonb, boolean) to anon, authenticated;
