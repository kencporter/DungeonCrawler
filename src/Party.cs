using System.Text.Json.Serialization;

namespace DungeonCrawler;

sealed class Character
{
    public string Name { get; set; } = "";
    public Dictionary<string, int> Attributes { get; set; } = [];
    public Dictionary<string, int> Skills { get; set; } = [];
    public int Level { get; set; } = 1;
    public int Hp { get; set; }
    public List<string> Learned { get; set; } = [];     // the names of the spells they know
    public int SpellPicks { get; set; }     // spells still to choose, from training
    public int SpellChanges { get; set; }   // free swaps, also from training
    public Dictionary<string, int> CastsUsed { get; set; } = [];        // since the last rest, as "Intellect 2"
    public int ExtraAttributePoints { get; set; }       // for those made when characters started with more
    public int Lantern { get; set; }        // turns left of a light that follows them
    public bool Dead { get; set; }
    public int Look { get; set; } = -1;     // the color they wear, wherever they walk
    public List<string> Pack { get; set; } = [];
    // What they use when their hands are free. A torch overrides these without changing them.
    public string? Weapon { get; set; }
    public string? Shield { get; set; }
    public string? Armor { get; set; }

    static Rules R => Rules.Current;

    public int Attribute(string name) => Attributes.GetValueOrDefault(name, R.StartAttribute);
    public int Skill(string name) => Skills.GetValueOrDefault(name);
    public int MaxHp => R.BaseHp + R.HpPerEndurance * Attribute("Endurance") + (Level - 1) * Attribute("Endurance") / 2;

    // ---- Spells ----

    [JsonIgnore] public IEnumerable<Spell> Spells => R.Spells.Where(s => Learned.Contains(s.Name));
    /// <summary>Each rank in a school of magic opens the spells of that level.</summary>
    public bool Opened(Spell s) => Skill(s.Skill) >= s.Level;
    /// <summary>Spells they could learn next.</summary>
    [JsonIgnore] public IEnumerable<Spell> Choices => R.Spells.Where(s => Opened(s) && !Learned.Contains(s.Name));
    public bool CanLearn => SpellPicks > 0 && Choices.Any();
    /// <summary>How many spells a new character knows: one for each point spent on Intellect or Spirit, whichever is higher. Nobody of average mind and spirit knows any.</summary>
    public int FirstSpells => Math.Max(0, R.BaseSpellsKnown + R.AttributeCost(Math.Max(Attribute("Intellect"), Attribute("Spirit"))));
    /// <summary>How many first spells a new character still has to choose, as far as their skills allow.</summary>
    public int FirstSpellsLeft => Math.Min(FirstSpells - Learned.Count, Choices.Count());

    /// <summary>Gives a new character as many first spells as they can know, keeping those already chosen.</summary>
    public void PickFirst()
    {
        Learned = R.Spells.Where(s => Opened(s) && Learned.Contains(s.Name)).Select(s => s.Name).Take(FirstSpells).ToList();
        Learned.AddRange(Choices.OrderByDescending(s => Skill(s.Skill)).Select(s => s.Name).Take(Math.Max(0, FirstSpellsLeft)).ToList());
    }

    /// <summary>The casts of a spell level they get from each rest: 1 when it opens and 1 more with each level since, up to half the attribute. Level 1 spells start with that many. The best school of that attribute decides which spell levels they have.</summary>
    public int MaxCasts(string attribute, int level) =>
        R.Spells.Where(s => s.Attribute == attribute).Select(s => Skill(s.Skill)).DefaultIfEmpty(0).Max() < level ? 0
        : Math.Max(1, Math.Min(Attribute(attribute) / 2, level == 1 ? 99 : Level - R.Leveling.SpellsAt[level - 1] + 1));
    public int CastsLeft(string attribute, int level) => Math.Max(0, MaxCasts(attribute, level) - CastsUsed.GetValueOrDefault($"{attribute} {level}"));
    public bool HasCast(Spell s) => s.Free || CastsLeft(s.Attribute, s.Level) > 0;
    public void UseCast(Spell s, int by = 1) { if (!s.Free) CastsUsed[$"{s.Attribute} {s.Level}"] = Math.Max(0, CastsUsed.GetValueOrDefault($"{s.Attribute} {s.Level}") + by); }

