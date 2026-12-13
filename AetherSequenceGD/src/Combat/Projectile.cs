using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Core;
using AetherSequence.Entities;
using Color = Godot.Color;

namespace AetherSequence.Combat;

/// <summary>Один бюджет возврата на весь залп, включая пробития и отскоки.</summary>
internal sealed class ArrowResourceBudget
{
    public float TensionLeft = 4f;
    public bool FocusGranted;
    public bool TimedRelease;
}

// Точечное включение, см. PlayerLogic.
//
// CS0649 отключён для файла: поля, начиная с IsArrow, заполняет система
// стрелка, а её в переносе ещё нет. Это состояние переноса, а не ошибка -
// предупреждения вернутся сами, когда стрелок появится.
#nullable enable
#pragma warning disable CS0649

/// <summary>Вид снаряда. Определяет только рисунок: логика полёта общая.</summary>
internal enum ProjectileStyle
{
    Orb,
    Bolt,
    Shard,
    Rock,
    Wave,
    Star,
    Vortex,
}

/// <summary>
/// Снаряд в полёте.
///
/// Это чистые данные: полёт, столкновения и урон считает CombatUtil,
/// а рисование - Godot-слой. Разделение обязательное: список снарядов
/// обновляется каждый кадр, и если бы он же рисовался, логика перестала
/// бы проверяться без запуска движка.
///
/// Поля ниже, начиная с <see cref="IsArrow"/>, заполняются только
/// системой стрелка. У магического снаряда они пустые, и весь код,
/// который их читает, защищён проверкой IsArrow.
/// </summary>
internal sealed class Projectile
{
    public string VisualKey = string.Empty;
    public float VisualSize = 28;
    public Vector2 Pos;
    public Vector2 Vel;
    public Vector2 Aim;
    public float Radius = 3f;
    public float Size = 3f;
    public float Length = 9f;
    public float Damage;
    public Element Element = Element.Fire;
    public Color Color = Godot.Colors.White;
    public bool Hostile;
    public int Pierce;
    public float Life = 2f;
    public float Age;
    public float Slow;
    public float Knockback;
    public float Stun;
    public bool Explode;
    public float ExplodeRadius = 28f;
    public float Homing;
    public float TrailTimer;
    public ProjectileStyle Style = ProjectileStyle.Orb;
    public bool Stretch;
    public bool Dead;
    public float Score = 1f;
    public float Wave;

    /// <summary>Кто выпустил снаряд: 0 - хост, 1 - гость, -1 - враг.</summary>
    public int Owner = -1;

    /// <summary>
    /// Идентификаторы уже задетых врагов.
    ///
    /// Нужен, чтобы снаряд с пробитием не бил одного и того же врага
    /// каждый кадр, пока летит сквозь него.
    /// </summary>
    public readonly HashSet<int> Hits = new();

    public float Speed => Vel.Length();

    // --- Поля стрелка.

    /// <summary>Это стрела, а не магический снаряд.</summary>
    public bool IsArrow;
    public ArrowResourceBudget? ResourceBudget;

/// <summary>Форма приёма: нужна для зон, ловушек и цепных переходов.</summary>
    public ArrowForm ArrowForm;

    /// <summary>
    /// Имя файла спрайта стрелы в res\assets\fx.
    ///
    /// Пустая строка - рисуется прежний белый квадрат. Заполняется
    /// при выстреле из формы приёма и цвета руны: стрела должна
    /// выглядеть по форме той техники, которой выпущена, и по цвету
    /// той стихии, которой заряжена. Имя, а не ссылка на текстуру:
    /// логика не знает про Godot-текстуры, а имя файла ей ничего не
    /// стоит.
    /// </summary>
    public string ArrowArt = string.Empty;

    /// <summary>Уровень руны 0-3: от него бонус дальности и сила следа.</summary>
    public int RuneLevel;

    /// <summary>Какая ячейка колчана выпустила стрелу.</summary>
    public int ArrowSlot;

    /// <summary>Стрелок, выпустивший стрелу. Нужен для крита и памяти колчана.</summary>
    public PlayerLogic? Shooter;

    /// <summary>Откуда выстрел: без этой точки бонус дальности не от чего считать.</summary>
    public Vector2 ShooterPos;

    /// <summary>Добавка за идеальный выстрел, наносится сверх основного урона.</summary>
    public float BonusDamage;

    /// <summary>Perfect Focus даёт гарантированный крит.</summary>
    public bool GuaranteedCrit;

