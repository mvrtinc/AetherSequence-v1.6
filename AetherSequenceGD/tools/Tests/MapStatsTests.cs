using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Обновление ECHOES, этап «карта и итоги».
///
/// Две независимые вещи, объединённые одной причиной: и карта, и экран
/// победы показывают данные, которых раньше не было. Поэтому каждая
/// проверка здесь спрашивает не «код выполнился», а «цифра правдива»:
///
/// 1. Карта: комната отмечена только когда игрок в неё вошёл, отметка
///    переживает повторные кадры и сбрасывается на новом этаже.
/// 2. Итоги: урон считается по убранному здоровью (без перебоя),
///    карты - по фактическим взятиям, серия - по рекорду, а не по
///    текущему значению, техника - по реальным выстрелам.
/// </summary>
internal static class MapStatsTests
{
    public static void Run()
    {
        VisitedRooms();
        DamageAndCards();
        StreakAndTechnique();
    }

    // --- Карта.

    /// <summary>
    /// Посещение - это вход ногами, а не освещение.
    ///
    /// Комната, в которую игрок не заходил, не может стать посещённой ни
    /// от кристалла, ни от времени: иначе карта врала бы о маршруте.
    /// </summary>
    private static void VisitedRooms()
    {
        Check.Group("карта: посещённые комнаты");

        GameLogic game = new();
        game.StartRun(20260501u);

        Check.That("новый этаж начинается без отметок",
            game.Level.VisitedRooms.Count == 0,
            $"отметок={game.Level.VisitedRooms.Count}");
        Check.That("до первого шага игрок нигде не бывал",
            !game.Level.IsRoomVisited(game.Level.RoomAt(game.Player.Pos)));

        // Враги убираются: драка в тёмной комнате не должна влиять на
        // проверку маршрута - в неё могли бы убить до второй телепортации.
        game.Enemies.Clear();
        game.StepPlaying(1f / 60f);

        int startRoom = game.Level.RoomAt(game.Player.Pos);
        Check.That("комната игрока отмечена после шага",
            startRoom >= 0 && game.Level.IsRoomVisited(startRoom),
            $"комната={startRoom}");
        Check.That("посещённая комната сразу открыта",
            game.Level.IsRoomRevealed(startRoom));

        // Повторные кадры на месте не растят счётчик: отметка - набор, а
        // не журнал входов.
        int steady = game.Level.VisitedRooms.Count;
        for (int i = 0; i < 10; i++) game.StepPlaying(1f / 60f);
        Check.That("стойка на месте не плодит отметки",
            game.Level.VisitedRooms.Count == steady,
            $"было={steady} стало={game.Level.VisitedRooms.Count}");

        // Переход в другую комнату добавляет ровно одну отметку.
        int other = -1;
        for (int i = 0; i < game.Level.Rooms.Count; i++)
        {
            if (game.Level.IsRoomVisited(i)) continue;
            other = i;
            break;
        }

        Check.That("на этаже есть непосещённая комната", other >= 0);
        if (other >= 0)
        {
            game.Player.Teleport(game.Level.Rooms[other].CenterPx);
            game.StepPlaying(1f / 60f);

            Check.That("вход в новую комнату отмечен",
                game.Level.IsRoomVisited(other), $"комната={other}");
            Check.That("старая отметка уцелела",
                game.Level.IsRoomVisited(startRoom));
            Check.That("счётчик вырос ровно на комнату",
                game.Level.VisitedRooms.Count == steady + 1,
                $"было={steady} стало={game.Level.VisitedRooms.Count}");
        }

        // Проверка на границе: несуществующий индекс не роняет и не
        // открывает ничего.
        game.Level.VisitRoom(-1);
        game.Level.VisitRoom(game.Level.Rooms.Count + 5);
        Check.That("границы комнат не ломают отметки",
            game.Level.VisitedRooms.Count == steady + 1,
            $"отметок={game.Level.VisitedRooms.Count}");

        // Незнакомая комната остаётся незнакомой: карту читать по ней нельзя.
        int unknown = -1;
        for (int i = 0; i < game.Level.Rooms.Count; i++)
        {
            if (game.Level.IsRoomVisited(i)) continue;
            unknown = i;
            break;
        }

        if (unknown >= 0)
        {
            Check.That("непосещённая комната не считается посещённой",
                !game.Level.IsRoomVisited(unknown));
        }
    }

