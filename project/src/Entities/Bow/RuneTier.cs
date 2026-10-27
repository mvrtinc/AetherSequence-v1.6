using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using Color = Godot.Color;


// Точечное включение nullable: см. PlayerLogic. Здесь null означает
// «стрелок ещё не известен» у следа и зоны, и без проверки это легко
// принять за ошибку порядка вызовов.
#nullable enable

/// <summary>Что стрела оставляет на земле в точке попадания.</summary>
internal enum MarkKind
{
    None,
    Fire,
    Water,
    Shadow,
    Light,
}

/// <summary>
/// Свойства стрелы на одном уровне одной руны. Приём задаёт форму,
/// эта структура - что стрела делает.
///
/// Все 24 записи (6 рун по 4 уровня) описывают 24 разницы между
/// "огненная стрела" и "огненный залп с горящим следом". Уровень растёт
/// числом нажатий руны подряд: F, FF, FFF, FFFF.
///
/// Перенесено из старой версии без правок: это баланс, и переписывать его
/// здесь значило бы переписать игру заново.
/// </summary>
internal sealed class RuneTier
{
    public float DamageMul { get; init; } = 1f;
    public float SpeedAdd { get; init; }
    public int Pierce { get; init; }
    public float Explode { get; init; }
    public float Slow { get; init; }
    public float Stun { get; init; }
    public float Knockback { get; init; }
    public float Pull { get; init; }
    public float Homing { get; init; }
    public int Chain { get; init; }
    public int Bounce { get; init; }
    public float Curve { get; init; }

    /// <summary>Что остаётся на земле в точке попадания.</summary>
    public MarkKind Drop { get; init; }

    public float MarkRadius { get; init; }
    public float MarkLife { get; init; }
    public float MarkDps { get; init; }

    /// <summary>Радиус света от стрелы, px. 0 - не светит в полёте.</summary>
    public float LightRadius { get; init; }

    public float LightLife { get; init; }

    /// <summary>Множитель цены натяжения за уровень руны.</summary>
    public float CostMul { get; init; } = 1f;

    /// <summary>
    /// Раскрывает ли руна туман войны. Это не <see cref="Drop"/>:
    /// след может жечь и при этом не светить.
    /// </summary>
    public bool Reveals => Drop == MarkKind.Light || LightRadius > 0f;
}

/// <summary>
/// Шесть рун стрелка по четыре уровня. Порядок рун тот же, что у мага,
/// поэтому цифры 1-6 нажимаются одинаково и переключение между классами
/// ничего не стоит.
/// </summary>
internal static class RuneTiers
{
    /// <summary>Максимальный уровень руны: четыре нажатия подряд.</summary>
    public const int MaxLevel = 4;

    // Огонь: взрыв и горящий след
    private static readonly RuneTier[] Fire =
    {
        new() { DamageMul = 1.00f, Drop = MarkKind.Fire, MarkRadius = 16f, MarkLife = 2.0f, MarkDps = 5f },
        new() { DamageMul = 1.15f, Explode = 28f, Drop = MarkKind.Fire, MarkRadius = 20f, MarkLife = 3.0f, MarkDps = 7f, CostMul = 1.2f },
        new() { DamageMul = 1.35f, Explode = 42f, Drop = MarkKind.Fire, MarkRadius = 26f, MarkLife = 4.0f, MarkDps = 10f, Knockback = 120f, CostMul = 1.45f },
        new() { DamageMul = 1.60f, Explode = 44f, Drop = MarkKind.Fire, MarkRadius = 34f, MarkLife = 6.0f, MarkDps = 14f, Pierce = 2, CostMul = 1.8f },
    };

