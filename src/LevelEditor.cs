using System.Drawing.Drawing2D;

namespace DungeonCrawler;

/// <summary>Draws, changes and saves the dungeon's levels.</summary>
sealed class LevelEditor
{
    enum Tool { Wall, Door, Secret, Open, Room, Torch, Dark, Monsters, Up, Down, Start }
    static readonly (Tool Tool, Keys Key, string Label, string Help)[] Tools =
    [
        (Tool.Wall, Keys.D1, "1  Wall", "Click between squares, or drag along a line."),
        (Tool.Door, Keys.D2, "2  Door", "Click between two squares."),
        (Tool.Secret, Keys.D3, "3  Secret door", "Looks like a wall until someone searches it."),
        (Tool.Open, Keys.D4, "4  Open", "Removes a wall or door."),
        (Tool.Room, Keys.D5, "5  Room", "Drag a box to wall it in. Existing doors stay."),
        (Tool.Torch, Keys.D6, "6  Torch", "Click near a wall. Click again to put it out."),
        (Tool.Dark, Keys.D7, "7  Magical darkness", "Paint squares that no light can enter."),
        (Tool.Monsters, Keys.D8, "8  Monsters", "Choose a group below, then click a square."),
        (Tool.Up, Keys.D9, "9  Stairs up", "Click near a wall. One per level."),
        (Tool.Down, Keys.D0, "0  Stairs down", "Click near a wall. One per level."),
        (Tool.Start, Keys.OemMinus, "-  Party start", "Where a new party begins. Click again to turn it.")
    ];
    const int Smallest = 4, Largest = 30, LongestName = 28, BiggestPack = 8;

    sealed class Doc(Level level, string file)
    {
        public Level Level = level;
        public readonly string File = file;
        public string Saved = level.ToText();
        public readonly Stack<string> Undo = new(), Redo = new();
        public bool Changed => Level.ToText() != Saved;
    }

    readonly string folder, backups;
    readonly Action leave;
    readonly Action<List<Level>, int, (int X, int Y)?, bool> test;
    readonly List<Doc> docs;
    readonly Dictionary<string, int> group = [];
    int current;
    Tool tool = Tool.Wall;
    bool showLight = true, naming, monstersInTest = true;
    int role;           // of the next monsters to be placed: 0 stays near home, 1 walks a route, 2 is the boss
    string message = "";
    RectangleF map;
    PointF mouse;
    MouseButtons held;
    string beforeStroke = "";
    (int X, int Y)? roomFrom;
    List<string> problems = [];
    HashSet<(int, int)> cutOff = [];

    public LevelEditor(string folder, string backups, Action leave, Action<List<Level>, int, (int X, int Y)?, bool> test)
    {
        (this.folder, this.backups, this.leave, this.test) = (folder, backups, leave, test);
        docs = Game.LevelFiles(folder).Select(f => new Doc(Level.Load(f), f)).ToList();
        group[Rules.Current.Monsters[0].Name] = 1;
        Check();
    }

    Doc Now => docs[current];
    Level Level => Now.Level;
    public bool Changed => docs.Any(d => d.Changed);
    public string Message { set => message = value; }

    // ---- Changing things ----

    void Remember(string before)
    {
        if (before == Level.ToText()) return;
        Now.Undo.Push(before);
        Now.Redo.Clear();
        message = "";
        Check();
    }

    void Change(Action change) { string before = Level.ToText(); change(); Level.UpdateLight(); Remember(before); }

    void Swap(Stack<string> from, Stack<string> to)
    {
        if (from.Count == 0) return;
        to.Push(Level.ToText());
        Now.Level = Level.Parse(from.Pop().Split('\n'), Path.GetFileName(Now.File));
        Check();
    }

    void Resize(int w, int h)
    {
        if (w is < Smallest or > Largest || h is < Smallest or > Largest) return;
        Change(() => Now.Level = Level.Resized(w, h));
    }

    void NewLevel()
    {
        int number = docs.Count + 1;
        string file = Path.Combine(folder, $"level{number}.txt");
        if (docs.Any(d => d.File.Equals(file, StringComparison.OrdinalIgnoreCase)) || File.Exists(file)) { message = $"level{number}.txt already exists."; return; }
        docs.Add(new Doc(Level.Blank(12, 12, $"Level {number}"), file) { Saved = "" });
        Show(docs.Count - 1);
        message = "A new, empty level. Try the Room tool, and remember the stairs up.";
    }

