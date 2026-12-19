begin;

create table public.nirvana_weapon_techniques (
    id text primary key,
    display_order smallint not null unique check (display_order between 1 and 100),
    definition jsonb not null,
    constraint nirvana_weapon_technique_identity check (
        jsonb_typeof(definition) = 'object'
        and (definition->>'id') is not distinct from id
        and coalesce(definition->>'target' in ('self', 'enemy'), false)
        and coalesce(definition->>'affinity' in ('any', 'tank', 'mage', 'venom'), false)
        and (definition->>'durationMs')::integer between 250 and 10000
        and (definition->>'cooldownMs')::integer between 6000 and 60000
    )
);
alter table public.nirvana_weapon_techniques enable row level security;
revoke all on table public.nirvana_weapon_techniques from public, anon, authenticated, service_role;
grant select on table public.nirvana_weapon_techniques to service_role;

create table public.nirvana_character_parameters (
    character_id uuid primary key references public.nirvana_characters(id) on delete cascade,
    level integer check (level between 1 and 100),
    xp integer not null check (xp >= 0),
    hp integer not null check (hp >= 0),
    hp_max integer check (hp_max >= hp),
    tp integer check (tp >= 0),
    tp_max integer check (tp_max >= tp),
    health_chakra integer not null check (health_chakra between 0 and 30),
    strength integer not null check (strength between 0 and 30),
    agility integer not null check (agility between 0 and 30),
    intellect integer not null check (intellect between 0 and 30),
    attack integer check (attack >= 1),
    critical_chance integer check (critical_chance between 0 and 100),
    accuracy integer check (accuracy between 0 and 100),
    evasion integer check (evasion between 0 and 100),
    physical_defense integer check (physical_defense >= 0),
    magic_resistance integer check (magic_resistance between 0 and 100),
    attack_delay_ms integer check (attack_delay_ms >= 100),
    move_delay_ms integer check (move_delay_ms >= 80),
    updated_at timestamptz not null default now()
);
alter table public.nirvana_character_parameters enable row level security;
revoke all on table public.nirvana_character_parameters from public, anon, authenticated, service_role;
grant select, insert, update on table public.nirvana_character_parameters to service_role;

create schema if not exists nirvana_private;
revoke all on schema nirvana_private from public, anon, authenticated;
grant usage on schema nirvana_private to service_role;

create function nirvana_private.sync_character_parameters()
returns trigger language plpgsql security invoker set search_path = ''
as $$
declare
    a jsonb := new.data->'attributes';
    p jsonb := new.data->'parameters';
begin
    insert into public.nirvana_character_parameters (
        character_id, level, xp, hp, hp_max, tp, tp_max, health_chakra, strength,
        agility, intellect, attack, critical_chance, accuracy, evasion, physical_defense, magic_resistance,
        attack_delay_ms, move_delay_ms
    ) values (
        new.id, (p->>'level')::integer, (new.data->>'xp')::integer, (new.data->>'health')::integer,
        (p->>'hpMax')::integer, coalesce((new.data->>'tp')::integer,(p->>'tp')::integer),
        (p->>'tpMax')::integer, coalesce((a->>'health')::integer,0), coalesce((a->>'strength')::integer,0),
        coalesce((a->>'agility')::integer,0), coalesce((a->>'intellect')::integer,0),
        (p->>'attack')::integer, (p->>'criticalChance')::integer, (p->>'accuracy')::integer,
        (p->>'evasion')::integer, (p->>'physicalDefense')::integer, (p->>'magicResistance')::integer,
        (p->>'attackDelayMs')::integer, (p->>'moveDelayMs')::integer
    )
    on conflict (character_id) do update set
        level=excluded.level, xp=excluded.xp, hp=excluded.hp, hp_max=excluded.hp_max,
        tp=excluded.tp, tp_max=excluded.tp_max, health_chakra=excluded.health_chakra,
        strength=excluded.strength, agility=excluded.agility, intellect=excluded.intellect,
        attack=excluded.attack, critical_chance=excluded.critical_chance, accuracy=excluded.accuracy,
        evasion=excluded.evasion, physical_defense=excluded.physical_defense, magic_resistance=excluded.magic_resistance,
        attack_delay_ms=excluded.attack_delay_ms, move_delay_ms=excluded.move_delay_ms, updated_at=now();
    return new;
end;
$$;
revoke all on function nirvana_private.sync_character_parameters() from public, anon, authenticated;
grant execute on function nirvana_private.sync_character_parameters() to service_role;

