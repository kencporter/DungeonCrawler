namespace DungeonCrawler;

sealed class Monster
{
    public string Kind { get; set; } = "";
    public int Hp { get; set; }
    public MonsterRule Rule => Rules.Current.Monster(Kind) ?? throw new InvalidDataException($"monsters.json has no monster called '{Kind}'");
}

/// <summary>How much the party can tell about monsters they only hear. Each step includes the ones before it.</summary>
enum Hearing { Noise, Direction, Kind, Number, Exact }

/// <summary>A group of monsters sharing one square of the dungeon.</summary>
sealed class Pack
{
    public int X { get; set; }
    public int Y { get; set; }
    public int HomeX { get; set; }
    public int HomeY { get; set; }
    public bool Hunting { get; set; }
    public bool Wary { get; set; }              // has fought the party before, so can't be surprised or shot at from a distance
    public int SeenX { get; set; } = -1;        // where a hunting group last saw the party
    public int SeenY { get; set; } = -1;
    public int Searched { get; set; }           // turns spent looking for a hidden party there
    public bool Slipped { get; set; }           // the party has hidden from it, and had half its XP
    public int Resting { get; set; }            // turns before it moves again
    public int RouteStep { get; set; }          // which stop of its route a patrol is heading for
    public List<Monster> Members { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public bool Patrol;     // the level decides this, not the save
    [System.Text.Json.Serialization.JsonIgnore] public bool Boss;       // once beaten, never comes back. Also up to the level.
    [System.Text.Json.Serialization.JsonIgnore] public bool OpensDoors => Members.All(m => m.Rule.OpensDoors);

    [System.Text.Json.Serialization.JsonIgnore] public bool Uneasy;     // almost noticed the party last turn
    [System.Text.Json.Serialization.JsonIgnore] public bool Close;      // could have found the party while they hid
    [System.Text.Json.Serialization.JsonIgnore] public bool Found;      // found the party hiding, so they know it is coming
    [System.Text.Json.Serialization.JsonIgnore] public string News = "";        // what to tell the party, if they can see it

    // What the party knows about it right now.
    [System.Text.Json.Serialization.JsonIgnore] public bool Visible;
    [System.Text.Json.Serialization.JsonIgnore] public bool Heard;
    [System.Text.Json.Serialization.JsonIgnore] public Hearing Detail;      // how much they can tell while they hear it

    /// <summary>Statues make no sound until they move.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Silent => !Hunting && (X, Y) == (HomeX, HomeY) && Members.All(m => m.Rule.Still);

    /// <summary>What the group sounds like. Only the best ears can pick out an archer among goblins.</summary>
    public string Guess(Hearing detail)
    {
        if (detail == Hearing.Exact) return Describe();
        var loudest = Members.GroupBy(m => m.Rule.Sound).MaxBy(g => g.Count())!;
        string kind = Rules.Current.Monsters.First(m => m.Sound == loudest.Key).Name;
        return detail < Hearing.Number ? $"{kind}s" : loudest.Count() switch { 1 => $"a single {kind}", <= 3 => $"a few {kind}s", _ => $"a lot of {kind}s" };
    }

    public Pack Fresh() => new() { X = HomeX, Y = HomeY, HomeX = HomeX, HomeY = HomeY, Patrol = Patrol, Boss = Boss, Members = Members.Select(m => new Monster { Kind = m.Kind, Hp = m.Rule.Hp }).ToList() };

    public string Describe() => string.Join(" and ", Members.GroupBy(m => m.Kind).Select(g => g.Count() == 1 ? $"{("aeiou".Contains(g.Key[0]) ? "an" : "a")} {g.Key}" : $"{g.Count()} {g.Key}s"));
}
