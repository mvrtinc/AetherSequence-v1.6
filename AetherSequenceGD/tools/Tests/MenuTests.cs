using AetherSequence.Game;

namespace AetherSequence.Tests;

/// <summary>
/// Проверки пунктов меню.
///
/// Класс добавлен после того, как экран настроек стал нечитаемым, а
/// вместе с ним всплыли две ошибки одного рода: список не помещался в
/// экран, и ползунки показывали не те значения, которые применяли.
/// Диапазоны и шаг - это логика, и она проверяется здесь без движка.
/// </summary>
internal static class MenuTests
{
    public static void Run()
    {
        Check.Group("меню: ползунки");

        SliderKeepsItsRange();
        SliderUsesItsOwnStep();
        SliderClampsAtEdges();
        SliderFormatsItsOwnValue();

        Check.Group("меню: переключатели");

        ChoiceWrapsAround();
        ActionWithoutValueStaysSilent();
    }

    /// <summary>
    /// Ползунок хранит значение в своём диапазоне, а не в 0..1.
    ///
    /// Именно из-за этого 12 градусов захвата показывались как «100%»:
    /// значение 12 зажималось в единицу, а 100% ползунка - это уже 45.
    /// </summary>
    private static void SliderKeepsItsRange()
    {
 float captured = -1f;
        MenuItem degrees = new("РАДИУС ЗАХВАТА", 12f, 0f, 45f, 1f, v => captured = v,
  v => $"{MathF.Round(v)}°");

        Check.That("градусы не срезаются в 0..1", Check.Near(degrees.Value, 12f),
            $"значение={degrees.Value}");
        Check.That("градусы показываются своими градусами", degrees.ValueText == "12°",
            $"вывод='{degrees.ValueText}'");

        degrees.Shift(1);
        Check.That("шаг вправо - плюс градус", Check.Near(degrees.Value, 13f),
            $"значение={degrees.Value}");
        Check.That("обработчик получил градусы, а не долю", Check.Near(captured, 13f),
            $"передано={captured}");

        degrees.Shift(-1);
        degrees.Shift(-1);
        Check.That("шаг влево - минус градус", Check.Near(degrees.Value, 11f),
            $"значение={degrees.Value}");
    }

    /// <summary>
    /// Шаг задаёт сам пункт, а не общее 0.1.
    ///
    /// У миллисекунд общий шаг давал бы 0.1 мс - неразличимые значения,
    /// а у градусов 4.5 - список перескакивал через половину шкалы.
    /// </summary>
    private static void SliderUsesItsOwnStep()
    {
        MenuItem interval = new("ИНТЕРВАЛ", 100f, 5f, 200f, 5f, _ => { });
        interval.Shift(1);
        Check.That("интервал шагает на 5 мс", Check.Near(interval.Value, 105f),
            $"значение={interval.Value}");

        MenuItem ui = new("МАСШТАБ", 1f, 0.8f, 1.4f, 0.05f, _ => { });
        ui.Shift(1);
        Check.That("масштаб шагает на 0.05", Check.Near(ui.Value, 1.05f),
            $"значение={ui.Value}");
    }

    /// <summary>
    /// Границы диапазона не пропускаются.
    ///
    /// Без этого ползунок уходил за пределы: масштаб интерфейса
    /// ползком на 1.4 превращался в 2.8 и разъезжался за экран.
    /// </summary>
    private static void SliderClampsAtEdges()
    {
        MenuItem ui = new("МАСШТАБ", 1.4f, 0.8f, 1.4f, 0.05f, _ => { });
        ui.Shift(1);
        ui.Shift(1);
        Check.That("сверху не выходит за максимум", Check.Near(ui.Value, 1.4f),
            $"значение={ui.Value}");

        for (int i = 0; i < 40; i++) ui.Shift(-1);
        Check.That("снизу не выходит за минимум", Check.Near(ui.Value, 0.8f),
            $"значение={ui.Value}");

        MenuItem outOfRange = new("МАСШТАБ", 9f, 0.8f, 1.4f, 0.05f, _ => { });
        Check.That("значение извне диапазона зажимается при создании",
            Check.Near(outOfRange.Value, 1.4f), $"значение={outOfRange.Value}");

        MenuItem under = new("РАДИУС", -30f, 0f, 45f, 1f, _ => { });
        Check.That("отрицательное значение зажимается в ноль",
      Check.Near(under.Value, 0f), $"значение={under.Value}");
    }

    /// <summary>
    /// У ползунка со своим диапазоном процент бессмыслен.
    ///
    /// Громкость остаётся в процентах, а интервал автовыстрела
    /// показывается в миллисекундах, иначе «22 МС» читалось бы
    /// как «22%». Ползунок без своей подписи показывает просто
    /// число: 12 градусов как «1200%» выглядели бы как ошибка.
    /// </summary>
    private static void SliderFormatsItsOwnValue()
    {
        MenuItem volume = new("ГРОМКОСТЬ", 0.75f, _ => { });
        Check.That("громкость остаётся в процентах", volume.ValueText == "75%",
            $"вывод='{volume.ValueText}'");

        MenuItem ms = new("ИНТЕРВАЛ", 22f, 5f, 200f, 5f, _ => { }, v => $"{MathF.Round(v)} МС");
        Check.That("интервал показан в миллисекундах", ms.ValueText == "22 МС",
            $"вывод='{ms.ValueText}'");

        MenuItem bare = new("РАДИУС", 12f, 0f, 45f, 1f, _ => { });
        Check.That("ползунок без подписи не печатает процент", bare.ValueText == "12",
            $"вывод='{bare.ValueText}'");

        MenuItem scale = new("МАСШТАБ", 1.4f, 0.8f, 1.4f, 0.05f, _ => { },
    v => $"{MathF.Round(v * 100f)}%");
        Check.That("масштаб с подписью остаётся в процентах", scale.ValueText == "140%",
     $"вывод='{scale.ValueText}'");
    }

    /// <summary>Переключатель по кругу: два варианта, стрелка меняет на другой.</summary>
    private static void ChoiceWrapsAround()
    {
        int index = -1;
        MenuItem toggle = new("МИНИКАРТА", new[] { "ВКЛ", "ВЫКЛ" }, 0, i => index = i);

        Check.That("переключатель показывает выбранный вариант",
    toggle.ValueText == "ВКЛ", $"вывод='{toggle.ValueText}'");

        toggle.Shift(1);
        Check.That("вправо листает вперёд", toggle.ValueText == "ВЫКЛ",
            $"вывод='{toggle.ValueText}'");

        toggle.Shift(1);
Check.That("с последнего варианта переходим на первый",
    toggle.ValueText == "ВКЛ", $"вывод='{toggle.ValueText}'");
   Check.That("обработчик получил индекс", index == 0, $"индекс={index}");

        toggle.Shift(-1);
        Check.That("лево листает назад", toggle.ValueText == "ВЫКЛ",
 $"вывод='{toggle.ValueText}'");
    }

    /// <summary>
    /// У пункта-действия нет значения: правая колонка должна быть пустой.
    ///
    /// Иначе в списке настроек у «НАЗАД» и «КЛАВИШИ» появлялось
    /// значение, хотя стрелки у них ничего не меняют.
    /// </summary>
    private static void ActionWithoutValueStaysSilent()
    {
        bool ran = false;
        MenuItem action = new("НАЗАД", () => ran = true);

        Check.That("у действия нет значения", action.ValueText.Length == 0,
         $"вывод='{action.ValueText}'");
        Check.That("действие не считается значением", !action.IsValue);

        action.Activate();
        Check.That("действие выполняется", ran);
    }
}
