#nullable enable
using System.Numerics;

namespace AetherSequence.Audio;

/// <summary>
/// Точки, где логика просит об звуке.
///
/// Логика не знает про Godot и не создаёт звуковых узлов - она лишь
/// сообщает, что произошло событие, а <c>AudioSystem</c> решает, что
/// с этим делать. Так же устроен свет: <c>EnemyLogic.LightProbe</c>
/// спрашивает освещённость у Godot-слоя.
///
/// Прямая ссылка на звук внутри логики невозможна по двум причинам:
/// тесты собираются без <c>src\Game</c> и без Godot вообще, а звук в
/// старой версии уже отвязывали от логики именно для этого. Здесь
/// та же связка, только адресная таблица вместо десятков прямых
/// вызовов в каждом месте.
/// </summary>
internal static class AudioHooks
{
    /// <summary>Звук заклинания или броска. Аргумент - стихия.</summary>
    public static Action<Combat.Element>? Cast;

    /// <summary>Слияние стихий.</summary>
    public static Action? Fusion;

    /// <summary>Взрыв снаряда или поля.</summary>
    public static Action? Explode;

    /// <summary>Игрок получил урон.</summary>
    public static Action? PlayerHurt;

    /// <summary>Враг получил урон.</summary>
    public static Action? EnemyHurt;

    /// <summary>Враг погиб.</summary>
    public static Action? EnemyDeath;

    /// <summary>Повышение уровня.</summary>
    public static Action? LevelUp;

    /// <summary>Взята карта.</summary>
    public static Action? CardPick;

    /// <summary>Подбор предмета.</summary>
    public static Action<Entities.PickupKind>? Pickup;

    /// <summary>Начался зажигаемый маяк.</summary>
    public static Action? BeaconLight;

    /// <summary>Начался рывок.</summary>
    public static Action? Dash;

    /// <summary>Натягивание лука.</summary>
    public static Action? BowDraw;

    /// <summary>Выстрел из лука.</summary>
    public static Action<bool>? BowRelease;

    /// <summary>Попадание стрелы.</summary>
    public static Action? ArrowHit;

    /// <summary>Телеграф врага: сейчас ударит.</summary>
    public static Action? Telegraph;

    /// <summary>Босс появился.</summary>
    public static Action? BossRoar;

    /// <summary>Босс сменил фазу.</summary>
    public static Action? BossPhase;

    /// <summary>Переход на следующую глубину.</summary>
    public static Action? Portal;

    /// <summary>Победа в забеге.</summary>
    public static Action? Victory;

    /// <summary>Смерть игрока.</summary>
    public static Action? Death;

    /// <summary>Шаг по камню.</summary>
    public static Action? Step;

    /// <summary>
    /// Звук интерфейса: переход между пунктами меню.
 ///
    /// Вынесен в хуки, а не вызывается прямо из меню: узел экрана не
    /// знает про звук, как и вся остальная отрисовка.
 /// </summary>
    public static Action? UiMove;

    /// <summary>Звук подтверждения пункта меню.</summary>
    public static Action? UiSelect;

    /// <summary>Звук возврата назад.</summary>
    public static Action? UiBack;

    /// <summary>
    /// Сбросить все подписки.
    ///
 /// Нужен между забегами: иначе хуки от удалённого узла продолжат
    /// звать мёртвый объект, и звук продолжит играть после выхода в меню.
 /// </summary>
    public static void Clear()
    {
        Cast = null;
        Fusion = null;
        Explode = null;
        PlayerHurt = null;
        EnemyHurt = null;
        EnemyDeath = null;
        LevelUp = null;
        CardPick = null;
        Pickup = null;
        BeaconLight = null;
        Dash = null;
        BowDraw = null;
        BowRelease = null;
        ArrowHit = null;
   Telegraph = null;
    BossRoar = null;
        BossPhase = null;
        Portal = null;
        Victory = null;
        Death = null;
        Step = null;
        UiMove = null;
        UiSelect = null;
        UiBack = null;
    }
}