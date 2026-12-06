using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using Color = Godot.Color;


/// <summary>
/// Форма выстрела. Задаёт, чем летит стрела и как она попадает.
/// Отдельные значения от <see cref="SpellKind"/> нужны там, где поведение
/// стрелы принципиально отличается от магического снаряда.
/// </summary>
internal enum ArrowForm
{
    /// <summary>Одиночный болт без бонуса.</summary>
    Single,

    /// <summary>Пробивает несколько целей насквозь.</summary>
    Pierce,

    /// <summary>Очень быстрый и дальний, бонус за дистанцию.</summary>
    Sniper,

    /// <summary>Несколько стрел веером, разброс умеренный.</summary>
    Volley,

    /// <summary>Широкий веер, стрелы уходят в стороны.</summary>
    Fan,

    /// <summary>Много быстрых телеграфов один за другим.</summary>
    Rain,

    /// <summary>Телеграф на земле, который не бьёт своего хозяина.</summary>
    Trap,

    /// <summary>Зона, тикающая уроном и удерживающая врагов.</summary>
    Field,

    /// <summary>Болт, оставляющий после себя источник света.</summary>
    Beacon,

    /// <summary>После попадания стрела перескакивает на другую цель.</summary>
    Chain,

    /// <summary>Дуга вокруг цели вместо прямой траектории.</summary>
    Curve,

    /// <summary>Отскакивает от стен заданное число раз.</summary>
    Bounce,

    /// <summary>Пробивает всё насквозь, урон сносится с задержкой.</summary>
    Phantom,
}

/// <summary>
/// Какому файлу стрелы соответствует форма приёма.
///
/// Всего файлов нарисовано пятнадцать, а форм приёмов четырнадцать,
/// и они не совпадают один в один: например, стрелы-ловушки и
/// телеграфы вообще не летят, поэтому своей картинки не имеют и
/// рисуются эффектом на земле.
///
/// Расстановка сделана по тому, что стрелка должна читаться по
/// силуэту: пробивающая - острее, снайперская - тоньше, тяжёлая -
/// толще. Смысл приёма игрок обязан угадывать за долю секунды, пока
/// стрела ещё в воздухе.
/// </summary>
internal static class ArrowArt
{
    public static string ForForm(ArrowForm form) => form switch
    {
        ArrowForm.Pierce => "piercing",
        ArrowForm.Sniper => "sniper",
        ArrowForm.Chain => "homing",
        ArrowForm.Curve => "ghost",
        ArrowForm.Bounce => "slow",
        ArrowForm.Phantom => "ghost",
        ArrowForm.Trap => "trap",
        ArrowForm.Beacon => "trap",
        _ => "normal",
    };

    /// <summary>
    /// Вид стрелы по форме и по стихии.
    ///
    /// Сначала проверяются особые формы: у них своя картинка, и
    /// стихия её не перебивает. Иначе берётся цвет руны - так
    /// «красная стрела» однозначно читается как огонь.
    /// </summary>
    public static string Name(ArrowForm form, Element element, bool explosive)
    {
        string special = ForForm(form);

        if (special is "piercing" or "sniper" or "homing") return special;

        // Ловушка и маяк оставляют след на земле, а не летят: им
        // стрела не нужна.
        if (form is ArrowForm.Trap or ArrowForm.Beacon or ArrowForm.Field or ArrowForm.Rain)
            return string.Empty;

        if (explosive) return "explosive";

        return Elements.FileTag(element);
    }
}

/// <summary>
/// Один приём колчана. Приём отвечает ТОЛЬКО за форму выстрела:
/// сколько стрел, как быстро, как далеко, сколько стоит натяжения.
///
/// Свойства стрелы задаёт руна, силу выстрела - зарядка лука.
/// Благодаря этому таблица остаётся маленькой: 18 приёмов на все
/// сочетания приём x руна x уровень, а не 18 x 6 x 4 описаний.
///
/// Перенесено из старой версии без правок.
/// </summary>
internal sealed class TechniqueDef
{
    public required string Name { get; init; }

    public required string Desc { get; init; }

    /// <summary>Форма выстрела: как именно летит и попадает стрела.</summary>
    public required ArrowForm Form { get; init; }

    /// <summary>Базовый урон одной стрелы, до руны, зарядки и фокуса.</summary>
    public float Damage { get; init; }

    /// <summary>Скорость полёта, px/с.</summary>
    public float Speed { get; init; } = 300f;

    /// <summary>Сколько стрел за выстрел.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Разброс веера, радианы.</summary>
    public float Spread { get; init; }

    /// <summary>Пробитие целей одной стрелой.</summary>
    public int Pierce { get; init; }

    /// <summary>Время жизни стрелы, сек.</summary>
    public float Life { get; init; } = 1.6f;

    /// <summary>Стоимость выстрела в натяжении, базовая.</summary>
    public float TensionCost { get; init; } = 8f;

