using System.Numerics;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Особые комнаты обновления ECHOES: зал кристалла и испытание.
///
/// Проверяются три разные вещи, и путать их нельзя:
///
/// 1. Генерация. Особая роль не должна вытеснять старт и выход,
///    пропадать на босс-этажах или размножаться больше одной на этаж.
/// 2. Заселение. В особых комнатах в начале этажа нет чужих врагов -
///    зал с кристаллом и испытание ведут себя сами, без доли в общем
///    бюджете толпы.
/// 3. Поведение. Зал платит за активацию, испытание поднимает волну по
///    входу, не блокирует выход и платит один раз за зачистку.
/// </summary>
internal static class SpecialRoomTests
{
    /// <summary>Сидов на прогон генерации.</summary>
    private const int Seeds = 210;

    private const uint SeedBase = 20260401u;

    public static void Run()
    {
        Generation();
        Population();
        ShrinePays();
        TrialRuns();
    }

    // --- Генерация.

    /// <summary>
    /// Особые комнаты появляются, но не захватывают этаж.
    ///
    /// Частоты проверяются с большим запасом вниз: шанс поставить зал -
    /// 0.7, испытания - 0.55, но комната может и не влезть в оставшееся
    /// место. Если проверка упала, значит, роли перестали попадать в
    /// список размещения вообще - это и есть поломка, а не везение.
    /// </summary>
    private static void Generation()
    {
        Check.Group("особые комнаты: генерация");

        int floors = 0;
        int bossFloors = 0;
        int shrines = 0;
        int trials = 0;
        int overgrown = 0;
        int onBossFloor = 0;
        int withoutBeacon = 0;

        for (int depth = 1; depth <= 15; depth++)
        {
            int perDepth = Seeds / 15 + 1;
            for (int s = 0; s < perDepth; s++)
            {
                Level lvl = Level.Generate(new Rng(SeedBase + (uint)s + (uint)depth * 997u), depth);
                if (lvl.Rooms.Count == 0) continue;

                int shrineCount = lvl.Rooms.Count(r => r.Kind == RoomKind.CrystalShrine);
                int trialCount = lvl.Rooms.Count(r => r.Kind == RoomKind.Trial);

                if (lvl.IsBoss)
                {
                    // Босс-этаж - одна арена: особые роли там не генерируются
                    // вовсе, и проверять придётся не частоту, а отсутствие.
                    bossFloors++;
                    if (shrineCount + trialCount > 0) onBossFloor++;
                    continue;
                }

                floors++;
                shrines += shrineCount;
                trials += trialCount;

                if (shrineCount > 1 || trialCount > 1) overgrown++;

                foreach (RoomRect r in lvl.Rooms)
                {
                    if (r.Kind is not (RoomKind.CrystalShrine or RoomKind.Trial)) continue;
                    if (!r.AllowBeacon) withoutBeacon++;
                }
            }
        }

        Check.That("обычных этажей проверено достаточно", floors > 100, $"этажей={floors}");
        Check.That("босс-этажей проверено достаточно", bossFloors > 10, $"этажей={bossFloors}");
        Check.That("на этаже не больше одной комнаты каждой роли", overgrown == 0,
            $"нарушений={overgrown}");
        Check.That("на босс-этаже особых комнат нет", onBossFloor == 0, $"нарушений={onBossFloor}");
        Check.That("зал и испытание под маяк", withoutBeacon == 0, $"без маяка={withoutBeacon}");

        // Частоты с запасом вниз (шансы 0.7 и 0.55 до отказов размещения).
        Check.That("зал кристалла встречается регулярно", shrines > floors * 0.4f,
            $"залов={shrines} из {floors}");
        Check.That("испытание встречается регулярно", trials > floors * 0.25f,
            $"испытаний={trials} из {floors}");
    }

    // --- Заселение.

