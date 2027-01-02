using System.Text.Json;

namespace DungeonCrawler;

sealed record AttributeRule(string Name, string About);
sealed record SkillRule(string Name, string Attribute, string About);
sealed record Item(string Name, string Kind, int[]? Damage = null, int Blocks = 0, string Skill = "", int Rank = 0, bool TwoHanded = false, string Type = "", int Range = 1, int Slows = 0,
    Dictionary<string, int>? Needs = null, bool Light = false, int MaxDodge = 99, int Price = 0, bool ShopOnly = false)
{
    public int Low => Damage?[0] ?? 0;
    public int High => Damage?[1] ?? 0;
    public double Average => (Low + High) / 2.0;
    public int SellPrice => Price / 2;
    public string Detail => Kind == "weapon" ? $"{Low}-{High} {Type}{(TwoHanded ? ", two hands" : "")}" : $"blocks {Blocks}{(MaxDodge < 99 ? $", dodge up to {MaxDodge}" : "")}";
}

/// <summary>Magic that stays on someone for a while.</summary>
enum Charm { Ward, Thorns, Hold, Slow, Blind, Weaken, Dread, Sleep }

sealed record Spell(string Name, string Skill, string Attribute, int Level, string Kind, string About, int Power = 0, int Range = 0, int Count = 1, int Area = 0,
    bool Free = false, bool Steady = false, string Also = "", string Verb = "strikes", bool Square = false)
{
    public static readonly string[] Kinds = ["damage", "darts", "heal", "ward", "thorns", "hold", "slow", "blind", "weaken", "dread", "sleep", "blink", "swap", "ice", "wind", "reveal", "light"];
    public bool Harms => Kind is "damage" or "darts";
    public Charm? Charm => Enum.TryParse<Charm>(Kind, true, out var charm) ? charm : null;
    public bool Hexes => Charm >= DungeonCrawler.Charm.Slow;
    /// <summary>Works on the mind, so it does nothing to the mindless.</summary>
    public bool Mental => Kind is "dread" or "sleep";
    /// <summary>How close an enemy can be and still be aimed at.</summary>
    public int Least => (Harms || Hexes) && !Steady ? 2 : 1;
    /// <summary>Aimed at a spot rather than at someone.</summary>
    public bool AtTile => Kind is "blink" or "ice" || (Area > 0 && Range > 0);
    public bool Explores => Kind is "heal" or "reveal" or "light";
    public bool Fights => Kind != "reveal";
}
sealed record MonsterRule(string Name, int Hp, int Aim, int Agility, int[] Damage, string Type, int Steps, int Xp, string Sound,
    int Blocks = 0, int Range = 1, bool Painless = false, bool Mindless = false, bool Coward = false, bool OpensDoors = false, string WeakTo = "", string Resists = "", int Gold = 0, int[]? CloseDamage = null,
    int Level = 1, int? Defense = null, int Mind = 4, int Body = 4, string Attacks = "weakest", int Strikes = 1, int Smash = 0, bool Still = false)
{
    public static readonly string[] Habits = ["weakest", "nearest", "last to hurt it", "hurt it most", "least armored", "most wounded"];
    public int Guard => Defense ?? Agility;
}
/// <summary>How characters grow. Xp is what each level after the first takes, RankAt the level that opens each skill rank, and SpellsAt the level where casts of each spell level start to grow.</summary>
sealed record LevelRules(int[] Xp, int GoldPerLevel, int AttributePoints, int SkillPoints, int MaxAttribute, int[] RankAt, int[] SpellsAt, int LessXp, int SpellChangeGold);
sealed record CombatRules(int HitBase, int HitPerPoint, int HitPerRank, int DamagePerRank, int GlanceBand, int LeastMiss, int Steps, int[] ExtraStepAt, int WoundedAt, int CriticalAt,
    int WoundedHit, int CriticalHit, int SlowedHit, int BlindHit, int DarkHit, int CrowdedHit, int BracedHit, int SlowedSteps, int WardBlocks, int SpellRounds, int DreadRounds, int SleepRounds, int ResistedRounds, int HexBase, int HexPerPoint, int HexPerRank, int JumpRange, int DownRounds,
    int CrowdedSpell, int LeaveSteps, int PointBlankRank, int UntrainedHit, int UntrainedAim, int UntrainedSteps, int UntrainedSpell);
sealed record Preset(string Name, Dictionary<string, int> Attributes, Dictionary<string, int> Skills, string About = "", int Look = -1);

/// <summary>The numbers from the files in the data folder.</summary>
/// <summary>How likely monsters are to notice the party each turn, in percent.</summary>
sealed record NoticeRules(int Beside, int PerSquare, int Dark, int Unseen, int Uneasy, int PerStealth, int Hiding, int NoisyArmor, int Least);

