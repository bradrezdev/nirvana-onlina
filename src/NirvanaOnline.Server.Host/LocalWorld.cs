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
    int Ward = 0, int Familiar = 0, Guid? Owner = null);

internal sealed class LocalWorld
{
    private sealed record Enemy(EnemySpawn Spawn, EnemyType Type, int Health, DateTimeOffset RespawnAt);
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

    public LocalWorld(string worldPath, ICharacterStore store, Character[] initial)
    {
        Definition = WorldDefinition.Load(worldPath);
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
            e => new Enemy(e, types[e.Type], types[e.Type].Health, DateTimeOffset.MinValue));
    }

    public async Task<object> Create(string? name, string? vocation, Appearance? appearance, string? weapon, bool shield, Guid? owner = null)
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
                Progression.Validate(appearance), Progression.Weapon(weapon).Id, shield, new(), Owner: owner);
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
            string message;
            switch (action.Kind)
            {
                case "move":
                    if (!((action.Dx is -1 or 1 && action.Dy == 0) || (action.Dy is -1 or 1 && action.Dx == 0)))
                        throw new GameError("Solo puedes avanzar una casilla.");
                    CheckDelay(moved, p.Id, now, Definition.Rules.MoveDelayMs);
                    var x = p.X + action.Dx;
                    var y = p.Y + action.Dy;
                    if (!Definition.IsWalkable(x, y) || IsNpc(x, y) ||
                        enemies.Values.Any(e => e.Health > 0 && e.Spawn.X == x && e.Spawn.Y == y))
                        throw new GameError("No puedes pasar por aquí.", 409);
                    p = p with { X = x, Y = y };
                    await Save(p);
                    moved[p.Id] = now;
                    message = "";
                    break;
                case "attack":
                    (p, message) = await Strike(p, action.Target, now, null);
                    break;
                case "skill":
                    var vocation = Progression.Vocation(p.Vocation);
                    CheckDelay(skilled, p.Id, now, vocation.Cooldown);
                    var stats = Stats(p);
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
                            IsPresent(other, now) && other.Health < MaxHealth(other) &&
                            InRange(p, other.X, other.Y, vocation.Range))
                            .OrderBy(other => Distance(p, other.X, other.Y)).ThenBy(other => other.Id)
                            .FirstOrDefault() ?? p;
                        var amount = Math.Min(MaxHealth(recipient) - recipient.Health,
                            7 + Progression.StatBonus(stats.Intellect));
                        if (amount == 0) throw new GameError("No hay nadie herido a tu alcance.", 409);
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
                    await Save(p);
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
        var weapon = Progression.Weapon(p.Weapon);
        CheckDelay(attacked, p.Id, now, Math.Max(100, Definition.Rules.AttackDelayMs + weapon.Tempo + (p.Shield ? 70 : 0)));
        if (target is null || !enemies.TryGetValue(target, out var enemy) || enemy.Health <= 0)
            throw new GameError("Ese enemigo ya no está disponible.", 409);
        var distance = Distance(p, enemy.Spawn.X, enemy.Spawn.Y);
        if (!InRange(p, enemy.Spawn.X, enemy.Spawn.Y, skill?.Range ?? weapon.Range))
            throw new GameError("Acércate al enemigo y busca un camino despejado.", 409);
        var stats = Stats(p);
        var baseHit = Definition.Rules.Attack + Level(p) - 1;
        var hit = skill?.Id switch
        {
            "barbaro" => baseHit + 4 + Progression.StatBonus(stats.Strength),
            "asesino" => baseHit + 2 + Progression.StatBonus(stats.Agility),
            "arquero" => baseHit + Progression.StatBonus(stats.Agility),
            "peleador" => baseHit + 2 + Progression.StatBonus(stats.Strength),
            "hechicero" => baseHit + 3 + Progression.StatBonus(stats.Intellect),
            _ => baseHit + Progression.WeaponPower(weapon, stats) - (p.Shield ? 1 : 0)
        };
        var accuracy = Progression.Accuracy(stats, enemy.Type.Evasion);
        var landed = (skill?.Id is "arquero" or "asesino") || Random.Shared.Next(100) < accuracy;
        if (landed && p.Familiar > 0)
        {
            hit += 2 + Progression.StatBonus(stats.Intellect) / 2;
            p = p with { Familiar = p.Familiar - 1 };
        }
        hit = landed ? Math.Max(1, hit) : 0;
        var remaining = Math.Max(0, enemy.Health - hit);
        string message;
        if (remaining == 0)
        {
            var bag = new Dictionary<string, int>(p.Inventory);
            bag[enemy.Type.Drop] = Math.Min(CounterCap, bag.GetValueOrDefault(enemy.Type.Drop) + 1);
            p = GrantXp(p with { Inventory = bag, QuestKills =
                p.QuestState == "active" && enemy.Type.Id == Definition.Quest.Target
                    ? Math.Min(Definition.Quest.Required, p.QuestKills + 1) : p.QuestKills }, enemy.Type.Xp);
            message = $"+{enemy.Type.Xp} XP · {enemy.Type.Drop} obtenido";
        }
        else
        {
            var counter = distance <= 1 ? enemy.Type.Attack : (enemy.Type.Attack + 1) / 2;
            var evaded = counter > 0 && Random.Shared.Next(100) < Progression.Dodge(stats);
            var received = evaded ? 0 : Math.Max(0, counter - Progression.Block(stats, p.Shield)
                - (skill?.Id == "peleador" ? 2 : 0) - (p.Ward > 0 ? 2 + Progression.StatBonus(stats.Health) / 2 : 0));
            p = p with { Health = Math.Max(0, p.Health - received),
                Ward = Math.Max(0, p.Ward - (counter > 0 && !evaded ? 1 : 0)) };
            message = (hit > 0 ? $"{skill?.Skill ?? "Golpe"}: {hit}" : "El enemigo esquivó")
                + (evaded ? " · Esquivaste el contragolpe" : $" · Daño recibido: {received}");
            if (p.Health == 0)
            {
                p = p with { X = Definition.Start.X, Y = Definition.Start.Y, Health = MaxHealth(p), Ward = 0, Familiar = 0 };
                message = "Caíste en combate. Volviste al refugio.";
            }
        }
        await Save(p);
        enemies[enemy.Spawn.Id] = enemy with { Health = remaining, RespawnAt = now.AddSeconds(Definition.Rules.RespawnSeconds) };
        attacked[p.Id] = now;
        return (p, message);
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
        return Level(result) > Level(p) ? result with { Health = MaxHealth(result) } : result;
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
            enemies[e.Spawn.Id] = e with { Health = e.Type.Health };
        }
    }

    private object Snapshot(Character p, DateTimeOffset now) => new
    {
        self = new { p.Id, p.Name, p.X, p.Y, p.Health, p.Xp, Level = Level(p),
            MaxHealth = MaxHealth(p), p.Inventory, p.QuestKills, p.QuestState,
            Vocation = Progression.Vocation(p.Vocation).Id, Weapon = Progression.Weapon(p.Weapon).Id,
            Appearance = p.Appearance ?? new Appearance(), p.Shield, Attributes = Stats(p),
            Points = Available(p), Evasion = Progression.Dodge(Stats(p)), p.Ward, p.Familiar,
            AttackPower = Math.Max(1, Definition.Rules.Attack + Level(p) - 1
                + Progression.WeaponPower(Progression.Weapon(p.Weapon), Stats(p)) - (p.Shield ? 1 : 0)),
            CanTrain = AtRefuge(p), SkillReadyInMs = skilled.TryGetValue(p.Id, out var lastSkill)
                ? Math.Max(0, (int)(lastSkill.AddMilliseconds(Progression.Vocation(p.Vocation).Cooldown) - now).TotalMilliseconds) : 0 },
        players = players.Values.Where(other => other.Id != p.Id && IsPresent(other, now))
            .Select(other => new { other.Id, other.Name, other.X, other.Y, other.Ward, other.Familiar,
                Vocation = Progression.Vocation(other.Vocation).Id, Weapon = Progression.Weapon(other.Weapon).Id,
                Appearance = other.Appearance ?? new Appearance(), other.Shield }).ToArray(),
        enemies = enemies.Values.Where(e => e.Health > 0)
            .Select(e => new { e.Spawn.Id, e.Spawn.Type, e.Spawn.X, e.Spawn.Y, e.Health, MaxHealth = e.Type.Health }).ToArray()
    };

    private async Task Save(Character character)
    {
        await store.Save(character, players.Values);
        players[character.Id] = character;
    }
}
