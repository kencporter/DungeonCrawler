using System.Text.Json;

namespace DungeonCrawler;

/// <summary>Everything needed to carry on later. One save slot, with the previous party kept as a backup.</summary>
sealed class SaveGame
{
    public sealed class LevelState { public string Map { get; set; } = ""; public string Cells { get; set; } = ""; public string Edges { get; set; } = ""; public string Torches { get; set; } = ""; public List<Pack>? Packs { get; set; } public string Beaten { get; set; } = ""; }

    const int Latest = 6;
    public int Version { get; set; }        // missing, so 0, in the earliest saves
    public List<Character> Party { get; set; } = [];
    public int Bearer { get; set; }
    public int Depth { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public Dir Facing { get; set; }
    public int Turns { get; set; }
    public int Torches { get; set; }
    public int TorchLeft { get; set; }
    public bool TorchLit { get; set; }
    public int Xp { get; set; }
    public int Gold { get; set; }
    public bool InTown { get; set; }
    public bool Hidden { get; set; }
    public List<LevelState> Levels { get; set; } = [];
    /// <summary>Whether this was saved before the party had a marching order.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Unordered { get; private set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DungeonCrawler", "saves", "save.json");

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>A separate copy, which later changes to the game can't touch.</summary>
    public SaveGame Copy() => JsonSerializer.Deserialize<SaveGame>(JsonSerializer.Serialize(this))!;

    public void Write(string path)
    {
        Version = Latest;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Write to one side first, so a crash halfway can't ruin the existing save.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Options));
        File.Move(path + ".new", path, true);
    }

    public static SaveGame Read(string path)
    {
        if (JsonSerializer.Deserialize<SaveGame>(File.ReadAllText(path)) is not { Party.Count: DungeonCrawler.Party.Size } save)
            throw new InvalidDataException("the save file is incomplete");
        save.Unordered = save.Version < 4;
        if (save.Version < 2) foreach (var c in save.Party) ReplaceHeavyWeapons(c);
        foreach (var c in save.Party)
        {
            c.Level = Math.Clamp(c.Level, 1, Rules.Current.TopLevel);
            c.Hp = c.Dead ? 0 : Math.Clamp(c.Hp, 1, c.MaxHp);
            if (save.Version < 5) ChooseSpells(c);
            if (save.Version < 6) c.ExtraAttributePoints = 2;       // they started with 8, not 6
            c.Learned = Rules.Current.Spells.Where(s => c.Opened(s) && c.Learned.Contains(s.Name)).Select(s => s.Name).ToList();
        }
        return save;
    }

    /// <summary>Spells used to follow from skills, and cost magic points. Everyone keeps what they knew, rested, and chooses a spell for each level since.</summary>
    static void ChooseSpells(Character c)
    {
        c.Learned = c.Choices.Where(s => s.Level == 1).OrderByDescending(s => c.Skill(s.Skill)).Take(c.FirstSpells).Select(s => s.Name).ToList();
        c.SpellPicks = c.SpellChanges = c.Learned.Count > 0 ? c.Level - 1 : Math.Min(1, c.Level - 1);
    }

    /// <summary>Heavy Weapons became Bludgeons, and new starting weapons arrived with it.</summary>
    static void ReplaceHeavyWeapons(Character c)
    {
        if (c.Skills.Remove("Heavy Weapons", out int rank)) c.Skills["Bludgeons"] = rank;
        c.Pack.AddRange(Rules.Current.Items.Where(i => i.Kind == "weapon" && !i.ShopOnly && c.Trained(i) && !c.Pack.Contains(i.Name)).Select(i => i.Name).ToList());
        if (Rules.Current.Item(c.Weapon) is { } held && !c.Trained(held)) c.Weapon = c.BestWeapon();
    }

    const int Backups = 5;

    /// <summary>Sets the current save aside before a new party starts, keeping the last few parties.</summary>
    public static void KeepBackup(string path)
    {
        if (!File.Exists(path)) return;
        string Old(int n) => Path.Combine(Path.GetDirectoryName(path)!, n == 1 ? "previous-party.json" : $"previous-party-{n}.json");
        for (int n = Backups; n > 1; n--) if (File.Exists(Old(n - 1))) File.Move(Old(n - 1), Old(n), true);
        File.Copy(path, Old(1), true);
    }
}
