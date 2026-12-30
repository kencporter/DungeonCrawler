namespace DungeonCrawler;

sealed class Character
{
    public string Name { get; set; } = "";
    public Dictionary<string, int> Attributes { get; set; } = [];
    public Dictionary<string, int> Skills { get; set; } = [];
    public int Hp { get; set; }
    public int Magic { get; set; }
    public bool Dead { get; set; }
    public List<string> Pack { get; set; } = [];
    // What they use when their hands are free. A torch overrides these without changing them.
    public string? Weapon { get; set; }
    public string? Shield { get; set; }
    public string? Armor { get; set; }

    static Rules R => Rules.Current;

    public int Attribute(string name) => Attributes.GetValueOrDefault(name, R.StartAttribute);
    public int Skill(string name) => Skills.GetValueOrDefault(name);
    public int MaxHp => R.BaseHp + R.HpPerEndurance * Attribute("Endurance");
    public int MaxMagic => Spells.Any() ? R.BaseMagic + R.MagicPerRank * R.Spells.Select(s => s.Skill).Distinct().Sum(Skill) : 0;
    public IEnumerable<Spell> Spells => R.Spells.Where(s => Skill(s.Skill) >= s.Rank);
    public int SpellsKnown => Math.Max(1, R.BaseSpellsKnown + Attribute("Intellect") - R.StartAttribute);

    public int AttributePointsLeft => R.AttributePoints - R.Attributes.Sum(a => R.AttributeCost(Attribute(a.Name)));
    public int SkillPointsLeft => R.SkillPoints - R.Skills.Sum(s => Rules.SkillCost(Skill(s.Name)));

    /// <summary>Changes an attribute during creation, if the points allow it.</summary>
    public bool AdjustAttribute(string name, int by)
    {
        int old = Attribute(name), now = old + by;
        if (now < R.MinAttribute || now > R.MaxStartAttribute) return false;
        Attributes[name] = now;
        if (by < 0 || AttributePointsLeft >= 0) return true;
        Attributes[name] = old;
        return false;
    }

    public bool AdjustSkill(string name, int by)
    {
        int old = Skill(name), now = old + by;
        if (now < 0 || now > R.MaxStartRank) return false;
        Skills[name] = now;
        if (by < 0 || SkillPointsLeft >= 0) return true;
        Skills[name] = old;
        return false;
    }

    public bool CanUse(Item item) => item.Skill == "" || Skill(item.Skill) >= item.Rank;
    public bool Uses(Item item) => item.Name == Weapon || item.Name == Shield || item.Name == Armor;

    public void Recover() { Hp = MaxHp; Magic = MaxMagic; Dead = false; }

    /// <summary>Gives a new character full health and everything their skills let them use, apart from what the shop keeps for itself.</summary>
    public void Outfit()
    {
        Recover();
        var gear = R.Items.Where(i => CanUse(i) && !i.ShopOnly).ToList();
        Pack = gear.Select(i => i.Name).ToList();
        Weapon = gear.Where(i => i.Kind == "weapon").MaxBy(i => i.Damage)?.Name;
        Shield = gear.Where(i => i.Kind == "shield").MaxBy(i => i.Blocks)?.Name;
        Armor = gear.Where(i => i.Kind == "armor").MaxBy(i => i.Blocks)?.Name;
    }

    /// <summary>Readies an item, or puts it away if it was already in use.</summary>
    public void ToggleEquip(Item item)
    {
        if (!CanUse(item) || !Pack.Contains(item.Name)) return;
        string? Swap(string? current) => current == item.Name ? null : item.Name;
        switch (item.Kind)
        {
            case "weapon": Weapon = Swap(Weapon); break;
            case "shield": Shield = Swap(Shield); break;
            case "armor": Armor = Swap(Armor); break;
        }
    }

    /// <summary>What is really in each hand, given whether one of them holds a torch.</summary>
    public (Item? Main, Item? Off) Hands(bool torch)
    {
        var weapon = R.Item(Weapon);
        if (torch && weapon is { TwoHanded: true }) weapon = null;
        return (weapon, torch || weapon is { TwoHanded: true } ? null : R.Item(Shield));
    }

    /// <summary>Damage stopped from each physical hit.</summary>
    public int Blocks(bool torch) => (R.Item(Armor)?.Blocks ?? 0) + (Hands(torch).Off?.Blocks ?? 0);

    /// <summary>What holding a torch stops them using, or null if nothing.</summary>
    public string? TorchStows()
    {
        var (before, after) = (Hands(false), Hands(true));
        return before.Main != after.Main ? before.Main!.Name : before.Off != after.Off ? before.Off!.Name : null;
    }
}

static class Party
{
    public const int Size = 4;

    public static List<Character> Blank() => Enumerable.Range(0, Size).Select(_ => new Character()).ToList();

    public static List<Character> ReadyMade() => Rules.Current.ReadyMade.Select(p =>
    {
        var c = new Character { Name = p.Name, Attributes = new(p.Attributes), Skills = new(p.Skills) };
        c.Outfit();
        return c;
    }).ToList();

    /// <summary>Why this character isn't finished, or null if they are.</summary>
    public static string? Problem(Character c) =>
        string.IsNullOrWhiteSpace(c.Name) ? "needs a name"
        : c.AttributePointsLeft > 0 ? $"has {Count(c.AttributePointsLeft, "attribute point")} left to spend"
        : c.SkillPointsLeft > 0 ? $"has {Count(c.SkillPointsLeft, "skill point")} left to spend"
        : c.AttributePointsLeft < 0 || c.SkillPointsLeft < 0 ? "has spent too many points" : null;

    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    /// <summary>The best torch bearer is whoever gives up the least to hold it.</summary>
    public static int BestBearer(List<Character> party) =>
        Enumerable.Range(0, party.Count).Where(i => !party[i].Dead).DefaultIfEmpty(0).MinBy(i => party[i].TorchStows() == null ? 0 : party[i].Hands(false).Main is { TwoHanded: true } ? 2 : 1);
}
