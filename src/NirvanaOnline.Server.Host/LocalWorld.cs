using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NirvanaOnline.Local;

public sealed record GameAction(string? Kind, int Dx = 0, int Dy = 0, string? Target = null);
public sealed class GameError(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

internal sealed record Character(Guid Id, string Name, string TokenHash, int X, int Y, int Health, int Xp,
    int QuestKills, string QuestState, Dictionary<string, int> Inventory, string? Vocation = null,
    Appearance? Appearance = null, string? Weapon = null, bool Shield = false, Attributes? Attributes = null,
    int Ward = 0, int Familiar = 0, Guid? Owner = null, int? Tp = null, string? Tradition = null,
    string? Technique = null, CombatParameters? Parameters = null);

internal sealed partial class LocalWorld
{
    private sealed record Enemy(EnemySpawn Spawn, EnemyType Type, int Health, DateTimeOffset RespawnAt,
        int Tp, Tile? Position = null, Guid? Aggro = null, DateTimeOffset NextMove = default,
        DateTimeOffset NextCounter = default, DateTimeOffset NextRecovery = default);
    private readonly SemaphoreSlim gate = new(1);
    private readonly ICharacterStore store;
    internal const int HostedLimit = 500;
    private readonly Dictionary<Guid, Character> players;
    private readonly Dictionary<string, Enemy> enemies;
    private readonly Dictionary<Guid, DateTimeOffset> seen = [];
    private readonly Dictionary<Guid, DateTimeOffset> moved = [];
    private readonly Dictionary<Guid, DateTimeOffset> attacked = [];
    private readonly Dictionary<Guid, DateTimeOffset> skilled = [];
    private const int CounterCap = 1_000_000;
    public WorldDefinition Definition { get; }
    public TechniqueBook Techniques { get; }

    public LocalWorld(string worldPath, ICharacterStore store, Character[] initial, TechniqueBook techniques)
    {
        Definition = WorldDefinition.Load(worldPath);
        Techniques = techniques;
        this.store = store;
        players = initial.ToDictionary(p => p.Id);
        foreach (var p in players.Values.ToArray())
        {
            var next = !Definition.IsWalkable(p.X, p.Y) || IsNpc(p.X, p.Y) ||
                Definition.Enemies.Any(e => e.X == p.X && e.Y == p.Y)
                ? p with { X = Definition.Start.X, Y = Definition.Start.Y } : p;
            players[p.Id] = next with { Health = Math.Clamp(next.Health, 1, MaxHealth(next)) };
        }
        var types = Definition.EnemyTypes.ToDictionary(t => t.Id);
        enemies = Definition.Enemies.ToDictionary(e => e.Id,
            e => new Enemy(e, types[e.Type], types[e.Type].Health, DateTimeOffset.MinValue, types[e.Type].Tp));
    }

    public async Task<object> Create(string? name, string? vocation, Appearance? appearance, string? weapon, bool shield, Guid? owner = null, string? tradition = null, string? technique = null)
    {
        name = name?.Trim().Normalize();
        if (name is null || !Regex.IsMatch(name, @"\A[\p{L}\p{N}][\p{L}\p{N} _-]{1,19}\z"))
            throw new GameError("Usa un nombre de 2 a 20 caracteres.");
        await gate.WaitAsync();
        try
        {
            if (owner is null && players.Count >= 50) throw new GameError("Esta partida local llegó a 50 personajes.", 409);
            if (owner is not null && (players.Count >= HostedLimit || players.Values.Count(p => p.Owner == owner) >= 5))
                throw new GameError("Ya no quedan espacios para crear otro personaje.", 409);
            if (players.Values.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new GameError("Ya existe un personaje con ese nombre.", 409);
            var key = owner is null ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : "";
            var p = new Character(Guid.NewGuid(), name, owner is null ? Hash(key) : "", Definition.Start.X, Definition.Start.Y,
                Definition.Rules.StartingHealth, 0, 0, "new", [], Progression.Vocation(vocation).Id,
                Progression.Validate(appearance), Progression.Weapon(weapon).Id, shield, new(), Owner: owner,
                Tradition: TechniqueBook.Tradition(tradition), Technique: Techniques.Get(technique).Id);
            if (!TechniqueBook.Allows(Techniques.Get(p.Technique),p))
                throw new GameError("Esa técnica no pertenece a tu afinidad.",403);
            await Save(p);
            var now = DateTimeOffset.UtcNow;
            seen[p.Id] = now;
            return new { token = owner is null ? key : p.Id.ToString(), state = Snapshot(p, now) };
        }
        finally { gate.Release(); }
    }

    public async Task<object> State(string token, Guid? owner = null)
    {
        await gate.WaitAsync();
        try
        {
            var p = Find(token, owner);
            var now = DateTimeOffset.UtcNow;
            seen[p.Id] = now;
            Respawn(now);
            await AdvanceCombat(now);
            p = await Recover(players[p.Id],now);
            return Snapshot(p, now);
        }
        finally { gate.Release(); }
    }

    public async Task<object> Act(string token, GameAction action, Guid? owner = null)
    {
        await gate.WaitAsync();
        try
        {
            var p = Find(token, owner);
            var now = DateTimeOffset.UtcNow;
            seen[p.Id] = now;
            Respawn(now);
            await AdvanceCombat(now);
            p = await Recover(players[p.Id],now);
            string message;
            if (action.Kind is "attack" or "weapon-skill" or "skill" or "move" && Incapacitated(Key(p),now))
                throw new GameError("Estás bajo un efecto de control breve.",409);
            switch (action.Kind)
            {
                case "move":
                    if (!((action.Dx is -1 or 1 && action.Dy == 0) || (action.Dy is -1 or 1 && action.Dx == 0)))
                        throw new GameError("Solo puedes avanzar una casilla.");
                    if (Power(Key(p),"root",now)>0) throw new GameError("Estás inmovilizado momentáneamente.",409);
                    CheckDelay(moved, p.Id, now, MoveDelay(p,now));
                    var x = p.X + action.Dx;
                    var y = p.Y + action.Dy;
                    if (!Definition.IsWalkable(x, y) || IsNpc(x, y) ||
                        enemies.Values.Any(e => e.Health > 0 && Position(e) == new Tile(x,y)))
                        throw new GameError("No puedes pasar por aquí.", 409);
                    p = p with { X = x, Y = y };
                    await Save(p);
                    moved[p.Id] = now;
                    message = "";
                    break;
                case "attack":
                    (p, message) = await Strike(p, action.Target, now, null);
                    break;
                case "weapon-skill":
                    (p,message) = await UseTechnique(p, action.Target, now);
                    break;
                case "technique":
                    RequireRefuge(p);
                    var chosen = Techniques.Get(action.Target);
                    if (!TechniqueBook.Allows(chosen,p)) throw new GameError("Esa técnica no pertenece a tu afinidad.",403);
                    p = p with { Technique = chosen.Id };
                    await Save(p);
                    ClearOwnEffects(p);
                    message = "Técnica de arma equipada.";
                    break;
                case "skill":
                    var vocation = Progression.Vocation(p.Vocation);
                    CheckDelay(skilled, p.Id, now, vocation.Cooldown);
                    var stats = Effective(p,now);
                    if (vocation.Id == "tanque")
                    {
                        if (p.Ward > 0) throw new GameError("Tu bastión sigue activo.", 409);
                        p = p with { Ward = 2 };
                        await Save(p);
                        message = "Bastión activo: protege de los próximos dos contragolpes.";
                    }
                    else if (vocation.Id == "invocador")
                    {
                        if (p.Familiar > 0) throw new GameError("Tu familiar sigue activo.", 409);
                        p = p with { Familiar = 2 };
                        await Save(p);
                        message = "Tu familiar acompañará tus próximos dos golpes acertados.";
                    }
                    else if (vocation.Id == "curador")
                    {
                        var recipient = players.Values.Where(other => other.Id != p.Id &&
                            IsPresent(other, now) && other.Health < MaxHealth(other) && Power(Key(other),"no-hp-heal",now)==0 &&
                            InRange(p, other.X, other.Y, vocation.Range))
                            .OrderBy(other => Distance(p, other.X, other.Y)).ThenBy(other => other.Id)
                            .FirstOrDefault() ?? p;
                        var amount = Math.Min(MaxHealth(recipient) - recipient.Health,
                            7 + Progression.StatBonus(stats.Intellect));
                        if (amount == 0 || Power(Key(recipient),"no-hp-heal",now)>0) throw new GameError("No hay nadie herido a tu alcance.", 409);
                        recipient = recipient with { Health = recipient.Health + amount };
                        await Save(recipient);
                        if (recipient.Id == p.Id) p = recipient;
                        message = $"Luz vital: {recipient.Name} recuperó {amount} de salud.";
                    }
                    else (p, message) = await Strike(p, action.Target, now, vocation);
                    skilled[p.Id] = now;
                    break;
                case "equip":
                    if (action.Target == "escudo") p = p with { Shield = !p.Shield };
                    else if (action.Target is not null) p = p with { Weapon = Progression.Weapon(action.Target).Id };
                    else throw new GameError("Elige qué equipar.");
                    await Save(p);
                    message = "Equipo actualizado.";
                    break;
                case "attribute":
                    if (Available(p) <= 0) throw new GameError("No tienes puntos disponibles.", 409);
                    p = p with { Attributes = Stats(p).Raise(action.Target) };
                    if (action.Target == "health") p = p with { Health = p.Health + 3 };
                    await Save(p);
                    message = "Atributo mejorado.";
                    break;
                case "vocation":
                    RequireRefuge(p);
                    if (action.Target is null) throw new GameError("Elige una clase.");
                    p = p with { Vocation = Progression.Vocation(action.Target).Id, Ward = 0, Familiar = 0 };
                    if (!TechniqueBook.Allows(Techniques.Get(p.Technique),p)) p = p with { Technique = TechniqueBook.Default };
                    await Save(p);
                    ClearOwnEffects(p);
                    message = "Clase actualizada. Conservaste tu equipo.";
                    break;
                case "reset-attributes":
                    RequireRefuge(p);
                    var missingHealth = MaxHealth(p) - p.Health;
                    p = p with { Attributes = new() };
                    p = p with { Health = Math.Max(1, MaxHealth(p) - missingHealth) };
                    await Save(p);
                    message = "Puedes volver a repartir tus puntos.";
                    break;
                case "quest":
                    var q = Definition.Quest;
                    if (!Near(p, q.Npc.X, q.Npc.Y))
                        throw new GameError($"Acércate a {q.NpcName} para hablar.", 409);
                    if (p.QuestState == "new")
                    {
                        p = p with { QuestState = "active", QuestKills = 0 };
                        await Save(p);
                        message = $"Misión aceptada: {q.Name}.";
                    }
                    else if (p.QuestState == "active" && p.QuestKills >= q.Required)
                    {
                        p = GrantXp(p with { QuestState = "done" }, q.RewardXp);
                        await Save(p);
                        message = $"Misión completada · +{q.RewardXp} XP";
                    }
                    else message = p.QuestState == "done" ? "Ya completaste esta misión." : $"Progreso: {p.QuestKills}/{q.Required}.";
                    break;
                default:
                    throw new GameError("Acción desconocida.");
            }
            return new { state = Snapshot(p, now), message };
        }
        finally { gate.Release(); }
    }

    private async Task<(Character, string)> Strike(Character p, string? target, DateTimeOffset now, Vocation? skill)
    {
        CheckDelay(attacked,p.Id,now,AttackDelay(p,now));
        if (target is null || !enemies.TryGetValue(target,out var enemy) || enemy.Health<=0)
            throw new GameError("Ese enemigo ya no está disponible.",409);
        var pos=Position(enemy);
        var distance=Distance(p,pos.X,pos.Y);
        if (!InRange(p,pos.X,pos.Y,skill?.Range ?? AttackRange(p,now)))
            throw new GameError("Acércate al enemigo y busca un camino despejado.",409);
        var selfKey=Key(p);
        var enemyKey=Key(enemy);
        var stats=Effective(p,now);
        var baseHit=Definition.Rules.Attack+Level(p)-1;
        var hit=skill?.Id switch
        {
            "barbaro" => baseHit+4+Progression.StatBonus(stats.Strength),
            "asesino" => baseHit+2+Progression.StatBonus(stats.Agility),
            "arquero" => baseHit+Progression.StatBonus(stats.Agility),
            "peleador" => baseHit+2+Progression.StatBonus(stats.Strength),
            "hechicero" => baseHit+3+Progression.StatBonus(stats.Intellect),
            _ => Measure(p,now,true).Attack
        };
        var weakness=Power(enemyKey,"weak-chakras",now);
        var accuracy=Math.Clamp(Progression.Accuracy(stats,Math.Max(0,enemy.Type.Evasion-weakness))
            + Power(selfKey,"hit",now)-Power(selfKey,"blind",now),0,100);
        var landed=skill?.Id is "arquero" or "asesino" || Random.Shared.Next(100)<accuracy;
        var critical=landed && Random.Shared.Next(100)<CritChance(stats);
        if (critical) hit+=Proportion(hit,50+Power(selfKey,"critical",now));
        if (landed && p.Familiar>0)
        {
            hit+=2+Progression.StatBonus(stats.Intellect)/2;
            p=p with { Familiar=p.Familiar-1 };
        }
        var empResistance=Math.Clamp(enemy.Type.Resistance-weakness-Power(enemyKey,"weak-magic",now),0,75);
        if (skill?.Id=="hechicero") hit=Loss(hit,empResistance);
        else hit-=Math.Max(0,enemy.Type.Defense-weakness-Power(enemyKey,"weak-defense",now));
        if (landed && skill is null && p.Vocation=="hechicero")
            hit+=Elements.Select(el=>Power(selfKey,el,now)).Where(v=>v>0)
                .Sum(v=>Loss(Math.Max(1,Proportion(baseHit,v)),empResistance));
        if (landed && skill is null && p.Tradition is "druka" or "karya" or "nakayuda" or "vidya")
        {
            var imbue=Power(selfKey,"venom",now);
            if (imbue>0) hit+=Math.Max(1,Proportion(baseHit,imbue));
        }

        hit=landed?Math.Clamp(hit,1,enemy.Health):0;
        if (hit>0)
        {
            var health=Power(selfKey,"no-hp-heal",now)>0 ? 0 : Proportion(hit,Power(selfKey,"hp-leech",now));
            var tp=Power(selfKey,"no-tp-heal",now)>0 ? 0 : Proportion(hit,Power(selfKey,"tp-leech",now));
            p=p with { Health=Math.Min(MaxHealth(p),p.Health+health),Tp=Math.Min(MaximumTp(p),CurrentTp(p)+tp) };
        }
        var wasSleeping=Power(enemyKey,"sleep",now)>0;
        var remaining=enemy.Health-hit;
        var received=0;
        var evaded=false;
        var countered=false;
        if (remaining>0 && !Incapacitated(enemyKey,now) && now >= enemy.NextCounter)
        {
            var counter=Math.Max(0,enemy.Type.Attack-weakness);
            if (distance>1) counter=(counter+1)/2;
            var magic=enemy.Type.Magic && enemy.Tp>=4;
            evaded=counter>0 && Random.Shared.Next(100)<Math.Min(45, Progression.Dodge(stats)+Power(selfKey,"dodge",now));
            var canHit=Random.Shared.Next(100)>=Power(enemyKey,"blind",now);
            if (counter>0 && !evaded && canHit)
            {
                received = magic
                    ? Loss(Loss(counter,Math.Min(60,stats.Intellect/2+Power(selfKey,"magic-resist",now))),Power(selfKey,"magic-absorb",now))
                    : Power(selfKey,"physical-immune",now)>0 ? 0
                    : Loss(Math.Max(0,counter-Progression.Block(stats,p.Shield)-Power(selfKey,"defense",now)),Power(selfKey,"absorb",now));
                received=Math.Max(0,received-(skill?.Id=="peleador"?2:0)-(p.Ward>0?2+Progression.StatBonus(stats.Health)/2:0));
                p=p with { Health=Math.Max(0,p.Health-received), Ward=Math.Max(0,p.Ward-1) };
                remaining=Math.Max(0,remaining-Proportion(received,Power(selfKey,"reflect",now)));
                countered=true;
            }
            enemy=enemy with { Tp=magic ? enemy.Tp-4 : enemy.Tp,
                NextCounter=Power(enemyKey,"slow-attack",now)>0
                    ? now.AddMilliseconds(450+Proportion(450,Power(enemyKey,"slow-attack",now))) : now };
        }
        string message;
        if (remaining==0)
        {
            var award=AwardKill(p,enemy,now);
            p=award.Player;
            message=award.Message;
        }
        else message=(hit>0 ? $"{skill?.Skill??"Golpe"}{(critical?" crítico":"")}: {hit}" : "El enemigo esquivó")
            +(evaded ? " · Esquivaste el contragolpe" : $" · Daño recibido: {received}");
        var fell=p.Health==0;
        if (fell)
        {
            p=p with { X=Definition.Start.X,Y=Definition.Start.Y,Health=MaxHealth(p),Tp=MaximumTp(p),Ward=0,Familiar=0 };
            message="Caíste en combate. Volviste al refugio.";
        }

        await Save(p);
        if (fell) effects.Remove(selfKey);
        else if (countered && received>0 && remaining>0) ApplyEnemyControl(enemy,p,now);
        if (wasSleeping && hit>0 && effects.TryGetValue(enemyKey,out var active)) active.Remove("sleep");
        enemies[enemy.Spawn.Id] = enemy with { Health=remaining,Aggro=p.Id,
            RespawnAt=now.AddSeconds(Definition.Rules.RespawnSeconds),
            NextRecovery=enemy.NextRecovery==default ? now.Add(RecoveryPeriod) : enemy.NextRecovery };
        attacked[p.Id]=now;
        return (p,message);
    }

    private (Character Player, string Message) AwardKill(Character p, Enemy enemy, DateTimeOffset now)
    {
        var bag=new Dictionary<string,int>(p.Inventory);
        bag[enemy.Type.Drop]=Math.Min(CounterCap,bag.GetValueOrDefault(enemy.Type.Drop)+1);
        var xp=enemy.Type.Xp+Proportion(enemy.Type.Xp,Power(Key(p),"xp",now));
        p=GrantXp(p with { Inventory=bag, QuestKills=p.QuestState=="active" && enemy.Type.Id==Definition.Quest.Target
            ? Math.Min(Definition.Quest.Required,p.QuestKills+1):p.QuestKills },xp);
        return (p,$"+{xp} XP · {enemy.Type.Drop} obtenido");
    }

    private static int Distance(Character p, int x, int y) => Math.Abs(p.X - x) + Math.Abs(p.Y - y);

    private bool InRange(Character p, int x, int y, int range)
    {
        if (Distance(p, x, y) > range) return false;
        var fromX = p.X;
        var fromY = p.Y;
        var dx = Math.Abs(x - fromX);
        var dy = Math.Abs(y - fromY);
        var ix = 0;
        var iy = 0;
        var stepX = Math.Sign(x - fromX);
        var stepY = Math.Sign(y - fromY);
        // Supercover: a ray passing exactly through a corner must clear both sides.
        while (ix < dx || iy < dy)
        {
            var decision = (1 + 2 * ix) * dy - (1 + 2 * iy) * dx;
            if (decision == 0)
            {
                if (!Definition.IsWalkable(fromX + stepX, fromY) ||
                    !Definition.IsWalkable(fromX, fromY + stepY)) return false;
                fromX += stepX; fromY += stepY; ix++; iy++;
            }
            else if (decision < 0) { fromX += stepX; ix++; }
            else { fromY += stepY; iy++; }
            if (!Definition.IsWalkable(fromX, fromY)) return false;
        }
        return true;
    }

    private bool IsPresent(Character p, DateTimeOffset now) =>
        seen.TryGetValue(p.Id, out var last) && now - last < TimeSpan.FromSeconds(15);
    private bool AtRefuge(Character p) => Near(p, Definition.Quest.Npc.X, Definition.Quest.Npc.Y);
    private void RequireRefuge(Character p)
    {
        if (!AtRefuge(p)) throw new GameError($"Vuelve junto a {Definition.Quest.NpcName} para ajustar tu personaje.", 409);
    }
    private static Attributes Stats(Character p) => p.Attributes ?? new();
    private int Available(Character p) => Progression.Available(Level(p), Stats(p));

    public async Task<object> Profiles(Guid owner)
    {
        await gate.WaitAsync();
        try { return players.Values.Where(p => p.Owner == owner).Select(p => new { key = p.Id, p.Name }).ToArray(); }
        finally { gate.Release(); }
    }

    private Character Find(string token, Guid? owner)
    {
        if (owner is not null)
            return Guid.TryParse(token, out var id) && players.TryGetValue(id, out var hosted) && hosted.Owner == owner
                ? hosted : throw new GameError("No encontré ese personaje en tu cuenta.", 404);
        if (token.Length != 64 || !token.All(Uri.IsHexDigit))
            throw new GameError("Entra con un personaje.", 401);
        var hash = Hash(token);
        return players.Values.FirstOrDefault(p => p.Owner is null && p.TokenHash == hash)
            ?? throw new GameError("La partida local no reconoce este personaje.", 401);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static bool Near(Character p, int x, int y) => Math.Abs(p.X - x) + Math.Abs(p.Y - y) <= 1;
    private bool IsNpc(int x, int y) => Definition.Quest.Npc == new Tile(x, y);
    private int Level(Character p) => Math.Min(100, 1 + p.Xp / Definition.Rules.XpPerLevel);
    private int MaxHealth(Character p) => Definition.Rules.StartingHealth + (Level(p) - 1) * Definition.Rules.LevelHealth + Stats(p).Health * 3;
    private Character GrantXp(Character p, int xp)
    {
        var result = p with { Xp = Math.Min(CounterCap, p.Xp + xp) };
        return Level(result) > Level(p) ? result with { Health = MaxHealth(result), Tp = MaximumTp(result) } : result;
    }
    private static void CheckDelay(Dictionary<Guid, DateTimeOffset> times, Guid id, DateTimeOffset now, int ms)
    {
        if (times.TryGetValue(id, out var then) && now < then.AddMilliseconds(ms))
            throw new GameError("Espera un momento.", 429);
    }

    private void Respawn(DateTimeOffset now)
    {
        foreach (var e in enemies.Values.Where(e => e.Health == 0 && e.RespawnAt <= now).ToArray())
        {
            if (players.Values.Any(p => p.X == e.Spawn.X && p.Y == e.Spawn.Y &&
                    seen.TryGetValue(p.Id, out var last) && now - last < TimeSpan.FromSeconds(15)))
                continue;
            effects.Remove(Key(e));
            // Hard-control protection is recycled only with that defeated encounter.
            controlProtected.Remove(Key(e));
            enemies[e.Spawn.Id] = new(e.Spawn,e.Type,e.Type.Health,DateTimeOffset.MinValue,e.Type.Tp);
        }
    }

    private object Snapshot(Character p, DateTimeOffset now) => new
    {
        self = new { p.Id, p.Name, p.X, p.Y, p.Health, p.Xp, Level = Level(p),
            MaxHealth = MaxHealth(p), p.Inventory, p.QuestKills, p.QuestState,
            Vocation = Progression.Vocation(p.Vocation).Id, Weapon = Progression.Weapon(p.Weapon).Id,
            Appearance = p.Appearance ?? new Appearance(), p.Shield, Attributes = Stats(p),
            Points = Available(p), Evasion = Measure(p,now,true).Evasion, p.Ward, p.Familiar,
            Tradition = TechniqueBook.Tradition(p.Tradition), Technique = Techniques.Get(p.Technique).Id,
            Tp = CurrentTp(p), TpMax = MaximumTp(p), Range = AttackRange(p,now),
            Parameters = Measure(p,now,true), Effects = VisibleEffects(Key(p),now),
            TechniqueReadyInMs = techniqueReady.TryGetValue(p.Id,out var ready) ? Math.Max(0,(int)(ready-now).TotalMilliseconds) : 0,
            AttackPower = Measure(p,now,true).Attack,
            CanTrain = AtRefuge(p), SkillReadyInMs = skilled.TryGetValue(p.Id, out var lastSkill)
                ? Math.Max(0, (int)(lastSkill.AddMilliseconds(Progression.Vocation(p.Vocation).Cooldown) - now).TotalMilliseconds) : 0 },
        players = players.Values.Where(other => other.Id != p.Id && IsPresent(other, now))
            .Select(other => new { other.Id, other.Name, other.X, other.Y, other.Ward, other.Familiar,
                Vocation = Progression.Vocation(other.Vocation).Id, Weapon = Progression.Weapon(other.Weapon).Id,
                Appearance = other.Appearance ?? new Appearance(), other.Shield }).ToArray(),
        enemies = enemies.Values.Where(e => e.Health > 0)
            .Select(e => new { e.Spawn.Id, e.Spawn.Type, Position(e).X, Position(e).Y, e.Health, MaxHealth = MaximumHp(e,now), e.Tp, TpMax = MaximumTp(e), Effects = VisibleEffects(Key(e),now) }).ToArray()
    };

    private async Task Save(Character character)
    {
        character = character with { Tp = CurrentTp(character) };
        character = character with { Parameters = Measure(character) };
        await store.Save(character, players.Values);
        players[character.Id] = character;
    }
}
