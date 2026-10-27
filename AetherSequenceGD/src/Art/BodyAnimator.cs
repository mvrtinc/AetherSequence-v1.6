#nullable enable

using Godot;

namespace AetherSequence.Art;

/// <summary>
/// Кадры анимации тела, выведенные из одного рисунка.
///
/// Механизм кадров в игре был и раньше, но кадры требовалось рисовать
/// вручную, и лежали они только у стрелка. Здесь то же самое делается
/// из одного файла тела: покачивание, наклон, сжатие и смаз.
///
/// Чего тут нет и быть не может: настоящей ходьбы. Ноги нарисованы в
/// одном положении, и сдвинуть их отдельно от корпуса нельзя, не
/// разрезав рисунок на части. А резать нельзя: посох, лук и катана
/// идут через несколько строк по вертикали, и разрез по границе
/// частей рвёт их пополам. Поэтому здесь только преобразования, которые
/// не могут испортить рисунок, - сдвиг, наклон, сжатие и растяжение.
///
/// Читается это как «живой силуэт», а не как шаг. Для шага нужен
/// настоящий набор кадров, нарисованный от руки.
///
/// Считается в C# по пикселям, а не в шейдере: тело 34x40 - это 1360
/// пикселей, а кадров на класс всего одиннадцать. Считается один раз
/// при загрузке и дальше просто переключается текстура, так что на
/// кадр это ноль работы.
///
/// Ручные кадры всегда важнее выведенных: если рядом лежит
/// archer_dash_0.png, будет взят он, а не этот. Так нарисованные
/// вручную кадры не теряются, а сгенерированные служат запасным
/// вариантом и для классов, у которых ручных кадров нет вовсе.
/// </summary>
internal static class BodyAnimator
{
 /// <summary>Кадров покоя, включая замыкающий.</summary>
 public const int IdleFrames = 3;

    /// <summary>Кадров ходьбы.</summary>
    public const int WalkFrames = 4;

    /// <summary>Кадров рывка.</summary>
    public const int DashFrames = 4;

    /// <summary>Кадров замаха.</summary>
    public const int CastFrames = 4;

    /// <summary>
/// Поза кадра: наклон, подъём, растяжение по ширине и по высоте.
    ///
 /// Наклон и подъём заданы долями высоты фигуры, а не пикселями.
    /// Это оказалось важно: при наклоне в пикселях величина в 0,06
    /// давала смещение меньше одного пикселя, округление съедало её,
    /// и ходьба выглядела как неподвижная фигура с микро-подёргиванием.
    /// Теперь наклон отсчитывается от низа по всей высоте, и на
    /// теле 17x20 качание в 0,15 даёт три пикселя на макушке.
 ///
    /// Опора - низ по центру, то есть то место, где у персонажа ноги.
    /// </summary>
    private readonly record struct Pose(float Shear, float Lift, float ScaleX, float ScaleY);

    // Покой: медленное дыхание. Тело слегка приподнимается и
  // расправляется, потом возвращается. Амплитуда маленькая, потому
    // что покой должен быть почти неподвижным.
    private static readonly Pose[] Idle =
    {
      new(0f, 0f, 1f, 1f),
    new(0f, -0.05f, 1f, 1.03f),
        new(0f, 0f, 1f, 1f),
    };

    // Ходьба: перекат с наклоном в одну сторону и в другую. Ноги не
    // двигаются, поэтому читается это как покачивание корпуса.
    private static readonly Pose[] Walk =
    {
        new(0f, 0f, 1f, 1f),
        new(0.15f, -0.03f, 1f, 1f),
        new(0f, 0f, 1f, 1f),
  new(-0.15f, 0f, 1f, 1f),
    };

    // Рывок: сильный наклон вперёд и растяжение по ширине, потом
    // возврат. Растяжение читается как смаз - тело как будто
    // размазалось по направлению движения.
    private static readonly Pose[] Dash =
    {
        new(0.20f, -0.03f, 1.05f, 1f),
    new(0.45f, -0.06f, 1.20f, 0.97f),
   new(0.25f, -0.03f, 1.08f, 1f),
 new(0f, 0f, 1f, 1f),
    };

    // Замах: тело приподнимается и расправляется, потом садится
  // обратно. Посох или лук при этом остаются на месте - двигается
    // только корпус.
    private static readonly Pose[] Cast =
    {
        new(0f, 0f, 1f, 1f),
        new(0f, -0.04f, 1.02f, 1.04f),
 new(0f, -0.08f, 1.04f, 1.08f),
        new(0f, 0f, 1f, 1f),
    };

    private static readonly Dictionary<string, ImageTexture[]> Cache = new();

    public static ImageTexture[]? IdleFramesOf(string tag, ImageTexture source)
        => Series(tag, "idle", source, Idle);

  public static ImageTexture[]? WalkFramesOf(string tag, ImageTexture source)
  => Series(tag, "walk", source, Walk);

    public static ImageTexture[]? DashFramesOf(string tag, ImageTexture source)
        => Series(tag, "dash", source, Dash);

    public static ImageTexture[]? CastFramesOf(string tag, ImageTexture source)
     => Series(tag, "cast", source, Cast);

    /// <summary>
    /// Позы пересобираются только при первом обращении к классу: иначе
 /// каждый кадр игры считал бы тысячу пикселей заново.
    /// </summary>
    private static ImageTexture[]? Series(string tag, string kind, ImageTexture source, Pose[] poses)
    {
        string key = $"{tag}:{kind}";

        if (Cache.TryGetValue(key, out ImageTexture[]? cached)) return cached;

        Image? original = source.GetImage();
        if (original is null) return null;

        Image src = (Image)original.Duplicate();

        ImageTexture[] frames = new ImageTexture[poses.Length];
        for (int i = 0; i < poses.Length; i++) frames[i] = Make(src, poses[i]);

        Cache[key] = frames;
        return frames;
    }

    /// <summary>
    /// Пересобрать тело в позе.
 ///
    /// Считается обратным отображением: для каждого пикселя результата
 /// ищется, откуда он взялся в оригинале. Так тянется и сжимается всё
 /// сразу, а не только рядами, и результат остаётся правильной
    /// формы. Всё, что не попало в тело, становится прозрачным, а не
    /// обрезается по краю.
    /// </summary>
    private static ImageTexture Make(Image src, Pose pose)
    {
int w = src.GetWidth();
    int h = src.GetHeight();

        Image outp = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);

        float ax = w * 0.5f;
        float ay = h;

        for (int dy = 0; dy < h; dy++)
        {
for (int dx = 0; dx < w; dx++)
      {
         float ox = dx - ax;
         float oy = dy - ay;

       float sx = ax + ox / MathF.Max(0.01f, pose.ScaleX);
    float sy = ay + oy / MathF.Max(0.01f, pose.ScaleY);

// Подъём двигает всё тело, наклон - верх относительно низа.
            // Обе величины в долях высоты: иначе наклон в 0,06 пикселя
   // съедался округлением и ходьба не читалась вовсе.
            sy -= pose.Lift * h;
      sx += pose.Shear * h * (1f - sy / h);

    int ix = (int)MathF.Round(sx);
  int iy = (int)MathF.Round(sy);

    if (ix < 0 || iy < 0 || ix >= w || iy >= h) continue;

        outp.SetPixel(dx, dy, src.GetPixel(ix, iy));
            }
        }

    return ImageTexture.CreateFromImage(outp);
    }
}