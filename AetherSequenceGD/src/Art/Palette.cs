using Color = Godot.Color;
using AetherSequence.Core;

namespace AetherSequence.Art;

/// <summary>
/// Палитра игры. Из старой версии перенесены только цвета - кисти,
/// перья и градиентные кисти там были ускорением для GDI+, и в Godot
/// они не нужны: цвет идёт прямо в свойства узлов.
///
/// Значения не менялись: это визуальная идентичность игры, и переезд
/// движка не должен её трогать.
/// </summary>
internal static class Palette
{
    public static readonly Color Void = GameMath.Argb(255, 8, 7, 14);
    public static readonly Color Floor = GameMath.Argb(255, 44, 39, 62);
    public static readonly Color FloorAlt = GameMath.Argb(255, 52, 46, 74);
    public static readonly Color FloorLine = GameMath.Argb(255, 34, 29, 50);
    public static readonly Color WallBody = GameMath.Argb(255, 40, 35, 58);
    public static readonly Color WallTop = GameMath.Argb(255, 88, 76, 122);
    public static readonly Color WallEdge = GameMath.Argb(255, 116, 102, 164);
    public static readonly Color WallShadow = GameMath.Argb(255, 18, 15, 28);
    public static readonly Color Pillar = GameMath.Argb(255, 58, 50, 84);
    public static readonly Color PillarTop = GameMath.Argb(255, 90, 80, 130);
    public static readonly Color ExitClosed = GameMath.Argb(255, 60, 40, 80);
    public static readonly Color ExitOpen = GameMath.Argb(255, 150, 220, 255);

    public static readonly Color Health = GameMath.Argb(255, 226, 74, 92);
    public static readonly Color Mana = GameMath.Argb(255, 86, 156, 255);
    public static readonly Color Xp = GameMath.Argb(255, 140, 226, 130);
    public static readonly Color Flow = GameMath.Argb(255, 255, 214, 120);
    public static readonly Color Gold = GameMath.Argb(255, 255, 208, 96);
    public static readonly Color Panel = GameMath.Argb(255, 20, 17, 30);
    public static readonly Color PanelEdge = GameMath.Argb(255, 96, 84, 138);
    public static readonly Color Paper = GameMath.Argb(255, 232, 228, 244);
    public static readonly Color Muted = GameMath.Argb(255, 150, 144, 178);
    public static readonly Color Danger = GameMath.Argb(255, 255, 96, 72);

    public static Color Fade(Color c, float alpha) => GameMath.Fade(c, alpha);

    public static Color Mix(Color a, Color b, float t) => GameMath.Mix(a, b, t);

    public static Color Shade(Color c, float factor) => GameMath.Shade(c, factor);

    public static Color Rgb(int r, int g, int b) => GameMath.Rgb(r, g, b);
}