    // The kinds of cast they have any use for.
    IEnumerable<(string Attribute, int Level)> Casts => Spells.Where(s => !s.Free).Select(s => s.Attribute).Distinct()
        .SelectMany(a => R.Spells.Select(s => s.Level).Distinct().Where(l => MaxCasts(a, l) > 0).Select(l => (a, l)));
    public int AllCasts => Casts.Sum(c => MaxCasts(c.Attribute, c.Level));
    public int AllCastsLeft => Casts.Sum(c => CastsLeft(c.Attribute, c.Level));
    /// <summary>Such as "Intellect 4/4 2/3": the casts left for each spell level.</summary>
    public string CastList => string.Join("   ", Casts.GroupBy(c => c.Attribute).Select(g => $"{g.Key} {string.Join(" ", g.Select(c => $"{CastsLeft(c.Attribute, c.Level)}/{MaxCasts(c.Attribute, c.Level)}"))}"));
    /// <summary>Uses up every cast.</summary>
    public void Exhaust() { foreach (var (a, l) in Casts.ToList()) CastsUsed[$"{a} {l}"] = MaxCasts(a, l); }

    // ---- Points ----

    public int AttributePointsLeft => R.AttributePoints + ExtraAttributePoints + (Level - 1) * R.Leveling.AttributePoints - R.Attributes.Sum(a => R.AttributeCost(Attribute(a.Name)));
    public int SkillPointsLeft => R.SkillPoints + (Level - 1) * R.Leveling.SkillPoints - R.Skills.Sum(s => Rules.SkillCost(Skill(s.Name)));

    /// <summary>The most an attribute or skill can be raised to at their level.</summary>
    public int AttributeLimit => Level > 1 ? R.Leveling.MaxAttribute : R.MaxStartAttribute;
    public int RankLimit => Level > 1 ? R.Leveling.RankAt.Count(l => l <= Level) : R.MaxStartRank;

    // Rows count the attributes first, then the skills, as they are listed on screen.
    static string RowName(int row) => row < R.Attributes.Count ? R.Attributes[row].Name : R.Skills[row - R.Attributes.Count].Name;

    /// <summary>The points it takes to raise a row by one.</summary>
    public int RaiseCost(int row) => row < R.Attributes.Count ? R.AttributeCost(Attribute(RowName(row)) + 1) - R.AttributeCost(Attribute(RowName(row))) : Skill(RowName(row)) + 1;
    public bool CanRaise(int row) => row < R.Attributes.Count ? Attribute(RowName(row)) < AttributeLimit && RaiseCost(row) <= AttributePointsLeft
        : Skill(RowName(row)) < RankLimit && RaiseCost(row) <= SkillPointsLeft;
    /// <summary>Whether they have enough points left for anything at all.</summary>
    public bool CanSpend => Enumerable.Range(0, R.Attributes.Count + R.Skills.Count).Any(CanRaise);
    public bool Adjust(int row, int by) => row < R.Attributes.Count ? AdjustAttribute(RowName(row), by) : AdjustSkill(RowName(row), by);

    /// <summary>Changes an attribute, if the points allow it.</summary>
    public bool AdjustAttribute(string name, int by)
    {
        int old = Attribute(name), now = old + by;
        if (now < R.MinAttribute || now > AttributeLimit) return false;
        Attributes[name] = now;
        if (by < 0 || AttributePointsLeft >= 0) return true;
        Attributes[name] = old;
        return false;
    }

    public bool AdjustSkill(string name, int by)
    {
        int old = Skill(name), now = old + by;
        if (now < 0 || now > RankLimit) return false;
        Skills[name] = now;
        if (by < 0 || SkillPointsLeft >= 0) return true;
        Skills[name] = old;
        return false;
    }

    public bool Trained(Item item) => item.Skill == "" || Skill(item.Skill) >= item.Rank;
    public bool Uses(Item item) => item.Name == Weapon || item.Name == Shield || item.Name == Armor;

