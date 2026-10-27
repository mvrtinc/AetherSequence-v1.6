using Godot;
using AetherSequence.Core;
using AetherSequence.Entities;
using Color = Godot.Color;

namespace AetherSequence.Art;

/// <summary>
/// Пиксельный спрайт из ASCII-описания.
///
/// В старой версии это был int[] пикселей с палитрой и списком span'ов,
/// а рисование шло через GDI+ по прямоугольникам. Здесь то же ASCII и
/// та же палитра. Ничего перерисовывать руками не пришлось, потому что
/// арт игры был всегда процедурным.
///
/// Разбор спрайта намеренно не трогает движок: это чистые данные, и их
/// можно проверять в обычном консольном приложении без Godot. Запекание
/// в текстуру - отдельный шаг, ему уже нужен Image.
/// </summary>
internal sealed class Sprite
{
    public int Width { get; }

    public int Height { get; }

    /// <summary>Индексы цветов по пикселям: -1 означает прозрачный.</summary>
    public int[] Pixels { get; }

    /// <summary>Палитра спрайта: индекс в Pixels - индекс в этом массиве.</summary>
    public Color[] Palette { get; }

    private Sprite(int w, int h, int[] pixels, Color[] colors)
    {
   Width = w;
      Height = h;
      Pixels = pixels;
        Palette = colors;
    }

/// <summary>Готовая текстура. Создаётся один раз при старте, узлы делят ссылку.</summary>
    public ImageTexture Bake()
    {
        Image image = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        for (int y = 0; y < Height; y++)
    {
     for (int x = 0; x < Width; x++)
   {
   int idx = Pixels[y * Width + x];
 if (idx < 0)
      {
 image.SetPixel(x, y, new Color(0f, 0f, 0f, 0f));
      continue;
      }

       Color c = Palette[idx];
    image.SetPixel(x, y, new Color(c.R, c.G, c.B, 1f));
   }
        }

        return ImageTexture.CreateFromImage(image);
    }

/// <summary>
    /// Текстура спрайта: файл с диска, если он есть, иначе ASCII.
    ///
    /// Приоритет у файла намеренный. ASCII-рисунок был единственным
    /// источником, пока файлов не существовало, но рисовать им
    /// удобно только для простых форм. Как только нарисовали
    /// настоящий спрайт, он должен побеждать, а править ASCII-таблицу
    /// под новый вид не нужно.
 ///
    /// Имя ASCII-спрайта одновременно служит именем файла: ArcherBody
    /// читается как archer_body.png.
 ///
    /// Размер файла может отличаться от размера ASCII: узлы
 /// центрируют спрайт по позиции, а не по левому верхнему углу.
    /// </summary>
public ImageTexture Texture(string asciiName)
    {
        ImageTexture fromFile = Assets.TryLoad(asciiName);

        if (fromFile is not null) return fromFile;

        return Bake();
    }


    /// <summary>
 /// Разобрать ASCII-рисунок. Символ '.' и любой символ вне палитры
    /// считаются прозрачными - как и в старой версии.
    /// </summary>
  public static Sprite Parse(string[] rows, Dictionary<char, Color> palette)
    {
        int h = rows.Length;
     int w = 0;
        foreach (string row in rows) w = Math.Max(w, row.Length);

        Dictionary<uint, int> colorIndex = new();
        List<Color> colors = new();
        int[] pixels = new int[w * h];

    for (int y = 0; y < h; y++)
   {
            string row = rows[y];
   for (int x = 0; x < w; x++)
     {
    char c = x < row.Length ? row[x] : '.';
    if (c == '.' || !palette.TryGetValue(c, out Color col))
   {
     pixels[y * w + x] = -1;
      continue;
  }

   if (!colorIndex.TryGetValue(col.ToRgba32(), out int idx))
            {
     idx = colors.Count;
     colors.Add(col);
    colorIndex[col.ToRgba32()] = idx;
       }

    pixels[y * w + x] = idx;
  }
  }

        Color[] palette2 = colors.ToArray();
        return new Sprite(w, h, pixels, palette2);
    }

