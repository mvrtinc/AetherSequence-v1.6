using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using Color = Godot.Color;


/// <summary>
/// Состояние зарядки лука. У мага ЛКМ просто стреляет, у стрелка ЛКМ
/// это натяжение: чем дольше держишь, тем сильнее выстрел.
/// </summary>
internal enum BowState
{
    /// <summary>ЛКМ не нажата.</summary>
    Idle,

    /// <summary>ЛКМ нажата, лук натягивается.</summary>
    Drawing,

    /// <summary>Лук натянут полностью, ждём отпускания или авто-стрельбы.</summary>
    Full,

    /// <summary>Тянем дольше предела: стреляем сами через равные интервалы.</summary>
    Auto,
}

/// <summary>
/// Один выстрел: всё, что нужно, чтобы выпустить стрелу.
///
/// Сделано классом, а не структурой: в структуре с инициализаторами полей
/// пришлось бы писать конструктор ради двух полей со значениями по
/// умолчанию, а выстрел всё равно передаётся дальше по ссылке - копия
/// тут ничего не экономит.
/// </summary>
internal sealed class ArrowShot
{
    public TechniqueDef Technique = default!;
    public RuneTier Rune = default!;
    public Element RuneElement;

    /// <summary>Уровень руны, 0-3. Три одинаковых руны подряд - третий.</summary>
    public int RuneLevel;

    public float Damage;
    public float Speed;
    public float Life;
    public float TensionCost;
    public float RangeBonus;

    /// <summary>
    /// Стрела на максимуме фокуса: гарантированный крит и усиленная руна.
    ///
    /// Идеальность выстрела сюда не входит намеренно: она зависит от
 /// момента отпускания, а не от руны, и передаётся в ShootArrow
    /// отдельным параметром.
    /// </summary>
    public bool PerfectFocus;

    public float Spread;
    public Color Color = Godot.Colors.White;
}

/// <summary>
/// Боевая система стрелка. Здесь живут оба ресурса, зарядка лука и
/// разрешающая функция, которая сводит приём, руну, зарядку и фокус
/// в конкретный выстрел.
///
/// Мага этот класс не касается: у него свой путь в PlayerLogic.Update
/// и своя база заклинаний. Общими остаются только маска света, зоны и урон.
/// </summary>
internal static class ArcherCombat
{
    // --- Натяжение ---
    public const float TensionMax = 100f;

    /// <summary>Сколько стоит самый простой выстрел и сколько даёт попадание.</summary>
    public const float CostQuick = 5f;

    public const float TensionOnHit = 3f;
    public const float TensionOnCrit = 7f;

    /// <summary>Бонус за серию попаданий подряд - растёт с 5-го попадания.</summary>
    public const float TensionStreakStep = 4f;

    public const int StreakBonusFrom = 5;

    /// <summary>Пассивный возврат натяжения, когда стрелок не стреляет.</summary>
    public const float TensionRegen = 4f;

    public const float TensionRegenDelay = 1.2f;

    // --- Фокус ---
    public const float FocusMax = 100f;
    public const float FocusOnHit = 2f;
    public const float FocusOnLongHit = 3f;
    public const float FocusOnFusion = 12f;
    public const float FocusOnKill = 4f;
    public const float FocusOnPerfectShot = 15f;
    public const float FocusOnMiss = -4f;
    public const float FocusOnHurt = -10f;
    public const float FocusIdle = -2f;

    /// <summary>
    /// Множитель набора фокуса после крита. Критическое попадание должно
    /// ощутимо отличаться от обычного, иначе фокус копится одинаково и
    /// PERFECT FOCUS перестаёт быть наградой за точность.
    /// </summary>
    public const float FocusGainCrit = 3f;

    /// <summary>За сколько секунд натягивается лук до полного.</summary>
    public const float DrawSeconds = 0.9f;

    /// <summary>Окно идеального выстрела по шкале зарядки.</summary>
    public const float PerfectLow = 0.82f;

    public const float PerfectHigh = 0.94f;

    /// <summary>Быстрый выстрел - тап короче этого времени.</summary>
    public const float TapSeconds = 0.12f;

    /// <summary>Дальше этого натяжения прицел начинает дрожать.</summary>
    public const float OverdrawSeconds = 1.6f;

    /// <summary>Сколько ждём полного натяжения перед авто-стрельбой.</summary>
    public const float AutoDelay = 0.35f;

