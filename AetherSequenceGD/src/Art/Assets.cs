using Godot;
using ImageTexture = Godot.ImageTexture;

namespace AetherSequence.Art;

/// <summary>
/// Загрузка картинок с диска.
///
/// В игре изначально не было ни одного файла: спрайты хранились как
/// ASCII-рисунки в коде, а тайлы печатались по пикселям. Когда
/// появились настоящие ассеты, понадобился источник, который берёт
/// картинку, если файл есть, и молча берёт старый вариант, если его
/// нет.
///
/// Именно так оно и работает. Правило простое: файл есть - рисуем
/// файл, файла нет - рисуем как раньше. Поэтому набор ассетов можно
/// присылать по частям и не бояться, что игра перестанет запускаться
/// из-за одного отсутствующего файла.
///
/// Путь ищется в двух местах: рядом с exe (собранный билд) и в
/// res\assets (запуск из исходников).
/// </summary>
internal static class Assets
{
    /// <summary>Загружено с диска. Ноль - значит работают спрайты из кода.</summary>
    public static bool ProceduralOnly { get; set; }

    public static int LoadedCount { get; private set; }

    /// <summary>Имена файлов, которых не нашлось: для отладочной строки.</summary>
    public static readonly List<string> Missing = new();

    // null означает «файла нет, рисуем из кода». Ключ - путь файла.
    private static readonly Dictionary<string, ImageTexture?> Cache = new();
    private static readonly Dictionary<string, ImageTexture?> ResourceCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Взять текстуру из res\assets\sprites.
    ///
    /// Имя файла совпадает с ASCII-именем спрайта, только строчными
    /// буквами и с подчёркиваниями: ArcherBody -&gt; archer_body.png.
    /// </summary>
    public static ImageTexture? TryLoad(string asciiName)
    {
        if (ProceduralOnly) return null;
        string file = ToFileName(asciiName);

        if (Cache.TryGetValue(file, out ImageTexture? cached)) return cached;

    ImageTexture? texture = Load("sprites", file);
        Cache[file] = texture;

    if (texture is null) Missing.Add(file);

        return texture;
    }

    /// <summary>Текстура из res\assets\fx: свет и эффекты.</summary>
    public static ImageTexture? TryLoadFx(string fileName) => Load("fx", fileName);

    /// <summary>
    /// Спрайт боевого объекта, у которого силуэт обязан читаться.
    ///
    /// Файл иногда выгружают с общей прозрачностью: у стрелы-призрака
    /// альфа поднялась максимум до 150 из 255, то есть стрела была
    /// вдвое прозрачнее остальных и на тёмной пещере её нельзя было
    /// разглядеть. Такие выгрузки нормализуются: альфа умножается так,
 /// чтобы самое плотное место стало непрозрачным, а внутренние
    /// перепады сохранились - призрак остаётся дымчатым, но виден.
    ///
    /// Отдельно от TryLoadFx, потому что для эффектов прозрачность
    /// часть замысла: у glow.png она 252, и выправлять её нельзя.
    /// </summary>
    public static ImageTexture? TryLoadSolidFx(string fileName)
    {
        ImageTexture? texture = TryLoadFx(fileName);

        if (texture is null) return null;

        Image source = texture.GetImage();
        if (source is null || source.IsEmpty()) return texture;

        NormalizeAlpha(source);
        return ImageTexture.CreateFromImage(source);
    }

    internal static void NormalizeAlpha(Image source)
    {
        int width = source.GetWidth();
        int height = source.GetHeight();

        int maxAlpha = 0;
        int[] alphas = new int[width * height];

        int index = 0;
        for (int y = 0; y < height; y++)
  {
          for (int x = 0; x < width; x++)
            {
            int a = (int)MathF.Round(source.GetPixel(x, y).A * 255f);
                alphas[index++] = a;
       if (a > maxAlpha) maxAlpha = a;
        }
        }

        // Полностью непрозрачный или полностью пустой спрайт не трогаем:
        // масштабировать нечего, а деление на ноль дало бы мусор.
        if (maxAlpha <= 0 || maxAlpha >= 255) return;

        float gain = 1f / maxAlpha;
    index = 0;
        for (int y = 0; y < height; y++)
        {
   for (int x = 0; x < width; x++)
       {
     Color c = source.GetPixel(x, y);
      c.A = Math.Clamp(alphas[index++] * gain, 0f, 1f);
    source.SetPixel(x, y, c);
     }
        }

    }

    /// <summary>Текстура из res\assets\tiles: стены, пол, колонны.</summary>
    public static ImageTexture? TryLoadTile(string fileName) => Load("tiles", fileName);

    /// <summary>
    /// Текстура из res\assets\ui: портреты, руны, рамки.
    ///
    /// Имя файла здесь уже готовое, без ASCII-имени: файлы интерфейса
    /// приходят своими именами (portrait_mage.png, rune_fire.png), а
    /// не по спрайтовой схеме. Поэтому преобразование имени не
    /// применяется - иначе получилось бы portrait_mage.png из
    /// portrait_Mage.
    /// </summary>
    public static ImageTexture? TryLoadUi(string fileName) => Load("ui", fileName);