    /// <summary>Центр спрайта - для позиционирования узла.</summary>
    public Vector2 Center => new(Width * 0.5f, Height * 0.5f);

    /// <summary>
    /// Силуэт спрайта одним цветом. Нужен для контура вокруг персонажа и
    /// для вспышки при получении урона. В старой версии это был отдельный
    /// метод отрисовки, здесь - та же картинка с modulate.
    /// </summary>
    public Sprite Silhouette(Color color)
    {
        Color[] flat = new Color[Math.Max(1, Palette.Length)];
        for (int i = 0; i < flat.Length; i++) flat[i] = color;
        return new Sprite(Width, Height, Pixels, flat);
    }
}

/// <summary>
/// Часть босса: прямоугольник, символ раскраски и группа для анимации.
/// В старой версии части рисовались заливкой прямоугольников, здесь
/// это данные - их рисует узел.
/// </summary>
internal readonly struct BossPart
{
    public readonly Godot.Rect2 Rect;
    public readonly char Key;
  public readonly int Group;

    public BossPart(float x, float y, float w, float h, char key, int group = 0)
    {
        Rect = new Godot.Rect2(x, y, w, h);
   Key = key;
        Group = group;
    }
}
internal static class Sprites
{
    public static readonly Sprite Mage = Sprite.Parse(new[]
    {
        "....KKKK....",
        "...KhhhhK.GG",
    "..Khhhhhk.gg",
        "..KhSSSSKh.T",
        "..KhSEsESKh.T",
        "..KhSSSSKh.T",
        "...KSSSSK..T",
        "..KKrrrrKK.T",
        ".KrrBBrrrK.T",
   ".KrRbBbrrK.T",
        ".KrrrrrrrK.T",
  "..KKrrrKK..T",
        "...KK.KK...T",
     "...KK.KK....",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(14, 11, 24),
 ['h'] = GameMath.Rgb(46, 33, 74),
    ['k'] = GameMath.Rgb(32, 23, 54),
      ['H'] = GameMath.Rgb(66, 48, 104),
     ['S'] = GameMath.Rgb(238, 198, 160),
        ['s'] = GameMath.Rgb(214, 170, 134),
        ['E'] = GameMath.Rgb(120, 240, 255),
        ['r'] = GameMath.Rgb(92, 58, 140),
        ['R'] = GameMath.Rgb(126, 84, 186),
        ['B'] = GameMath.Rgb(216, 179, 74),
        ['G'] = GameMath.Rgb(140, 240, 255),
        ['g'] = GameMath.Rgb(70, 150, 220),
 ['T'] = GameMath.Rgb(138, 90, 43),
    });

    /// <summary>
    /// Тело мага в рабочем размере 16x20. Прежний спрайт 12x14 был заметно
    /// меньше остальных спрайтов игры, и персонаж читался как точка.
    ///
    /// Посоха в спрайте нет намеренно: он рисуется процедурно, как лук и
    /// факел стрелка. Когда посох был частью карты, он вылезал из силуэта
    /// отдельными кусками наконечника.
 ///
    /// Символы: K - контур, h/H - капюшон, S - лицо, E - светящиеся глаза,
 /// r/R - плащ, B - застёжка.
    /// </summary>
    public static readonly Sprite MageBody = Sprite.Parse(new[]
    {
     ".....KKKKKK.....",
        "...KKKhhhhhKKK..",
        "..KhhHHHHHHHhhK.",
        "..KhSSSSSSSSShK.",
        "..KhSESSESSEShK.",
        "..KhSSSSSSSSShK.",
        "..KhhSSSSSSSShK.",
        "...KKhhhhhhhKK..",
   "..KKKrrrrrrKKK..",
        ".KrrrRrrrrRrrrK.",
        ".KrrrrRrrrrrrrK.",
  ".KrrrBBrrBBrrrK.",
        ".KrrrrrrrrrrrK..",
  ".KrRrrrrrrrrRrK.",
        ".KrrrrrrrrrrrK..",
        "..KKrrrrrrrrKK..",
        "...KKrrrrrrKK...",
        "...KKKK..KKKK...",
        "..KKK....KK.....",
        "...KK.....KK....",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(14, 11, 24),
        ['h'] = GameMath.Rgb(46, 33, 74),
        ['k'] = GameMath.Rgb(32, 23, 54),
   ['H'] = GameMath.Rgb(66, 48, 104),
        ['S'] = GameMath.Rgb(226, 186, 150),
        ['s'] = GameMath.Rgb(196, 152, 118),
     ['E'] = GameMath.Rgb(120, 240, 255),
        ['r'] = GameMath.Rgb(92, 58, 140),
        ['R'] = GameMath.Rgb(126, 84, 186),
        ['B'] = GameMath.Rgb(216, 179, 74),
    });