sealed record Rules(
    int StartAttribute, int AttributePoints, int MinAttribute, int MaxStartAttribute, int ExpensiveFrom,
    int SkillPoints, int MaxStartRank, int MaxRank, LevelRules Leveling, int BaseHp, int HpPerEndurance, int BaseSpellsKnown,
    int TorchSteps, int Torches, int StartGold, int TorchPrice, NoticeRules Notice, CombatRules Combat, List<Spell> Spells, List<MonsterRule> Monsters,
    List<AttributeRule> Attributes, List<SkillRule> Skills, List<Item> Items, List<Preset> ReadyMade)
{
    public static Rules Current { get; private set; } = null!;

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    };

    /// <summary>Reads every file in the data folder.</summary>
    public static void Load(string folder)
    {
        T Read<T>(string file)
        {
            try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(folder, file)), Options) ?? throw new InvalidDataException($"{file} is empty"); }
            catch (JsonException e) { throw new InvalidDataException($"{file}, line {e.LineNumber + 1}: {e.Message}"); }
        }

        List<Item> weapons = Read<List<Item>>("weapons.json"), armor = Read<List<Item>>("armor.json");
        var r = Current = Read<Rules>("rules.json") with
        {
            Items = [.. weapons, .. armor], Spells = [.. Read<List<Spell>>("spells.json").OrderBy(s => s.Level)], Monsters = Read<List<MonsterRule>>("monsters.json")
        };
        if (r.Attributes is null || r.Skills is null || r.Combat is null || r.Notice is null || r.Leveling?.Xp is null || r.Leveling.RankAt?.Length != r.MaxRank || r.Leveling.SpellsAt?.Length != r.MaxRank || r.ReadyMade is not { Count: Party.Size })
            throw new InvalidDataException($"rules.json needs attributes, skills, notice, combat, leveling with a level for each rank, and a readyMade party of {Party.Size}");
        static bool Range(int[]? d) => d is [var low, var high] && low >= 1 && high >= low;
        foreach (var i in weapons)
        {
            if (i.Type is not ("slashing" or "piercing" or "bludgeoning")) throw new InvalidDataException($"weapons.json: {i.Name} needs a type: slashing, piercing or bludgeoning");
            if (!Range(i.Damage)) throw new InvalidDataException($"weapons.json: {i.Name} needs damage like [4, 8]");
        }
        foreach (var s in r.Spells)
        {
            if (!Spell.Kinds.Contains(s.Kind)) throw new InvalidDataException($"spells.json: {s.Name} has an unknown kind, {s.Kind}");
            if (r.Skills.All(k => k.Name != s.Skill || k.Attribute != s.Attribute)) throw new InvalidDataException($"spells.json: {s.Name} needs a skill and the attribute that goes with it");
            if (s.Level < 1 || s.Level > r.MaxRank) throw new InvalidDataException($"spells.json: {s.Name} needs a level from 1 to {r.MaxRank}");
        }
        foreach (var m in r.Monsters)
        {
            if (!Range(m.Damage)) throw new InvalidDataException($"monsters.json: {m.Name} needs damage like [4, 8]");
            if (m.Strikes < 1 || m.Smash < 0) throw new InvalidDataException($"monsters.json: {m.Name} needs at least 1 strike, and a smash of 0 or more");
            if (!MonsterRule.Habits.Contains(m.Attacks)) throw new InvalidDataException($"monsters.json: {m.Name} attacks an unknown target, {m.Attacks}");
        }
        foreach (var (file, items) in new[] { ("weapons.json", weapons), ("armor.json", armor) })
            foreach (var i in items)
            {
                if (i.Skill != "" && r.Skills.All(s => s.Name != i.Skill)) throw new InvalidDataException($"{file}: {i.Name} needs an unknown skill, {i.Skill}");
                foreach (var need in i.Needs?.Keys.ToList() ?? [])
                    if (r.Attributes.All(a => a.Name != need)) throw new InvalidDataException($"{file}: {i.Name} needs an unknown attribute, {need}");
            }
        foreach (var name in r.ReadyMade.SelectMany(p => p.Attributes.Keys).Except(r.Attributes.Select(a => a.Name))
                     .Concat(r.ReadyMade.SelectMany(p => p.Skills.Keys).Except(r.Skills.Select(s => s.Name))))
            throw new InvalidDataException($"rules.json: the readyMade party uses an unknown name, {name}");
    }

    public Item? Item(string? name) => Items.Find(i => i.Name == name);

    public MonsterRule? Monster(string name) => Monsters.Find(m => m.Name == name);

    /// <summary>Points to move an attribute from its starting value. Negative when lowered.</summary>
    public int AttributeCost(int value)
    {
        int cost = Math.Min(0, value - StartAttribute);
        for (int v = StartAttribute; v < value; v++) cost += v >= ExpensiveFrom ? 2 : 1;
        return cost;
    }

    public int TopLevel => Leveling.Xp.Length + 1;
    /// <summary>The level that much XP is enough for.</summary>
    public int LevelFor(int xp) => 1 + Leveling.Xp.Count(x => xp >= x);

    public static int SkillCost(int rank) => rank * (rank + 1) / 2;
}
