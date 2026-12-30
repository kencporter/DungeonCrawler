namespace DungeonCrawler;

sealed class Monster
{
    public string Kind { get; set; } = "";
    public int Hp { get; set; }
    public MonsterRule Rule => Rules.Current.Monster(Kind) ?? throw new InvalidDataException($"monsters.json has no monster called '{Kind}'");
}

/// <summary>A group of monsters sharing one square of the dungeon.</summary>
sealed class Pack
{
    public int X { get; set; }
    public int Y { get; set; }
    public int HomeX { get; set; }
    public int HomeY { get; set; }
    public bool Hunting { get; set; }
    public int Resting { get; set; }            // turns before it moves again
    public List<Monster> Members { get; set; } = [];

    // What the party knows about it right now.
    [System.Text.Json.Serialization.JsonIgnore] public bool Visible;
    [System.Text.Json.Serialization.JsonIgnore] public bool Heard;

    public Pack Fresh() => new() { X = HomeX, Y = HomeY, HomeX = HomeX, HomeY = HomeY, Members = Members.Select(m => new Monster { Kind = m.Kind, Hp = m.Rule.Hp }).ToList() };

    public string Describe() => string.Join(" and ", Members.GroupBy(m => m.Kind).Select(g => g.Count() == 1 ? $"{("aeiou".Contains(g.Key[0]) ? "an" : "a")} {g.Key}" : $"{g.Count()} {g.Key}s"));
}