    /// <summary>Дистанция, начиная с которой работает <see cref="RangeBonus"/>.</summary>
    public float MinRange { get; init; }

    /// <summary>Дальность, на которой бонус максимален.</summary>
    public float MaxRange { get; init; } = 220f;

    /// <summary>Насколько урон растёт на <see cref="MaxRange"/>, доля.</summary>
    public float RangeBonus { get; init; }

    /// <summary>Радиус зоны для Trap, Field и Rain.</summary>
    public float Radius { get; init; }

    /// <summary>Насколько широко раскидываются точки дождя вокруг стрелка, px.</summary>
    public float Scatter { get; init; } = 84f;

    /// <summary>Задержка между телеграфами Rain, сек.</summary>
    public float Delay { get; init; } = 0.08f;

    /// <summary>Множитель урона на высшей руне приёма.</summary>
    public float TierBonus { get; init; } = 1f;

    /// <summary>
    /// Сила отбрасывания, свойственная самому приёму. Руна добавляет своё
    /// поверх, поэтому приём «ОТБРОС» бьёт сильнее просто потому, что он
    /// про отбрасывание, а не из-за высокого уровня руны.
    /// </summary>
    public float Knockback { get; init; }

    /// <summary>Замедление, свойственное приёму.</summary>
    public float Slow { get; init; }
}

/// <summary>Пул приёмов. Игрок экипирует любые три, все открыты сразу.</summary>
internal static class TechniqueSet
{
    public const int Count = 18;

    /// <summary>Стартовый колчан: пробой, залп и одиночная.</summary>
    public static readonly int[] DefaultQuiver = { 1, 3, 0 };

    private static readonly TechniqueDef[] Defs =
    {
        // 0 - быстрый выстрел
        new()
        {
            Name = "БЫСТРЫЙ", Desc = "Один точный выстрел, минимальное натяжение",
            Form = ArrowForm.Single, Damage = 7f, Speed = 340f, TensionCost = 5f,
            MaxRange = 180f, RangeBonus = 0.05f,
        },
        // 1 - пробой
        new()
        {
            Name = "ПРОБОЙ", Desc = "Пробивает нескольких врагов насквозь",
            Form = ArrowForm.Pierce, Damage = 12f, Speed = 300f, Pierce = 3,
            TensionCost = 8f, MaxRange = 240f, RangeBonus = 0.05f,
        },
        // 2 - снайперский
        new()
        {
            Name = "СНАЙПЕР", Desc = "Очень быстрая и дальняя, сильнее вдали",
            Form = ArrowForm.Sniper, Damage = 26f, Speed = 520f, Life = 1.3f,
            TensionCost = 12f, MinRange = 90f, MaxRange = 300f, RangeBonus = 0.45f,
        },
        // 3 - залп
        new()
        {
            Name = "ЗАЛП", Desc = "Три стрелы веером",
            Form = ArrowForm.Volley, Damage = 8f, Speed = 320f, Count = 3, Spread = 0.22f,
            TensionCost = 12f, MaxRange = 200f,
        },
        // 4 - веер
        new()
        {
            Name = "ВЕЕР", Desc = "Пять стрел широким веером",
            Form = ArrowForm.Fan, Damage = 6f, Speed = 300f, Count = 5, Spread = 0.75f,
            TensionCost = 14f, MaxRange = 180f,
        },
        // 5 - град стрел
        new()
        {
            Name = "ГРАД", Desc = "Много быстрых падений одно за другим",
            Form = ArrowForm.Rain, Damage = 4f, Count = 12, Radius = 13f, Delay = 0.06f,
            TensionCost = 22f, Scatter = 96f,
        },
        // 6 - связывающая
        new()
        {
            Name = "СВЯЗЬ", Desc = "Оставляет вязкий след, замедляет",
            Form = ArrowForm.Single, Damage = 9f, Speed = 280f, TensionCost = 8f, Slow = 0.25f,
            MaxRange = 200f,
        },
        // 7 - ловушка
        new()
        {
            Name = "ЛОВУШКА", Desc = "Зона на земле, которая не бьёт вас",
            Form = ArrowForm.Trap, Damage = 16f, Speed = 300f, Radius = 30f,
            TensionCost = 10f,
        },
        // 8 - отбрасывающая
        new()
        {
            Name = "ОТБРОС", Desc = "Сильный толчок, отбрасывает врагов",
            Form = ArrowForm.Single, Damage = 10f, Speed = 330f, TensionCost = 7f,
            Knockback = 220f, MaxRange = 190f,
        },
        // 9 - замедляющая
        new()
        {
            Name = "ТОРМОЗ", Desc = "Сильное замедление цели",
            Form = ArrowForm.Single, Damage = 8f, Speed = 300f, TensionCost = 6f, Slow = 0.2f,
            MaxRange = 210f,
        },
        // 10 - световой маяк
        new()
        {
            Name = "МАЯК", Desc = "Оставляет источник света в точке падения",
            Form = ArrowForm.Beacon, Damage = 7f, Speed = 340f, TensionCost = 10f,
            MaxRange = 260f,
        },
        // 11 - взрывная
        new()
        {
            Name = "ВЗРЫВ", Desc = "Взрывается при попадании",
            Form = ArrowForm.Single, Damage = 13f, Speed = 300f, TensionCost = 11f,
            MaxRange = 200f, Radius = 34f,
        },
        // 12 - самонаводящаяся
        new()
        {
            Name = "ИСКАТЕЛЬ", Desc = "Сама находит ближайшего врага",
            Form = ArrowForm.Chain, Damage = 11f, Speed = 260f, TensionCost = 9f,
            MaxRange = 240f,
        },
        // 13 - призрачная
        new()
        {
            Name = "ПРИЗРАК", Desc = "Проходит сквозь всех, урон с задержкой",
            Form = ArrowForm.Phantom, Damage = 15f, Speed = 350f, Pierce = 99,
            TensionCost = 13f, MaxRange = 220f,
        },
        // 14 - эфирный залп
        new()
        {
            Name = "ЭФИРНЫЙ ЗАЛП", Desc = "Семь стрел залпом",
            Form = ArrowForm.Volley, Damage = 10f, Speed = 360f, Count = 7, Spread = 0.5f,
            TensionCost = 26f, MaxRange = 220f, TierBonus = 1.25f,
        },
        // 15 - разлом
        new()
        {
            Name = "РАЗЛОМ", Desc = "Втягивает врагов в точку попадания",
            Form = ArrowForm.Field, Damage = 20f, Speed = 280f, Radius = 42f,
            TensionCost = 24f,
        },
        // 16 - дождь стрел
        new()
        {
            Name = "ДОЖДЬ", Desc = "Пять крупных падений, оставляют следы",
            Form = ArrowForm.Rain, Damage = 14f, Count = 5, Radius = 22f, Delay = 0.22f,
            TensionCost = 20f, Scatter = 84f,
        },
        // 17 - абсолютный выстрел
        new()
        {
            Name = "АБСОЛЮТ", Desc = "Пробивает всех и взрывается, руна на два уровня выше",
            Form = ArrowForm.Phantom, Damage = 55f, Speed = 300f, Pierce = 99,
            TensionCost = 34f, Radius = 48f, MaxRange = 320f, RangeBonus = 0.25f,
        },
    };