    /// <summary>
    /// «Раскалённый пробой»: стрела кладёт огненные следы прямо на лету.
    ///
    /// Отличие от DropKind: тот оставляет след в точке попадания, этот -
    /// по всей траектории, и проверяется отдельной веткой в полёте.
    /// </summary>
    public bool PierceFireTrail;

    /// <summary>Таймер кладки огненного следа по траектории, сек.</summary>
    public float FireTrailTimer;

    /// <summary>«Добивание»: БЫСТРЫЙ бьёт раненых цели сильнее.</summary>
    public bool QuickFinish;

    /// <summary>Сколько отскоков от стен осталось.</summary>
    public int BounceLeft;

    /// <summary>Сколько переходов на другую цель осталось.</summary>
    public int ChainLeft;

    /// <summary>Кривизна полёта: скорость вращения вектора скорости, рад/с.</summary>
    public float Curve;

    /// <summary>С какой дистанции начинает работать бонус дальности.</summary>
    public float MinRange;

    /// <summary>Насколько урон растёт на дистанции, доля.</summary>
    public float RangeBonus;

    /// <summary>Что остаётся на земле после попадания.</summary>
    public MarkKind DropKind;

    public float MarkRadius;
    public float MarkLife;
    public float MarkDps;

    /// <summary>Свет на полёте и источник света после попадания.</summary>
    public float LightRadius;
    public float LightLife;

    /// <summary>Ловушка бьёт только врагов, не того, кто её поставил.</summary>
    public bool FriendlyTrap;

    /// <summary>Кто выстрелил: 0 - хост, 1 - гость, 255 - одиночная игра.</summary>
    public byte OwnerShooter;

    /// <summary>
    /// Стрела падает сверху, а не летит: приёмы «ГРАД» и «ДОЖДЬ».
    ///
    /// Пока <see cref="RainDelay"/> не кончилась, стрела висит над точкой
    /// падения и рисует телеграф. Это и есть суть дождя: игрок должен
    /// успеть выйти из-под него.
    /// </summary>
    public bool RainFall;

    public float RainDelay;

    /// <summary>
    /// «ПРИЗРАК»: урон приходит с задержкой после касания.
    ///
    /// Само касание регистрируется сразу, чтобы стрела честно проходила
    /// сквозь врага, а вот урон наносится чуть позже - иначе «проходит
    /// сквозь всех» выглядело бы как «бьёт всех мгновенно».
    /// </summary>
    public float PhantomDelay;

    /// <summary>
    /// Параметры зоны для приёмов «ЛОВУШКА» и «РАЗЛОМ».
    ///
    /// Стрела-носитель летит с нулевым уроном: её работа не в том, чтобы
    /// бить по пути, а в том, чтобы донести точку и руну. Сама зона
    /// создаётся, когда носитель долетел, и живёт своей жизнью.
    /// </summary>
    public float ZoneDamage;
    public float ZoneRadius;
    public float ZoneLife;
    public float ZoneSlow;
    public float ZonePull;
    public float ZoneStun;
    public float ZoneKnockback;

    /// <summary>Отскок был в этом кадре: иначе проверка стены убьёт стрелу сразу.</summary>
    public bool BouncedThisFrame;

    /// <summary>
    /// Откуда стрела была в начале кадра. Нужна для фьюзий: пересечение
    /// следа ищется по отрезку полёта, а не по конечной точке, иначе
    /// стрела срабатывала бы только вплотную к следу.
    /// </summary>
    public Vector2 FlightFrom;

    /// <summary>
    /// Главный цвет снаряда для рисования. В старой версии считался прямо
    /// в Draw из White и собственного цвета - здесь тот же расчёт, но
    /// отдельно, чтобы слой отрисовки не занимался логикой.
    /// </summary>
    public Color CoreColor => GameMath.Mix(Godot.Colors.White, Color, 0.25f);

    /// <summary>
    /// Растянуть снаряд по вектору скорости.
    ///
    /// Возвращает вектор скорости нормализованным и перпендикуляр к нему.
    /// Рисующий слой строит четырёхугольник по этой паре, поэтому логика
    /// здесь, а геометрия - в узле.
    /// </summary>
    public (Vector2 Side, Vector2 Along) Shape()
    {
        Vector2 dir = GameMath.Normalized(Vel);
        return (new Vector2(-dir.Y, dir.X), dir);
    }
}
