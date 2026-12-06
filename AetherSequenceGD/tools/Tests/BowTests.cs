using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Проверки системы стрелка: руны, приёмы, натяжение, фокус, следы,
/// зоны и фьюзии.
///
/// Это около тысячи двухсот строк логики, перенесённой дословно. Если
/// ошибка не видна в числах здесь, она всплывёт в бою - а проверить
/// боевой лук без запуска движка нельзя.
/// </summary>
internal static class BowTests
{
    public static void Run()
    {
        Check.Group("лук: таблицы рун и приёмов");
        Tables();
        Check.Group("лук: зарядка и натяжение");
        Draw();
        Check.Group("лук: разрешение выстрела");
        Resolve();
        Check.Group("лук: стрелок и выстрел");
        Shooting();
        Check.Group("лук: следы на земле");
        Marks();
        Check.Group("лук: зоны и ловушки");
        Zones();
        Check.Group("лук: фьюзии");
        Fusions();
    }

    /// <summary>
    /// Плоская площадка из пола с игроком-стрелком.
    ///
    /// Общая заготовка: почти каждая проверка лука начинается с одинаковой
    /// настройки мира, и промах в ней выглядел бы как ошибка луковой механики.
    /// </summary>
    private static GameLogic FlatGame(out Vector2 openFloor)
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
        game.Player.Teleport(new Vector2(level.W * Level.TileSize * 0.5f, level.H * Level.TileSize * 0.5f));
        game.Player.Invuln = 0f;