    /// <summary>
    /// Тело стрелка в размере 16x20, по приложенному референсу: капюшон,
/// плащ, колчан стрел за правым плечом.
    ///
    /// Лицо у стрелка закрыто капюшоном: видна узкая полоса кожи и горящие
    /// глаза в тени. У мага лицо открыто, он смотрит на мир; стрелок из
    /// капюшона выглядывает. Вместе с более тёплыми тонами и отсутствием
    /// посоха это даёт два разных силуэта, а не две перекрашенные копии.
    ///
    /// В руках ничего нет - лук и факел рисуются процедурно.
    /// </summary>
    public static readonly Sprite ArcherBody = Sprite.Parse(new[]
    {
        ".....KKKKKKK.AA",
 "...AKKhhhhhKKAA",
        "..AKhhHHHHHhkAA",
   "..AhhhkSSSSskk.",
        "..AhhkSSESSEsk.",
        "..AhhkSSSSSSsk.",
        "..AhhhkSSSSkk..",
        "...AKhhhhhhhKA.",
        "..AKKKrrrrKKKA.",
  ".AKrrrRrrrrRrrKA",
        ".AKrrrrRrrrrrrKA",
    ".AKrrrBBrrBBrrKA",
        ".AKrrrrrrrrrrrKA",
        ".AKrRrrrrrrrrrKA",
        ".AKrrrrrrrrrrrKA",
        "..AKKrrrrrrrrKA",
        "...AKKrrrrrrKKA",
 "...AKKK..KKKK..",
        "..AKK......KKK.",
     "...KK.......KK..",
    }, new Dictionary<char, Color>
    {
      ['K'] = GameMath.Rgb(16, 12, 20),
        ['h'] = GameMath.Rgb(58, 44, 52),
        ['k'] = GameMath.Rgb(38, 29, 38),
        ['H'] = GameMath.Rgb(84, 64, 70),
['S'] = GameMath.Rgb(214, 176, 140),
     ['s'] = GameMath.Rgb(168, 132, 102),
        ['E'] = GameMath.Rgb(255, 176, 96),
   ['r'] = GameMath.Rgb(74, 52, 46),
        ['R'] = GameMath.Rgb(104, 74, 62),
     ['B'] = GameMath.Rgb(186, 146, 70),
        ['A'] = GameMath.Rgb(142, 116, 82),
    });