    // Земля: масса, пробитие, оглушение
    private static readonly RuneTier[] Earth =
    {
        new() { DamageMul = 1.10f, Knockback = 90f },
        new() { DamageMul = 1.20f, Pierce = 2, Knockback = 120f, CostMul = 1.2f },
        new() { DamageMul = 1.35f, Pierce = 2, Stun = 0.6f, Knockback = 140f, CostMul = 1.45f },
        new() { DamageMul = 1.55f, Pierce = 4, Stun = 1.2f, Knockback = 220f, CostMul = 1.8f },
    };

    // Вода: контроль пространства
    private static readonly RuneTier[] Water =
    {
        new() { DamageMul = 0.95f, Slow = 0.35f },
        new() { DamageMul = 1.05f, Slow = 0.45f, Drop = MarkKind.Water, MarkRadius = 22f, MarkLife = 3.0f, MarkDps = 4f, CostMul = 1.2f },
        new() { DamageMul = 1.20f, Slow = 0.55f, Drop = MarkKind.Water, MarkRadius = 32f, MarkLife = 6.0f, MarkDps = 7f, CostMul = 1.45f },
        new() { DamageMul = 1.45f, Slow = 0.60f, Knockback = 260f, Drop = MarkKind.Water, MarkRadius = 34f, MarkLife = 5.0f, MarkDps = 8f, CostMul = 1.8f },
    };

    // Ветер: траектория и скорость
    private static readonly RuneTier[] Wind =
    {
        new() { DamageMul = 0.90f, SpeedAdd = 60f },
        new() { DamageMul = 0.95f, SpeedAdd = 80f, Homing = 1.6f, CostMul = 1.2f },
        new() { DamageMul = 1.05f, SpeedAdd = 60f, Bounce = 2, CostMul = 1.45f },
        new() { DamageMul = 1.20f, SpeedAdd = 40f, Curve = 3.4f, Bounce = 3, CostMul = 1.8f },
    };

    // Свет: освещение и раскрытие тумана войны.
    //
    // У света есть и Drop, и LightRadius, и это не дублирование: след -
    // это то, что остаётся на земле и светит, а LightRadius - это ещё и
    // ореол самой стрелы в полёте. Без Drop свет просто подсвечивал бы
    // полёт и не оставил бы маяка, ради которого его и берут.
    private static readonly RuneTier[] Light =
    {
        new() { DamageMul = 1.00f, LightRadius = 30f, LightLife = 2.0f, Drop = MarkKind.Light, MarkRadius = 14f, MarkLife = 3.0f },
        new() { DamageMul = 1.10f, LightRadius = 48f, LightLife = 4.0f, Drop = MarkKind.Light, MarkRadius = 18f, MarkLife = 5.0f, CostMul = 1.2f },
        new() { DamageMul = 1.25f, LightRadius = 64f, LightLife = 8.0f, Drop = MarkKind.Light, MarkRadius = 22f, MarkLife = 9.0f, CostMul = 1.45f },
        new() { DamageMul = 1.45f, LightRadius = 70f, LightLife = 6.0f, Drop = MarkKind.Light, MarkRadius = 24f, MarkLife = 7.0f, Pierce = 1, CostMul = 1.8f },
    };

    // Тьма: поиск цели и цепные переходы
    private static readonly RuneTier[] Dark =
    {
        new() { DamageMul = 1.05f, Homing = 2.0f },
        new() { DamageMul = 1.15f, Homing = 4.5f, CostMul = 1.2f },
        new() { DamageMul = 1.30f, Homing = 3.0f, Chain = 2, CostMul = 1.45f },
        new() { DamageMul = 1.50f, Homing = 3.0f, Chain = 4, CostMul = 1.8f },
    };

    /// <summary>Порядок столбцов совпадает с <c>Runes.Order</c>.</summary>
    private static readonly RuneTier[][] Table = { Fire, Wind, Water, Earth, Dark, Light };

    /// <summary>Свойства стрелы по руне и уровню (0-3).</summary>
    public static RuneTier Get(Element element, int level)
    {
        RuneTier[] column = Table[(int)element];
        return column[Math.Clamp(level, 0, column.Length - 1)];
    }
}
