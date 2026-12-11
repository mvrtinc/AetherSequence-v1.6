using Godot;
using ImageTexture = Godot.ImageTexture;

namespace AetherSequence.Art;

/// <summary>
/// Растровые анимации заклинаний.
///
/// В старой версии листы нарезались на кадры через GDI+ и блитились
/// прямо в игровой кадр. Здесь то же самое, но нарезка идёт через
/// Godot.Image, а рисование - через узел отрисовки симуляции.
///
/// Почему это отдельный класс, а не ещё один вызов в Assets: спрайт
/// состоит из нескольких кадров в одной картинке, и нарезка должна
/// идти один раз при загрузке, а не на каждый кадр анимации.
///
/// Листы рисуются с фильтром Linear, а не Nearest: они нарисованы
/// крупно (128 пикселей на кадр) и показываются в размере от 30 до 70
/// мировых пикселей. При Nearest кадры рассыпались бы на пиксели при
/// уменьшении, а каждая анимация каста дёргалась бы на стыках кадров.
/// Персонажи и тайлы - наоборот, остаются Nearest.
/// </summary>
internal static class SpellSheets
{
    /// <summary>Раскладка листа: сколько кадров и как они разложены.</summary>
    private readonly record struct Sheet(string File, int Columns, int Rows, int CellW, int CellH);

    // Раскладки перенесены из старой версии дословно. Размеры кадров
    // разные: у comet-rain кадр шире остальных, иначе падающие
    // кометы обрезались бы по бокам.
    private static readonly Dictionary<string, Sheet> Layouts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["arcane-nova"] = new("arcane-nova.png", 5, 2, 128, 128),
        ["claw-bolt"] = new("claw-bolt.png", 5, 2, 128, 128),
        ["void-field"] = new("void-field.png", 5, 3, 128, 128),
        ["ring-nova"] = new("ring-nova.png", 8, 1, 128, 128),
        ["shard-rain"] = new("shard-rain.png", 6, 1, 128, 128),
        ["smoke-bolt"] = new("smoke-bolt.png", 7, 1, 128, 128),
        ["fire-bolt"] = new("fire-bolt.png", 5, 2, 128, 128),
        ["comet-rain"] = new("comet-rain.png", 5, 3, 192, 128),
        ["shock-ring"] = new("shock-ring.png", 5, 3, 128, 128),
    };

    /// <summary>Кадры одного листа. Null - листа нет, рисовать нечего.</summary>
    private sealed class Clip
    {
        public readonly ImageTexture[] Frames;

        public readonly int CellW;
        public readonly int CellH;

        public Clip(ImageTexture[] frames, int cellW, int cellH)
        {
            Frames = frames;
            CellW = cellW;
            CellH = cellH;
        }
    }

    // null в значении означает «лист искали и не нашли»: повторно
    // искать не нужно, иначе каждый каст лез бы на диск.
    private static readonly Dictionary<string, Clip?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Хватает ли вообще листов. Пусто - анимаций не будет.</summary>
    public static bool Available => AnyPresent();

    private static bool _anyPresent;

    /// <summary>Проверка уже шла: иначе каждый каст спрашивал бы заново.</summary>
    private static bool _anyPresentChecked;

    private static bool AnyPresent()
    {
        if (_anyPresentChecked) return _anyPresent;

        _anyPresentChecked = true;

        foreach (string key in Layouts.Keys)
        {
            if (Ensure(key) is not null)
            {
                _anyPresent = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>Кадр анимации по ключу и прогрессу, либо null.</summary>
    public static ImageTexture? Frame(string key, float t01)
    {
        Clip? clip = Ensure(key);

        if (clip is null || clip.Frames.Length == 0) return null;

        float t = AetherSequence.Core.GameMath.Clamp01(t01);
        int index = (int)(t * clip.Frames.Length);
        if (index >= clip.Frames.Length) index = clip.Frames.Length - 1;
        if (index < 0) index = 0;

        return clip.Frames[index];
    }

    /// <summary>Размер кадра в исходных пикселях: нужен для сохранения пропорций.</summary>
    public static Godot.Vector2 CellSize(string key)
    {
        Clip? clip = Ensure(key);
        return clip is null ? Godot.Vector2.One : new Godot.Vector2(clip.CellW, clip.CellH);
    }

    private static Clip? Ensure(string key)
    {
        if (Cache.TryGetValue(key, out Clip? cached)) return cached;

        Clip? clip = Load(key);
        Cache[key] = clip;

        return clip;
    }

    private static Clip? Load(string key)
    {
        if (!Layouts.TryGetValue(key, out Sheet sheet))
        {
            if (!key.StartsWith("c16-", StringComparison.Ordinal)) return null;
            sheet = new Sheet("cursed/" + key + ".png", 4, 1, 128, 128);
        }

        ImageTexture? whole = Assets.TryLoadSpell($"{sheet.File}");

        if (whole is null) return null;

        Image image = whole.GetImage();
        int totalW = image.GetWidth();
        int totalH = image.GetHeight();

        // Лист может оказаться меньше раскладки: тогда часть кадров
        // просто не существует. Обрезаем по факту, а не рисуем
        // пустые кадры - иначе анимация зависала бы в конце.
        int columns = Math.Max(1, Math.Min(sheet.Columns, totalW / sheet.CellW));
        int rows = Math.Max(1, Math.Min(sheet.Rows, totalH / sheet.CellH));

        List<ImageTexture> frames = new();

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                int x = c * sheet.CellW;
                int y = r * sheet.CellH;

                if (x + sheet.CellW > totalW || y + sheet.CellH > totalH) continue;

                Image frame = image.GetRegion(new Rect2I(x, y, sheet.CellW, sheet.CellH));
                frames.Add(ImageTexture.CreateFromImage(frame));
            }
        }

        return frames.Count == 0 ? null : new Clip(frames.ToArray(), sheet.CellW, sheet.CellH);
    }
}



