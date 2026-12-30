namespace DungeonCrawler;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        string levels = Path.Combine(AppContext.BaseDirectory, "levels"), rules = Path.Combine(AppContext.BaseDirectory, "data", "rules.json");
        if (args is ["--check", ..])
        {
            Rules.Load(rules);
            return Checks.Run(levels, args.Length > 1 ? args[1] : null);
        }
        ApplicationConfiguration.Initialize();
        try
        {
            Rules.Load(rules);
            // --save lets tests use their own save file.
            Application.Run(new MainForm(levels, args is ["--save", var path] ? path : SaveGame.DefaultPath));
            return 0;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Dungeon Crawler"); return 1; }
    }
}