    /// <summary>
    /// Лист анимации заклинания из res\assets\spells.
    ///
    /// Эти картинки пришли из старой версии вместе с их раскладкой:
    /// в одной картинке несколько кадров, и режет их
    /// <see cref="SpellSheets"/>. Обычный <see cref="TryLoad"/>
    /// здесь не годится - он вернул бы весь лист целиком.
    /// </summary>
    public static ImageTexture? TryLoadSpell(string fileName) => Load("spells", fileName);

    /// <summary>ASCII-имя спрайта превращается в имя файла.</summary>
    private static string ToFileName(string asciiName)
    {
        System.Text.StringBuilder sb = new();

        for (int i = 0; i < asciiName.Length; i++)
        {
            char c = asciiName[i];

       if (c >= 'A' && c <= 'Z')
   {
                if (i > 0) sb.Append('_');
        sb.Append(char.ToLowerInvariant(c));
      }
   else
            {
            sb.Append(c);
            }
        }

        string name = sb.ToString();

        // Расширение может уже стоять в имени: LoadSeries зовёт TryLoad с
        // "_0.png" на конце, и второе ".png" давало archer_body_0.png.png -
        // файла с таким именем на диске нет, и серия всегда была пустой.
        return name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? name
            : name + ".png";
    }

    /// <summary>
    /// Загрузить картинку ассета.
    ///
    /// Сначала - через ресурсную систему движка. Это единственный
    /// способ, работающий и в редакторе, и в собранной игре: в
    /// экспорте исходных PNG рядом с exe нет, там лежит только
    /// импортированный ресурс внутри .pck, и GlobalizePath на него
    /// не указывает. Раньше читался только сырой файл, поэтому игра
    /// шла из редактора с картинками, а собранный .exe падал на
    /// первом же тайле с NullReferenceException.
    ///
    /// Если ресурс не нашёлся, остаётся чтение с диска - на случай
    /// запуска из папки, где Godot ещё не импортировал картинки.
  /// </summary>
    private static ImageTexture? Load(string folder, string fileName)
  {
        if (ProceduralOnly) return null;
        string key = folder + "/" + fileName;
        if (ResourceCache.TryGetValue(key, out ImageTexture? cached)) return cached;
        ImageTexture? texture = LoadUncached(folder, fileName);
        ResourceCache[key] = texture;
        return texture;
    }

    // HUD и кольца запрашивают картинки каждый кадр. Создаём GPU-текстуру один раз,
    // включая отрицательный результат для отсутствующих опциональных файлов.
    private static ImageTexture? LoadUncached(string folder, string fileName)
    {
   foreach (string res in ResPaths(folder, fileName))
   {
    // Проверка до загрузки обязательна: отсутствующий файл - это
    // норма для спрайтов, которых ещё не прислали, и без неё Godot
     // писал ошибку в консоль на каждый выстрел и каждое здание.
       if (!Godot.ResourceLoader.Exists(res)) continue;

            Texture2D texture = GD.Load<Texture2D>(res);
    if (texture is null) continue;

   Image image = texture.GetImage();
      if (image is null || image.IsEmpty()) continue;

    // Сжатая текстура не распаковывается сама: без этого чтение
    // пикселей вернёт мусор, а вырезка листов заклинаний и сборка
      // уровня идут именно по пикселям.
  if (image.IsCompressed() && image.Decompress() != Error.Ok) continue;

       LoadedCount++;
            return ImageTexture.CreateFromImage(image);
        }

    foreach (string root in Roots())
   {
  string path = Path.Combine(root, folder, fileName);
   if (!Godot.FileAccess.FileExists(path)) continue;

   // Битая картинка не должна ронять игру: возвращается
            // null, и вызывающий код берёт спрайт из кода.
            Image image = Image.LoadFromFile(path);

    if (image is null || image.IsEmpty())
      {
        GD.PushWarning($"[art] не удалось прочитать {path}");
     return null;
            }

      LoadedCount++;
      return ImageTexture.CreateFromImage(image);
        }

        return null;
    }

    /// <summary>
    /// Пути ассета внутри ресурсной системы движка.
    ///
    /// Основной - <c>res://res/assets</c>, потому что папка с
    /// картинками лежит именно там. Второй оставлен на случай
    /// переноса: <c>res://assets</c> - то, что пробовали раньше.
 /// </summary>
    private static IEnumerable<string> ResPaths(string folder, string fileName)
    {
        yield return $"res://res/assets/{folder}/{fileName}";
        yield return $"res://assets/{folder}/{fileName}";
    }

    /// <summary>Папки, где ищутся ассеты, в порядке приоритета.</summary>
    private static IEnumerable<string> Roots()
    {
        string baseDir = ProjectSettings.GlobalizePath("res://");
        yield return Path.Combine(baseDir, "assets");
        yield return Path.Combine(baseDir, "res", "assets");
    }

    /// <summary>
 /// Что удалось загрузить. Печатается один раз при старте: без этой
    /// строки набор файлов не виден - игра выглядит как обычно, и
  /// непонятно, подхватились картинки или нет.
    /// </summary>
    public static string Summary()
    {
if (LoadedCount == 0) return "[art] ассетов на диске нет, работают спрайты из кода";

        return Missing.Count > 0
    ? $"[art] с диска взято {LoadedCount} ассетов, не найдено: {string.Join(' ', Missing)}"
     : $"[art] с диска взято {LoadedCount} ассетов";
    }
}