    /// <summary>
    /// Тело Самурая: тот же размер 16x20, что у мага и стрелка.
    ///
    /// ЭТО ЗАГЛУШКА, а не готовый ассет. Файла samurai_body.png в
    /// res\assets\sprites нет, и как только он появится, загрузчик
    /// подхватит его автоматически по имени SamuraiBody - рисунок
    /// ниже останется запасным вариантом, как и у остальных классов.
    ///
    /// Силуэт отличается от стрелка: широкие плечи, пояс и прямой
    /// клинок в руке вместо лука. По нему класс должен читаться на
    /// тёмном фоне, где детали не видны.
    /// </summary>
    public static readonly Sprite SamuraiBody = Sprite.Parse(new[]
    {
 ".....KKKKKKK.AA",
        "...AKKhhhhhKKAA",
        "..AKhhHHHHHhkAA",
        "..AhhhkSSSSskk.",
        "..AhhkSESSSEsk.",
   "..AhhkSSSSSSsk.",
     "..AhhhkSSSSkk..",
 "...AKhhhhhhhKA.",
        "..AKKKrrrrKKKA.",
        ".AKrrrRrrrrRrrKA",
     ".AKrrrrRrrrrrrKA",
        ".AKrrrBBrrBBrrKA",
        ".AKrrrrrrrrrrrKA",
    ".AKrRrrrrrrrrrKA",
 ".AKrrrrrrrrrrrKA",
     "..AKKrrrrrrrrKA",
        "...AKKrrrrrrKKA",
        "...AKKK..KKKK..",
        "..AKK......KKK.",
        "...KK.......KK..",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(16, 12, 20),
   ['h'] = GameMath.Rgb(70, 62, 74),
    ['k'] = GameMath.Rgb(46, 40, 52),
        ['H'] = GameMath.Rgb(104, 98, 116),
      ['S'] = GameMath.Rgb(222, 190, 158),
        ['s'] = GameMath.Rgb(176, 148, 126),
        ['E'] = GameMath.Rgb(90, 208, 200),
        ['r'] = GameMath.Rgb(52, 54, 74),
        ['R'] = GameMath.Rgb(74, 78, 104),
        ['B'] = GameMath.Rgb(198, 206, 222),
   ['A'] = GameMath.Rgb(126, 132, 150),
    });

/// <summary>Факел стрелка: палка и пляшущее пламя, рисуется поверх тела.</summary>
    public static readonly Sprite Torch = Sprite.Parse(new[]
    {
     "..oo.",
        ".oyyo",
   "..oyo.",
        "..oo.",
  ".oTTo.",
    "oTTTTo",
     ".oTT.",
        "..o..",
    }, new Dictionary<char, Color>
    {
        ['o'] = GameMath.Rgb(255, 128, 40),
        ['y'] = GameMath.Rgb(255, 226, 150),
     ['T'] = GameMath.Rgb(122, 78, 40),
    });

    public static readonly Sprite MageCape = Sprite.Parse(new[]
    {
        "...KKKKK..",
        "..KrrrrrK.",
  ".KrRrrrrK.",
        ".KrrrrrrK.",
        ".KrrRrrrK.",
        "..KrrrrK..",
        "...KKKK...",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(14, 11, 24),
   ['r'] = GameMath.Rgb(70, 40, 108),
        ['R'] = GameMath.Rgb(104, 62, 158),
    });

    /// <summary>
    /// Плащ стрелка для контрового света. Короче и плотнее, чем у мага:
 /// стрелок держится ближе к земле иначе с луком не ходить.
    /// </summary>
  public static readonly Sprite ArcherCape = Sprite.Parse(new[]
    {
        "..KKKKKK..",
    ".KrrrrrrK.",
        ".KrRrrrrK.",
        ".KrrrrrrK.",
        ".KrRrrrK..",
        "..KrrrrK..",
        "...KKKK...",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(16, 12, 20),
        ['r'] = GameMath.Rgb(60, 42, 38),
        ['R'] = GameMath.Rgb(92, 64, 54),
    });

    public static readonly Sprite Slime = Sprite.Parse(new[]
    {
        "....KKKKKK....",
        "..KKrrrrrrKK..",
        ".KrrRRrrrrrrK.",
        "KrrRRRRRRRRrrK",
        "KrRRssssssRRrK",
        "KrrSEsssSEsrK",
        "KrrssssssssrK",
        ".KrrrrrrrrrrK.",
        "..KKrrrrrrKK..",
        "...KKKKKKKK...",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(12, 26, 18),
        ['r'] = GameMath.Rgb(46, 132, 84),
        ['R'] = GameMath.Rgb(78, 184, 118),
        ['s'] = GameMath.Rgb(150, 236, 190),
        ['S'] = GameMath.Rgb(18, 26, 24),
        ['E'] = GameMath.Rgb(255, 255, 255),
    });

