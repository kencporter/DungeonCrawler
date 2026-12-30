namespace DungeonCrawler;

/// <summary>One character's attributes, skills and gear.</summary>
static class SheetView
{
    public static void Draw(Ui ui, RectangleF area, Game game, int member, Action<int> show)
    {
        var c = game.Party[member];
        var r = Rules.Current;
        bool torch = game.HoldsTorch(member);
        float pad = ui.Pad, y = area.Top + pad, x = area.Left + pad * 1.5f, column = (area.Width - pad * 5) / 3;
        ui.G.FillRectangle(ui.Panel, area);
        float line = Math.Min(ui.Body.Height * 1.3f, (area.Height - ui.Title.Height - ui.Body.Height * 2 - pad * 5) / (r.Skills.Count + 1f));

        ui.Text(c.Name, ui.Title, ui.Gold, new RectangleF(x, y, column * 2, ui.Title.Height));
        float b = ui.Body.Height * 1.5f;
        ui.Button("<", new RectangleF(area.Right - pad - b * 5.2f, y, b, b), () => show((member + Party.Size - 1) % Party.Size));
        ui.Button(">", new RectangleF(area.Right - pad - b * 4.1f, y, b, b), () => show((member + 1) % Party.Size));
        ui.Button("Close", new RectangleF(area.Right - pad - b * 3, y, b * 3, b), () => show(-1));
        y += ui.Title.Height + pad;
        var (main, off) = c.Hands(torch);
        ui.Text($"Health {c.Hp}/{c.MaxHp}     Damage {(main == null ? "1" : $"{main.Low}-{main.High}")} {main?.Type ?? "bludgeoning"}     Blocks {c.Blocks(torch)}     {(c.MaxMagic > 0 ? $"Magic {c.Magic}/{c.MaxMagic}     " : "")}{(c.SpellsKnown > 0 ? $"Knows {c.Spells.Count()} of {c.SpellsKnown} spells" : "")}",
            ui.Body, ui.Ink, new RectangleF(x, y, area.Width - pad * 3, ui.Body.Height));
        y += ui.Body.Height + pad;

        float top = y;
        void Line(float left, string text, Font font, Brush brush, string value = "")
        {
            ui.Text(text, font, brush, new RectangleF(left, y, column * (value == "" ? 1 : 0.68f), line));
            if (value != "") ui.Text(value, ui.Bold, brush, new RectangleF(left + column * 0.68f, y, column * 0.32f, line));
            y += line;
        }

        Line(x, "Attributes", ui.Bold, ui.Gold);
        foreach (var a in r.Attributes) Line(x, a.Name, ui.Body, ui.Ink, c.Attribute(a.Name).ToString());

        var smooth = ui.G.SmoothingMode;
        ui.G.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        x += column + pad; y = top;
        Line(x, "Skills", ui.Bold, ui.Gold);
        foreach (var s in r.Skills)
        {
            int rank = c.Skill(s.Name);
            float dot = ui.Body.Size * 0.6f, dy = y + (line - dot) / 2;
            for (int i = 0; i < r.MaxRank; i++)
                ui.G.FillEllipse(i < rank ? ui.Gold : ui.Raised, x + column * 0.66f + i * dot * 1.5f, dy, dot, dot);
            Line(x, s.Name, ui.Body, rank > 0 ? ui.Ink : ui.Dim);
        }

        ui.G.SmoothingMode = smooth;
        x += column + pad; y = top;
        Line(x, "In hand", ui.Bold, ui.Gold);
        Line(x, main?.Name ?? "Nothing", ui.Body, ui.Ink);
        Line(x, torch ? $"Torch ({game.TorchLeft} turns)" : main is { TwoHanded: true } ? "(both hands)" : off?.Name ?? "Nothing", ui.Body, torch ? ui.Gold : ui.Ink);
        // What using things they can't handle costs them.
        if (c.HandlingHit(main ?? new Item("", ""), torch) is < 0 and var clumsy) Line(x, $"Clumsy: {clumsy}% to hit", ui.Body, ui.Red);
        if (c.Shortfall(r.Item(c.Armor)) > 0) Line(x, $"Armor: only {c.Steps} step{(c.Steps == 1 ? "" : "s")} a turn", ui.Body, ui.Red);
        if (c.Spells.Any() && c.SpellFailure(torch) is > 0 and var fail) Line(x, $"Spells fail {fail}% of the time in a fight", ui.Body, ui.Red);
        y += line / 2;
        Line(x, "Gear (click to use or put away)", ui.Bold, ui.Gold);
        foreach (var item in c.Pack.Select(r.Item).OfType<Item>())
        {
            bool chosen = item.Name == c.Weapon || item.Name == c.Shield || item.Name == c.Armor;
            bool idle = item != main && item != off && item.Kind != "armor";
            var spot = new RectangleF(x, y, column, line);
            if (chosen) ui.G.FillRectangle(ui.Raised, spot);
            if (game.Battle == null) ui.Spot(spot, () => c.ToggleEquip(item));
            var lacks = c.Lacks(item);
            string detail = lacks.Count > 0 ? string.Join(", ", lacks.Select(Short)) : item.Kind == "weapon" ? $"{item.Low}-{item.High} {item.Type}{(item.TwoHanded ? ", two hands" : "")}" : $"blocks {item.Blocks}{(item.MaxDodge < 99 ? $", dodge up to {item.MaxDodge}" : "")}";
            Line(x, $"{item.Name} ({detail}){(chosen && idle ? " - stowed" : item == c.Sidearm(torch) ? " - at range" : "")}", ui.Body, lacks.Count > 0 ? ui.Red : chosen && !idle ? ui.Ink : ui.Faded);
        }
        y += line / 2;
        if (y + b <= area.Bottom)
            ui.Button(torch ? "Holding the torch" : game.TorchLit ? "Take the torch" : member == game.Bearer ? "Carries the next torch" : "Carry the next torch",
                new RectangleF(x, y, column, b), () => game.PassTorch(member), member != game.Bearer && game.Battle == null && !c.Dead);

        static string Short(string need) => Rules.Current.Attributes.Any(a => need.StartsWith(a.Name + " ")) ? need[..3] + need[need.LastIndexOf(' ')..] : need;

        // Spells go under the attributes, where there is room.
        x = area.Left + pad * 1.5f; y = top + line * (r.Attributes.Count + 1.5f);
        if (!c.Spells.Any()) return;
        Line(x, "Spells", ui.Bold, ui.Gold);
        foreach (var s in c.Spells)
        {
            if (y + line > area.Bottom) return;
            Line(x, $"{s.Name} ({s.Cost} magic)", ui.Body, ui.Ink);
            if (s.Kind != "heal") continue;
            ui.Button("Cast on the worst hurt", new RectangleF(x, y, column, line), () => game.Mend(member, s), game.Battle == null && c.Magic >= s.Cost && !c.Dead);
            y += line * 1.2f;
        }
    }
}
