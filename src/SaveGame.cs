using System.Text.Json;

namespace DungeonCrawler;

/// <summary>Everything needed to carry on later. One save slot, with the previous party kept as a backup.</summary>
sealed class SaveGame
{
    public sealed class LevelState { public string Map { get; set; } = ""; public string Cells { get; set; } = ""; public string Edges { get; set; } = ""; public string Torches { get; set; } = ""; }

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
    public List<LevelState> Levels { get; set; } = [];

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DungeonCrawler", "saves", "save.json");

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Write to one side first, so a crash halfway can't ruin the existing save.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Options));
        File.Move(path + ".new", path, true);
    }

    public static SaveGame Read(string path) =>
        JsonSerializer.Deserialize<SaveGame>(File.ReadAllText(path)) is { Party.Count: DungeonCrawler.Party.Size } save
            ? save : throw new InvalidDataException("the save file is incomplete");

    /// <summary>Sets the current save aside before a new party starts.</summary>
    public static void KeepBackup(string path)
    {
        if (File.Exists(path)) File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, "previous-party.json"), true);
    }
}
