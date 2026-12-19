namespace NirvanaOnline.Local;

internal sealed partial class LocalWorld
{
    private static readonly TimeSpan RecoveryPeriod = TimeSpan.FromSeconds(3);
    private sealed record ActiveEffect(string Id, int Power, DateTimeOffset Until, Guid Source,
        DateTimeOffset NextTick, int TicksLeft = 0);
    private readonly Dictionary<string, Dictionary<string, ActiveEffect>> effects = [];
    private readonly Dictionary<string, DateTimeOffset> controlProtected = [];
    private readonly Dictionary<Guid, DateTimeOffset> recovering = [];
    private readonly Dictionary<Guid, DateTimeOffset> techniqueReady = [];
    private static readonly string[] Elements = ["fire", "ice", "thunder"];

    private static string Key(Character p) => "p:" + p.Id.ToString("N");
    private static string Key(Enemy e) => "e:" + e.Spawn.Id;
    private static Tile Position(Enemy e) => e.Position ?? new(e.Spawn.X, e.Spawn.Y);
    private Dictionary<string, ActiveEffect> Active(string key)
    {
        if (!effects.TryGetValue(key, out var map)) effects[key] = map = [];
        return map;
    }
    private int Power(string key, string id, DateTimeOffset now) =>
        effects.TryGetValue(key, out var map) && map.TryGetValue(id, out var effect) && effect.Until > now ? effect.Power : 0;
    private static int Proportion(int value, int percent) => (int)((long)value * percent / 100);
    private static int Loss(int value, int percent) => Math.Clamp(value - Proportion(value, percent), 0, value);
    private void ClearOwnEffects(Character p)
    {
        if (effects.TryGetValue(Key(p),out var map))
            foreach (var id in map.Values.Where(e=>e.Source==p.Id).Select(e=>e.Id).ToArray()) map.Remove(id);
    }
    private bool Incapacitated(string key, DateTimeOffset now) => Power(key, "stun", now) + Power(key, "sleep", now) > 0;
    private IEnumerable<object> VisibleEffects(string key, DateTimeOffset now) =>
        effects.TryGetValue(key, out var map) ? map.Values.Where(effect => effect.Until > now)
            .Select(effect => new { effect.Id, remainingMs = (int)(effect.Until-now).TotalMilliseconds }) : [];

    private Attributes Effective(Character p, DateTimeOffset now)
    {
        var a = Stats(p);
        var delta = Power(Key(p), "chakras", now) - Power(Key(p), "weak-chakras", now);
        return new(Math.Max(0, a.Health + delta), Math.Max(0, a.Strength + delta),
            Math.Max(0, a.Agility + delta), Math.Max(0, a.Intellect + delta));
    }
    private int MaximumTp(Character p) => 24 + Stats(p).Intellect * 2 + (Level(p) - 1) * 2;
    private int CurrentTp(Character p) => Math.Clamp(p.Tp ?? MaximumTp(p), 0, MaximumTp(p));
    private int MaximumTp(Enemy e) => e.Type.Tp;
    private int MaximumHp(Enemy e, DateTimeOffset now) =>
        Math.Max(1, Loss(e.Type.Health, Power(Key(e), "max-hp", now)));
    private int AttackDelay(Character p, DateTimeOffset now) => Math.Max(100,
        Definition.Rules.AttackDelayMs + Progression.Weapon(p.Weapon).Tempo + (p.Shield ? 70 : 0)
        + Proportion(Definition.Rules.AttackDelayMs, Power(Key(p),"slow-attack",now) - Power(Key(p),"attack-speed",now)));
    private int AttackRange(Character p, DateTimeOffset now) => Progression.Weapon(p.Weapon).Range + Power(Key(p), "range", now);
    private int MoveDelay(Character p, DateTimeOffset now) => Math.Max(80,
        Definition.Rules.MoveDelayMs + Proportion(Definition.Rules.MoveDelayMs, Power(Key(p),"slow-move",now) - Power(Key(p),"move-speed",now)));
    private int CritChance(Attributes a) => Math.Min(22, a.Agility);
    private CombatParameters Measure(Character p, DateTimeOffset now = default, bool temporary = false)
    {
        var stats = temporary ? Effective(p,now) : Stats(p);
        var key = Key(p);
        var baseAttack = Definition.Rules.Attack + Level(p) - 1;
        var attack = Math.Max(1, baseAttack + Progression.WeaponPower(Progression.Weapon(p.Weapon),stats) - (p.Shield ? 1 : 0));
        return new(Level(p), p.Xp, p.Health, MaxHealth(p), CurrentTp(p), MaximumTp(p),
            stats.Strength, stats.Agility, stats.Health, stats.Intellect,
            attack + (temporary ? Proportion(baseAttack, Power(key,"attack",now)) : 0), CritChance(stats),
            Math.Clamp(Progression.Accuracy(stats, 18) + (temporary ? Power(key, "hit", now) - Power(key,"blind",now) : 0), 0, 100),
            Math.Min(45, Progression.Dodge(stats) + (temporary ? Power(key, "dodge", now) : 0)),
            Progression.Block(stats,p.Shield) + (temporary ? Power(key,"defense",now) : 0),
            Math.Min(60, stats.Intellect / 2 + (temporary ? Power(key,"magic-resist",now) : 0)),
            temporary ? AttackDelay(p,now) : Math.Max(100, Definition.Rules.AttackDelayMs + Progression.Weapon(p.Weapon).Tempo + (p.Shield ? 70 : 0)),
            temporary ? MoveDelay(p,now) : Definition.Rules.MoveDelayMs);
    }