    /// <summary>
    /// В особых комнатах в начале этажа нет никого, кроме находки.
    ///
    /// Вес особых комнат в бюджете врагов - ноль. Если это правило
    /// сломается, зал с кристаллом начнётся с толпы под ноги, а волна
    /// испытания встанет рядом с мирными обитателями - двойная драка,
    /// о которой игрок не просил.
    /// </summary>
    private static void Population()
    {
        Check.Group("особые комнаты: заселение");

        int levels = 0;
        int strangers = 0;
        int shrines = 0;
        int shrinesWithoutCrystal = 0;
        int trials = 0;

        for (int s = 0; s < Seeds; s++)
        {
            GameLogic sim = new();
            sim.StartRun(SeedBase + (uint)s);
            if (sim.Level.IsBoss || sim.Level.Rooms.Count == 0) continue;
            levels++;

            for (int i = 0; i < sim.Level.Rooms.Count; i++)
            {
                RoomKind kind = sim.Level.Rooms[i].Kind;
                if (kind is not (RoomKind.CrystalShrine or RoomKind.Trial)) continue;

                if (kind == RoomKind.CrystalShrine)
                {
                    shrines++;

                    // У Самурая кристаллов нет по классу - для него зал
                    // платит находкой-подбором. Класс по умолчанию не
                    // слепой, поэтому в прогоне маяк обязан стоять.
                    bool crystal = false;
                    foreach (Crystal c in sim.Crystals)
                    {
                        if (c.RoomIndex == i) crystal = true;
                    }

                    if (!crystal) shrinesWithoutCrystal++;
                }
                else
                {
                    trials++;
                }

                foreach (AetherSequence.Entities.EnemyLogic e in sim.Enemies)
                {
                    if (sim.Level.RoomAt(e.Pos) == i) strangers++;
                }
            }
        }

        Check.That("этажей проверено достаточно", levels > 100, $"этажей={levels}");
        Check.That("залов кристалла найдено", shrines > 40, $"залов={shrines}");
        Check.That("испытаний найдено", trials > 25, $"испытаний={trials}");
        Check.That("в особых комнатах нет мирных обитателей", strangers == 0,
            $"чужих={strangers}");
        Check.That("в каждом зале стоит кристалл", shrinesWithoutCrystal == 0,
            $"без кристалла={shrinesWithoutCrystal}");
    }

    // --- Зал кристалла.

    /// <summary>
    /// Зал платит за активацию: выбор карты и баннер с находкой.
    ///
    /// Зарядка идёт по-настоящему - тем же путём, что и игроком: прицел
    /// наведён на кристалл, клавиша зарядки держится, шаги мира идут
    /// до активации. Иначе проверка подтвердила бы код награды, но не
    /// то, что награда достижима.
    /// </summary>
    private static void ShrinePays()
    {
        Check.Group("зал кристалла: награда");

        GameLogic? game = null;
        Crystal? shrine = null;

        for (int s = 0; s < Seeds && shrine is null; s++)
        {
            GameLogic sim = new();
            sim.StartRun(SeedBase + (uint)s);
            if (sim.Level.IsBoss) continue;

            foreach (Crystal c in sim.Crystals)
            {
                if (sim.Level.Rooms[c.RoomIndex].Kind != RoomKind.CrystalShrine) continue;
                game = sim;
                shrine = c;
                break;
            }
        }

        Check.That("нашёлся сид со залом кристалла", game is not null && shrine is not null);
        if (game is null || shrine is null) return;

        // Мир очищен от врагов, чтобы проверка не зависела от того,
        // дошёл ли боец до кристалла раньше, чем его убьют.
        game.Enemies.Clear();
        game.Player.Teleport(shrine.Pos + new Vector2(14f, 0f));
        game.MouseInside = true;
        game.MouseWorld = shrine.Pos;
        game.ChargeHeld = true;

        int before = game.PendingLevelUps;
        for (int i = 0; i < 30 && !shrine.Activated; i++)
        {
            game.StepPlaying(0.1f);
        }

        Check.That("кристалл зала заряжен и активирован", shrine.Activated);
        Check.That("за зал выдан выбор карты", game.PendingLevelUps > before,
            $"выборов={game.PendingLevelUps} было={before}");
        Check.That("баннер сообщает находке", game.Banner.Contains("НАХОДКА"), game.Banner);

        // Повторные касания кристалла не платят: награда ровно одна.
        int after = game.PendingLevelUps;
        for (int i = 0; i < 10; i++)
        {
            game.StepPlaying(0.1f);
        }

        Check.That("награда выдаётся один раз", game.PendingLevelUps == after,
            $"стало={game.PendingLevelUps} было={after}");
    }