    public static readonly Sprite SlimeMini = Sprite.Parse(new[]
    {
        "..KKKK..",
        ".KrrrrK.",
        "KrRRrrRK",
        "KrSssSrK",
        ".KrrrrK.",
        "..KKKK..",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(12, 26, 18),
        ['r'] = GameMath.Rgb(46, 132, 84),
        ['R'] = GameMath.Rgb(78, 184, 118),
        ['s'] = GameMath.Rgb(150, 236, 190),
        ['S'] = GameMath.Rgb(18, 26, 24),
    });

    public static readonly Sprite Knight = Sprite.Parse(new[]
    {
        "...KKKKKKKK...",
        "..KaaaaaaaaK..",
        ".KaaaaaaaaaaK.",
        ".KaVVVVVVVVaK.",
        ".KaVaaaaaaVaK.",
        ".KaaaaaaaaaaK.",
        "..KaaaMMaaaK..",
        "..KcAAAAAAcK..",
        ".KCcAAAAAAcCK.",
        ".KCcAAAAAAscK.",
        "KCCCcAAAAcCCCK",
        "K.CCcAAAaCcCCK",
        "K..KCcAAAaCcKK",
        "...KCcAAAAcCCK.",
        "....KCccCcK...",
        "....KK...KK...",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(12, 14, 20),
        ['A'] = GameMath.Rgb(56, 64, 84),
        ['a'] = GameMath.Rgb(104, 118, 146),
        ['V'] = GameMath.Rgb(88, 255, 216),
        ['M'] = GameMath.Rgb(206, 232, 255),
        ['C'] = GameMath.Rgb(168, 50, 74),
        ['c'] = GameMath.Rgb(104, 28, 46),
    });

    public static readonly Sprite Shade = Sprite.Parse(new[]
    {
        "...KKKKKK...",
        "..KhhhhhhK..",
        ".KhEVhVEhK..",
        ".KhEVhVEhK..",
        ".KhhhhhhhhK.",
        ".KhwwwwwwhK.",
        "..KwwwwwwK..",
        "..KwwwwwwK..",
        "...KwwwwK...",
        "...KwK.Kw...",
        "..Kww..wwK..",
        ".Kw......wK.",
        ".K........K.",
        "..K......K..",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(8, 6, 16),
        ['h'] = GameMath.Rgb(38, 28, 64),
        ['w'] = GameMath.Rgb(58, 42, 96),
        ['E'] = GameMath.Rgb(255, 224, 102),
        ['V'] = GameMath.Rgb(255, 242, 176),
    });

    public static readonly Sprite Sentinel = Sprite.Parse(new[]
    {
        ".....KKKK.....",
        "...KKaaaaKK...",
        "..KaaaaaaaaK..",
        ".KaaVVVVVVaaK.",
        ".KaVVEEEEVVaK.",
        ".KaaVVVVVVaaK.",
        "..KaaaaaaaaK..",
        "...KaaaaaaK...",
        "....KaEEaK....",
        "...KaaaaaaK...",
        "..KaK....KaK..",
        ".KaK......KaK.",
        "K.K........K.K",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(12, 16, 22),
        ['a'] = GameMath.Rgb(74, 106, 138),
        ['V'] = GameMath.Rgb(34, 48, 76),
        ['E'] = GameMath.Rgb(102, 255, 224),
    });

