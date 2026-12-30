using System.Text.Json;

namespace DungeonCrawler;

/// <summary>Everything needed to carry on later. One save slot, with the previous party kept as a backup.</summary>
sealed class SaveGame
{
    public sealed class LevelState { public string Map { get; set; } = ""; public string Cells { get; set; } = ""; public string Edges { get; set; } = ""; public string Torches { get; set; } = ""; public List<Pack>? Packs { get; set; } }

    const int Latest = 3;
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
    public List<LevelState> Levels { get; set; } = [];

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
        if (save.Version < 2) foreach (var c in save.Party) ReplaceHeavyWeapons(c);
        foreach (var c in save.Party)
        {
            if (save.Version < 3) c.Magic = c.MaxMagic;
            c.Hp = c.Dead ? 0 : Math.Clamp(c.Hp, 1, c.MaxHp);
            c.Magic = Math.Clamp(c.Magic, 0, c.MaxMagic);
        }
        return save;
    }

    /// <summary>Heavy Weapons became Bludgeons, and new starting weapons arrived with it.</summary>
    static void ReplaceHeavyWeapons(Character c)
    {
        if (c.Skills.Remove("Heavy Weapons", out int rank)) c.Skills["Bludgeons"] = rank;
        c.Pack.AddRange(Rules.Current.Items.Where(i => i.Kind == "weapon" && !i.ShopOnly && c.CanUse(i) && !c.Pack.Contains(i.Name)).Select(i => i.Name).ToList());
        if (Rules.Current.Item(c.Weapon) is { } held && !c.CanUse(held))
            c.Weapon = c.Pack.Select(Rules.Current.Item).OfType<Item>().Where(i => i.Kind == "weapon" && c.CanUse(i)).MaxBy(i => i.Damage)?.Name;
    }

    /// <summary>Sets the current save aside before a new party starts.</summary>
    public static void KeepBackup(string path)
    {
        if (File.Exists(path)) File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, "previous-party.json"), true);
    }
}
