using System.Reflection;

namespace DungeonCrawler;

static class Program
{
    /// <summary>The project's own levels when they are there, so edits are kept; otherwise the copy beside the program.</summary>
    static string LevelFolder()
    {
        string? source = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "SourceFolder")?.Value;
        string project = Path.Combine(source ?? "", "levels");
        return source != null && Directory.Exists(project) ? project : Path.Combine(AppContext.BaseDirectory, "levels");
    }

    [STAThread]
    static int Main(string[] args)
    {
        // --save and --levels let tests use their own files.
        string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        string levels = Option("--levels") ?? LevelFolder(), rules = Path.Combine(AppContext.BaseDirectory, "data", "rules.json");
        if (args is ["--check", ..])
        {
            Rules.Load(rules);
            return Checks.Run(levels, args.Length > 1 ? args[1] : null);
        }
        ApplicationConfiguration.Initialize();
        try
        {
            Rules.Load(rules);
            Application.Run(new MainForm(levels, Option("--save") ?? SaveGame.DefaultPath));
            return 0;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Dungeon Crawler"); return 1; }
    }
}