    /// <summary>
    /// Кристалл освещения. Тёмно-синий каменный постамент со светящимися
 /// жилами и высокий циановый кристалл с белой сердцевиной.
    /// </summary>
    public static readonly Sprite Crystal = Sprite.Parse(new[]
    {
   "..............K..............",
        ".............KSK.............",
        "............KSCSK............",
        "...........KSCCCSK...........",
        "..........KSCCCCCSK..........",
   ".........KSCccccCCS K.........",
        ".........KSCcfffcCSK.........",
     "........KSCCffWWffCCSK........",
        "........KSCCffWWffCCSK........",
      "........KSCcfffcCSK..........",
        ".........KSCccccCSK..........",
     ".........KSCCccCCSK...........",
      "........KSCCCCCCSK...........",
        ".......KSCCCCCCCCSK..........",
        "......KSCCCffCCCCCSK.........",
        ".....KSCCCffWWffCCCcK........",
        "....KSCCCCffWWffCCCCSK.......",
        "...KSCCCCCffWWffCCCCCSK......",
        "..KSCCCCCCffWWffCCCCCCSK.....",
        "..KSCCCCCCffffCCCCCCCCSK.....",
        ".KSCCCCCCCCCCCccccCCCCCSK....",
        ".KSCCCCCCCCCCSSSSCCCCCCSK....",
        ".KsSSSSSSSSSSSSSSSSSSSsCK....",
        ".KsPPPPPPPPPPPPPPPPPPPPsCK....",
   ".KsPPaPPaPPaPPaPPaPPaPPsCK....",
        ".KsPPaPPaPPaPPaPPaPPaPPsCK....",
        ".KsPPPPPPPPPPPPPPPPPPPPsCK....",
        ".KssPPPPPPPPPPPPPPPPPPssK.....",
        ".KsssPPPPPPPPPPPPPPPPsssK.....",
 "..KssssPPPPPPPPPPPPPPssssK.....",
        "..KsssssPPPPPPPPPPPPssssK......",
        "...KsssssPPPPPPPPPPssssK......",
      "....KsssssPPPPPPPPPssssK......",
      ".....KsssssPPPPPPPssssK.......",
        "......KsssssPPPPPPssssK.......",
      ".......KKssssssssssssKK.......",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(6, 7, 18),
     ['S'] = GameMath.Rgb(28, 34, 66),
        ['s'] = GameMath.Rgb(22, 26, 52),
  ['C'] = GameMath.Rgb(48, 96, 178),
   ['c'] = GameMath.Rgb(96, 176, 244),
        ['f'] = GameMath.Rgb(150, 220, 255),
        ['W'] = GameMath.Rgb(226, 246, 255),
    ['P'] = GameMath.Rgb(30, 34, 62),
        ['a'] = GameMath.Rgb(58, 108, 190),
        ['d'] = GameMath.Rgb(20, 24, 48),
    });

    /// <summary>
    /// Костёр: каменная круговерша, поленья и угли. Заменяет кристалл у
    /// стрелка. Свет у него тёплый и живой, поэтому при рисовании
    /// добавляется мерцание - спрайт сам по себе статичен.
    ///
    /// Пламя нарисовано тремя слоями: белое ядро, оранжевая середина и
    /// тёмно-красные края. Боковые языки пламени разной длины - костёр
    /// должен выглядеть живым даже на неподвижном кадре.
    /// </summary>
    public static readonly Sprite Campfire = Sprite.Parse(new[]
    {
     "..........WwW...........",
        ".........WFFW...........",
        "........WfFFf....f......",
        ".......WfFFfFf..ff......",
        "......WfwwFfFffff.......",
      ".....WfwwFfFffFwf.......",
        ".....WfwwwWfFwwf........",
        "....WfwwwwwWfwwf........",
      "...WfwwwwwWWWffwf.......",
    "....WfwwwwwwWWwfwf.......",
        ".....KKKKwwWWKKKK.......",
        "...KKKKKKKKWKKKKKKK....",
        "..sPPPPssKKWKKssPPPPs...",
   "..sPPPPPPPPPPPPPPPPPPs...",
        "..sPPPqPPPPPPPPPPPqPPPs..",
        "...sPqqqPPPPPPPPPqqqPs...",
        "...sPqqqPPPPPPPPPqqqPs...",
        "....sPPqqPPPPPPPqqPPs....",
        ".....sPPPqqPPPPPqqPPPs...",
     ".....sPPPPPPPPPPPPPPPs...",
        "......sPPPPPPPPPPPPs....",
        ".......sPPPPPPPPPPs.....",
        "........sPPPPPPPPs......",
        ".........sPPPPPPs.......",
        "...........sPPPs........",
        "............sss.........",
    }, new Dictionary<char, Color>
    {
        ['K'] = GameMath.Rgb(14, 11, 20),
        ['W'] = GameMath.Rgb(255, 232, 168),
        ['F'] = GameMath.Rgb(255, 158, 46),
        ['f'] = GameMath.Rgb(204, 84, 26),
        ['w'] = GameMath.Rgb(238, 118, 34),
        ['s'] = GameMath.Rgb(52, 49, 66),
        ['P'] = GameMath.Rgb(84, 81, 102),
        ['q'] = GameMath.Rgb(112, 108, 132),
    });

