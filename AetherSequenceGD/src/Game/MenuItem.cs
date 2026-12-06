#nullable enable
using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Core;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Один пункт меню.
///
/// Вынесен в отдельный класс потому, что пункт бывает трёх видов и у
/// всех трёх разный набор полей: у кнопки есть только подпись, у
/// переключателя ещё и варианты, у ползунка - текущее значение.
/// Если держать всё в структуре меню, каждое поле пришлось бы
/// проверять на «а задано ли», и ошибка была бы не компиляционной.
/// </summary>
internal sealed class MenuItem
{
    private enum Kind
    {
        Action,
        Choice,
        Slider,
    }

    private readonly Kind _kind;

    private readonly string[] _labels = Array.Empty<string>();

    public MenuItem(string label, Action action, bool enabled = true)
    {
        _kind = Kind.Action;
        Label = label;
        Action = action;
        Enabled = enabled;
    }

    /// <summary>
    /// Переключатель между вариантами.
    ///
    /// Отдельный вид, а не действие с замыканием: значение должно
    /// показываться справа от подписи и обновляться сразу, а не
    /// перерисовывать весь список заново.
    /// </summary>
    public MenuItem(string label, string[] labels, int selected, Action<int> onChange)
    {
        _kind = Kind.Choice;
     Label = label;
        _labels = labels;
        Selected = selected;
        OnChange = onChange;
        Enabled = true;
    }

    /// <summary>
    /// Ползунок в диапазоне 0..1: так хранятся громкости.
    ///
    /// Значение в долях единицы, а на экране процент: игроку «0.75»
    /// ничего не говорит, а «75%» читается сразу.
    /// </summary>
    public MenuItem(string label, float value, Action<float> onChange)
        : this(label, value, 0f, 1f, 0.1f, onChange)
    {
    }

    /// <summary>
    /// Ползунок в произвольном диапазоне.
    ///
    /// Громкости живут в 0..1, а радиус захвата, масштаб интерфейса и
    /// интервал автовыстрела - в градусах, долях и миллисекундах. Раньше
    /// для них тоже брался диапазон 0..1, и значение молча ломалось:
    /// 12 градусов превращались в «100%» ползунка, то есть в 45, а
    /// масштаб 1.0 показывался как 100% и тут же применялся как 1.4.
    /// Шаг у таких ползунков тоже не 0.1, а собственный: у градусов
    /// один шаг - это один градус, а не 4.5.
    /// </summary>
    public MenuItem(string label, float value, float min, float max, float step,
        Action<float> onChange, Func<float, string>? format = null)
    {
   _kind = Kind.Slider;
        Label = label;
        Min = min;
        Max = max;
     Step = step;
        _format = format;
        Value = Math.Clamp(value, min, max);
        OnChangeFloat = onChange;
        Enabled = true;
    }

    /// <summary>Нижняя граница ползунка.</summary>
    private float Min { get; }

    /// <summary>Верхняя граница ползунка.</summary>
    private float Max { get; }

    /// <summary>Шаг ползунка.</summary>
    private float Step { get; }

    /// <summary>Как показать значение; без него - процент.</summary>
    private readonly Func<float, string>? _format;


    public string Label { get; }

 public Action? Action { get; }

    /// <summary>Смена варианта у переключателя.</summary>
    public Action<int>? OnChange { get; }

    /// <summary>Смена значения у ползунка.</summary>
    public Action<float>? OnChangeFloat { get; }

    public bool Enabled { get; set; }

    public int Selected { get; private set; }

    public float Value { get; private set; }

    public bool IsSlider => _kind == Kind.Slider;

/// <summary>
/// Есть ли у пункта изменяемое значение.
///
/// Отличается от <see cref="IsSlider"/>: переключатель значения тоже
/// имеет, но это не ползунок.
/// </summary>
public bool IsValue => _kind is Kind.Choice or Kind.Slider;

    /// <summary>
    /// Подпись значения для правой колонки.
    ///
    /// Для громкостей это процент: в долях единицы игрок ничего не
    /// видит, а «70%» читается сразу. У ползунков со своим диапазоном
    /// процент бессмыслен - из 12 градусов получалось бы «1200%», -
    /// поэтому они либо передают свою подпись, либо показывают просто
    /// число. Числом по умолчанию становится и любой новый ползунок
    /// с диапазоном: забыть подпись нельзя, испортить вывод нельзя.
    /// </summary>
    public string ValueText => _kind switch
    {
        Kind.Choice => _labels[Math.Clamp(Selected, 0, _labels.Length - 1)],
Kind.Slider => _format is not null
  ? _format(Value)
      : UnitRange
     ? $"{MathF.Round(Value * 100f)}%"
 : $"{MathF.Round(Value)}",
        _ => string.Empty,
    };

    /// <summary>Диапазон 0..1 - доли, и для них процент уместен.</summary>
    private bool UnitRange => Min == 0f && Max == 1f;

    /// <summary>Сдвинуть переключатель или ползунок. Клавиши вверх-вниз.</summary>
    public void Shift(int direction)
    {
        switch (_kind)
      {
            case Kind.Choice:
   {
        int count = _labels.Length;
   Selected = (Selected + direction + count) % count;
   OnChange?.Invoke(Selected);
    break;
      }

            case Kind.Slider:
            {
   // Шаг задаёт сам пункт: у громкости это 0.1, у градусов - 1, у
          // миллисекунд - 5. Мышиного сдвига в меню нет, и общий шаг
    // либо был слишком мелким, либо слишком крупным для своего
    // диапазона.
       Value = Math.Clamp(Value + direction * Step, Min, Max);
     OnChangeFloat?.Invoke(Value);
   break;
        }
        }
    }

    /// <summary>
    /// Нажать пункт.
    ///
    /// Возвращает false, если пункт выключен: чтобы по нему нельзя было
    /// провалиться в действие, которое уже не имеет смысла.
    /// </summary>
    public bool Activate()
    {
   if (!Enabled) return false;
        Action?.Invoke();
        return true;
    }
}