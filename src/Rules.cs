using System.Text.Json;

namespace DungeonCrawler;

sealed record AttributeRule(string Name, string About);
sealed record SkillRule(string Name, string Attribute, string About);
sealed record Item(string Name, string Kind, int Damage = 0, int Blocks = 0, string Skill = "", int Rank = 0, bool TwoHanded = false, string Type = "");
sealed record Preset(string Name, Dictionary<string, int> Attributes, Dictionary<string, int> Skills);

/// <summary>The numbers from data/rules.json.</summary>
sealed record Rules(
    int StartAttribute, int AttributePoints, int MinAttribute, int MaxStartAttribute, int ExpensiveFrom,
    int SkillPoints, int MaxStartRank, int MaxRank, int BaseHp, int HpPerEndurance, int BaseSpellsKnown,
    int TorchSteps, int Torches,
    List<AttributeRule> Attributes, List<SkillRule> Skills, List<Item> Items, List<Preset> ReadyMade)
{
    public static Rules Current { get; private set; } = null!;

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    };

    public static void Load(string path)
    {
        try { Current = JsonSerializer.Deserialize<Rules>(File.ReadAllText(path), Options)!; }
        catch (JsonException e) { throw new InvalidDataException($"rules.json, line {e.LineNumber + 1}: {e.Message}"); }
        var r = Current;
        if (r.Attributes is null || r.Skills is null || r.Items is null || r.ReadyMade is not { Count: Party.Size })
            throw new InvalidDataException($"rules.json needs attributes, skills, items and a readyMade party of {Party.Size}");
        foreach (var i in r.Items)
            if (i.Kind == "weapon" && i.Type is not ("slashing" or "piercing" or "bludgeoning")) throw new InvalidDataException($"rules.json: {i.Name} needs a type: slashing, piercing or bludgeoning");
        foreach (var i in r.Items)
            if (i.Skill != "" && r.Skills.All(s => s.Name != i.Skill)) throw new InvalidDataException($"rules.json: {i.Name} needs an unknown skill, {i.Skill}");
        foreach (var name in r.ReadyMade.SelectMany(p => p.Attributes.Keys).Except(r.Attributes.Select(a => a.Name))
                     .Concat(r.ReadyMade.SelectMany(p => p.Skills.Keys).Except(r.Skills.Select(s => s.Name))))
            throw new InvalidDataException($"rules.json: the readyMade party uses an unknown name, {name}");
    }

    public Item? Item(string? name) => Items.Find(i => i.Name == name);

    /// <summary>Points to move an attribute from its starting value. Negative when lowered.</summary>
    public int AttributeCost(int value)
    {
        int cost = Math.Min(0, value - StartAttribute);
        for (int v = StartAttribute; v < value; v++) cost += v >= ExpensiveFrom ? 2 : 1;
        return cost;
    }

    public static int SkillCost(int rank) => rank * (rank + 1) / 2;
}
