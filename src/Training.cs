namespace DungeonCrawler;

/// <summary>A visit to the trainers in town: paying for new levels and spending the points. What was learned on earlier visits can't be undone.</summary>
sealed class Training(Game game)
{
    static Rules R => Rules.Current;
    readonly Dictionary<Character, (Dictionary<string, int> Attributes, Dictionary<string, int> Skills)> before =
        game.Party.ToDictionary(c => c, c => (new Dictionary<string, int>(c.Attributes), new Dictionary<string, int>(c.Skills)));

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
        c.Magic = Math.Min(c.Magic, c.MaxMagic);
        return done;
    }

    /// <summary>Health gained or lost along the way counts at once, without healing anything else.</summary>
    static void Healthy(Character c, Action change)
    {
        int most = c.MaxHp;
        change();
        if (!c.Dead) c.Hp = Math.Clamp(c.Hp + c.MaxHp - most, 1, c.MaxHp);
    }
}