    /// <summary>Интервал авто-стрельбы.</summary>
    public const float AutoInterval = 0.22f;

    /// <summary>Дистанция, с которой попадание считается дальним.</summary>
    public const float LongRangeMin = 150f;

    /// <summary>Шкала зарядки 0..1 по времени удержания.</summary>
    public static float Draw01(float held) => GameMath.Clamp01(held / DrawSeconds);

    /// <summary>Попадание в окно идеального выстрела.</summary>
    public static bool IsPerfect(float held)
    {
        float c = Draw01(held);
        return c >= PerfectLow && c <= PerfectHigh;
    }

    /// <summary>
    /// Джиттер прицела при передержке лука. Растёт со временем и
    /// обнуляется на отпускании, поэтому затяжной выстрел всегда хуже
    /// короткого: это цена за «повиснуть» на луке.
    /// </summary>
    public static float OverdrawJitter(float held)
    {
        if (held <= OverdrawSeconds) return 0f;
        float extra = held - OverdrawSeconds;
        return GameMath.Clamp01(extra * 0.35f) * 0.09f;
    }

    /// <summary>
    /// Порог фокуса: 0 - 25 - 50 - 75 - 100. Возвращает номер ступени 0-4.
    /// </summary>
    public static int FocusTier(float focus)
    {
        if (focus >= FocusMax) return 4;
        if (focus >= 75f) return 3;
        if (focus >= 50f) return 2;
        if (focus >= 25f) return 1;
        return 0;
    }

    /// <summary>Бонус к урону от текущей ступени фокуса.</summary>
    public static float FocusDamageMul(float focus) => FocusTier(focus) >= 3 ? 1.20f : 1f;

    /// <summary>Бонус к шансу крита от текущей ступени фокуса.</summary>
    public static float FocusCritAdd(float focus) => FocusTier(focus) >= 1 ? 0.04f : 0f;

    /// <summary>Бонус к скорости стрел от текущей ступени фокуса.</summary>
    public static float FocusSpeedMul(float focus) => FocusTier(focus) >= 2 ? 1.12f : 1f;

    /// <summary>
    /// Собрать выстрел из приёма, руны, зарядки и фокуса. Это единственное
    /// место, где смешиваются четыре оси, поэтому править баланс нужно здесь.
    /// </summary>
    public static ArrowShot Resolve(TechniqueDef tech, Element element, int runeLevel,
        float drawn, float focus, bool perfectFocus)
    {
        RuneTier rune = RuneTiers.Get(element, runeLevel);
        float charge = Draw01(drawn);

        ArrowShot shot = new()
        {
            Technique = tech,
            Rune = rune,
            RuneElement = element,
            RuneLevel = runeLevel,
            Spread = tech.Spread,
            Color = Elements.Color(element),
        };

        // Зарядка даёт и урон, и цену: сильный выстрел дороже.
        float chargeDamage = 1f + charge * 0.6f;
        float chargeCost = 1f + charge * 0.6f;

        float damage = tech.Damage * rune.DamageMul * chargeDamage * FocusDamageMul(focus);

        // Высшая руна приёма усиливает и стартовые уровни, иначе высокие
        // приёмы были бы бессмысленны с одной руной.
        damage *= 1f + (runeLevel / 3f) * (tech.TierBonus - 1f);

        if (perfectFocus)
        {
            // PERFECT FOCUS: гарантированный крит, +50% урона, руна работает
            // на два уровня выше. Руна усиливается на Resolve, здесь только числа.
            damage *= 1.5f;
            chargeCost *= 1.25f;
        }

        shot.Damage = damage;
        shot.TensionCost = tech.TensionCost * rune.CostMul * chargeCost;
        shot.Speed = (tech.Speed + rune.SpeedAdd) * FocusSpeedMul(focus);
        shot.Life = tech.Life;
        shot.RangeBonus = tech.RangeBonus;
        shot.PerfectFocus = perfectFocus;
        return shot;
    }

    /// <summary>
    /// Применение идеального выстрела: руна работает на два уровня выше.
    /// Возвращает усиленный уровень, а не меняет стрелу на месте - выстрел
    /// уходит по копии.
    /// </summary>
    public static int BoostLevel(int runeLevel, bool perfect, bool perfectFocus)
    {
        int level = runeLevel;
        if (perfect) level += 1;
        if (perfectFocus) level += 2;
        return Math.Clamp(level, 0, RuneTiers.MaxLevel - 1);
    }
}