    // --- Урон и карты.

    /// <summary>
    /// Урон считается по здоровью, карты - по факту взятия.
    ///
    /// Перебой здесь главная ловушка: выстрел в слизня на пять
    /// процентов здоровья дал бы в итогах всю силу выстрела, и цифра
    /// «УРОН» расходилась бы с реальностью в разы.
    /// </summary>
    private static void DamageAndCards()
    {
        Check.Group("итоги: урон и карты");

        GameLogic game = FlatGame();
        EnemyLogic e = AddEnemy(game, game.Player.Pos + new Vector2(60f, 0f));
        e.MaxHp = 100f;
        e.Hp = 100f;

        Element fire = Element.Fire;
        e.Hurt(game, 30f, game.Player.Pos, fire, 0f, 0f);
        Check.That("урон записан", Check.Near(game.DamageDealt, 30f, 0.01f),
            $"урон={game.DamageDealt:F1}");

        // Перебой: 50 урона по цели с 10 здоровьем - в счёт идёт 10.
        e.Hp = 10f;
        e.Hurt(game, 50f, game.Player.Pos, fire, 0f, 0f);
        Check.That("перебой не считается уроном",
            Check.Near(game.DamageDealt, 40f, 0.01f),
            $"урон={game.DamageDealt:F1}");

        Check.That("цель убита", e.Dead);
        float afterKill = game.DamageDealt;
        e.Hurt(game, 999f, game.Player.Pos, fire, 0f, 0f);
        Check.That("удар по мёртвому не пишется в счёт",
            Check.Near(game.DamageDealt, afterKill, 0.01f),
            $"урон={game.DamageDealt:F1}");

        // Взятие карты. Неверный индекс не тратит и не считается.
        GameLogic run = new();
        run.StartRun(20260502u);
        run.OfferCards(3);

        Check.That("предложение карт выдано", run.Choices.Count > 0,
            $"выборов={run.Choices.Count}");
        Check.That("до взятия счётчик пуст", run.UpgradesTaken == 0,
            $"взято={run.UpgradesTaken}");

        bool taken = run.TakeCard(0);
        Check.That("карта взята", taken);
        Check.That("взятие записано в итоги", run.UpgradesTaken == 1,
            $"взято={run.UpgradesTaken}");

        bool rejected = run.TakeCard(-1);
        Check.That("неверный индекс отклонён", !rejected);
        Check.That("отклонение не считается взятием", run.UpgradesTaken == 1,
            $"взято={run.UpgradesTaken}");

        // Новый забег обнуляет оба счётчика, между глубинами - нет.
        run.DamageDealt = 123f;
        run.UpgradesTaken = 7;
        run.StartRun(20260503u);
        Check.That("новый забег начинается с нуля",
            Check.Near(run.DamageDealt, 0f, 0.01f) && run.UpgradesTaken == 0,
            $"урон={run.DamageDealt} карт={run.UpgradesTaken}");
    }

    // --- Серия и техника.