    private async Task<(Character, string)> UseTechnique(Character p, string? target, DateTimeOffset now)
    {
        var t = Techniques.Get(p.Technique);
        if (!TechniqueBook.Allows(t,p)) throw new GameError("Esa técnica no pertenece a tu afinidad.", 403);
        if (techniqueReady.TryGetValue(p.Id,out var ready) && now < ready)
            throw new GameError("La técnica todavía se está recuperando.",429);
        if (CurrentTp(p) < t.Cost) throw new GameError("No tienes suficiente TP.",409);

        Enemy? enemy = null;
        string key = Key(p);
        if (t.Target == "enemy")
        {
            if (target is null || !enemies.TryGetValue(target,out enemy) || enemy.Health <= 0)
                throw new GameError("Selecciona un enemigo visible.",409);
            var pos = Position(enemy);
            if (!InRange(p,pos.X,pos.Y,t.Reach)) throw new GameError("El enemigo está fuera de alcance.",409);
            key = Key(enemy);
            if (t.Id is "stun" or "sleep" && controlProtected.TryGetValue(key,out var immune) && immune > now)
                throw new GameError("Ese enemigo está protegido temporalmente contra aturdir y dormir.",409);
        }
        else if (target is not null)
            throw new GameError("Esta técnica solo se aplica a tu personaje.",400);

        var projected = p with { Tp = CurrentTp(p) - t.Cost };
        var poison = Power(Key(p),"venom",now);
        var power = t.Id == "poison" ? t.Power + Proportion(t.Power,poison) + (poison > 0 ? 1 : 0) : t.Power;
        var ticking = t.Id is "poison" or "bleed" or "tp-drain";
        var tickCount = ticking ? t.DurationMs / 1000 : 0;
        var fx = new ActiveEffect(t.Id,power,now.AddMilliseconds(t.DurationMs),p.Id,now.AddSeconds(1),tickCount);
        var note = t.Name + " · " + t.DurationMs / 1000.0 + " s";
        if (enemy is not null)
        {
            enemy = enemy with { Aggro = p.Id };
            if (t.Id is "push" or "pull")
            {
                var shifted = Shift(enemy,p.X,p.Y,t.Id == "pull",now);
                if (shifted == Position(enemy)) note = t.Name + " · Desplazamiento bloqueado";
                else enemy = enemy with { Position = shifted, NextMove = now.AddMilliseconds(550) };
            }
            if (t.Id == "tp-zero") enemy = enemy with { Tp = 0 };
            if (t.Id == "max-hp") enemy = enemy with { Health = Math.Min(enemy.Health, Math.Max(1,Loss(enemy.Type.Health,t.Power))) };
        }

        await Save(projected);
        techniqueReady[p.Id] = now.AddMilliseconds(t.CooldownMs);
        var active = Active(key);
        // Unique per effect. Refreshing never duplicates ticks or lets a weaker hit replace a stronger live one.
        if (!active.TryGetValue(t.Id,out var previous) || previous.Until <= now || previous.Power <= power)
            active[t.Id] = fx;
        if (t.Id is "stun" or "sleep") controlProtected[key] = now.AddSeconds(30);
        if (enemy is not null) enemies[enemy.Spawn.Id] = enemy;
        return (projected,note);
    }

    private Tile Shift(Enemy enemy, int x, int y, bool toward, DateTimeOffset now)
    {
        var from = Position(enemy);
        var dx = x - from.X;
        var dy = y - from.Y;
        var sign = toward ? 1 : -1;
        var step = Math.Abs(dx) >= Math.Abs(dy) && dx != 0
            ? new Tile(from.X + sign*Math.Sign(dx),from.Y)
            : new Tile(from.X,from.Y + sign*Math.Sign(dy));
        return step != from && OpenEnemyTile(enemy,step,now) ? step : from;
    }

    private bool OpenEnemyTile(Enemy enemy, Tile tile, DateTimeOffset now) =>
        Definition.IsWalkable(tile.X,tile.Y) && !IsNpc(tile.X,tile.Y)
        && !players.Values.Any(p => p.X==tile.X && p.Y==tile.Y && IsPresent(p,now))
        && !enemies.Values.Any(e => e.Spawn.Id != enemy.Spawn.Id && e.Health>0 && Position(e)==tile);