    /// <summary>Страж Эфира: заострённые наплечники, парящие обломки, кристалл-глаз.</summary>
    public static readonly BossPart[] BossParts =
    {
        new(6f, 0f, 2f, 4f, 'H', 1),
        new(18f, 0f, 2f, 4f, 'H', 1),
        new(9f, 0f, 8f, 7f, 'a', 1),
        new(10f, 0f, 6f, 2f, 'h', 1),
        new(9f, 4f, 8f, 2f, 'V', 1),
        new(2f, 6f, 22f, 5f, 'A', 0),
        new(2f, 6f, 22f, 1f, 'h', 0),
        new(0f, 7f, 4f, 10f, 'a', 2),
        new(0f, 7f, 4f, 2f, 'h', 2),
        new(22f, 7f, 4f, 10f, 'a', 3),
        new(22f, 7f, 4f, 2f, 'h', 3),
        new(5f, 10f, 16f, 8f, 'A', 0),
        new(10f, 12f, 6f, 6f, 'E', 4),
        new(11f, 13f, 4f, 4f, 'e', 4),
        new(6f, 18f, 14f, 3f, 'A', 0),
        new(6f, 21f, 5f, 4f, 'a', 0),
        new(15f, 21f, 5f, 4f, 'a', 0),
    };

    /// <summary>Гнилой Король: рваный силуэт, корона из костей, трон в глазу.</summary>
    public static readonly BossPart[] RotKingParts =
    {
        new(6f, 0f, 3f, 3f, 'B', 5),
        new(10f, 0f, 3f, 3f, 'B', 5),
        new(14f, 0f, 3f, 3f, 'B', 5),
        new(3f, 2f, 2f, 2f, 'B', 6),
        new(19f, 2f, 2f, 2f, 'B', 6),
        new(8f, 3f, 10f, 6f, 'E', 1),
        new(9f, 3f, 3f, 2f, 'G', 0),
        new(14f, 3f, 3f, 2f, 'G', 0),
        new(11f, 4f, 4f, 3f, 'V', 4),
        new(10f, 6f, 6f, 2f, 'G', 0),
        new(1f, 9f, 24f, 4f, 'c', 0),
        new(3f, 9f, 20f, 1f, 'G', 0),
        new(0f, 11f, 4f, 8f, 'g', 2),
        new(2f, 11f, 2f, 2f, 'G', 2),
        new(22f, 11f, 4f, 8f, 'g', 3),
        new(20f, 11f, 2f, 2f, 'G', 3),
        new(6f, 13f, 14f, 6f, 'c', 0),
        new(8f, 13f, 2f, 6f, 'B', 0),
        new(12f, 13f, 2f, 6f, 'B', 0),
        new(16f, 13f, 2f, 6f, 'B', 0),
        new(10f, 15f, 6f, 2f, 'B', 0),
        new(3f, 19f, 20f, 4f, 'c', 0),
        new(5f, 21f, 3f, 2f, 'B', 0),
        new(11f, 22f, 4f, 1f, 'B', 0),
        new(18f, 21f, 3f, 2f, 'B', 0),
    };

