begin;

-- This table is deliberately inaccessible to browsers, even with a signed-in JWT.
-- All mutations and character ownership checks happen in the authoritative game server.
create table public.nirvana_characters (
    id uuid primary key,
    owner_id uuid not null references auth.users(id) on delete cascade,
    data jsonb not null,
    name_key text generated always as (lower(data->>'name')) stored not null,
    constraint nirvana_character_shape check (
        jsonb_typeof(data) = 'object'
        and (data->>'id') is not distinct from id::text
        and (data->>'owner') is not distinct from owner_id::text
        and jsonb_typeof(data->'name') is not distinct from 'string'
        and char_length(data->>'name') between 2 and 20
        and octet_length(data::text) < 131072
    ),
    constraint nirvana_character_name_unique unique (name_key)
);

create index nirvana_characters_owner_id_idx on public.nirvana_characters(owner_id);
alter table public.nirvana_characters enable row level security;
revoke all on table public.nirvana_characters from public, anon, authenticated, service_role;
grant select, insert, update on table public.nirvana_characters to service_role;

commit;