    private void ApplyEnemyControl(Enemy enemy, Character victim, DateTimeOffset now)
    {
        var kind = enemy.Type.Control;
        if (kind is null || Random.Shared.Next(100) >= 20) return;
        var key = Key(victim);
        if (controlProtected.TryGetValue(key,out var until) && until > now) return;
        var duration = Loss(kind is "stun" or "sleep" ? 650 : 1400,Power(key,"resist-"+kind,now));
        if (duration <= 0) return;
        Active(key)[kind] = new(kind,kind == "blind" ? 25 : 100,now.AddMilliseconds(duration),Guid.Empty,now);
        controlProtected[key] = now.AddSeconds(30);
    }

    private async Task AdvanceCombat(DateTimeOffset now)
    {
        foreach (var original in enemies.Values.ToArray())
        {
            if (original.Health <= 0) continue;
            var e = original;
            var key = Key(e);
            if (effects.TryGetValue(key,out var map))
            {
                foreach (var fx in map.Values.Where(f => f.TicksLeft > 0 && f.NextTick <= now).ToArray())
                {
                    var count = Math.Min(fx.TicksLeft, 1 + (int)Math.Min(10,(now-fx.NextTick).TotalSeconds));
                    if (fx.Id == "tp-drain")
                        e = e with { Tp = Math.Max(0,e.Tp - Math.Max(1,Proportion(MaximumTp(e),fx.Power))*count) };
                    else
                        e = e with { Health = Math.Max(0,e.Health - Math.Max(1,Proportion(e.Type.Health,fx.Power))*count) };
                    map[fx.Id] = fx with { NextTick = fx.NextTick.AddSeconds(count), TicksLeft = fx.TicksLeft-count };
                    if (e.Health == 0)
                    {
                        if (players.TryGetValue(fx.Source,out var player))
                        {
                            try { await Save(AwardKill(player,e,now).Player); }
                            catch
                            {
                                // A failed durable save cannot consume the lethal tick.
                                map[fx.Id] = fx;
                                throw;
                            }
                        }
                        e = e with { RespawnAt = now.AddSeconds(Definition.Rules.RespawnSeconds) };
                        break;
                    }
                    // Publish a nonlethal tick before another effect can attempt a durable kill.
                    enemies[e.Spawn.Id]=e;
                }
            }
            if (e.Health > 0 && e.Aggro is not null)
            {
                var pos = Position(e);
                if (players.TryGetValue(e.Aggro.Value,out var quarry) && IsPresent(quarry,now) &&
                    Distance(quarry,pos.X,pos.Y) is > 1 and <= 5 && now >= e.NextMove &&
                    Math.Abs(pos.X-e.Spawn.X) + Math.Abs(pos.Y-e.Spawn.Y) < 4 &&
                    !Incapacitated(key,now) && Power(key,"root",now)==0)
                {
                    var step = Shift(e,quarry.X,quarry.Y,true,now);
                    e = e with { Position = step, NextMove = now.AddMilliseconds(850 + Proportion(850, Power(key,"slow-move",now))) };
                }
                if (e.NextRecovery == default) e = e with { NextRecovery=now.Add(RecoveryPeriod) };
                else if (now >= e.NextRecovery)
                {
                    var hp = Power(key,"no-hp-regen",now)>0 ? 0 : 1;
                    var tp = Power(key,"no-tp-regen",now)>0 ? 0 : 2;
                    var current = e.Tp;
                    if (e.Type.Magic && e.Health <= MaximumHp(e,now)/3 && current>=6 && Power(key,"no-hp-heal",now)==0)
                    { hp += 3; current -= 6; }
                    else if (e.Type.Magic && current<4 && Power(key,"no-tp-heal",now)==0) tp += 3;
                    e = e with { Health=Math.Min(MaximumHp(e,now),e.Health+hp),
                        Tp=Math.Min(MaximumTp(e),current+tp), NextRecovery=now.Add(RecoveryPeriod) };
                }
            }
            enemies[e.Spawn.Id]=e;
        }
        foreach (var (key,map) in effects.ToArray())
        {
            foreach (var id in map.Values.Where(f=>f.TicksLeft==0 && f.Until<=now).Select(f=>f.Id).ToArray())
                map.Remove(id);
            if (map.Count==0) effects.Remove(key);
        }
        foreach (var key in controlProtected.Where(x=>x.Value<=now).Select(x=>x.Key).ToArray()) controlProtected.Remove(key);
    }

    private async Task<Character> Recover(Character p, DateTimeOffset now)
    {
        if (!recovering.TryGetValue(p.Id,out var last))
        { recovering[p.Id]=now; return p; }
        if (now-last < RecoveryPeriod) return p;
        var key=Key(p);
        var hp=Power(key,"no-hp-regen",now)>0 ? 0 : 1+Power(key,"hp-regen",now);
        var tp=Power(key,"no-tp-regen",now)>0 ? 0 : 3+Power(key,"tp-regen",now);
        var next=p with { Health=Math.Min(MaxHealth(p),p.Health+hp), Tp=Math.Min(MaximumTp(p),CurrentTp(p)+tp) };
        if (next.Health!=p.Health || next.Tp!=CurrentTp(p)) await Save(next);
        recovering[p.Id]=now;
        return next;
    }
}