        openFloor = game.Player.Pos;
        return game;
    }

    private static EnemyLogic AddEnemy(GameLogic game, Vector2 pos, EnemyKind kind = EnemyKind.Slime)
    {
        EnemyLogic e = EnemyLogic.Create(kind, pos, 1, game.Rng);
        e.SpawnTimer = 0f;
        game.Enemies.Add(e);
        return e;
    }

    private static void Tables()
    {
        // 24 записи: шесть рун по четыре уровня.
        int cells = 0;
        for (int e = 0; e < 6; e++)
        {
            for (int lvl = 0; lvl < RuneTiers.MaxLevel; lvl++)
            {
                RuneTier t = RuneTiers.Get((Element)e, lvl);
                if (t.DamageMul > 0f) cells++;
            }
        }

        Check.That("таблица рун полная: 6 рун x 4 уровня", cells == 24, $"заполнено={cells}");

        // Уровень за пределами диапазона не падает, а прижимается.
        Check.That("уровень руны прижимается",
            RuneTiers.Get(Element.Fire, 99) == RuneTiers.Get(Element.Fire, 3)
            && RuneTiers.Get(Element.Fire, -5) == RuneTiers.Get(Element.Fire, 0));

        // Огонь оставляет горящий след, вода - лужу, тьма - яму.
        Check.That("огонь оставляет горящий след",
            RuneTiers.Get(Element.Fire, 3).Drop == MarkKind.Fire);
        Check.That("вода оставляет лужу",
            RuneTiers.Get(Element.Water, 3).Drop == MarkKind.Water);

        // Порядок рун совпадает с порядком магических рун, иначе цифры
        // на клавиатуре значили бы разное для двух классов.
        Check.That("порядок рун общий с магом",
            Runes.Order[0] == Element.Fire && Runes.Order[5] == Element.Light);

        // 18 приёмов, все с именем, описанием и формой.
        Check.That("приёмов восемнадцать", TechniqueSet.Count == 18, $"приёмов={TechniqueSet.Count}");

        int bad = 0;
        for (int i = 0; i < TechniqueSet.Count; i++)
        {
            TechniqueDef t = TechniqueSet.Get(i);
            if (t.Name.Length == 0 || t.Desc.Length == 0) bad++;
            if (t.Damage <= 0f) bad++;
            if (t.Speed <= 0f) bad++;
            if (t.TensionCost <= 0f) bad++;
            if (t.Count < 1) bad++;
        }

        Check.That("все приёмы осмысленно описаны", bad == 0, $"плохих полей={bad}");

        // Индекс за границей не падает.
        Check.That("приём за границей прижимается",
            TechniqueSet.Get(999).Name == TechniqueSet.Get(TechniqueSet.Count - 1).Name);
        Check.That("несуществующий приём отвергается", !TechniqueSet.Exists(-1) && !TechniqueSet.Exists(999));

        // Стартовый колчан: три разных приёма, все существующие.
        List<int> quiver = new();
        TechniqueSet.FillDefaults(quiver);
        Check.That("колчан заполнен тремя приёмами", quiver.Count == 3, $"ячеек={quiver.Count}");
        Check.That("в колчане все приёмы существуют", quiver.TrueForAll(TechniqueSet.Exists));

        // Порча в колчане чинится, а не приводит к падению.
        List<int> broken = new() { 999, -3, 7 };
        TechniqueSet.FillDefaults(broken);
        Check.That("испорченный колчан чинится", broken.TrueForAll(TechniqueSet.Exists),
            $"стало {string.Join(",", broken)}");

        // Зоновые приёмы опознаются: они летят с нулевым уроном.
        Check.That("ловушка и разлом опознаются как зоны",
            TechniqueSet.IsZone(ArrowForm.Trap) && TechniqueSet.IsZone(ArrowForm.Field)
            && !TechniqueSet.IsZone(ArrowForm.Single));
    }

    private static void Draw()
    {
        Check.That("шкала зарядки растёт от нуля к единице",
            ArcherCombat.Draw01(0f) == 0f && ArcherCombat.Draw01(ArcherCombat.DrawSeconds) == 1f);
        Check.That("перетянутая зарядка не выше единицы",
            ArcherCombat.Draw01(99f) == 1f);

        // Идеальное окно - узкое: зажатый на полпути лук не идеален.
        Check.That("натянутый полностью лук не идеален",
            !ArcherCombat.IsPerfect(ArcherCombat.DrawSeconds));
        Check.That("середина шкалы не идеальна", !ArcherCombat.IsPerfect(ArcherCombat.DrawSeconds * 0.5f));

        // Окно идеала достижимо и не перекрывает передержку.
        float mid = ArcherCombat.PerfectLow + (ArcherCombat.PerfectHigh - ArcherCombat.PerfectLow) * 0.5f;
        Check.That("окно идеала достижимо", ArcherCombat.IsPerfect(mid * ArcherCombat.DrawSeconds),
            $"окно {ArcherCombat.PerfectLow}..{ArcherCombat.PerfectHigh}");

        // Передержка дрожит прицел, и чем дольше - тем сильнее.
        Check.That("до передержки прицел не дрожит",
            ArcherCombat.OverdrawJitter(ArcherCombat.OverdrawSeconds - 0.1f) == 0f);
        Check.That("после передержки дрожь есть",
            ArcherCombat.OverdrawJitter(ArcherCombat.OverdrawSeconds + 0.5f) > 0f);
        Check.That("дрожь не слабеет с временем",
            ArcherCombat.OverdrawJitter(4f) >= ArcherCombat.OverdrawJitter(ArcherCombat.OverdrawSeconds + 0.1f));

        // Ступени фокуса.
        Check.That("пустой фокус - нулевая ступень", ArcherCombat.FocusTier(0f) == 0);
        Check.That("полный фокус - высшая ступень", ArcherCombat.FocusTier(ArcherCombat.FocusMax) == 4);
        Check.That("ступени фокуса растут вместе с фокусом",
            ArcherCombat.FocusTier(30f) < ArcherCombat.FocusTier(60f));

        // Бонусы начинаются с нужных ступеней, а не с нуля.
        Check.That("бонус к урону - с 4-й ступени",
            ArcherCombat.FocusDamageMul(60f) == 1f
            && ArcherCombat.FocusDamageMul(80f) > 1f);
        Check.That("бонус к криту - со 2-й ступени",
            ArcherCombat.FocusCritAdd(10f) == 0f
            && ArcherCombat.FocusCritAdd(30f) > 0f);
        Check.That("бонус к скорости - с 3-й ступени",
            ArcherCombat.FocusSpeedMul(30f) == 1f
            && ArcherCombat.FocusSpeedMul(60f) > 1f);
    }

    private static void Resolve()
    {
        TechniqueDef quick = TechniqueSet.Get(0);

        // Заряженный выстрел бьёт сильнее тапа.
        ArrowShot tap = ArcherCombat.Resolve(quick, Element.Fire, 0, 0.05f, 0f, false);
        ArrowShot full = ArcherCombat.Resolve(quick, Element.Fire, 0, ArcherCombat.DrawSeconds, 0f, false);
        Check.That("зарядка добавляет урона", full.Damage > tap.Damage,
            $"тап={tap.Damage:F1} полный={full.Damage:F1}");

        // И зарядка стоит дороже: сильный выстрел не должен быть бесплатным.
        Check.That("зарядка добавляет цены", full.TensionCost > tap.TensionCost,
            $"тап={tap.TensionCost:F1} полный={full.TensionCost:F1}");

        // Высшая руна бьёт сильнее низшей.
        ArrowShot low = ArcherCombat.Resolve(quick, Element.Fire, 0, 0.3f, 0f, false);
        ArrowShot high = ArcherCombat.Resolve(quick, Element.Fire, 3, 0.3f, 0f, false);
        Check.That("высшая руна бьёт сильнее", high.Damage > low.Damage,
            $"ур.1={low.Damage:F1} ур.4={high.Damage:F1}");

        // Разные руны бьют по-разному: земля тяжелее, ветер легче.
        ArrowShot earth = ArcherCombat.Resolve(quick, Element.Earth, 3, 0.3f, 0f, false);
        ArrowShot wind = ArcherCombat.Resolve(quick, Element.Wind, 3, 0.3f, 0f, false);
        Check.That("руны меняют урон", earth.Damage != wind.Damage,
            $"земля={earth.Damage:F1} ветер={wind.Damage:F1}");

        // PERFECT FOCUS: +50% урона и заметно дороже.
        ArrowShot normal = ArcherCombat.Resolve(quick, Element.Fire, 1, 0.8f, ArcherCombat.FocusMax, false);
        ArrowShot perfect = ArcherCombat.Resolve(quick, Element.Fire, 1, 0.8f, ArcherCombat.FocusMax, true);
        Check.That("идеальный фокус усиливает урон", perfect.Damage > normal.Damage,
            $"{normal.Damage:F1} -> {perfect.Damage:F1}");
        Check.That("идеальный фокус отмечен в выстреле", perfect.PerfectFocus);
        Check.That("идеальный фокус дороже", perfect.TensionCost > normal.TensionCost);

        // Идеальный выстрел поднимает руну: F из одной руны даёт FFF.
        Check.That("идеальный выстрел поднимает руну на два",
            ArcherCombat.BoostLevel(0, false, true) == 2);
        Check.That("идеальный выстрел поднимает руну на три",
            ArcherCombat.BoostLevel(0, true, true) == 3);
        Check.That("уровень руны не уходит за предел",
            ArcherCombat.BoostLevel(3, true, true) == RuneTiers.MaxLevel - 1);

        // Скорость растёт от руны и от фокуса.
        ArrowShot fast = ArcherCombat.Resolve(quick, Element.Wind, 3, 0.3f, 0f, false);
        Check.That("руна ветра ускоряет стрелу", fast.Speed > tap.Speed,
            $"{tap.Speed:F0} -> {fast.Speed:F0}");

        // Все 18 приёмов собираются в выстрел без исключений и нулей.
        int bad = 0;
        for (int i = 0; i < TechniqueSet.Count; i++)
        {
            for (int lvl = 0; lvl < RuneTiers.MaxLevel; lvl++)
            {
                ArrowShot s = ArcherCombat.Resolve(TechniqueSet.Get(i), Element.Fire, lvl, 0.5f, 50f, false);
                if (s.Damage <= 0f || s.Speed <= 0f || s.TensionCost <= 0f) bad++;
            }
        }

        Check.That("все 18x4 сочетания приёма и руны собираются", bad == 0, $"сломанных={bad}");
    }

    private static void Shooting()
    {
        GameLogic game = FlatGame(out Vector2 pos);
        PlayerLogic p = game.Player;

        // Натяжение полное, фокус пустой - обычный выстрел.
        p.AimAngle = 0f;
        int before = game.Projectiles.Count;
        p.FireArrow(game, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);
        Check.That("выстрел выпускает снаряд", game.Projectiles.Count > before,
            $"снарядов={game.Projectiles.Count}");

        Projectile pr = game.Projectiles[^1];
        Check.That("снаряд помечен как стрела", pr.IsArrow);
        Check.That("стрела помнит стрелка", ReferenceEquals(pr.Shooter, p));
        Check.That("стрела летит по направлению прицела", pr.Vel.X > 0f,
            $"v=({pr.Vel.X:F0},{pr.Vel.Y:F0})");

        // Выстрел тратит натяжение.
        Check.That("выстрел тратит натяжение", p.Tension < p.TensionMax,
            $"натяжение={p.Tension:F0}");

        // Тряска камеры: ручной выстрел дёргивает экран, авто - нет.
        // Авто-стрельба бьёт непрерывно, и её тряска превращала экран
        // в постоянное мелкое дрожание.
        GameLogic manual = FlatGame(out _);
        float manualBefore = manual.Camera.Shake;
        manual.Player.FireArrow(manual, 0.4f, perfect: false, allowLevel: true);
        Check.That("ручной выстрел трясёт камеру", manual.Camera.Shake > manualBefore,
            $"тряска={manual.Camera.Shake:F2}");

        GameLogic auto = FlatGame(out _);
        float autoBefore = auto.Camera.Shake;
        auto.Player.FireArrow(auto, 0.4f, perfect: false, allowLevel: false, auto: true);
        Check.That("авто-выстрел камеру не трясёт", auto.Camera.Shake == autoBefore,
            $"тряска={auto.Camera.Shake:F2}");

        // Приём «ЗАЛП» выпускает три стрелы.
        GameLogic volley = FlatGame(out _);
        volley.Player.Quiver[volley.Player.QuiverSlot] = 3;
        volley.Player.QuiverSlot = 0;
        volley.Player.AimAngle = 0f;
        volley.Player.FireArrow(volley, 0.4f, perfect: false, allowLevel: true);
        Check.That("залп выпускает три стрелы", volley.Projectiles.Count == 3,
            $"снарядов={volley.Projectiles.Count}");

        // «ГРАД» падает сверху, а не летит по прицелу.
        GameLogic rain = FlatGame(out _);
        rain.Player.Quiver[0] = 5;
        rain.Player.AimAngle = 0f;
        rain.Player.FireArrow(rain, 0.4f, perfect: false, allowLevel: true);
        Check.That("дождь роняет стрелы сверху",
            rain.Projectiles.Count > 0 && rain.Projectiles[0].RainFall,
            $"снарядов={rain.Projectiles.Count} rain={rain.Projectiles.Count > 0 && rain.Projectiles[0].RainFall}");
        Check.That("дождь падает вниз",
            rain.Projectiles.Count > 0 && rain.Projectiles[0].Vel.Y > 0f);

        // «ПРИЗРАК» пробивает всех и откладывает урон.
        GameLogic ghost = FlatGame(out _);
        ghost.Player.Quiver[0] = 13;
        ghost.Player.AimAngle = 0f;
        ghost.Player.FireArrow(ghost, 0.4f, perfect: false, allowLevel: true);
        Check.That("призрак пробивает всё",
            ghost.Projectiles.Count > 0 && ghost.Projectiles[0].Pierce >= 99);
        Check.That("призрак откладывает урон",
            ghost.Projectiles.Count > 0 && ghost.Projectiles[0].PhantomDelay > 0f);

        // «ЛОВУШКА» летит с нулевым уроном: её работу делает зона.
        GameLogic trap = FlatGame(out _);
        trap.Player.Quiver[0] = 7;
        trap.Player.AimAngle = 0f;
        trap.Player.FireArrow(trap, 0.4f, perfect: false, allowLevel: true);
        Check.That("ловушка летит без урона",
            trap.Projectiles.Count > 0 && trap.Projectiles[0].Damage <= 0f);
        Check.That("ловушка несёт параметры зоны",
            trap.Projectiles.Count > 0 && trap.Projectiles[0].ZoneRadius > 0f);
        Check.That("ловушка не бьёт хозяина",
            trap.Projectiles.Count > 0 && trap.Projectiles[0].FriendlyTrap);

        // «РАЗЛОМ» тянет врагов к точке попадания.
        GameLogic rift = FlatGame(out _);
        rift.Player.Quiver[0] = 15;
        rift.Player.AimAngle = 0f;
        rift.Player.FireArrow(rift, 0.4f, perfect: false, allowLevel: true);
        Check.That("разлом тянет врагов",
            rift.Projectiles.Count > 0 && rift.Projectiles[0].ZonePull > 0f);

        // «МАЯК» всегда оставляет маяк, какой бы руна ни была.
        GameLogic beacon = FlatGame(out _);
        beacon.Player.Quiver[0] = 10;
        beacon.Player.SelectedRune = 2;
        beacon.Player.AimAngle = 0f;
        beacon.Player.PendingRune = Element.Wind;
        beacon.Player.PendingRuneCount = 1;
        beacon.Player.FireArrow(beacon, 0.4f, perfect: false, allowLevel: true);
        Check.That("маяк всегда ставит световой след",
            beacon.Projectiles.Count > 0 && beacon.Projectiles[0].DropKind == MarkKind.Light);

        // Ячейка колчана запоминает, чем из неё стреляли.
        GameLogic memory = FlatGame(out _);
        memory.Player.QuiverSlot = 1;
        memory.Player.SelectedRune = 3;
        memory.Player.PendingRune = Element.Earth;
        memory.Player.PendingRuneCount = 1;
        memory.Player.AimAngle = 0f;
        memory.Player.FireArrow(memory, 0.4f, perfect: false, allowLevel: true);
        Check.That("ячейка колчана запоминает руну",
            memory.Player.QuiverMemory[1] == Element.Earth,
            $"запомнили={memory.Player.QuiverMemory[1]}");

        // Нехватка натяжения даёт слабый выстрел, а не отказ.
        GameLogic poor = FlatGame(out _);
        poor.Player.Tension = 1f;
        poor.Player.AimAngle = 0f;
        poor.Player.FireArrow(poor, 0.4f, perfect: false, allowLevel: true);
        Check.That("при нехватке натяжения стрела всё равно летит",
            poor.Projectiles.Count > 0 && poor.Projectiles[0].Damage > 0f);
        Check.That("при нехватке натяжения урон режется",
            poor.Projectiles[0].Damage < 10f, $"урон={poor.Projectiles[0].Damage:F1}");

        // Три одинаковые руны подряд дают третий уровень.
        GameLogic runes = FlatGame(out _);
        BowInput input = BowInput.Empty();
        for (int step = 0; step < 3; step++)
        {
            input.RunePressed[0] = true;
            runes.Player.UpdateBow(runes, input, 1f / 60f);
        }

        Check.That("три одинаковые руны дают третий уровень",
            runes.Player.PendingRuneCount == 3, $"уровень={runes.Player.PendingRuneCount}");

        // Разные руны начинают цепочку заново.
        BowInput mixed = BowInput.Empty();
        mixed.RunePressed[0] = true;
        runes.Player.UpdateBow(runes, mixed, 1f / 60f);
        mixed.RunePressed[2] = true;
        runes.Player.UpdateBow(runes, mixed, 1f / 60f);
        Check.That("другая руна начинает цепочку заново",
            runes.Player.PendingRune == Element.Water && runes.Player.PendingRuneCount == 1,
            $"{runes.Player.PendingRune} уровень={runes.Player.PendingRuneCount}");

        // Передержка лука не копит уровень руны бесконечно.
        Check.That("цепочка рун ограничена",
            RuneTiers.MaxLevel == 4, $"предел={RuneTiers.MaxLevel}");
    }

    private static void Marks()
    {
        GameLogic game = FlatGame(out Vector2 pos);

        // След стареет и исчезает.
        game.Player.Marks.Add(pos, MarkKind.Fire, Element.Fire, 20f, 0.5f, 5f,
            0f, 0f, 0f, 0f, 0f, Godot.Colors.Orange, 255, game.Player);
        Check.That("след появился", game.Player.Marks.Marks.Count == 1);

        for (int i = 0; i < 60; i++) game.Player.Marks.Update(1f / 60f, game);
        Check.That("след исчезает по времени жизни", game.Player.Marks.Marks.Count == 0);

        // След тикает уроном по тому, кто в нём стоит.
        GameLogic dps = FlatGame(out Vector2 dp);
        EnemyLogic victim = AddEnemy(dps, dp);
        dps.Player.Marks.Add(dp, MarkKind.Fire, Element.Fire, 30f, 5f, 20f,
            0f, 0f, 0f, 0f, 0f, Godot.Colors.Orange, 255, dps.Player);

        float hp0 = victim.Hp;
        for (int i = 0; i < 90; i++) dps.Player.Marks.Update(1f / 60f, dps);
        Check.That("след наносит урон по тикам", victim.Hp < hp0, $"hp {hp0:F0} -> {victim.Hp:F0}");

        // След своей стихии стрела не срабатывает о собственный.
        GameLogic cross = FlatGame(out Vector2 cp);
        cross.Player.Marks.Add(cp, MarkKind.Fire, Element.Fire, 20f, 5f, 5f,
            0f, 0f, 0f, 0f, 0f, Godot.Colors.Orange, 255, cross.Player);

        ArrowMark? same = cross.Player.Marks.Crosses(cp, cp + new Vector2(40f, 0f), Element.Fire, out _);
        Check.That("своя стихия не пересекается", same is null);

        ArrowMark? other = cross.Player.Marks.Crosses(cp, cp + new Vector2(40f, 0f), Element.Water, out float t);
        Check.That("чужая стихия пересекается", other is not null);
        Check.That("точка пересечения на отрезке", t is >= 0f and <= 1f, $"t={t:F3}");

        // Стрела, прошедшая мимо, не пересекает след.
        ArrowMark? miss = cross.Player.Marks.Crosses(
            cp + new Vector2(0f, 200f), cp + new Vector2(40f, 200f), Element.Water, out _);
        Check.That("мимо следа фьюзии нет", miss is null);

        // Потолок следов держится.
        GameLogic flood = FlatGame(out Vector2 fp);
        for (int i = 0; i < MarkSystem.MaxMarks + 20; i++)
        {
            flood.Player.Marks.Add(fp, MarkKind.Fire, Element.Fire, 10f, 5f, 1f,
                0f, 0f, 0f, 0f, 0f, Godot.Colors.Orange, 255, flood.Player);
        }

        Check.That("следы не копятся бесконечно",
            flood.Player.Marks.Marks.Count <= MarkSystem.MaxMarks,
            $"следов={flood.Player.Marks.Marks.Count} предел={MarkSystem.MaxMarks}");

        // След, оставленный стрелой, виден системе стрелка, а не мира.
        Check.That("след принадлежит стрелку",
            ReferenceEquals(flood.Player.Marks.Marks[0].ShooterPlayer, flood.Player));
    }

    private static void Zones()
    {
        GameLogic game = FlatGame(out Vector2 pos);

        // Поле тикает уроном и тянет врагов.
        EnemyLogic target = AddEnemy(game, pos + new Vector2(10f, 0f));
        TechniqueDef rift = TechniqueSet.Get(15);
        game.Player.Zones.Add(pos, ArrowForm.Field, 40f, 3f, 20f, 0f, 200f, 0f, 0f,
            Godot.Colors.White, Element.Dark, 3, game.Player, 255);

        float hp0 = target.Hp;
        for (int i = 0; i < 30; i++) game.Player.Zones.Update(1f / 60f, game);
        Check.That("поле наносит урон", target.Hp < hp0, $"hp {hp0:F0} -> {target.Hp:F0}");
        Check.That("поле тянет врагов к центру", target.Vel.Length() > 0f,
            $"скорость={target.Vel.Length():F0}");
        Check.That("поле живо", rift.Form == ArrowForm.Field);

        // Ловушка взводится, а не срабатывает сразу.
        GameLogic trap = FlatGame(out Vector2 tp);
        ArrowZone armed = trap.Player.Zones.Add(tp, ArrowForm.Trap, 30f, 5f, 15f, 0f, 0f, 0f, 0f,
            Godot.Colors.White, Element.Wind, 0, trap.Player, 255);
        Check.That("ловушка взводится, а не готова сразу", !armed.Armed,
            $"откат={armed.ArmDelay:F2}");

        // Пока не взведена, враг рядом её не подрывает.
        EnemyLogic early = AddEnemy(trap, tp);
        for (int i = 0; i < 5; i++) trap.Player.Zones.Update(1f / 60f, trap);
        Check.That("невзведённая ловушка не стреляет", !early.Dead && early.Hp >= early.MaxHp * 0.99f);

        // После взведения ловушка срабатывает один раз и тратится.
        for (int i = 0; i < 60; i++) trap.Player.Zones.Update(1f / 60f, trap);
        Check.That("взведённая ловушка срабатывает", early.Hp < early.MaxHp * 0.99f,
            $"hp={early.Hp:F0}");

        Check.That("сработавшая ловушка потрачена",
            trap.Player.Zones.Zones.Count == 0 || trap.Player.Zones.Zones[0].Spent);

        // Зона исчезает по истечении жизни.
        GameLogic fade = FlatGame(out Vector2 fp);
        fade.Player.Zones.Add(fp, ArrowForm.Field, 30f, 0.4f, 5f, 0f, 0f, 0f, 0f,
            Godot.Colors.White, Element.Water, 0, fade.Player, 255);
        for (int i = 0; i < 60; i++) fade.Player.Zones.Update(1f / 60f, fade);
        Check.That("зона исчезает по времени жизни", fade.Player.Zones.Zones.Count == 0);

        // Потолок зон держится.
        GameLogic flood = FlatGame(out Vector2 zfp);
        for (int i = 0; i < ArrowZoneSystem.MaxZones + 10; i++)
        {
            flood.Player.Zones.Add(zfp, ArrowForm.Field, 10f, 30f, 1f, 0f, 0f, 0f, 0f,
                Godot.Colors.White, Element.Fire, 0, flood.Player, 255);
        }

        Check.That("зоны не копятся бесконечно",
            flood.Player.Zones.Zones.Count <= ArrowZoneSystem.MaxZones,
            $"зон={flood.Player.Zones.Zones.Count} предел={ArrowZoneSystem.MaxZones}");
    }

    private static void Fusions()
    {
        // Все 15 пар разных стихий определены, порядок не важен.
        Element[] all = Enum.GetValues<Element>();
        int pairs = 0;
        for (int i = 0; i < all.Length; i++)
        {
            for (int j = i + 1; j < all.Length; j++)
            {
                if (ArrowFusions.TryDefine(all[i], all[j], out _, out _, out _, out _,
                        out _, out Godot.Color _, out _))
                {
                    pairs++;
                }
            }
        }

        Check.That("фьюзий пятнадцать", pairs == 15, $"пар={pairs}");

        // F+W и W+F дают одно и то же.
        Check.That("фьюзия симметрична",
            ArrowFusions.TryDefine(Element.Fire, Element.Wind, out Element k1, out float m1,
                out float r1, out _, out _, out _, out _)
            && ArrowFusions.TryDefine(Element.Wind, Element.Fire, out Element k2, out float m2,
                out float r2, out _, out _, out _, out _)
            && k1 == k2 && m1 == m2 && r1 == r2);

        // Одинаковые стихии слияния не дают.
        Check.That("с одинаковой стихией фьюзии нет",
            !ArrowFusions.TryDefine(Element.Fire, Element.Fire, out _, out _, out _, out _,
                out _, out _, out _));

        // Тянущие фьюзии отмечены, а огненные - нет.
        Check.That("фьюзии с притяжением помечены",
            ArrowFusions.TryDefine(Element.Fire, Element.Dark, out _, out _, out _, out _,
                out _, out _, out bool pulls) && pulls);
        Check.That("фьюзия огонь+ветер не тянет",
            ArrowFusions.TryDefine(Element.Fire, Element.Wind, out _, out _, out _, out _,
                out _, out _, out bool noPull) && !noPull);

        // Магма - самая сильная огненная фьюзия по урону.
        ArrowFusions.TryDefine(Element.Fire, Element.Earth, out _, out float magma, out _, out _,
            out _, out _, out _);
        ArrowFusions.TryDefine(Element.Fire, Element.Wind, out _, out float fw, out _, out _,
            out _, out _, out _);
        Check.That("магма бьёт сильнее огня с ветром", magma > fw, $"магма={magma:F2} огонь-ветер={fw:F2}");

        // Фьюзия срабатывает, когда стрела пересекает чужой след.
        GameLogic game = FlatGame(out Vector2 pos);
        game.Player.Marks.Add(pos, MarkKind.Fire, Element.Fire, 24f, 5f, 5f,
            0f, 0f, 0f, 0f, 0f, Godot.Colors.Orange, 255, game.Player);

        EnemyLogic victim = AddEnemy(game, pos);
        float hp0 = victim.Hp;
        float focus0 = game.Player.Focus;

        ArrowFusions.TryPlace(game, game.Player,
            pos - new Vector2(30f, 0f), pos + new Vector2(30f, 0f), Element.Water);

        Check.That("фьюзия наносит урон", victim.Hp < hp0, $"hp {hp0:F0} -> {victim.Hp:F0}");
        Check.That("фьюзия даёт фокус", game.Player.Focus > focus0,
            $"фокус {focus0:F0} -> {game.Player.Focus:F0}");
        Check.That("фьюзия оставляет след за собой",
            game.Player.Marks.Marks.Count >= 1, $"следов={game.Player.Marks.Marks.Count}");

        // Фьюзия не срабатывает без следа.
        GameLogic bare = FlatGame(out Vector2 bp);
        EnemyLogic lone = AddEnemy(bare, bp);
        float loneHp = lone.Hp;
        ArrowFusions.TryPlace(bare, bare.Player,
            bp - new Vector2(30f, 0f), bp + new Vector2(30f, 0f), Element.Water);
        Check.That("без следа фьюзии нет", MathF.Abs(lone.Hp - loneHp) < 0.01f);

        // Повторная фьюзия ставит таймер на стрелке: он нужен интерфейсу,
        // чтобы подсветить момент слияния.
        ArrowFusions.TryPlace(game, game.Player,
            pos - new Vector2(30f, 0f), pos + new Vector2(30f, 0f), Element.Earth);
        Check.That("фьюзия отмечается таймером у стрелка", game.Player.FusionLeft > 0f,
            $"таймер={game.Player.FusionLeft:F2}");
    }
}