    // --- Испытание.

    /// <summary>
    /// Испытание: волна по входу, выход не блокируется, награда одна.
    ///
    /// Здесь же проверяется главное свойство роли - её опциональность.
    /// Элиты живы, этаж считается зачищенным, и игрок в любой момент
    /// может уйти к лестнице, не убив ни одного из них.
    /// </summary>
    private static void TrialRuns()
    {
        Check.Group("испытание: волна и награда");

        GameLogic? game = null;
        int roomIndex = -1;

        for (int s = 0; s < Seeds && game is null; s++)
        {
            GameLogic sim = new();
            sim.StartRun(SeedBase + (uint)s);
            if (sim.Level.IsBoss) continue;

            for (int i = 0; i < sim.Level.Rooms.Count; i++)
            {
                if (sim.Level.Rooms[i].Kind != RoomKind.Trial) continue;
                game = sim;
                roomIndex = i;
                break;
            }
        }

        Check.That("нашёлся сид с испытанием", game is not null && roomIndex >= 0);
        if (game is null || roomIndex < 0) return;

        RoomRect room = game.Level.Rooms[roomIndex];
        int ambientBefore = game.Enemies.Count;

        game.Player.Teleport(room.CenterPx);
        game.StepPlaying(1f / 60f);

        List<AetherSequence.Entities.EnemyLogic> wave = new();
        foreach (AetherSequence.Entities.EnemyLogic e in game.Enemies)
        {
            if (e.TrialElite) wave.Add(e);
        }

        Check.That("волна поднялась по входу", wave.Count >= 3, $"элит={wave.Count}");
        Check.That("волну составляют усиленные элиты",
            wave.TrueForAll(e => e.CountsForClear == false && e.MaxHp > 0f),
            $"элит={wave.Count}");
        Check.That("мирная толпа не прибавилась", game.Enemies.Count - wave.Count == ambientBefore,
            $"было={ambientBefore} стало={game.Enemies.Count - wave.Count}");

        // Элиты не входят в зачистку: убиваем всех обычных врагов, и
        // выход должен открыться, пока волна ещё цела.
        foreach (AetherSequence.Entities.EnemyLogic e in game.Enemies)
        {
            if (e.CountsForClear) e.Dead = true;
        }

        game.StepPlaying(1f / 60f);
        Check.That("выход открыт при живой волне", game.Level.ExitOpen);
        Check.That("«ОСТАЛОСЬ» не считает волну", game.EnemiesLeft == 0,
            $"осталось={game.EnemiesLeft}");

        // Награда: раненый игрок лечится и получает выбор карты.
        game.Player.Hp = 30f;
        int pendingBefore = game.PendingLevelUps;
        float hpBefore = game.Player.Hp;

        foreach (AetherSequence.Entities.EnemyLogic e in wave)
        {
            e.Dead = true;
        }

        game.StepPlaying(1f / 60f);

        Check.That("за зачистку волны выдан выбор карты", game.PendingLevelUps > pendingBefore,
            $"выборов={game.PendingLevelUps} было={pendingBefore}");
        Check.That("игрока вылечили", game.Player.Hp > hpBefore,
            $"здоровье={game.Player.Hp:F0} было={hpBefore:F0}");
        Check.That("баннер сообщает пройденном испытании",
            game.Banner.Contains("ПРОЙДЕНО"), game.Banner);

        // Повторный вход волну не поднимает - иначе комната была бы
        // фермой элит.
        int eliteBefore = 0;
        foreach (AetherSequence.Entities.EnemyLogic e in game.Enemies)
        {
            if (e.TrialElite) eliteBefore++;
        }

        game.Player.Teleport(game.Level.Spawn);
        game.StepPlaying(1f / 60f);
        game.Player.Teleport(room.CenterPx);
        game.StepPlaying(1f / 60f);

        int eliteAfter = 0;
        foreach (AetherSequence.Entities.EnemyLogic e in game.Enemies)
        {
            if (e.TrialElite) eliteAfter++;
        }

        Check.That("повторный вход не поднимает волну заново", eliteAfter == eliteBefore,
            $"было={eliteBefore} стало={eliteAfter}");
    }
}