create trigger sync_nirvana_character_parameters
after insert or update of data on public.nirvana_characters
for each row execute function nirvana_private.sync_character_parameters();

-- Preserve existing saves. Values not yet measured are left null until that character is saved by the new server.
insert into public.nirvana_character_parameters(character_id, xp, hp, health_chakra, strength, agility, intellect)
select id, coalesce((data->>'xp')::integer,0), coalesce((data->>'health')::integer,0),
    coalesce((data->'attributes'->>'health')::integer,0), coalesce((data->'attributes'->>'strength')::integer,0),
    coalesce((data->'attributes'->>'agility')::integer,0), coalesce((data->'attributes'->>'intellect')::integer,0)
from public.nirvana_characters;

insert into public.nirvana_weapon_techniques(id,display_order,definition)
select id,display_order,definition from jsonb_to_recordset($catalog$
[{"display_order":1,"id":"attack","definition":{"id":"attack","name":"Filo creciente","description":"Aumenta tu ataque base un 20%.","category":"Ofensiva","target":"self","affinity":"any","durationMs":4500,"power":20,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":2,"id":"critical","definition":{"id":"critical","name":"Golpe profundo","description":"Aumenta el multiplicador de tus golpes críticos.","category":"Ofensiva","target":"self","affinity":"any","durationMs":5000,"power":25,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":3,"id":"bleed","definition":{"id":"bleed","name":"Herida abierta","description":"Quita un 4% de vida máxima por segundo.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":3000,"power":4,"cost":6,"cooldownMs":10000,"reach":3}},{"display_order":4,"id":"poison","definition":{"id":"poison","name":"Mordedura de víbora","description":"Inflige daño venenoso durante cuatro segundos.","category":"Ofensiva","target":"enemy","affinity":"venom","durationMs":4000,"power":3,"cost":6,"cooldownMs":11000,"reach":3}},{"display_order":5,"id":"push","definition":{"id":"push","name":"Empuje","description":"Empuja una casilla y deja un breve rastro. No atraviesa obstáculos.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":1500,"power":1,"cost":4,"cooldownMs":7000,"reach":2}},{"display_order":6,"id":"pull","definition":{"id":"pull","name":"Gancho","description":"Jala una casilla hacia ti, sin atravesar obstáculos.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":1500,"power":1,"cost":4,"cooldownMs":7000,"reach":3}},{"display_order":7,"id":"no-hp-heal","definition":{"id":"no-hp-heal","name":"Herida sellada","description":"Bloquea curaciones activas de HP.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":4500,"power":100,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":8,"id":"no-tp-heal","definition":{"id":"no-tp-heal","name":"Conducto sellado","description":"Bloquea curaciones activas de TP.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":4500,"power":100,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":9,"id":"no-hp-regen","definition":{"id":"no-hp-regen","name":"Pulso marchito","description":"Interrumpe la regeneración natural de HP.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":5000,"power":100,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":10,"id":"no-tp-regen","definition":{"id":"no-tp-regen","name":"Pulso apagado","description":"Interrumpe la regeneración natural de TP.","category":"Ofensiva","target":"enemy","affinity":"any","durationMs":5000,"power":100,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":11,"id":"fire","definition":{"id":"fire","name":"Filo ígneo","description":"Añade daño mágico de fuego a tus golpes.","category":"Ofensiva","target":"self","affinity":"mage","durationMs":5000,"power":35,"cost":6,"cooldownMs":10000,"reach":0}},{"display_order":12,"id":"ice","definition":{"id":"ice","name":"Filo glacial","description":"Añade daño mágico de hielo a tus golpes.","category":"Ofensiva","target":"self","affinity":"mage","durationMs":5000,"power":35,"cost":6,"cooldownMs":10000,"reach":0}},{"display_order":13,"id":"thunder","definition":{"id":"thunder","name":"Filo de tormenta","description":"Añade daño mágico de trueno a tus golpes.","category":"Ofensiva","target":"self","affinity":"mage","durationMs":5000,"power":35,"cost":6,"cooldownMs":10000,"reach":0}},{"display_order":14,"id":"venom","definition":{"id":"venom","name":"Ungir de veneno","description":"Añade daño de veneno a tus golpes y potencia tu veneno periódico.","category":"Ofensiva","target":"self","affinity":"venom","durationMs":5000,"power":30,"cost":6,"cooldownMs":10000,"reach":0}},{"display_order":15,"id":"defense","definition":{"id":"defense","name":"Guardia firme","description":"Sube tu defensa física plana.","category":"Defensiva","target":"self","affinity":"any","durationMs":4500,"power":2,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":16,"id":"absorb","definition":{"id":"absorb","name":"Espalda de hierro","description":"Absorbe un 30% del daño físico recibido.","category":"Defensiva","target":"self","affinity":"any","durationMs":4500,"power":30,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":17,"id":"reflect","definition":{"id":"reflect","name":"Espejo de acero","description":"Devuelve un 30% del daño que recibes.","category":"Defensiva","target":"self","affinity":"any","durationMs":4000,"power":30,"cost":5,"cooldownMs":9000,"reach":0}},{"display_order":18,"id":"magic-resist","definition":{"id":"magic-resist","name":"Piel rúnica","description":"Reduce el daño mágico recibido un 25%.","category":"Defensiva","target":"self","affinity":"any","durationMs":5000,"power":25,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":19,"id":"magic-absorb","definition":{"id":"magic-absorb","name":"Barricada arcana","description":"Absorbe un 35% del daño mágico recibido.","category":"Defensiva","target":"self","affinity":"any","durationMs":4000,"power":35,"cost":5,"cooldownMs":9000,"reach":0}},{"display_order":20,"id":"hp-leech","definition":{"id":"hp-leech","name":"Sangre prestada","description":"Recuperas HP equivalente al 25% del daño que hagas.","category":"Sustain","target":"self","affinity":"any","durationMs":5000,"power":25,"cost":5,"cooldownMs":9000,"reach":0}},{"display_order":21,"id":"tp-leech","definition":{"id":"tp-leech","name":"Pulso prestado","description":"Recuperas TP equivalente al 25% del daño que hagas.","category":"Sustain","target":"self","affinity":"any","durationMs":5000,"power":25,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":22,"id":"tp-drain","definition":{"id":"tp-drain","name":"Drenaje","description":"Drena un 20% del TP máximo por segundo.","category":"Sustain","target":"enemy","affinity":"any","durationMs":3000,"power":20,"cost":6,"cooldownMs":10000,"reach":3}},{"display_order":23,"id":"tp-zero","definition":{"id":"tp-zero","name":"Vacío","description":"Reduce el TP del objetivo a cero una vez y deja una marca breve.","category":"Sustain","target":"enemy","affinity":"any","durationMs":2000,"power":100,"cost":8,"cooldownMs":14000,"reach":3}},{"display_order":24,"id":"physical-immune","definition":{"id":"physical-immune","name":"Guardia perfecta","description":"Inmunidad física durante dos segundos.","category":"Sustain","target":"self","affinity":"any","durationMs":2000,"power":100,"cost":8,"cooldownMs":17000,"reach":0}},{"display_order":25,"id":"resist-stun","definition":{"id":"resist-stun","name":"Voluntad de hierro","description":"Reduce la duración del aturdimiento recibido.","category":"Sustain","target":"self","affinity":"any","durationMs":6000,"power":70,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":26,"id":"resist-root","definition":{"id":"resist-root","name":"Paso arraigado","description":"Reduce la duración de inmovilización recibida.","category":"Sustain","target":"self","affinity":"any","durationMs":6000,"power":70,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":27,"id":"resist-sleep","definition":{"id":"resist-sleep","name":"Vigilia","description":"Reduce la duración de sueño recibido.","category":"Sustain","target":"self","affinity":"any","durationMs":6000,"power":70,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":28,"id":"resist-blind","definition":{"id":"resist-blind","name":"Vista clara","description":"Reduce la duración de ceguera recibida.","category":"Sustain","target":"self","affinity":"any","durationMs":6000,"power":70,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":29,"id":"stun","definition":{"id":"stun","name":"Impacto de guardia","description":"Aturde brevemente. Comparte protección de 30 s con dormir.","category":"Control","target":"enemy","affinity":"tank","durationMs":650,"power":100,"cost":9,"cooldownMs":24000,"reach":1}},{"display_order":30,"id":"root","definition":{"id":"root","name":"Enredadera","description":"Impide movimiento sin impedir ataques.","category":"Control","target":"enemy","affinity":"any","durationMs":1600,"power":100,"cost":5,"cooldownMs":12000,"reach":3}},{"display_order":31,"id":"sleep","definition":{"id":"sleep","name":"Arrullo arcano","description":"Duerme brevemente; un golpe lo despierta. Comparte protección de 30 s con aturdir.","category":"Control","target":"enemy","affinity":"mage","durationMs":850,"power":100,"cost":9,"cooldownMs":26000,"reach":2}},{"display_order":32,"id":"blind","definition":{"id":"blind","name":"Polvo brillante","description":"Reduce el acierto; no impide atacar.","category":"Control","target":"enemy","affinity":"any","durationMs":2500,"power":25,"cost":5,"cooldownMs":10000,"reach":3}},{"display_order":33,"id":"chakras","definition":{"id":"chakras","name":"Sintonía","description":"Da +2 temporal a cada chakra, sin gastar puntos.","category":"Buff","target":"self","affinity":"any","durationMs":5000,"power":2,"cost":5,"cooldownMs":9000,"reach":0}},{"display_order":34,"id":"hit","definition":{"id":"hit","name":"Pulso certero","description":"Aumenta el acierto en 15 puntos.","category":"Buff","target":"self","affinity":"any","durationMs":5000,"power":15,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":35,"id":"dodge","definition":{"id":"dodge","name":"Paso ligero","description":"Aumenta la evasión en 12 puntos.","category":"Buff","target":"self","affinity":"any","durationMs":4500,"power":12,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":36,"id":"attack-speed","definition":{"id":"attack-speed","name":"Ritmo de batalla","description":"Reduce el tiempo entre golpes básicos un 20%.","category":"Buff","target":"self","affinity":"any","durationMs":4500,"power":20,"cost":5,"cooldownMs":9000,"reach":0}},{"display_order":37,"id":"move-speed","definition":{"id":"move-speed","name":"Viento a favor","description":"Reduce el tiempo entre pasos un 20%.","category":"Buff","target":"self","affinity":"any","durationMs":4500,"power":20,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":38,"id":"xp","definition":{"id":"xp","name":"Meditación","description":"Sube la experiencia de combate un 15% mientras dura.","category":"Buff","target":"self","affinity":"any","durationMs":8000,"power":15,"cost":5,"cooldownMs":13000,"reach":0}},{"display_order":39,"id":"hp-regen","definition":{"id":"hp-regen","name":"Aliento sano","description":"Suma 2 HP por intervalo de recuperación.","category":"Buff","target":"self","affinity":"any","durationMs":6500,"power":2,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":40,"id":"tp-regen","definition":{"id":"tp-regen","name":"Aliento vital","description":"Suma 3 TP por intervalo de recuperación.","category":"Buff","target":"self","affinity":"any","durationMs":6500,"power":3,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":41,"id":"range","definition":{"id":"range","name":"Empuñadura larga","description":"Añade una casilla al alcance de tu arma.","category":"Buff","target":"self","affinity":"any","durationMs":5000,"power":1,"cost":4,"cooldownMs":9000,"reach":0}},{"display_order":42,"id":"slow-attack","definition":{"id":"slow-attack","name":"Peso de plomo","description":"Aumenta el tiempo entre ataques del objetivo un 30%.","category":"Debuff","target":"enemy","affinity":"any","durationMs":4500,"power":30,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":43,"id":"slow-move","definition":{"id":"slow-move","name":"Paso pesado","description":"Aumenta el tiempo entre pasos del objetivo un 35%.","category":"Debuff","target":"enemy","affinity":"any","durationMs":4500,"power":35,"cost":4,"cooldownMs":7000,"reach":3}},{"display_order":44,"id":"weak-chakras","definition":{"id":"weak-chakras","name":"Sello del cauce","description":"Debilita los chakras: baja ataque, evasión y resistencia del enemigo.","category":"Debuff","target":"enemy","affinity":"any","durationMs":4200,"power":3,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":45,"id":"max-hp","definition":{"id":"max-hp","name":"Desgaste","description":"Reduce temporalmente la vida máxima un 15%.","category":"Debuff","target":"enemy","affinity":"any","durationMs":4500,"power":15,"cost":6,"cooldownMs":12000,"reach":3}},{"display_order":46,"id":"weak-defense","definition":{"id":"weak-defense","name":"Romper defensa","description":"Reduce la defensa física plana.","category":"Debuff","target":"enemy","affinity":"any","durationMs":5000,"power":2,"cost":4,"cooldownMs":9000,"reach":3}},{"display_order":47,"id":"weak-magic","definition":{"id":"weak-magic","name":"Quebrar runas","description":"Reduce resistencia mágica en 20 puntos.","category":"Debuff","target":"enemy","affinity":"any","durationMs":5000,"power":20,"cost":4,"cooldownMs":9000,"reach":3}}]
$catalog$::jsonb) as s(id text,display_order smallint,definition jsonb);

commit;
