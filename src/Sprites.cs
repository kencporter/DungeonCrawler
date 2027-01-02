using System.Drawing.Drawing2D;

namespace DungeonCrawler;

/// <summary>16x16 pixel figures, used in both the first-person view and on the battlefield.</summary>
sealed class Sprite
{
    public const int Size = 16;
    public readonly int[] Pixels = new int[Size * Size];    // 0 is see-through
    public readonly bool[] Glows = new bool[Size * Size];   // eyes that shine in the dark
    public readonly Bitmap Image = new(Size, Size);
    public double Height = 0.7;                             // compared with the dungeon's walls

    static readonly Dictionary<char, int> Palette = new()
    {
        ['g'] = 0x6E9A44, ['G'] = 0x567A34, ['y'] = 0xFFE24A, ['d'] = 0x241E1C, ['b'] = 0x7A5230, ['k'] = 0x4A3322, ['w'] = 0xE4DEC8, ['W'] = 0xB4AD97,
        ['r'] = 0x7D6A5E, ['p'] = 0xD29A92, ['e'] = 0xFF4A32, ['h'] = 0x6B4426, ['s'] = 0xE0AC82, ['n'] = 0x54483E, ['m'] = 0xD4DAE2, ['o'] = 0x9A6A36,
        ['f'] = 0xFFA834, ['F'] = 0xFFE68A, ['a'] = 0xA8B0BC, ['u'] = 0x7FA68E, ['U'] = 0x4C6A5A, ['q'] = 0x6C82B0, ['Q'] = 0x414E74
    };

