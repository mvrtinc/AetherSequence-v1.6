using System.Numerics;
using Color = Godot.Color;

namespace AetherSequence.Core;

/// <summary>
/// Математика и работа с цветом. Перенесена из старой версии без правок,
/// кроме одного: цвет теперь Godot.Color, потому что он идёт прямо в
/// свойства узлов (Modulate, Color, Light2D). В System.Drawing.Color
/// не было бы способа отдать цвет движку без конвертации в каждом месте.
///
/// Вектор остаётся System.Numerics.Vector2 - на нём написана вся игровая
/// логика, и тащить её на Godot.Vector2 значило бы править 19000 строк
/// вместо переноса. Конвертация живёт только на границе с узлами.
/// </summary>
internal static class GameMath
{
    public const float Tau = MathF.PI * 2f;

    public const float DegToRad = MathF.PI / 180f;

    public const float RadToDeg = 180f / MathF.PI;

    public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

    public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

    public static int ClampI(int v, int min, int max) => v < min ? min : v > max ? max : v;

    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    public static float Approach(float v, float target, float step)
        => v < target ? MathF.Min(v + step, target) : MathF.Max(v - step, target);

    public static Vector2 Normalized(Vector2 v)
    {
        float l = v.Length();
  return l > 0.0001f ? v / l : Vector2.Zero;
    }

    public static Vector2 FromAngle(float a) => new(MathF.Cos(a), MathF.Sin(a));

    public static float AngleOf(Vector2 v) => MathF.Atan2(v.Y, v.X);

    public static Vector2 ClampLength(Vector2 v, float max)
    {
        float l = v.Length();
   return l > max && l > 0.0001f ? v * (max / l) : v;
    }

    public static Vector2 Rotate(Vector2 v, float rad)
    {
float c = MathF.Cos(rad);
        float s = MathF.Sin(rad);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
  }

  public static float ApproachAngle(float from, float to, float maxStep)
    {
        float d = MathF.Atan2(MathF.Sin(to - from), MathF.Cos(to - from));
        return MathF.Abs(d) <= maxStep ? to : from + MathF.Sign(d) * maxStep;
    }

    public static bool CircleRect(Vector2 c, float r, float rx, float ry, float rw, float rh)
     => c.X + r > rx && c.X - r < rx + rw && c.Y + r > ry && c.Y - r < ry + rh;

    public static Color Mix(Color a, Color b, float t)
    {
      t = Clamp(t, 0f, 1f);
return new Color(Lerp(a.R, b.R, t), Lerp(a.G, b.G, t), Lerp(a.B, b.B, t), Lerp(a.A, b.A, t));
    }

  public static Color Shade(Color c, float factor)
        => new Color(
   Clamp01(c.R * factor), Clamp01(c.G * factor), Clamp01(c.B * factor), c.A);

    public static Color Fade(Color c, float alpha) => new Color(c.R, c.G, c.B, Clamp01(c.A * alpha));

    public static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

    /// <summary>
    /// Замена System.Drawing.Color.FromArgb.
    ///
    /// В Godot.Color такого метода нет, а в логике вызовов набралось
    /// два десятка - почти все в темах пещер. Держать их в логике было бы
    /// проще, чем переписывать, поэтому метод живёт здесь и принимает
    /// те же 0..255.
    /// </summary>
    public static Color Argb(int a, int r, int g, int b)
        => new Color(r / 255f, g / 255f, b / 255f, a / 255f);

    /// <summary>Непрозрачный цвет из трёх байтов - как Color.FromArgb(r, g, b).</summary>
    public static Color Argb(int r, int g, int b) => Rgb(r, g, b);

    /// <summary>Байты 0..255 в один Godot.Color.</summary>
    public static Color RgbA(int r, int g, int b, int a)
        => new Color(r / 255f, g / 255f, b / 255f, a / 255f);

    // --- Граница с движком. Дальше в логике Godot.Vector2 не появляется.

    /// <summary>
    /// Равномерный масштаб интерфейса под окно.
    ///
    /// Раньше в семи экранах масштаб считался поосям независимо:
    /// <c>window / (960, 540)</c>. При пропорциях 16:9 обе оси дают одно
    /// и то же значение, и разницы не видно. Но стоит открыть окно в
    /// другом соотношении - и интерфейс растягивается: в окне 800x750
    /// это 0,833 по горизонтали и 1,389 по вертикали, то есть
    /// вертикально в 1,7 раза. Текст вытягивался, кружки и полосы
    /// становились овалами.
    ///
    /// Берётся меньшая из двух осей, и интерфейс вписывается в окно
    /// с полями, а не тянется. Цена - пустое поле по краю окна.
    ///
    /// При 16:9 поведение не меняется ни на пиксель: обе оси дают
    /// одно значение, и минимум равен ему же.
    /// </summary>
    public static float UniformUiScale(float windowW, float windowH, float designW = 960f, float designH = 540f)
    {
        float byWidth = designW > 0f ? windowW / designW : 1f;
        float byHeight = designH > 0f ? windowH / designH : 1f;

        return MathF.Min(byWidth, byHeight);
    }

    public static Godot.Vector2 ToGodot(Vector2 v) => new(v.X, v.Y);

    public static Vector2 FromGodot(Godot.Vector2 v) => new(v.X, v.Y);

    public static Vector2 FromGodot(Godot.Vector2I v) => new(v.X, v.Y);
}