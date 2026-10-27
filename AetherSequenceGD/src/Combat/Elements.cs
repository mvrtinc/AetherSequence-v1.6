using AetherSequence.Core;
using Color = Godot.Color;

namespace AetherSequence.Combat;

/// <summary>
/// Стихии. Перенесены из старой версии без правок, кроме цвета:
/// System.Drawing.Color заменён на Godot.Color, потому что цвет стихии
/// сразу идёт в Modulate спрайта и в Color источника света.
/// </summary>
internal enum Element
{
    Fire,
    Wind,
    Water,
    Earth,
    Dark,
    Light,

    /// <summary>
    /// Вне стихий: клинок Самурая.
    ///
    /// Добавлен последним и только потому, что цвет элемента берётся по
    /// индексу: новое значение в конце не сдвигает остальные. Без него
    /// пришлось бы выдавать стальной удар за чужую стихию, и подпись
    /// урона врага показывала бы не то, чем его нанесли.
    /// </summary>
    Neutral,
}

internal static class Elements
{
    public static readonly Color[] Colors =
    {
        GameMath.Rgb(255, 122, 48),
        GameMath.Rgb(150, 240, 220),
        GameMath.Rgb(72, 150, 255),
        GameMath.Rgb(196, 150, 70),
        GameMath.Rgb(168, 92, 255),
        GameMath.Rgb(255, 226, 130),
        GameMath.Rgb(206, 216, 228),
    };

public static readonly string[] Names =
    {
        "ОГОНЬ",
 "ВЕТЕР",
    "ВОДА",
        "ЗЕМЛЯ",
        "ТЬМА",
        "СВЕТ",
        "СТАЛЬ",
    };

    public static readonly string[] Glyphs = { "ОГ", "ВЕ", "ВО", "ЗЕ", "ТЬ", "СВ", "СТ" };

    public static Color Color(Element e) => Colors[(int)e];

    public static string Name(Element e) => Names[(int)e];

    public static string Glyph(Element e) => Glyphs[(int)e];

    /// <summary>
    /// Имя стихии для файлов ассетов: fire, wind, water...
 ///
    /// Отдельная строка, а не перевод кириллицы: в игре подпись
    /// переводили один раз, а имена файлов переводить нельзя - они
    /// приходят из res\assets\ui и должны совпадать с тем, что там
    /// лежит. Порядок совпадает с Runes.Order.
 /// </summary>
public static readonly string[] Tags =
    {
        "fire",
     "wind",
        "water",
        "earth",
        "dark",
        "light",
        "steel",
    };

    public static string FileTag(Element e) => Tags[(int)e];
}

/// <summary>
/// Руны. Буквы нужны не только интерфейсу: в старой версии это были
/// горячие клавиши (D1..D6), и <see cref="KeyToSlot"/> разбирал их.
/// В Godot раскладку читает <c>InputMap</c> в проекте, поэтому разбор
/// клавиш переехал в Godot-часть, а здесь осталась только логика порядка.
/// </summary>
internal static class Runes
{
    public const char Fire = 'F';
    public const char Wind = 'W';
    public const char Water = 'A';
    public const char Earth = 'E';
    public const char Dark = 'D';
    public const char Light = 'L';

    public static readonly Element[] Order =
    {
        Element.Fire,
     Element.Wind,
        Element.Water,
    Element.Earth,
      Element.Dark,
        Element.Light,
    };

    public static char Glyph(Element e) => e switch
    {
        Element.Fire => Fire,
        Element.Wind => Wind,
        Element.Water => Water,
    Element.Earth => Earth,
        Element.Dark => Dark,
        _ => Light,
    };

    public static string AsString(IEnumerable<Element> elements)
    {
        System.Text.StringBuilder sb = new();
        foreach (Element e in elements) sb.Append(Glyph(e));
        return sb.ToString();
    }

    /// <summary>
    /// Слот 0..5 по номеру руны, либо -1 если это не руна.
    /// Раньше здесь был разбор клавиши D1..D6, но раскладку теперь
 /// читает InputMap движка и логике она не нужна.
    /// </summary>
    public static int KeyToSlot(int keyIndex) => keyIndex >= 0 && keyIndex <= 5 ? keyIndex : -1;
}
