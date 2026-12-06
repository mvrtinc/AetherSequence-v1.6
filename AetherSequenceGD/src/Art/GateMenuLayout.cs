using System;
using Godot;

namespace AetherSequence.Art;

/// <summary>
/// Раскладка экрана ворот меню: чистая геометрия без узлов и состояния.
///
/// Все прямоугольники заданы в «дизайнерских» координатах 960×540 — тех же,
/// в которых рисуется интерфейс. Один и тот же <see cref="Scale"/> применяется
/// и к отрисовке, и к попаданию клика: если считать их разными числами,
/// выстрел по кнопке уедет от нарисованной кнопки ровно на разницу округлений.
/// Поэтому масштаб считается в одном месте, а клик сначала переводится в
/// дизайн-пространство (<see cref="ToDesign"/>), и только потом ищет элемент.
/// </summary>
internal static class GateMenuLayout
{
    /// <summary>Размер, для которого расставлены все прямоугольники.</summary>
    public static readonly Vector2 DesignSize = new(960, 540);

    /// <summary>Заголовок: широкая полоса сверху, под неё ничего не заходит.</summary>
    public static readonly Rect2 Title = new(20, 0, 390, 155);

    /// <summary>Ноги героя у нижней кромки: точка привязки рисунка, не кликабельна.</summary>
    public static readonly Vector2 HeroFoot = new(540, 484);

    /// <summary>Строго три кнопки: 0..2, шаг 58 по вертикали.</summary>
    public static Rect2 Button(int index)
    {
        if (index < 0 || index > 2)
            throw new ArgumentOutOfRangeException(nameof(index), index, "ожидается индекс 0..2");

        return new Rect2(44, 176 + index * 58, 304, 48);
    }

    /// <summary>Портреты трёх классов: колонка под кнопками, шаг 118 по горизонтали.</summary>
    public static Rect2 Portrait(int index)
    {
        if (index < 0 || index > 2)
            throw new ArgumentOutOfRangeException(nameof(index), index, "ожидается индекс 0..2");

        return new Rect2(28 + index * 118, 370, 108, 124);
    }

    /// <summary>
    /// Общий множитель для рисования и для клика.
    ///
    /// Окно не обязано быть 16:9, поэтому берётся меньший из отношений —
    /// так картинка целиком помещается в экран (letterbox), а не рвётся.
    /// Размеры обязаны быть положительными и конечными: нулевой или
    /// NaN-экран сделал бы масштаб нулевым, а деление в <see cref="ToDesign"/> — бесконечным.
    /// </summary>
    public static float Scale(Vector2 viewport)
    {
        if (!IsUsable(viewport.X) || !IsUsable(viewport.Y))
            throw new ArgumentOutOfRangeException(
                nameof(viewport), viewport, "размер окна должен быть положительным и конечным");

        return Math.Min(viewport.X / DesignSize.X, viewport.Y / DesignSize.Y);
    }

    /// <summary>Левый верхний угол дизайн-пространства на экране (центрирование).</summary>
    public static Vector2 Origin(Vector2 viewport) =>
        (viewport - DesignSize * Scale(viewport)) / 2f;

    /// <summary>
    /// Точка экрана → точка в дизайне 960×540.
    ///
    /// Ровно тот же Scale, что у отрисовки: клик проверяется там же,
    /// где нарисовано, иначе попадание смещалось бы при нестандартном окне.
    /// </summary>
    public static Vector2 ToDesign(Vector2 point, Vector2 viewport) =>
        (point - Origin(viewport)) / Scale(viewport);

    /// <summary>Индекс нажатой кнопки в дизайн-координатах или −1, если мимо.</summary>
    public static int HitButton(Vector2 designPoint)
    {
        for (int i = 0; i <= 2; i++)
            if (Button(i).HasPoint(designPoint))
                return i;

        return -1;
    }

    /// <summary>Индекс нажатого портрета в дизайн-координатах или −1, если мимо.</summary>
    public static int HitPortrait(Vector2 designPoint)
    {
        for (int i = 0; i <= 2; i++)
            if (Portrait(i).HasPoint(designPoint))
                return i;

        return -1;
    }

    /// <summary>
    /// Пригоден ли размер для масштаба: больше нуля и не NaN/∞.
    ///
    /// Пары прямоугольников друг с другом не пересекаются: кнопки живут
    /// в полосе y=176..340, портреты — в y=370..494, поэтому конфликт
    /// «два элемента в одной точке» исключён и порядок перебора не важен.
    /// </summary>
    private static bool IsUsable(float value) => value > 0f && float.IsFinite(value);
}
