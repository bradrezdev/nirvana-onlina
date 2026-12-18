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
    int QuestKills, string QuestState, Dictionary<string, int> Inventory);

public sealed class LocalWorld
{
    private sealed record Enemy(EnemySpawn Spawn, EnemyType Type, int Health, DateTimeOffset RespawnAt);
    private readonly object gate = new();
    private readonly string savePath;
    private readonly Dictionary<Guid, Character> players;
    private readonly Dictionary<string, Enemy> enemies;
    private readonly Dictionary<Guid, DateTimeOffset> seen = [];
    private readonly Dictionary<Guid, DateTimeOffset> moved = [];
    private readonly Dictionary<Guid, DateTimeOffset> attacked = [];
    private const int CounterCap = 1_000_000;
    public WorldDefinition Definition { get; }

    public LocalWorld(string worldPath, string savePath)
    {
        Definition = WorldDefinition.Load(worldPath);
        this.savePath = Path.GetFullPath(savePath);
        players = File.Exists(this.savePath)
            ? (JsonSerializer.Deserialize<Character[]>(File.ReadAllText(this.savePath), WorldDefinition.Json)
                ?? throw new InvalidDataException("Invalid character save.")).ToDictionary(p => p.Id)
            : [];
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

    public object Create(string? name)
    {
        name = name?.Trim().Normalize();
        if (name is null || !Regex.IsMatch(name, @"\A[\p{L}\p{N}][\p{L}\p{N} _-]{1,19}\z"))
            throw new GameError("Usa un nombre de 2 a 20 caracteres.");
        lock (gate)
        {
            if (players.Count >= 50) throw new GameError("Esta partida local llegó a 50 personajes.", 409);
            if (players.Values.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new GameError("Ya existe un personaje con ese nombre.", 409);
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var p = new Character(Guid.NewGuid(), name, Hash(key), Definition.Start.X, Definition.Start.Y,
                Definition.Rules.StartingHealth, 0, 0, "new", []);
            Save(p);
            var now = DateTimeOffset.UtcNow;
            seen[p.Id] = now;
            return new { token = key, state = Snapshot(p, now) };
        }
    }

    public object State(string token)
    {
        lock (gate)
        {
            var p = Find(token);
            var now = DateTimeOffset.UtcNow;
            seen[p.Id] = now;
            Respawn(now);
            return Snapshot(p, now);
        }
    }

    public object Act(string token, GameAction action)
    {
        lock (gate)
        {
            var p = Find(token);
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
                    Save(p);
                    moved[p.Id] = now;
                    message = "";
                    break;
                case "attack":
                    CheckDelay(attacked, p.Id, now, Definition.Rules.AttackDelayMs);
                    if (action.Target is null || !enemies.TryGetValue(action.Target, out var enemy) || enemy.Health <= 0)
                        throw new GameError("Ese enemigo ya no está disponible.", 409);
                    if (!Near(p, enemy.Spawn.X, enemy.Spawn.Y))
                        throw new GameError("Acércate al enemigo para atacar.", 409);
                    var hit = Definition.Rules.Attack + Level(p) - 1;
                    var remaining = Math.Max(0, enemy.Health - hit);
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
                        p = p with { Health = Math.Max(0, p.Health - enemy.Type.Attack) };
                        message = $"Golpe: {hit} · Daño recibido: {enemy.Type.Attack}";
                        if (p.Health == 0)
                        {
                            p = p with { X = Definition.Start.X, Y = Definition.Start.Y, Health = MaxHealth(p) };
                            message = "Caíste en combate. Volviste al refugio.";
                        }
                    }
                    Save(p);
                    enemies[enemy.Spawn.Id] = enemy with { Health = remaining,
                        RespawnAt = now.AddSeconds(Definition.Rules.RespawnSeconds) };
                    attacked[p.Id] = now;
                    break;
                case "quest":
                    var q = Definition.Quest;
                    if (!Near(p, q.Npc.X, q.Npc.Y))
                        throw new GameError($"Acércate a {q.NpcName} para hablar.", 409);
                    if (p.QuestState == "new")
                    {
                        p = p with { QuestState = "active", QuestKills = 0 };
                        Save(p);
                        message = $"Misión aceptada: {q.Name}.";
                    }
                    else if (p.QuestState == "active" && p.QuestKills >= q.Required)
                    {
                        p = GrantXp(p with { QuestState = "done" }, q.RewardXp);
                        Save(p);
                        message = $"Misión completada · +{q.RewardXp} XP";
                    }
                    else message = p.QuestState == "done" ? "Ya completaste esta misión." : $"Progreso: {p.QuestKills}/{q.Required}.";
                    break;
                default:
                    throw new GameError("Acción desconocida.");
            }
            return new { state = Snapshot(p, now), message };
        }
    }

    private Character Find(string token)
    {
        if (token.Length != 64 || !token.All(Uri.IsHexDigit))
            throw new GameError("Entra con un personaje.", 401);
        var hash = Hash(token);
        return players.Values.FirstOrDefault(p => p.TokenHash == hash)
            ?? throw new GameError("La partida local no reconoce este personaje.", 401);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static bool Near(Character p, int x, int y) => Math.Abs(p.X - x) + Math.Abs(p.Y - y) <= 1;
    private bool IsNpc(int x, int y) => Definition.Quest.Npc == new Tile(x, y);
    private int Level(Character p) => Math.Min(100, 1 + p.Xp / Definition.Rules.XpPerLevel);
    private int MaxHealth(Character p) => Definition.Rules.StartingHealth + (Level(p) - 1) * Definition.Rules.LevelHealth;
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
            MaxHealth = MaxHealth(p), p.Inventory, p.QuestKills, p.QuestState },
        players = players.Values.Where(other => other.Id != p.Id &&
            seen.TryGetValue(other.Id, out var last) && now - last < TimeSpan.FromSeconds(15))
            .Select(other => new { other.Id, other.Name, other.X, other.Y }).ToArray(),
        enemies = enemies.Values.Where(e => e.Health > 0)
            .Select(e => new { e.Spawn.Id, e.Spawn.Type, e.Spawn.X, e.Spawn.Y, e.Health, MaxHealth = e.Type.Health }).ToArray()
    };

    private void Save(Character character)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
        var next = players.Values.Where(p => p.Id != character.Id).Append(character).ToArray();
        var temp = savePath + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(next, WorldDefinition.Json));
            File.Move(temp, savePath, overwrite: true);
            players[character.Id] = character;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