    /// <summary>What an item asks for that they don't have. Anything can be used anyway, but badly.</summary>
    public List<string> Lacks(Item item)
    {
        var lacks = (item.Needs ?? []).Where(n => Attribute(n.Key) < n.Value).Select(n => $"{n.Key} {n.Value}").ToList();
        if (!Trained(item)) lacks.Add($"{item.Skill} {item.Rank}");
        return lacks;
    }

    /// <summary>What to show beside an item: what it does or, when they can't handle it, what they lack.</summary>
    public string Describe(Item item)
    {
        string Short(string need) => R.Attributes.Any(a => need.StartsWith(a.Name + " ")) ? need[..3] + need[need.LastIndexOf(' ')..] : need;
        return Lacks(item) is { Count: > 0 } lacks ? string.Join(", ", lacks.Select(Short)) : item.Detail;
    }

    /// <summary>How many attribute points and skill ranks they are short of handling an item well.</summary>
    public int Shortfall(Item? item) => item == null ? 0
        : (item.Needs ?? []).Sum(n => Math.Max(0, n.Value - Attribute(n.Key))) + (item.Skill == "" ? 0 : Math.Max(0, item.Rank - Skill(item.Skill)));

    /// <summary>The attribute a weapon is used with. Light ones suit the quick as well as the strong.</summary>
    public string AttackAttribute(Item weapon) => weapon.Range > 1 ? "Perception"
        : weapon.Light && Attribute("Agility") > Attribute("Strength") ? "Agility" : "Strength";

    /// <summary>What their attributes and skill add to a weapon's damage.</summary>
    public int DamageBonus(Item weapon) => (int)Math.Floor((Attribute(AttackAttribute(weapon)) - R.StartAttribute) / 2.0)
        + (weapon.Skill == "" ? 0 : Math.Max(0, Skill(weapon.Skill) - 1) * R.Combat.DamagePerRank);
    public string DamageRange(Item weapon) => $"{Math.Max(1, weapon.Low + DamageBonus(weapon))}-{Math.Max(1, weapon.High + DamageBonus(weapon))}";

    /// <summary>How well they avoid being hit: Agility, as far as their armor lets them use it.</summary>
    public int Dodge => Math.Min(Attribute("Agility"), R.Item(Armor)?.MaxDodge ?? 99);

    /// <summary>Steps lost to armor: its weight, and more when it is too much for them.</summary>
    public int ArmorSteps => R.Item(Armor) is { } worn ? worn.Slows + Shortfall(worn) * R.Combat.UntrainedSteps : 0;

    /// <summary>Steps in a turn when healthy.</summary>
    public int Steps => Math.Max(1, R.Combat.Steps + R.Combat.ExtraStepAt.Count(a => Attribute("Agility") >= a) - ArmorSteps);

    /// <summary>Added to the chance to hit, for a weapon or shield they can't handle well.</summary>
    public int HandlingHit(Item weapon, bool torch) => (Shortfall(weapon) + Shortfall(Hands(torch).Off)) * R.Combat.UntrainedHit
        + (weapon.Range > 1 && weapon.Skill != "" && Skill(weapon.Skill) == 0 ? R.Combat.UntrainedAim : 0);

    /// <summary>The chance, in percent, that armor and a shield they can't handle ruin a spell.</summary>
    public int SpellFailure(bool torch) => Math.Min(95, (Shortfall(R.Item(Armor)) + Shortfall(Hands(torch).Off)) * R.Combat.UntrainedSpell);

    /// <summary>A one-handed ranged weapon in the pack, for when nobody is within reach of the one in hand.</summary>
    public Item? Sidearm(bool torch) => (Hands(torch).Main?.Range ?? 1) > 1 ? null
        : Pack.Select(R.Item).OfType<Item>().Where(i => i is { Kind: "weapon", Range: > 1, TwoHanded: false }).MaxBy(i => i.Average - Shortfall(i));

