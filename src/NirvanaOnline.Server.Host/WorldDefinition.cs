using System.Text.Json;

namespace NirvanaOnline.Local;

public record Tile(int X, int Y);
public record Rules(int StartingHealth, int Attack, int XpPerLevel, int LevelHealth, int MoveDelayMs,
    int AttackDelayMs, int RespawnSeconds);
public record EnemyType(string Id, string Name, int Health, int Attack, int Xp, string Drop, int Evasion = 0, int Tp = 24, int Defense = 0, int Resistance = 0, bool Magic = false, string? Control = null);
public record EnemySpawn(string Id, string Type, int X, int Y);
public record LocalQuest(string Name, string NpcName, Tile Npc, string Target, int Required, int RewardXp);

public sealed record WorldDefinition(string Name, string[] Map, Tile Start, Rules Rules,
    EnemyType[] EnemyTypes, EnemySpawn[] Enemies, LocalQuest Quest)
{
    public const string Walkable = ".s";
    public bool IsWalkable(int x, int y) => y >= 0 && y < Map.Length && x >= 0 &&
        x < Map[y].Length && Walkable.Contains(Map[y][x]);
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static WorldDefinition Load(string path)
    {
        var world = JsonSerializer.Deserialize<WorldDefinition>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("World data is empty.");
        world.Validate();
        return world;
    }

    private void Validate()
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }
        Require(!string.IsNullOrWhiteSpace(Name) && Map is { Length: >= 5 and <= 80 } &&
            Map[0] is { Length: >= 5 and <= 80 } &&
            Map.All(row => row is not null && row.Length == Map[0].Length &&
                row.All(tile => ".s#~".Contains(tile))), "Map must be a rectangular 5–80 tile grid.");
        Require(Start is not null && IsWalkable(Start.X, Start.Y), "Start tile must be walkable.");
        Require(Rules is { StartingHealth: >= 1 and <= 10000, Attack: >= 1 and <= 10000,
            XpPerLevel: >= 1 and <= 10000, LevelHealth: >= 0 and <= 10000,
            MoveDelayMs: >= 80 and <= 2000, AttackDelayMs: >= 100 and <= 5000,
            RespawnSeconds: >= 1 and <= 600 }, "Rules are outside the supported range.");
        Require(EnemyTypes is { Length: > 0 } && EnemyTypes.All(t => t is not null &&
            !string.IsNullOrWhiteSpace(t.Id) && !string.IsNullOrWhiteSpace(t.Name) &&
            !string.IsNullOrWhiteSpace(t.Drop) && t is { Health: >= 1 and <= 10000,
            Attack: >= 0 and <= 10000, Xp: >= 1 and <= 10000, Evasion: >= 0 and <= 50, Tp: >= 4 and <= 1000, Defense: >= 0 and <= 30, Resistance: >= 0 and <= 60 }
            && t.Control is null or "stun" or "root" or "sleep" or "blind") &&
            EnemyTypes.Select(t => t.Id).Distinct().Count() == EnemyTypes.Length, "Invalid enemy type.");
        Require(Enemies is { Length: > 0 and <= 256 } && Enemies.All(e => e is not null &&
            !string.IsNullOrWhiteSpace(e.Id) && EnemyTypes.Any(t => t.Id == e.Type) &&
            IsWalkable(e.X, e.Y) && new Tile(e.X, e.Y) != Start) &&
            Enemies.Select(e => e.Id).Distinct().Count() == Enemies.Length &&
            Enemies.Select(e => (e.X, e.Y)).Distinct().Count() == Enemies.Length, "Invalid enemy spawn.");
        Require(Quest is { Npc: not null, Required: >= 1 and <= 10000, RewardXp: >= 1 and <= 10000 } &&
            !string.IsNullOrWhiteSpace(Quest.Name) && !string.IsNullOrWhiteSpace(Quest.NpcName) &&
            IsWalkable(Quest.Npc.X, Quest.Npc.Y) && Quest.Npc != Start &&
            Enemies.Any(e => e.Type == Quest.Target) && !Enemies.Any(e => new Tile(e.X, e.Y) == Quest.Npc),
            "Quest must point to an existing enemy and have its own walkable NPC tile.");
    }
}