    public static TechniqueDef Get(int index) => Defs[Math.Clamp(index, 0, Defs.Length - 1)];

    public static string Name(int index) => Get(index).Name;

    public static bool Exists(int index) => index >= 0 && index < Defs.Length;

    // Индексы приёмов, которые правят карты-модификаторы ECHOES.
    //
    // Нужны цифры, а не имена: сравнение строки «ЗАЛП» сломалось бы молча
    // при переименовании, а несуществующий индекс не сломается никогда -
    // Get зажмёт его в границы, и карта перестанет работать тихо. Поэтому
    // индексы заданы здесь, рядом с таблицей, где они и числятся.
    public const int QuickIndex = 0;
    public const int PierceIndex = 1;
    public const int VolleyIndex = 3;

    /// <summary>Выпущен ли этот приём? Сравнение по ссылке: Defs создаётся один раз.</summary>
    public static bool Is(TechniqueDef tech, int index) => ReferenceEquals(tech, Get(index));

    /// <summary>Три приёма стартового колчана, если игрок ничего не выбрал.</summary>
    public static void FillDefaults(List<int> target)
    {
        while (target.Count < 3) target.Add(0);
        for (int i = 0; i < 3; i++)
        {
            if (!Exists(target[i])) target[i] = DefaultQuiver[i];
        }
    }

    /// <summary>
    /// Приём ставит объект на землю, а не летит сам.
    ///
    /// Вынесено отдельно, потому что такие приёмы портируют носитель
    /// с нулевым уроном, и проверять это приходится в трёх местах.
    /// </summary>
    public static bool IsZone(ArrowForm form) => form is ArrowForm.Trap or ArrowForm.Field;

/// <summary>
 /// Цвет приёма в интерфейсе колчана.
 ///
 /// Там, где цвет совпадает с цветом стихии, берётся палитра из
 /// <see cref="Elements"/>: таблицы расходились, и правка одного
 /// цвета разъезжалась с двумя другими - без единого сообщения
 /// компилятора. Свои, не стихийные цвета остаются числами.
 /// </summary>
    public static Color Tint(int index) => Get(index).Form switch
  {
        ArrowForm.Rain => GameMath.Rgb(255, 176, 92),
      ArrowForm.Field => Elements.Color(Element.Dark),
        ArrowForm.Trap => GameMath.Rgb(120, 220, 180),
        ArrowForm.Beacon => Elements.Color(Element.Light),
ArrowForm.Chain => GameMath.Rgb(150, 110, 255),
        _ => Elements.Color(Element.Wind),
    };
}
