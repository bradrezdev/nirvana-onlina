namespace NirvanaOnline.Local;

public sealed record Appearance(int Height = 1, int Hair = 0, int Skin = 2);
public sealed record Attributes(int Health = 0, int Strength = 0, int Agility = 0, int Intellect = 0)
{
    public int Spent => Health + Strength + Agility + Intellect;

    public Attributes Raise(string? attribute) => attribute switch
    {
        "health" when Health < Progression.StatCap => this with { Health = Health + 1 },
        "strength" when Strength < Progression.StatCap => this with { Strength = Strength + 1 },
        "agility" when Agility < Progression.StatCap => this with { Agility = Agility + 1 },
        "intellect" when Intellect < Progression.StatCap => this with { Intellect = Intellect + 1 },
        _ => throw new GameError("Atributo desconocido o en su máximo.")
    };
}
public sealed record Vocation(string Id, string Name, string Skill, string Description, int Range, int Cooldown);
public sealed record Weapon(string Id, string Name, string Scaling, int Range, int Power, int Tempo);

internal static class Progression
{
    public const int StatCap = 30;
    public const string DefaultVocation = "peleador";
    public const string DefaultWeapon = "espada";

    public static readonly Vocation[] Vocations =
    [
        new("barbaro", "Bárbaro", "Tajo brutal", "Golpe cercano que escala con fuerza.", 1, 3500),
        new("tanque", "Tanque", "Bastión", "Absorbe parte de los próximos dos contragolpes.", 0, 6500),
        new("asesino", "Asesino", "Punto ciego", "Golpe cercano preciso que escala con agilidad.", 1, 3000),
        new("arquero", "Arquero", "Disparo certero", "Ataque a distancia que escala con agilidad.", 4, 3500),
        new("peleador", "Peleador", "Golpe de quiebre", "Golpe cercano que amortigua el contragolpe.", 1, 3000),
        new("curador", "Curador", "Luz vital", "Cura al aliado herido más próximo o a ti. Escala con intelecto.", 3, 5500),
        new("hechicero", "Hechicero", "Chispa arcana", "Hechizo a distancia que escala con intelecto.", 3, 3500),
        new("invocador", "Invocador", "Llamar al familiar", "Invoca un espíritu que potencia tus próximos dos golpes con cualquier arma.", 0, 6500)
    ];
    public static readonly Weapon[] Weapons =
    [
        new("espada", "Espada", "strength", 1, 0, 0),
        new("guantes", "Guantes", "agility", 1, -1, -120),
        new("arco", "Arco", "agility", 4, -2, 100),
        new("baston", "Bastón", "intellect", 3, -1, 120)
    ];

    public static Vocation Vocation(string? id) => Vocations.FirstOrDefault(v => v.Id == (id ?? DefaultVocation))
        ?? throw new GameError("Elige una clase válida.");
    public static Weapon Weapon(string? id) => Weapons.FirstOrDefault(v => v.Id == (id ?? DefaultWeapon))
        ?? throw new GameError("Elige un arma válida.");
    public static Appearance Validate(Appearance? appearance)
    {
        var result = appearance ?? new();
        if (result.Height is < 0 or > 2 || result.Hair is < 0 or > 4 || result.Skin is < 0 or > 5)
            throw new GameError("Elige una apariencia válida.");
        return result;
    }

    public static int StatBonus(int value) => value <= 10 ? value : 10 + (value - 10) / 2;
    public static int Dodge(Attributes stats) => Math.Min(30, stats.Agility * 2);
    public static int Block(Attributes stats, bool shield) => shield ? 1 + StatBonus(stats.Health) / 5 : 0;
    public static int Accuracy(Attributes stats, int evasion = 0) => Math.Clamp(100 - evasion + stats.Agility * 2, 50, 100);
    public static int Available(int level, Attributes stats) => Math.Min(120, 4 + (level - 1) * 2) - stats.Spent;
    public static int WeaponPower(Weapon weapon, Attributes stats) =>
        weapon.Power + StatBonus(weapon.Scaling switch
        {
            "agility" => stats.Agility,
            "intellect" => stats.Intellect,
            _ => stats.Strength
        });
}
