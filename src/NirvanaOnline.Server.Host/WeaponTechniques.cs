using System.Text.Json;

namespace NirvanaOnline.Local;

internal sealed record WeaponTechnique(string Id, string Name, string Description, string Category, string Target,
    string Affinity, int DurationMs, int Power, int Cost, int CooldownMs, int Reach);

internal sealed class TechniqueBook
{
    public static readonly string[] Traditions = ["libre", "druka", "karya", "nakayuda", "vidya"];
    public const string Default = "push";
    public WeaponTechnique[] All { get; }
    private readonly Dictionary<string, WeaponTechnique> byId;

    public TechniqueBook(WeaponTechnique[] all)
    {
        var safeSelf = new HashSet<string>(("attack critical fire ice thunder venom defense absorb reflect magic-resist magic-absorb "
            + "hp-leech tp-leech physical-immune resist-stun resist-root resist-sleep resist-blind chakras hit dodge attack-speed "
            + "move-speed xp hp-regen tp-regen range").Split(' '));
        var safeEnemy = new HashSet<string>(("bleed poison push pull no-hp-heal no-tp-heal no-hp-regen no-tp-regen tp-drain "
            + "tp-zero stun root sleep blind slow-attack slow-move weak-chakras max-hp weak-defense weak-magic").Split(' '));
        foreach (var t in all)
        {
            var affinity = t.Id switch
            {
                "fire" or "ice" or "thunder" or "sleep" => "mage",
                "venom" or "poison" => "venom",
                "stun" => "tank",
                _ => "any"
            };
            var hard = t.Id is "stun" or "sleep";
            var powerCap = t.Id switch
            {
                "push" or "pull" or "range" => 1,
                "chakras" or "weak-chakras" or "defense" or "weak-defense" or "hp-regen" or "tp-regen" => 5,
                "bleed" or "poison" => 5,
                "max-hp" => 20,
                "physical-immune" or "tp-zero" or "stun" or "sleep" or "root" or
                    "no-hp-heal" or "no-tp-heal" or "no-hp-regen" or "no-tp-regen" => 100,
                _ => 50 + (t.Id.StartsWith("resist-") ? 25 : 0)
            };
            if (t.Target != (safeSelf.Contains(t.Id) ? "self" : "enemy") ||
                (!safeSelf.Contains(t.Id) && !safeEnemy.Contains(t.Id)) || t.Affinity != affinity ||
                string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Description) ||
                t.DurationMs < 250 || t.DurationMs > (hard ? 900 : t.Id == "physical-immune" ? 2000 : 10000) ||
                t.CooldownMs < (hard ? 24000 : 6000) || t.CooldownMs > 60000 || t.Cost is < 2 or > 24 ||
                t.Power < 1 || t.Power > powerCap || t.Reach < (t.Target == "self" ? 0 : 1) ||
                t.Reach > (t.Target == "self" ? 0 : 4))
                throw new InvalidDataException($"Invalid weapon technique: {t.Id}");
        }
        byId = all.ToDictionary(t => t.Id);
        if (byId.Count != safeSelf.Count + safeEnemy.Count || !byId.ContainsKey(Default))
            throw new InvalidDataException("The weapon technique catalog is incomplete.");
        All = all;
    }

    public static TechniqueBook FromFile(string file) => new(
        JsonSerializer.Deserialize<WeaponTechnique[]>(File.ReadAllText(file), WorldDefinition.Json)
            ?? throw new InvalidDataException("No weapon techniques."));

    public WeaponTechnique Get(string? id) => byId.TryGetValue(id ?? Default, out var item)
        ? item : throw new GameError("Elige una técnica de arma válida.");

    public static string Tradition(string? id)
    {
        var value = id ?? "libre";
        return Traditions.Contains(value) ? value : throw new GameError("Elige una tradición válida.");
    }

    public static bool Allows(WeaponTechnique t, Character p) => t.Affinity switch
    {
        "mage" => p.Vocation == "hechicero",
        "venom" => p.Tradition is "druka" or "karya" or "nakayuda" or "vidya",
        "tank" => p.Vocation == "tanque",
        _ => true
    };
}

internal sealed record CombatParameters(int Level, int Xp, int Hp, int HpMax, int Tp, int TpMax,
    int Strength, int Agility, int Health, int Intellect, int Attack, int CriticalChance, int Accuracy, int Evasion,
    int PhysicalDefense, int MagicResistance, int AttackDelayMs, int MoveDelayMs);