    /// <summary>A weapon in the pack for enemies too close to shoot. Skilled archers don't need one.</summary>
    public Item? Backup(bool torch) => !TooClose(Hands(torch).Main) ? null
        : Pack.Select(R.Item).OfType<Item>().Where(i => i is { Kind: "weapon", Range: <= 1 } && !(torch && i.TwoHanded)).MaxBy(i => i.Average - 2 * Shortfall(i));

    /// <summary>Whether they can't use a weapon on someone right beside them.</summary>
    public bool TooClose(Item? weapon) => weapon is { Range: > 1 } && Skill("Ranged") < R.Combat.PointBlankRank;

    Item? Best(string kind, Func<Item, double> worth) =>
        Pack.Select(R.Item).OfType<Item>().Where(i => i.Kind == kind && Trained(i)).MaxBy(i => worth(i) - 2 * Shortfall(i));

    /// <summary>The strongest weapon they are trained with. Slings and the like stay in the pack until needed.</summary>
    public string? BestWeapon()
    {
        bool shield = Pack.Select(R.Item).Any(i => i is { Kind: "shield" });
        return Best("weapon", i => i.Average - (i is { Range: > 1, TwoHanded: false } ? 10 : 0) + (shield && !i.TwoHanded ? 1 : 0))?.Name;
    }

    public void Recover() { Hp = MaxHp; CastsUsed.Clear(); Dead = false; }

    /// <summary>Starting gear they have the skill for, but not the strength or agility.</summary>
    public List<string> OutOfReach => R.Items.Where(i => !i.ShopOnly && i.Skill != "" && Trained(i) && Shortfall(i) > 0).Select(i => $"{i.Name} ({string.Join(", ", Lacks(i))})").ToList();

    /// <summary>Gives a new character full health, their first spells and everything they can handle well, apart from what the shop keeps for itself.</summary>
    public void Outfit()
    {
        if (Level == 1) PickFirst();
        Recover();
        Pack = R.Items.Where(i => !i.ShopOnly && Shortfall(i) == 0).Select(i => i.Name).ToList();
        Weapon = BestWeapon();
        Shield = Best("shield", i => i.Blocks)?.Name;
        Armor = Best("armor", i => i.Blocks)?.Name;
    }

    /// <summary>Readies an item, or puts it away if it was already in use.</summary>
    public void ToggleEquip(Item item)
    {
        if (!Pack.Contains(item.Name)) return;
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
    public int Blocks(bool torch) => (R.Item(Armor)?.Blocks ?? 0) + (Hands(torch).Off?.Blocks ?? 0) + (Hands(torch).Main?.Blocks ?? 0);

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
    /// <summary>The marching order is the order of the party: this many walk in front.</summary>
    public const int FrontRow = 2;

    public static List<Character> Blank() => Enumerable.Range(0, Size).Select(_ => new Character()).ToList();

    public static List<Character> ReadyMade() => Rules.Current.ReadyMade.Select(p =>
    {
        var c = new Character { Name = p.Name, Attributes = new(p.Attributes), Skills = new(p.Skills), Look = p.Look };
        c.Outfit();
        return c;
    }).ToList();

    /// <summary>Why this character isn't finished, or null if they are.</summary>
    public static string? Problem(Character c) =>
        string.IsNullOrWhiteSpace(c.Name) ? "needs a name"
        : c.AttributePointsLeft > 0 ? $"has {Count(c.AttributePointsLeft, "attribute point")} left to spend"
        : c.SkillPointsLeft > 0 ? $"has {Count(c.SkillPointsLeft, "skill point")} left to spend"
        : c.AttributePointsLeft < 0 || c.SkillPointsLeft < 0 ? "has spent too many points"
        : c.FirstSpellsLeft > 0 ? $"has {Count(c.FirstSpellsLeft, "spell")} left to choose" : null;

    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    /// <summary>The best torch bearer is whoever gives up the least to hold it.</summary>
    public static int BestBearer(List<Character> party) =>
        Enumerable.Range(0, party.Count).Where(i => !party[i].Dead).DefaultIfEmpty(0).MinBy(i => party[i].TorchStows() == null ? 0 : party[i].Hands(false).Main is { TwoHanded: true } ? 2 : 1);
}
