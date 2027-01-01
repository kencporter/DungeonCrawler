namespace DungeonCrawler;

/// <summary>A visit to the trainers in town: paying for new levels and spending the points. What was learned on earlier visits can't be undone.</summary>
sealed class Training(Game game)
{
    static Rules R => Rules.Current;
    readonly Dictionary<Character, (Dictionary<string, int> Attributes, Dictionary<string, int> Skills, List<string> Spells)> before =
        game.Party.ToDictionary(c => c, c => (new Dictionary<string, int>(c.Attributes), new Dictionary<string, int>(c.Skills), c.Learned.ToList()));
    readonly Dictionary<Character, int> paid = [];      // swaps paid for in gold on this visit

    /// <summary>What the next level costs a character in gold.</summary>
    public static int Price(Character c) => R.Leveling.GoldPerLevel * c.Level;

    /// <summary>Why someone can't train for the next level, or null if they can.</summary>
    public string? Refusal(int member)
    {
        var c = game.Party[member];
        return c.Dead ? $"{c.Name} has to be revived first."
            : c.Level >= R.TopLevel ? $"{c.Name} has nothing left to learn from the trainers."
            : c.Level >= game.LevelEarned ? $"Level {c.Level + 1} takes {R.Leveling.Xp[c.Level - 1]} XP. The party has {game.Xp}."
            : game.Gold < Price(c) ? $"Level {c.Level + 1} costs {Price(c)} gold. The party has {game.Gold}." : null;
    }

    public bool Train(int member)
    {
        if (!game.InTown || Refusal(member) != null) return false;
        var c = game.Party[member];
        game.Gold -= Price(c);
        Healthy(c, () => c.Level++);
        // Someone with no magic yet gets one spell when they take it up, not one for every level so far.
        c.SpellPicks = R.Spells.Any(c.Opened) ? c.SpellPicks + 1 : 1;
        c.SpellChanges++;
        game.Say($"{c.Name} trains hard and reaches level {c.Level}.");
        return true;
    }

    /// <summary>Whether a point can be spent or, if it was spent on this visit, taken back. Attributes come first, then skills.</summary>
    public bool Can(int member, int row, int by)
    {
        var c = game.Party[member];
        if (by > 0) return !c.Dead && c.CanRaise(row);
        bool attribute = row < R.Attributes.Count;
        string name = attribute ? R.Attributes[row].Name : R.Skills[row - R.Attributes.Count].Name;
        return attribute ? c.Attribute(name) > before[c].Attributes.GetValueOrDefault(name, R.StartAttribute) : c.Skill(name) > before[c].Skills.GetValueOrDefault(name);
    }

    public bool Adjust(int member, int row, int by)
    {
        if (!game.InTown || !Can(member, row, by)) return false;
        var c = game.Party[member];
        bool done = false;
        Healthy(c, () => done = c.Adjust(row, by));
        // Taking back a rank closes the spells it opened.
        foreach (var s in c.Spells.Where(s => !c.Opened(s)).ToList()) { c.Learned.Remove(s.Name); c.SpellPicks++; }
        return done;
    }

    /// <summary>What forgetting a spell costs in gold. Each level gives one free change, and a spell learned on this visit can simply be taken back.</summary>
    public int ForgetPrice(int member, Spell s)
    {
        var c = game.Party[member];
        return c.SpellChanges > 0 || !before[c].Spells.Contains(s.Name) ? 0 : R.Leveling.SpellChangeGold;
    }

    /// <summary>Whether a spell can be learned or, if they know it, forgotten to make room for another.</summary>
    public bool CanSwitch(int member, Spell s)
    {
        var c = game.Party[member];
        return !c.Dead && (c.Learned.Contains(s.Name) ? game.Gold >= ForgetPrice(member, s) : c.SpellPicks > 0 && c.Opened(s));
    }

    public bool Switch(int member, Spell s)
    {
        if (!game.InTown || !CanSwitch(member, s)) return false;
        var c = game.Party[member];
        bool old = before[c].Spells.Contains(s.Name);
        if (c.Learned.Contains(s.Name))
        {
            int price = ForgetPrice(member, s);
            game.Gold -= price;
            if (price > 0) paid[c] = paid.GetValueOrDefault(c) + 1; else if (old) c.SpellChanges--;
            c.Learned.Remove(s.Name);
            c.SpellPicks++;
            return true;
        }
        // Changing their mind about forgetting it costs nothing.
        if (old && paid.GetValueOrDefault(c) > 0) { paid[c]--; game.Gold += R.Leveling.SpellChangeGold; } else if (old) c.SpellChanges++;
        c.Learned.Add(s.Name);
        c.SpellPicks--;
        return true;
    }

    /// <summary>Health gained or lost along the way counts at once, without healing anything else.</summary>
    static void Healthy(Character c, Action change)
    {
        int most = c.MaxHp;
        change();
        if (!c.Dead) c.Hp = Math.Clamp(c.Hp + c.MaxHp - most, 1, c.MaxHp);
    }
}
