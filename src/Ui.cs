namespace DungeonCrawler;

/// <summary>Shared look, plus clickable areas that are rebuilt every time a screen is drawn.</summary>
sealed class Ui : IDisposable
{
    public static readonly Color BackColor = Color.FromArgb(18, 17, 20), PanelColor = Color.FromArgb(30, 28, 33), RaisedColor = Color.FromArgb(52, 48, 56),
        InkColor = Color.FromArgb(222, 214, 196), FadedColor = Color.FromArgb(150, 143, 131), GoldColor = Color.FromArgb(232, 178, 84);

    public readonly Graphics G;
    public readonly Size Size;
    public readonly int Pad;
    public readonly Font Body, Bold, Small, Title;
    public readonly SolidBrush Ink = new(InkColor), Faded = new(FadedColor), Gold = new(GoldColor), Panel = new(PanelColor), Raised = new(RaisedColor),
        Red = new(Color.FromArgb(196, 66, 56)), Dim = new(Color.FromArgb(92, 87, 84));
    readonly List<(RectangleF Area, Action Click)> spots = [];
    readonly StringFormat trimmed = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
    readonly StringFormat centred = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

    public Ui(Graphics g, Size size)
    {
        (G, Size) = (g, size);
        float unit = Math.Max(12, Math.Min(size.Height / 48f, size.Width / 72f));
        Pad = (int)(unit * 0.6f);
        Body = new Font("Segoe UI", unit, GraphicsUnit.Pixel);
        Bold = new Font("Segoe UI", unit, FontStyle.Bold, GraphicsUnit.Pixel);
        Small = new Font("Segoe UI", Math.Max(11, unit * 0.82f), GraphicsUnit.Pixel);
        Title = new Font("Georgia", unit * 1.7f, FontStyle.Bold, GraphicsUnit.Pixel);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    /// <summary>One line of text, vertically centred in its area and cut short with "..." if it doesn't fit.</summary>
    public void Text(string text, Font font, Brush brush, RectangleF area) => G.DrawString(text, font, brush, area, trimmed);
    public void Centre(string text, Font font, Brush brush, RectangleF area) => G.DrawString(text, font, brush, area, centred);

    public void Spot(RectangleF area, Action click) => spots.Add((area, click));

    public void Button(string text, RectangleF area, Action click, bool enabled = true, bool chosen = false)
    {
        G.FillRectangle(enabled ? Raised : Panel, area);
        if (chosen) using (var pen = new Pen(GoldColor, 2)) G.DrawRectangle(pen, area.X, area.Y, area.Width, area.Height);
        Centre(text, Body, !enabled ? Dim : chosen ? Gold : Ink, area);
        if (enabled) Spot(area, click);
    }

    public void Bar(RectangleF area, double full, Brush brush)
    {
        G.FillRectangle(Raised, area);
        G.FillRectangle(brush, area.X, area.Y, (float)(area.Width * Math.Clamp(full, 0, 1)), area.Height);
    }

    /// <summary>The clickable areas, topmost first.</summary>
    public List<(RectangleF Area, Action Click)> Spots => Enumerable.Reverse(spots).ToList();

    public void Dispose()
    {
        foreach (IDisposable d in new IDisposable[] { Body, Bold, Small, Title, Ink, Faded, Gold, Panel, Raised, Red, Dim, trimmed, centred }) d.Dispose();
    }
}