    /// <summary>Builds a figure from its left half, mirrored, with extra pixels such as weapons drawn over it.</summary>
    Sprite(string half, int tunic = 0, params string[] extras)
    {
        var rows = half.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++) Set(x, y, rows[y][x < 8 ? x : 15 - x], tunic);
        foreach (var extra in extras)
            foreach (var part in extra.Split(' '))
            {
                // x,y,width,height,colour
                var p = part.Split(',');
                for (int j = 0; j < int.Parse(p[3]); j++) for (int i = 0; i < int.Parse(p[2]); i++) Set(int.Parse(p[0]) + i, int.Parse(p[1]) + j, p[4][0], tunic);
            }
        for (int i = 0; i < Pixels.Length; i++) if (Pixels[i] != 0) Image.SetPixel(i % Size, i / Size, Color.FromArgb(Pixels[i]));
    }

    void Set(int x, int y, char c, int tunic)
    {
        if (c == '.') return;
        int i = y * Size + x;
        Pixels[i] = unchecked((int)0xFF000000) | (c == 't' ? tunic : Palette[c]);
        Glows[i] = c is 'y' or 'e';
    }

    const string Goblin = """
        ........
        ......gg
        .....ggg
        g...gggg
        gg.ggygg
        .ggggygg
        ...ggggg
        ....ggdd
        .....GGG
        ...gbbbb
        ..ggbbbb
        ..g.bbbb
        ..g.kkkk
        ....bbbb
        ....gg..
        ...kkg..
        """, Skeleton = """
        .....www
        ....wwww
        ....wddw
        ....wdew
        .....wwd
        .....wdw
        .......W
        ...wwwww
        ..w.dddw
        ..w..www
        ..w.dddw
        ..W...ww
        .....www
        .....W..
        .....W..
        ....ww..
        """, Rat = """
        ........
        ........
        ........
        ........
        ........
        ........
        ........
        ....rr..
        ....rprr
        .....rrr
        ....rrer
        ...rrrrr
        ..rrrrrr
        ..rrrrpp
        ..rrrrrr
        ...p..p.
        """, Spider = """
        ........
        ........
        ......dd
        .....ddd
        .d..ddnn
        d.d.ddnd
        d..ddddd
        d....ddd
        .ddddddd
        d...dddd
        d.dddedd
        .d..dded
        .d.ddddd
        d.d..ddd
        ..d...w.
        .d......
        """, Ooze = """
        ........
        ........
        ........
        ........
        ........
        ......gg
        ....gggg
        ...ggwgg
        ..ggwggg
        ..ggggyg
        .gggggyg
        .ggggggg
        ggggGgdd
        gGggggGg
        GGGggGGG
        .GGGGGGG
        """, Ogre = """
        ......oo
        .....ooo
        ....oooo
        ....ooyo
        ....oooo
        .....owd
        ..oooooo
        .ooooooo
        ooo.oooo
        oo.ossss
        oo.ossss
        oo.kkkkk
        ...kkkkk
        ...ooo..
        ...ooo..
        ..oooo..
        """, Ghoul = """
        ........
        ......uu
        .....uuu
        .....uuu
        .....eUu
        .....uud
        ..uu.Uwd
        .uuuuuUu
        .uU.uudu
        .uu.uuuu
        .uU.uudu
        uu...uuu
        uU..nnnn
        w.w.nn.n
        ....uU..
        ...uuu..
        """, Gargoyle = """
        ....q...
        ....qq..
        .Q...qqq
        QQ..qqqq
        QQQ.qyqq
        QqQ.qqqd
        QqQQqqdq
        QqqQQqqq
        QqqQqqqq
        QqQqqqqq
        QQ.qqQqq
        Q..qqQQQ
        ...qqqqq
        ...qqq..
        ...qq...
        ..qqqq..
        """, Hero = """
        ......hh
        .....hhh
        .....hss
        .....sds
        .....sss
        ......ss
        ....tttt
        ...ttttt
        ..tttttt
        ..t.tttt
        ..s.tttt
        ....kkkk
        ....tttt
        ....nn..
        ....nn..
        ...kkk..
        """;
    const string Blade = "13,3,1,7,m 12,9,3,1,o", Club = "13,5,1,6,o 12,3,3,3,a", Bow = "13,4,1,8,o 12,3,1,1,o 12,12,1,1,o 11,4,1,8,w", Shield = "0,7,4,5,o 1,8,2,3,a",
        Torch = "2,6,1,5,o 1,3,3,3,f 2,4,1,2,F", Helmet = "5,0,6,2,a 5,2,1,3,a 10,2,1,3,a", Staff = "13,2,1,13,o 12,1,3,1,o";

    static readonly Dictionary<string, Sprite> monsters = new()
    {
        ["rat"] = new(Rat) { Height = 0.62 },
        ["goblin"] = new(Goblin, 0, Blade) { Height = 0.62 },
        ["goblin archer"] = new(Goblin, 0, Bow) { Height = 0.62 },
        ["skeleton"] = new(Skeleton, 0, Blade) { Height = 0.8 },
        ["spider"] = new(Spider) { Height = 0.42 },
        ["ooze"] = new(Ooze) { Height = 0.65 },
        ["ogre"] = new(Ogre, 0, "13,4,2,6,h 13,10,1,2,k") { Height = 0.95 },
        ["ghoul"] = new(Ghoul) { Height = 0.78 },
        ["gargoyle"] = new(Gargoyle) { Height = 0.9 }
    };
    static readonly Dictionary<string, Sprite> heroes = [];
    static readonly int[] Tunics = [0x3E6FB4, 0xD9CFA8, 0x8A4FB0, 0x4C8A58];

    /// <summary>Monsters added to the rules without artwork borrow the goblin's.</summary>
    public static Sprite Of(string kind) => monsters.GetValueOrDefault(kind, monsters["goblin"]);

    public static Sprite Of(Character c, bool torch)
    {
        int index = Math.Max(0, c.Look);
        var (main, off) = c.Hands(torch);
        string weapon = main switch { null => "", { Range: > 1 } => Bow, { Type: "bludgeoning", Blocks: > 0 } => Staff, { Type: "bludgeoning" } => Club, _ => Blade };
        string left = torch ? Torch : off != null ? Shield : "", head = Rules.Current.Item(c.Armor)?.Blocks >= 2 ? Helmet : "", key = $"{index}|{weapon}|{left}|{head}";
        if (!heroes.TryGetValue(key, out var s))
            heroes[key] = s = new Sprite(Hero, Tunics[index % Tunics.Length], new[] { weapon, left, head }.Where(p => p != "").ToArray());
        return s;
    }

    public void Draw(Graphics g, RectangleF area)
    {
        var (mode, offset) = (g.InterpolationMode, g.PixelOffsetMode);
        (g.InterpolationMode, g.PixelOffsetMode) = (InterpolationMode.NearestNeighbor, PixelOffsetMode.Half);
        g.DrawImage(Image, area);
        (g.InterpolationMode, g.PixelOffsetMode) = (mode, offset);
    }
}