    void Show(int index) { if (index < 0 || index >= docs.Count) return; (current, naming, message) = (index, false, ""); Check(); }

    /// <summary>Writes every changed level, keeping a copy of what was there before.</summary>
    public bool Save()
    {
        try
        {
            var changed = docs.Where(d => d.Changed).ToList();
            foreach (var d in changed)
            {
                if (File.Exists(d.File))
                {
                    Directory.CreateDirectory(backups);
                    File.Copy(d.File, Path.Combine(backups, $"{Path.GetFileNameWithoutExtension(d.File)}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt"), true);
                }
                string text = d.Level.ToText();
                File.WriteAllText(d.File + ".new", text.ReplaceLineEndings());
                File.Move(d.File + ".new", d.File, true);
                d.Saved = text;
            }
            message = changed.Count == 0 ? "Nothing to save." : $"Saved {string.Join(" and ", changed.Select(d => Path.GetFileName(d.File)))}.";
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { message = $"Saving failed: {e.Message}"; return false; }
    }

    void Test(bool here)
    {
        var copies = docs.Select(d => Level.Parse(d.Level.ToText().Split('\n'), Path.GetFileName(d.File))).ToList();
        test(copies, current, here && CellAt(mouse) is { } c ? c : null, monstersInTest);
    }

    /// <summary>Looks for things that would make the level impossible or confusing.</summary>
    void Check()
    {
        problems = [];
        cutOff = [];
        var l = Level;
        (int X, int Y)? up = Find(-1), down = Find(1), entry = current == 0 && l.StartX >= 0 ? (l.StartX, l.StartY) : up;
        if (current == 0 && l.StartX < 0) problems.Add("The first level needs a party start.");
        if (up == null) problems.Add(current == 0 ? "No stairs up, so the party can't leave the dungeon." : "No stairs up, so the party can't get here.");
        if (down == null && current < docs.Count - 1) problems.Add("No stairs down to the next level.");
        if (down != null && current == docs.Count - 1) problems.Add("The stairs down lead nowhere until there is another level.");
        if (entry is not { } e) return;
        var seen = new HashSet<(int X, int Y)>();
        var todo = new Stack<(int X, int Y)>([e]);
        while (todo.TryPop(out var p))
            if (seen.Add(p))
                for (int d = 0; d < 4; d++) if (l[p.X, p.Y].Sides[d].Kind != EdgeKind.Wall) todo.Push((p.X + Dirs.Dx[d], p.Y + Dirs.Dy[d]));
        for (int y = 0; y < l.Height; y++) for (int x = 0; x < l.Width; x++) if (!seen.Contains((x, y))) cutOff.Add((x, y));
        if (cutOff.Count > 0) problems.Add($"{cutOff.Count} square{(cutOff.Count == 1 ? "" : "s")} can't be reached (marked in red).");
    }

    (int X, int Y)? Find(int stairs)
    {
        for (int y = 0; y < Level.Height; y++) for (int x = 0; x < Level.Width; x++) if (Level[x, y].Stairs == stairs) return (x, y);
        return null;
    }

    // ---- The mouse on the map ----

    float Scale => map.Width / Level.Width;

    /// <summary>Where a point on the level is on the screen, for tests.</summary>
    public PointF PointOf(double x, double y) => new((float)(map.X + x * Scale), (float)(map.Y + y * Scale));
    public Level Editing => Level;

    (int X, int Y)? CellAt(PointF p)
    {
        int x = (int)Math.Floor((p.X - map.X) / Scale), y = (int)Math.Floor((p.Y - map.Y) / Scale);
        return Level.Contains(x, y) ? (x, y) : null;
    }

    /// <summary>The side of a square nearest the mouse, and how far away it is (0 on the line, 0.5 in the middle).</summary>
    (int X, int Y, Dir Side, double Away)? SideAt(PointF p)
    {
        if (CellAt(p) is not { } c) return null;
        double fx = (p.X - map.X) / Scale - c.X, fy = (p.Y - map.Y) / Scale - c.Y;
        var (away, side) = new[] { (fy, Dir.North), (1 - fx, Dir.East), (1 - fy, Dir.South), (fx, Dir.West) }.Min();
        return (c.X, c.Y, side, away);
    }

    static bool ByLine(Tool t) => t is Tool.Wall or Tool.Door or Tool.Secret or Tool.Open;
    static bool BySide(Tool t) => ByLine(t) || t is Tool.Torch or Tool.Up or Tool.Down;

    public void MouseDown(PointF p, MouseButtons button)
    {
        mouse = p;
        naming = false;
        if (held != MouseButtons.None || button is not (MouseButtons.Left or MouseButtons.Right) || CellAt(p) is not { } c) return;
        held = button;
        beforeStroke = Level.ToText();
        if (tool == Tool.Room && button == MouseButtons.Left) { roomFrom = c; return; }
        Stroke(true);
    }

    public void MouseMove(PointF p) { mouse = p; if (held != MouseButtons.None && roomFrom == null) Stroke(false); }

    public void MouseUp(PointF p, MouseButtons button)
    {
        if (button != held) return;
        mouse = p;
        if (roomFrom is { } a)
        {
            var b = CellAt(new PointF(Math.Clamp(p.X, map.Left, map.Right - 1), Math.Clamp(p.Y, map.Top, map.Bottom - 1)))!.Value;
            Room(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }
        (held, roomFrom) = (MouseButtons.None, null);
        Level.UpdateLight();
        Remember(beforeStroke);
    }

    void Room(int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                foreach (Dir d in Enum.GetValues<Dir>())
                {
                    int nx = x + Dirs.Dx[(int)d], ny = y + Dirs.Dy[(int)d];
                    if (nx >= x0 && nx <= x1 && ny >= y0 && ny <= y1) Level.SetEdge(x, y, d, EdgeKind.Open);
                    else if (Level[x, y].Sides[(int)d].Kind == EdgeKind.Open) Level.SetEdge(x, y, d, EdgeKind.Wall);
                }
    }

    /// <summary>Applies the tool under the mouse. "First" is the click itself, rather than dragging on from it.</summary>
    void Stroke(bool first)
    {
        if (SideAt(mouse) is not { } s) return;
        bool erase = held == MouseButtons.Right;
        var cell = Level[s.X, s.Y];
        if (ByLine(tool) || (tool == Tool.Room && erase))
        {
            // While dragging, ignore the middle of squares so a line doesn't sprout branches.
            if (!first && s.Away > 0.25) return;
            var kind = erase ? EdgeKind.Open : tool switch { Tool.Wall => EdgeKind.Wall, Tool.Door => EdgeKind.Door, Tool.Secret => EdgeKind.Secret, _ => EdgeKind.Open };
            bool outer = !Level.Contains(s.X + Dirs.Dx[(int)s.Side], s.Y + Dirs.Dy[(int)s.Side]);
            if (Level.SetEdge(s.X, s.Y, s.Side, kind)) Level.UpdateLight();
            else if (outer && first && kind != EdgeKind.Wall) message = "The outer walls stay solid.";
            return;
        }
        if (tool == Tool.Dark) { cell.MagicDark = !erase; return; }
        if (!first) return;
        bool wall = cell.Sides[(int)s.Side].Kind == EdgeKind.Wall;
        switch (tool)
        {
            case Tool.Torch:
                if (erase) cell.Torches[(int)s.Side] = null;
                else if (!wall) message = "Torches need a solid wall.";
                else if (cell.Stairs != 0 && cell.StairsSide == s.Side) message = "The stairs are in the way.";
                else cell.Torches[(int)s.Side] = new WallTorch { Lit = cell.Torches[(int)s.Side] is not { Lit: true } };
                break;
            case Tool.Up or Tool.Down:
                int kind = tool == Tool.Up ? -1 : 1;
                if (erase) { if (cell.Stairs == kind) cell.Stairs = 0; break; }
                if (!wall) { message = "Stairs need a solid wall."; break; }
                if (Find(kind) is { } old) Level[old.X, old.Y].Stairs = 0;
                (cell.Stairs, cell.StairsSide, cell.Torches[(int)s.Side]) = (kind, s.Side, null);
                Level.SetPack(s.X, s.Y, []);
                break;
            case Tool.Monsters:
                if (!erase && cell.Stairs != 0) { message = "Stairs are kept clear of monsters."; break; }
                Level.SetPack(s.X, s.Y, erase ? [] : group.SelectMany(k => Enumerable.Repeat(k.Key, k.Value)), role == 1, role == 2);
                break;
            case Tool.Start when !erase:
                if (current != 0) { message = "The party always starts on the first level."; break; }
                Level.StartFacing = (Level.StartX, Level.StartY) == (s.X, s.Y) ? Level.StartFacing.Turn(1) : Level.StartFacing;
                (Level.StartX, Level.StartY) = (s.X, s.Y);
                break;
        }
        Level.UpdateLight();
    }

    // ---- Keys ----

    public bool Key(Keys key)
    {
        if (held != MouseButtons.None) return true;
        if (naming)
        {
            if (key is Keys.Enter or Keys.Escape or Keys.Tab) { naming = false; return true; }
            if ((key & Keys.Control) == 0) return false;        // let it be typed
        }
        foreach (var t in Tools) if (t.Key == key || (key is >= Keys.NumPad0 and <= Keys.NumPad9 && t.Key == key - Keys.NumPad0 + Keys.D0)) { Choose(t.Tool); return true; }
        switch (key)
        {
            case Keys.Control | Keys.Z: Swap(Now.Undo, Now.Redo); return true;
            case Keys.Control | Keys.Y or Keys.Control | Keys.Shift | Keys.Z: Swap(Now.Redo, Now.Undo); return true;
            case Keys.Control | Keys.S or Keys.F5: Save(); return true;
            case Keys.PageUp: Show(current - 1); return true;
            case Keys.PageDown: Show(current + 1); return true;
            case Keys.P: Test(true); return true;
            case Keys.R when tool == Tool.Monsters: role = (role + 1) % 3; return true;
            case Keys.L: showLight = !showLight; return true;
            case Keys.Escape: leave(); return true;
            default: return false;
        }
    }

    public void Type(char c)
    {
        if (!naming) return;
        string name = Level.Name;
        if (c == '\b') name = name.Length > 0 ? name[..^1] : name;
        else if (!char.IsControl(c) && name.Length < LongestName) name += c;
        Change(() => Level.Name = name);
    }

    void Choose(Tool t) { tool = t; message = ""; }

    // ---- Drawing ----

    public void Draw(Ui ui)
    {
        var g = ui.G;
        g.Clear(Ui.BackColor);
        float pad = ui.Pad, w = ui.Size.Width, h = ui.Size.Height, line = ui.Body.Height * 1.3f, side = ui.Body.Size * 17;

        // Top row: which level, its name and size.
        float y = pad, x = pad;
        ui.Button("<", new RectangleF(x, y, line, line), () => Show(current - 1), current > 0); x += line + 3;
        ui.Centre($"Level {current + 1} of {docs.Count}", ui.Bold, ui.Gold, new RectangleF(x, y, ui.Body.Size * 7, line)); x += ui.Body.Size * 7 + 3;
        ui.Button(">", new RectangleF(x, y, line, line), () => Show(current + 1), current < docs.Count - 1); x += line + pad;
        var name = new RectangleF(x, y, ui.Body.Size * 15, line);
        g.FillRectangle(ui.Raised, name);
        if (naming) using (var pen = new Pen(Ui.GoldColor, 2)) g.DrawRectangle(pen, name.X, name.Y, name.Width, name.Height);
        ui.Text(Level.Name + (naming ? "|" : ""), ui.Body, ui.Ink, name);
        ui.Spot(name, () => naming = true);
        x = name.Right + pad;
        void Size(string label, int value, Action less, Action more)
        {
            float text = ui.Body.Size * 5;
            ui.Button("−", new RectangleF(x, y, line, line), less); x += line;
            ui.Centre($"{label} {value}", ui.Body, ui.Ink, new RectangleF(x, y, text, line)); x += text;
            ui.Button("+", new RectangleF(x, y, line, line), more); x += line + pad;
        }
        Size("Wide", Level.Width, () => Resize(Level.Width - 1, Level.Height), () => Resize(Level.Width + 1, Level.Height));
        Size("Tall", Level.Height, () => Resize(Level.Width, Level.Height - 1), () => Resize(Level.Width, Level.Height + 1));
        ui.Button("New level", new RectangleF(w - side - pad, y, side, line), NewLevel);

        float top = y + line + pad, bottom = h - pad - ui.Body.Height * 2.3f;
        DrawMap(ui, RectangleF.FromLTRB(pad, top, w - side - 2 * pad, bottom));

        // Right side: tools.
        x = w - side - pad; y = top;
        float bh = Math.Min(line, (h - top - pad * 3) / (Tools.Length + 7 + Rules.Current.Monsters.Count) - 2);
        foreach (var t in Tools) { var each = t.Tool; ui.Button(t.Label, new RectangleF(x, y, side, bh), () => Choose(each), true, tool == each); y += bh + 2; }
        y += pad / 2;
        if (tool == Tool.Monsters)
        {
            foreach (var m in Rules.Current.Monsters)
            {
                int n = group.GetValueOrDefault(m.Name);
                ui.Text(m.Name, ui.Body, n > 0 ? ui.Ink : ui.Faded, new RectangleF(x, y, side - bh * 3.3f, bh));
                ui.Button("−", new RectangleF(x + side - bh * 3.2f, y, bh, bh), () => group[m.Name] = n - 1, n > 0);
                ui.Centre(n.ToString(), ui.Bold, ui.Ink, new RectangleF(x + side - bh * 2.2f, y, bh * 1.2f, bh));
                ui.Button("+", new RectangleF(x + side - bh, y, bh, bh), () => group[m.Name] = n + 1, group.Values.Sum() < BiggestPack);
                y += bh + 2;
            }
            ui.Button(role switch { 1 => "R  Walks a route", 2 => "R  Boss, fought once", _ => "R  Stays near home" }, new RectangleF(x, y, side, bh), () => role = (role + 1) % 3, true, role > 0);
        }
        y = h - pad - 5 * (bh + 2);
        float halfWide = (side - 3) / 2;
        ui.Button($"L  Light: {(showLight ? "shown" : "hidden")}", new RectangleF(x, y, side, bh), () => showLight = !showLight); y += bh + 2;
        ui.Button($"Monsters in test: {(monstersInTest ? "yes" : "no")}", new RectangleF(x, y, side, bh), () => monstersInTest = !monstersInTest); y += bh + 2;
        ui.Button("P  Walk around it", new RectangleF(x, y, side, bh), () => Test(false)); y += bh + 2;
        ui.Button("Undo", new RectangleF(x, y, halfWide, bh), () => Swap(Now.Undo, Now.Redo), Now.Undo.Count > 0);
        ui.Button("Redo", new RectangleF(x + halfWide + 3, y, halfWide, bh), () => Swap(Now.Redo, Now.Undo), Now.Redo.Count > 0); y += bh + 2;
        ui.Button(Changed ? "Save *" : "Save", new RectangleF(x, y, halfWide, bh), () => Save(), Changed);
        ui.Button("Leave", new RectangleF(x + halfWide + 3, y, halfWide, bh), leave);

        // Bottom: help, then whatever is under the mouse or wrong with the level.
        float text = w - side - 3 * pad;
        string help = Tools.First(t => t.Tool == tool).Help + " Right-click removes.";
        ui.Text(message != "" ? message : help, ui.Body, message != "" ? ui.Gold : ui.Ink, new RectangleF(pad, bottom + pad / 2, text, ui.Body.Height));
        string under = CellAt(mouse) is { } at ? $"{at.X},{at.Y}{(Level.StartPacks.Find(p => (p.X, p.Y) == at) is { } pack ? $": {pack.Describe()}{(pack.Boss ? ", the boss" : pack.Patrol ? ", on patrol" : "")}" : "")}     " : "";
        ui.Text(under + (problems.Count > 0 ? string.Join("  ", problems) : "No problems found."), ui.Small, problems.Count > 0 ? ui.Red : ui.Faded, new RectangleF(pad, bottom + pad / 2 + ui.Body.Height, text, ui.Body.Height));
    }

    void DrawMap(Ui ui, RectangleF area)
    {
        var g = ui.G;
        var l = Level;
        float s = MathF.Floor(Math.Min(area.Width / l.Width, area.Height / l.Height));
        map = new RectangleF(MathF.Round(area.X + (area.Width - s * l.Width) / 2), MathF.Round(area.Y + (area.Height - s * l.Height) / 2), s * l.Width, s * l.Height);
        using var brush = new SolidBrush(Color.Black);
        const int parts = 4;
        for (int y = 0; y < l.Height; y++)
            for (int x = 0; x < l.Width; x++)
            {
                var c = l[x, y];
                float cx = map.X + x * s, cy = map.Y + y * s, q = s / parts;
                for (int j = 0; j < parts; j++)
                    for (int i = 0; i < parts; i++)
                    {
                        double light = c.MagicDark ? 0 : showLight ? 0.3 + Math.Min(1, l.LightAt(x, y, x + (i + 0.5) / parts, y + (j + 0.5) / parts)) * 0.9 : 0.7;
                        brush.Color = c.MagicDark ? Color.FromArgb(26, 16, 40) : Color.FromArgb((int)Math.Min(255, 112 * light * 1.15), (int)(100 * light), (int)(92 * (0.15 + light * 0.75)));
                        g.FillRectangle(brush, cx + i * q, cy + j * q, q + 0.5f, q + 0.5f);
                    }
                if (cutOff.Contains((x, y))) { brush.Color = Color.FromArgb(90, 220, 50, 40); g.FillRectangle(brush, cx, cy, s, s); }
            }
        using (var faint = new Pen(Color.FromArgb(38, 255, 255, 255)))
        {
            for (int x = 1; x < l.Width; x++) g.DrawLine(faint, map.X + x * s, map.Y, map.X + x * s, map.Bottom);
            for (int y = 1; y < l.Height; y++) g.DrawLine(faint, map.X, map.Y + y * s, map.Right, map.Y + y * s);
        }

        // What the mouse would change.
        if (roomFrom is { } a && CellAt(mouse) is { } b)
        {
            brush.Color = Color.FromArgb(70, Ui.GoldColor);
            g.FillRectangle(brush, map.X + Math.Min(a.X, b.X) * s, map.Y + Math.Min(a.Y, b.Y) * s, (Math.Abs(a.X - b.X) + 1) * s, (Math.Abs(a.Y - b.Y) + 1) * s);
        }
        else if (SideAt(mouse) is { } m)
        {
            if (BySide(tool)) using (var pen = new Pen(Color.FromArgb(170, Ui.GoldColor), Math.Max(5, s / 6))) { var (p1, p2) = Ends(m.X, m.Y, (int)m.Side, s); g.DrawLine(pen, p1, p2); }
            else { brush.Color = Color.FromArgb(60, Ui.GoldColor); g.FillRectangle(brush, map.X + m.X * s, map.Y + m.Y * s, s, s); }
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var wall = new Pen(Ui.InkColor, Math.Max(2, s / 13)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var secret = new Pen(Color.FromArgb(200, 130, 235), Math.Max(2, s / 13)) { DashStyle = DashStyle.Dot };
        using var symbol = new Font("Segoe UI", Math.Max(9, s * 0.42f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var sky = new SolidBrush(Color.FromArgb(140, 200, 245));
        for (int y = 0; y < l.Height; y++)
            for (int x = 0; x < l.Width; x++)
            {
                var c = l[x, y];
                float cx = map.X + (x + 0.5f) * s, cy = map.Y + (y + 0.5f) * s;
                for (int d = 0; d < 4; d++)
                {
                    if (d is 1 or 2 && l.Contains(x + Dirs.Dx[d], y + Dirs.Dy[d])) continue;       // the neighbour draws it
                    var kind = c.Sides[d].Kind;
                    if (kind == EdgeKind.Open) continue;
                    var (p1, p2) = Ends(x, y, d, s);
                    g.DrawLine(kind == EdgeKind.Secret ? secret : wall, p1, p2);
                    if (kind != EdgeKind.Door) continue;
                    brush.Color = Color.FromArgb(214, 132, 66);
                    bool across = d is 0 or 2;
                    float dx = (p1.X + p2.X) / 2, dy = (p1.Y + p2.Y) / 2, dw = across ? s * 0.5f : s * 0.2f, dh = across ? s * 0.2f : s * 0.5f;
                    g.FillRectangle(brush, dx - dw / 2, dy - dh / 2, dw, dh);
                }
                for (int d = 0; d < 4; d++)
                    if (c.Torches[d] is { } torch)
                    {
                        float r = s * 0.1f, tx = cx + Dirs.Dx[d] * s * 0.36f, ty = cy + Dirs.Dy[d] * s * 0.36f;
                        brush.Color = torch.Lit ? Color.FromArgb(255, 190, 70) : Color.FromArgb(110, 104, 98);
                        g.FillEllipse(brush, tx - r, ty - r, 2 * r, 2 * r);
                    }
                if (c.Stairs != 0) ui.Centre(c.Stairs < 0 ? "▲" : "▼", symbol, sky, new RectangleF(cx - s + Dirs.Dx[(int)c.StairsSide] * s * 0.2f, cy - s + Dirs.Dy[(int)c.StairsSide] * s * 0.2f, 2 * s, 2 * s));
            }

        using (var way = new Pen(Color.FromArgb(150, 226, 74, 58), Math.Max(2, s / 18)) { DashStyle = DashStyle.Dash, LineJoin = LineJoin.Round })
        using (var stop = new SolidBrush(Color.FromArgb(200, 226, 74, 58)))
            foreach (var p in l.StartPacks.Where(p => p.Patrol))
            {
                PointF Middle((int X, int Y) at) => new(map.X + (at.X + 0.5f) * s, map.Y + (at.Y + 0.5f) * s);
                var path = l.RoutePath(p);
                if (path.Count > 1) g.DrawLines(way, path.Select(Middle).ToArray());
                foreach (var at in l.Route(p).Skip(1)) { var m = Middle(at); g.FillEllipse(stop, m.X - s * 0.13f, m.Y - s * 0.13f, s * 0.26f, s * 0.26f); }
            }
        foreach (var p in l.StartPacks)
        {
            float px = map.X + p.X * s, py = map.Y + p.Y * s;
            if (p.Boss) using (var frame = new Pen(Ui.GoldColor, Math.Max(2, s / 18))) g.DrawRectangle(frame, px + s * 0.07f, py + s * 0.07f, s * 0.86f, s * 0.86f);
            Sprite.Of(p.Members[0].Kind).Draw(g, new RectangleF(px + s * 0.12f, py + s * 0.1f, s * 0.76f, s * 0.76f));
            ui.Centre(p.Members.Count.ToString(), ui.Bold, Brushes.Black, new RectangleF(px + s * 0.55f + 1, py + s * 0.55f + 1, s * 0.45f, s * 0.45f));
            ui.Centre(p.Members.Count.ToString(), ui.Bold, Brushes.White, new RectangleF(px + s * 0.55f, py + s * 0.55f, s * 0.45f, s * 0.45f));
        }
        if (current == 0 && l.StartX >= 0)
        {
            var state = g.Save();
            g.TranslateTransform(map.X + (l.StartX + 0.5f) * s, map.Y + (l.StartY + 0.5f) * s);
            g.RotateTransform((int)l.StartFacing * 90);
            brush.Color = Color.FromArgb(120, 220, 120);
            g.FillPolygon(brush, [new PointF(0, -s * 0.3f), new PointF(s * 0.22f, s * 0.24f), new PointF(0, s * 0.1f), new PointF(-s * 0.22f, s * 0.24f)]);
            g.Restore(state);
        }
        g.SmoothingMode = SmoothingMode.None;
    }

    (PointF, PointF) Ends(int x, int y, int side, float s)
    {
        float l = map.X + x * s, t = map.Y + y * s, r = l + s, b = t + s;
        return side switch { 0 => (new(l, t), new(r, t)), 1 => (new(r, t), new(r, b)), 2 => (new(l, b), new(r, b)), _ => (new(l, t), new(l, b)) };
    }
}