    /// <summary>Пепельный Голем: широкий блок, раскалённые трещины, жар в груди.</summary>
    public static readonly BossPart[] AshGolemParts =
    {
        new(1f, 0f, 26f, 6f, 'L', 0),
        new(3f, 1f, 22f, 2f, 'C', 0),
        new(9f, 1f, 8f, 1f, 'C', 0),
        new(0f, 6f, 30f, 7f, 'L', 0),
        new(4f, 7f, 22f, 1f, 'C', 0),
        new(0f, 13f, 6f, 11f, 'L', 2),
        new(24f, 13f, 6f, 11f, 'L', 3),
        new(4f, 13f, 22f, 12f, 'L', 0),
        new(7f, 14f, 16f, 1f, 'C', 0),
        new(9f, 16f, 12f, 1f, 'C', 0),
        new(7f, 19f, 16f, 1f, 'C', 0),
        new(11f, 15f, 8f, 7f, 'E', 4),
        new(13f, 17f, 4f, 3f, 'e', 4),
        new(4f, 25f, 22f, 3f, 'L', 0),
        new(8f, 25f, 14f, 1f, 'C', 0),
        new(6f, 4f, 3f, 2f, 'S', 5),
        new(21f, 4f, 3f, 2f, 'S', 5),
        new(15f, 2f, 2f, 2f, 'S', 6),
    };

    public static readonly Color[] BossColors =
    {
        GameMath.Rgb(14, 12, 20),
        GameMath.Rgb(64, 70, 96),
        GameMath.Rgb(104, 116, 150),
        GameMath.Rgb(76, 88, 116),
        GameMath.Rgb(150, 110, 255),
        GameMath.Rgb(255, 240, 200),
        GameMath.Rgb(255, 120, 90),
        GameMath.Rgb(255, 196, 120),
    };

    /// <summary>Палитра Короля: гнилая плоть, кость, мшистая зелень.</summary>
    public static readonly Color[] RotKingColors =
    {
        GameMath.Rgb(22, 30, 22),
        GameMath.Rgb(58, 88, 54),
        GameMath.Rgb(150, 158, 132),
        GameMath.Rgb(38, 56, 36),
        GameMath.Rgb(150, 255, 190),
        GameMath.Rgb(238, 234, 210),
        GameMath.Rgb(120, 200, 96),
        GameMath.Rgb(226, 222, 196),
    };

    /// <summary>Палитра Голема: обсидиан, тлеющие трещины, угли.</summary>
    public static readonly Color[] AshGolemColors =
    {
        GameMath.Rgb(16, 10, 8),
        GameMath.Rgb(92, 56, 46),
        GameMath.Rgb(132, 84, 66),
        GameMath.Rgb(108, 66, 54),
        GameMath.Rgb(255, 208, 120),
        GameMath.Rgb(255, 236, 190),
        GameMath.Rgb(255, 140, 60),
        GameMath.Rgb(255, 176, 92),
    };

    private static Color BossColor(char key) => key switch
    {
        'K' => BossColors[0],
        'A' => BossColors[1],
        'a' => BossColors[2],
        'h' => BossColors[3],
        'V' => BossColors[4],
        'E' => BossColors[5],
        'e' => BossColors[6],
        'H' => BossColors[7],
        _ => BossColors[1],
    };

    private static Color RotKingColor(char key) => key switch
    {
        'c' => RotKingColors[1],
        'g' => RotKingColors[2],
        'G' => RotKingColors[3],
        'V' => RotKingColors[4],
        'E' => RotKingColors[5],
        'e' => RotKingColors[6],
        'B' => RotKingColors[7],
        _ => RotKingColors[0],
    };

    private static Color AshGolemColor(char key) => key switch
    {
        'L' => AshGolemColors[1],
        'C' => AshGolemColors[7],
        'E' => AshGolemColors[5],
        'e' => AshGolemColors[6],
        'V' => AshGolemColors[4],
        'S' => AshGolemColors[6],
        _ => AshGolemColors[0],
    };

    public static readonly float BossWidth = 26f;

    /// <summary>Ширина спрайта выбранного босса - нужна для попаданий и отрисовки.</summary>
    public static float BossWidthFor(BossKind kind) => kind switch
    {
        BossKind.RotKing => 26f,
        BossKind.AshGolem => 30f,
        _ => BossWidth,
    };

    /// <summary>Высота спрайта выбранного босса.</summary>
    public static float BossHeightFor(BossKind kind) => kind switch
    {
        BossKind.RotKing => 24f,
        BossKind.AshGolem => 28f,
        _ => BossHeight,
    };

    public static readonly float BossHeight = 25f;
}