    /// <summary>
    /// Рекорд серии живёт отдельно от текущей, техника - по выстрелам.
    ///
    /// Лучшая серия не может быть текущей: к концу забега серия почти
    /// всегда обнулась, и строка итогов показывала бы ноль вместо
    /// настоящего рекорда.
    /// </summary>
    private static void StreakAndTechnique()
    {
        Check.Group("итоги: серия и техника");

        GameLogic game = FlatGame();
        PlayerLogic p = game.Player;

        p.StreakHit();
        p.StreakHit();
        p.StreakHit();
        Check.That("серия растёт", p.HitStreak == 3, $"серия={p.HitStreak}");
        Check.That("рекорд следует за серией", p.BestStreak == 3,
            $"рекорд={p.BestStreak}");

        p.HitStreak = 0;
        p.StreakHit();
        Check.That("после обнуления рекорд удержан",
            p.BestStreak == 3 && p.HitStreak == 1,
            $"рекорд={p.BestStreak} серия={p.HitStreak}");

        // Настоящий путь: попадание стрелы. Фьюзия идёт через ту же
        // процедуру, поэтому отдельно её проверять незачем.
        GameLogic shot = FlatGame();
        EnemyLogic e = AddEnemy(shot, shot.Player.Pos + new Vector2(70f, 0f));
        e.MaxHp = 1000f;
        e.Hp = 1000f;
        shot.Player.Quiver[shot.Player.QuiverSlot] = 0;
        shot.Player.QuiverSlot = 0;
        shot.Player.AimAngle = 0f;
        shot.Player.FireArrow(shot, 0.4f, perfect: false, allowLevel: true);

        for (int i = 0; i < 90 && shot.Player.HitStreak == 0; i++)
        {
            shot.Update(1f / 60f);
        }

        Check.That("попадание стрелы завело серию", shot.Player.HitStreak > 0,
            $"серия={shot.Player.HitStreak}");
        Check.That("рекорд не меньше текущей серии",
            shot.Player.BestStreak >= shot.Player.HitStreak,
            $"рекорд={shot.Player.BestStreak} серия={shot.Player.HitStreak}");

        // Техника: каждый выстрел засчитан тому приёму, который стоял
        // в слоте, и разные приёмы считаются отдельно.
        GameLogic tech = FlatGame();
        PlayerLogic t = tech.Player;

        t.Quiver[t.QuiverSlot] = 3;
        t.QuiverSlot = 0;
        t.AimAngle = 0f;
        t.FireArrow(tech, 0.4f, perfect: false, allowLevel: true);

        t.Quiver[t.QuiverSlot] = 0;
        t.UpdateBow(tech, AetherSequence.Bow.BowInput.Empty(), .5f);
        t.FireArrow(tech, 0.4f, perfect: false, allowLevel: true);
        t.UpdateBow(tech, AetherSequence.Bow.BowInput.Empty(), .5f);
        t.FireArrow(tech, 0.4f, perfect: false, allowLevel: true);

        int volley = t.TechniqueShots.GetValueOrDefault(3);
        int quick = t.TechniqueShots.GetValueOrDefault(0);
        Check.That("залп посчитан своей строкой", volley == 1, $"выстрелов={volley}");
        Check.That("быстрый посчитан своей строкой", quick == 2,
            $"выстрелов={quick}");
        Check.That("итоговых строк техник ровно две",
            t.TechniqueShots.Count == 2, $"строк={t.TechniqueShots.Count}");

        // Маг не стреляет луком: у него словарь пуст, и итоги не
        // рисуют строку без данных.
        GameLogic mage = new();
        mage.StartRun(20260504u);
        Check.That("у нестрелка счётчика техник нет",
            mage.Player.TechniqueShots.Count == 0,
            $"строк={mage.Player.TechniqueShots.Count}");
    }

    // --- Общая обвязка.

    /// <summary>Плоская комната: промах здесь означал бы поломку механики, а не рельеф.</summary>
    private static GameLogic FlatGame()
    {
        GameLogic game = new();
        Level level = Level.Create(48, 34);
        for (int y = 1; y < 33; y++)
        {
            for (int x = 1; x < 47; x++)
            {
                level.Tiles[y * level.W + x] = Tile.Floor;
            }
        }

        game.Level = level;
        game.Player = new PlayerLogic { Class = PlayerClass.Archer };
        game.Player.ApplyClass();
        game.Player.Teleport(new Vector2(
            level.W * Level.TileSize * 0.5f, level.H * Level.TileSize * 0.5f));
        game.Player.Invuln = 0f;
        return game;
    }

    private static EnemyLogic AddEnemy(GameLogic game, Vector2 pos)
    {
        EnemyLogic e = EnemyLogic.Create(EnemyKind.Slime, pos, 1, game.Rng);
        e.SpawnTimer = 0f;
        game.Enemies.Add(e);
        return e;
    }
}
