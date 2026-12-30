namespace DungeonCrawler;

static class Program
{
    static string LevelFolder => Path.Combine(AppContext.BaseDirectory, "levels");

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--check", ..]) return Checks.Run(LevelFolder, args.Length > 1 ? args[1] : null);
        ApplicationConfiguration.Initialize();
        try { Application.Run(new MainForm(new Game(LevelFolder))); return 0; }
        catch (Exception e) { MessageBox.Show(e.Message, "Dungeon Crawler"); return 1; }
    }
}
