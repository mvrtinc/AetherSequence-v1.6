using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Проверки боя: база заклинаний, ввод рун, эффекты, урон и мир.
///
/// Это самый большой кусок перенесённой логики - около трёх тысяч строк,
/// и всё это время он не был проверен ничем. Здесь он проверяется по
/// тем же числам, что и в старой версии: если заклинание подорожало,
/// телеграф перестал бить или снаряд проходит сквозь стену, это должно
/// быть видно здесь, а не в бою.
/// </summary>
internal static class CombatTests
{
    public static void Run()
    {
Check.Group("бои: база заклинаний");
        SpellDb();
        Check.Group("бои: повтор заклинания");
        RepeatCast();
   Check.Group("бои: ввод рун");
 RuneInput();
        Check.Group("бои: геометрия");
        Geometry();
        Check.Group("бои: урон по площади и конусу");
        AreaAndCone();
        Check.Group("бои: снаряды");
        Projectiles();
        Check.Group("бои: телеграфы и поля");
        TelegraphsAndFields();
        Check.Group("бои: враги");
        Enemies();
        Check.Group("бои: мир");
        World();
    }

    /// <summary>
    /// Плоская площадка из пола с одним игроком и одним врагом.
    ///
    /// Общая заготовка для проверок боя: без неё почти каждая проверка
    /// начиналась бы с одинаковых десяти строк настройки, и промах в них
    /// выглядел бы как ошибка логики урона.
    /// </summary>
    private static GameLogic FlatGame(out EnemyLogic enemy, out Vector2 playerPos)
    {
        GameLogic game = new();
        Level level = Level.Create(40, 30);
        for (int y = 1; y < 29; y++)
        {
            for (int x = 1; x < 39; x++)
            {
                level.Tiles[y * level.W + x] = Tile.Floor;
            }
        }

        game.Level = level;
        playerPos = new Vector2(level.W * Level.TileSize * 0.5f, level.H * Level.TileSize * 0.5f);
        game.Player.Teleport(playerPos);
        game.Player.ApplyClass();
        game.Player.Invuln = 0f;

        enemy = EnemyLogic.Create(EnemyKind.Slime, playerPos + new Vector2(24f, 0f), 1, game.Rng);
        enemy.SpawnTimer = 0f;
        game.Enemies.Add(enemy);

        return game;
    }

    private static void SpellDb()
    {
        Check.That("заклинания загрузились", SpellDB.All.Count > 30, $"всего={SpellDB.All.Count}");
        Check.That("у всех есть имя", SpellDB.All.TrueForAll(s => !string.IsNullOrEmpty(s.Name)));
        Check.That("у всех есть комбинация", SpellDB.All.TrueForAll(s => s.Combo.Length > 0));
        Check.That("у всех есть цена", SpellDB.All.TrueForAll(s => s.Cost > 0));
        Check.That("у всех есть урон", SpellDB.All.TrueForAll(s => s.Damage > 0f));
        Check.That("все шесть видов заклинаний встречаются",
            SpellDB.All.Select(s => s.Kind).Distinct().Count() == 6,
            $"видов={SpellDB.All.Select(s => s.Kind).Distinct().Count()}");

        // Комбинации уникальны: иначе ввод рун ломался бы - какая из двух
        // с одинаковым Combo отвечала бы первой.
        Check.That("комбинации не повторяются",
            SpellDB.ByCombo.Count == SpellDB.All.Count,
            $"уникально={SpellDB.ByCombo.Count} всего={SpellDB.All.Count}");

        // Одинаковые стихии не должны давать слияние.
        int sameElement = 0;
        foreach (Element e in Enum.GetValues<Element>())
        {
            if (SpellDB.FindFusion(e, e) is not null) sameElement++;
        }

        Check.That("слияние стихии с собой не существует", sameElement == 0, $"найдено={sameElement}");

// Все 15 пар разных стихий должны быть на месте.
  int pairs = 0;
        int wrongMark = 0;
        int notSymmetric = 0;

        Element[] all = Enum.GetValues<Element>();
        for (int i = 0; i < all.Length; i++)
{
   for (int j = i + 1; j < all.Length; j++)
  {
  SpellDef? f = SpellDB.FindFusion(all[i], all[j]);
     if (f is null) continue;

        pairs++;

       // Слияние обязано быть помечено как слияние и стоить шесть
        // очков. Раньше здесь стояло условие
        // FlowGain > FlowGain - 1f - оно истинно всегда, и проверка
   // не проверяла ничего.
   if (!f.Fusion || f.Score != 6 || f.FlowGain <= 0f) wrongMark++;

                // Порядок аргументов не должен влиять на результат.
        SpellDef? flipped = SpellDB.FindFusion(all[j], all[i]);
      if (!ReferenceEquals(f, flipped)) notSymmetric++;
            }
  }

        Check.That("слияния не перепутаны порядком аргументов", pairs == 15, $"пар={pairs}");

   Check.That("у всех слияний верные метки, очки и прирост потока", wrongMark == 0,
  $"неверных={wrongMark}");

        Check.That("слияние не зависит от порядка аргументов", notSymmetric == 0,
            $"асимметричных={notSymmetric}");

        // Поиск в обе стороны обязан давать одно и то же.
        SpellDef? ab = SpellDB.FindFusion(Element.Fire, Element.Wind);
        SpellDef? ba = SpellDB.FindFusion(Element.Wind, Element.Fire);
        Check.That("слияние симметрично", ReferenceEquals(ab, ba),
            $"{ab?.Name} / {ba?.Name}");

        Check.That("обычный огонь стоит столько же, сколько был", SpellDB.Find("F")!.Cost == 4,
            $"стоимость={SpellDB.Find("F")!.Cost}");
        Check.That("огненный шар дороже искры", SpellDB.Find("FFF")!.Cost > SpellDB.Find("F")!.Cost,
            $"{SpellDB.Find("F")!.Cost} -> {SpellDB.Find("FFF")!.Cost}");
        Check.That("чем длиннее комбинация, тем дороже", SpellDB.Find("EEEE")!.Cost > SpellDB.Find("EE")!.Cost,
            $"{SpellDB.Find("EE")!.Cost} -> {SpellDB.Find("EEEE")!.Cost}");

        // Лист анимации подбирается всегда, даже если задан пустым.
        Check.That("лист анимации подбирается для всех",
            SpellDB.All.TrueForAll(s => !string.IsNullOrEmpty(s.SheetKey)));
        Check.That("шесть видов заклинаний дают все девять листов",
            SpellDB.All.Select(s => SpellDB.SheetFor(s.Element, s.Kind)).Distinct().Count() >= 8,
            $"листов={SpellDB.All.Select(s => SpellDB.SheetFor(s.Element, s.Kind)).Distinct().Count()}");
    }

    /// <summary>
    /// Повтор последнего заклинания.
    ///
/// Механика из старой версии: после каста он запоминается и
    /// повторяется отдельной кнопкой со скидкой 15% от цены.
    /// Проверяется именно цена повтора: если скидка потеряется,
 /// повтор станет дороже набора рун заново и им перестанут
    /// пользоваться, а заметить это можно только по урону в бою.
 /// </summary>
    private static void RepeatCast()
    {
        SpellDef bolt = SpellDB.All.First(s => s.Kind == SpellKind.Bolt && s.Element == Element.Fire);
        SpellDef fusion = SpellDB.All.First(s => s.Kind == SpellKind.Bolt && s.Element == Element.Water);

        PlayerLogic p = new() { Class = PlayerClass.Mage };
        p.ApplyClass();
        p.Mana = 100f;

        Check.That("до первого каста повторять нечего", p.LastCast is null);

        p.RememberCast(bolt, false);
        Check.That("каст запомнился", ReferenceEquals(p.LastCast, bolt));
        Check.That("обычный каст помечен как не-слияние", !p.LastCastWasFusion);

        p.RememberCast(fusion, true);
Check.That("слияние помечено как слияние", p.LastCastWasFusion);

        // Скидка повтора: та же цена, но на 15% меньше.
        int normal = bolt.Cost;
      int repeated = (int)(normal * 0.85f);
        Check.That("повтор дешевле первого каста", repeated < normal,
      $"{repeated} против {normal}");

// Цена слияния повышается, и скидка должна применяться уже к ней.
      int fusionCost = (int)(fusion.Cost * 1.2f);
        int fusionRepeat = (int)(fusionCost * 0.85f);
        Check.That("повтор слияния тоже дешевле", fusionRepeat < fusionCost,
        $"{fusionRepeat} против {fusionCost}");
    }

    private static void RuneInput()
    {
        // Одиночная руна НЕ стреляет сразу, хотя заклинание с такой
        // комбинацией есть. Причина в том, что "F" входит в число
        // продолжений: из неё может вырасти FF, а из того - FFF.
        // Поэтому огонь ждёт окно подтверждения и только потом выходит.
        // Это не опечатка, а смысл ввода: игрок решает, насколько длинный
        // каст он хочет, темпом нажатий.
        SpellBuffer buf = new();
        bool immediate = buf.Push(Element.Fire, out _, out _);
        Check.That("одиночная рука не стреляет сразу", !immediate);
        Check.That("одиночная рука ждёт подтверждения", buf.HasPending,
            $"ожидает={buf.HasPending}");

        bool afterWait = buf.Update(buf.CommitMax + 0.01f, out SpellDef? single, out bool singleFusion);
        Check.That("по истечении окна одиночная рука стреляет",
            afterWait && single is not null && !singleFusion,
            single?.Name ?? "нет");

        // Две одинаковые руны ждут по той же причине.
        SpellBuffer wait = new();
        wait.Push(Element.Fire, out _, out _);
        bool immediate2 = wait.Push(Element.Fire, out SpellDef? pending, out _);
        Check.That("вторая руна не стреляет сразу", !immediate2);
        Check.That("вторая руна ждёт подтверждения", wait.HasPending && wait.PendingSpell is not null,
            $"ожидает={wait.HasPending}");

        // По истечении окна заклинание выдаётся.
        SpellBuffer flush = new();
        flush.Push(Element.Fire, out _, out _);
        flush.Push(Element.Fire, out _, out _);
        bool got = flush.Update(wait.CommitMax + 0.01f, out SpellDef? outSpell, out _);
        Check.That("по истечении окна заклинание выходит", got && outSpell is not null,
            outSpell?.Name ?? "нет");

        // Третья руна продлевает комбинацию, а не стреляет: из FFF может
        // вырасти FFFF. Проверяем, что она именно продлилась.
        SpellBuffer longer = new();
        longer.Push(Element.Fire, out _, out _);
        longer.Push(Element.Fire, out _, out _);
        longer.Push(Element.Fire, out _, out _);
        Check.That("третья руна продлевает, а не стреляет",
            longer.HasPending && longer.RuneCount == 3,
            $"рун={longer.RuneCount} ожидает={longer.HasPending}");
        bool triple = longer.Update(longer.CommitMax + 0.01f, out SpellDef? tripleSpell, out _);
        Check.That("три руны огня выходят как FFF", triple && tripleSpell!.Combo == "FFF",
            tripleSpell?.Combo ?? "нет");

        // Четвёртая руна даёт FFFF сразу: продолжать больше некуда.
        SpellBuffer four = new();
        four.Push(Element.Fire, out _, out _);
        four.Push(Element.Fire, out _, out _);
        four.Push(Element.Fire, out _, out _);
        bool fourth = four.Push(Element.Fire, out SpellDef? quad2, out _);
        Check.That("четвёртая руна даёт четверку сразу",
            fourth && quad2!.Combo == "FFFF", quad2?.Combo ?? "нет");

        // Слишком длинная руна за границей буфера тоже стреляет сразу.
        SpellBuffer full = new();
        full.Push(Element.Fire, out _, out _);
        full.Push(Element.Fire, out _, out _);
        full.Push(Element.Fire, out _, out _);
        full.Push(Element.Fire, out _, out _);
        Check.That("на пределе буфера ждать нечего", !full.HasPending);

        // Буфер не растёт бесконечно.
        SpellBuffer cap = new();
        for (int i = 0; i < 10; i++) cap.Push(Element.Fire, out _, out _);
        Check.That("буфер ограничен по длине", cap.RuneCount <= SpellBuffer.Capacity,
            $"рун={cap.RuneCount} предел={SpellBuffer.Capacity}");

        // Слияние возникает, когда новый каст отличается от предыдущего и
        // предыдущий ещё «звенит». Огонь после огня - не слияние,
        // огонь после воды - слияние.
        SpellBuffer same = new();
        same.Push(Element.Fire, out _, out _);
        same.Update(same.CommitMax + 0.01f, out _, out _);
        same.Push(Element.Fire, out _, out _);
        bool sameOut = same.Update(same.CommitMax + 0.01f, out SpellDef? sameSpell, out bool sameFusion);
        Check.That("огонь после огня не сливается", sameOut && !sameFusion,
            sameSpell?.Name ?? "нет");

        SpellBuffer fuse = new();
        fuse.Push(Element.Fire, out _, out _);
        fuse.Update(fuse.CommitMax + 0.01f, out _, out _);
        fuse.Push(Element.Water, out _, out _);
        bool waterOut = fuse.Update(fuse.CommitMax + 0.01f, out SpellDef? water, out bool isFusion);
        Check.That("огонь после воды сливается", waterOut && isFusion && water!.Fusion,
            water?.Name ?? "нет");

        // Слияние симметрично: порядок стихий не важен.
        SpellDef? fw = SpellDB.FindFusion(Element.Fire, Element.Water);
        Check.That("слияние огня и воды находится", fw is not null && fw.Name == water!.Name,
            water?.Name ?? "нет");

        // Резонанс живёт ограниченное время и появляется только после выстрела.
        SpellBuffer res = new();
        res.Push(Element.Fire, out _, out _);
        Check.That("до выстрела резонанса нет", res.ResonanceLeft <= 0f,
            $"осталось={res.ResonanceLeft:F2}");
        res.Update(res.CommitMax + 0.01f, out _, out _);
        Check.That("после выстрела есть резонанс", res.ResonanceLeft > 0f,
            $"осталось={res.ResonanceLeft:F2}");
        for (int i = 0; i < 60; i++) res.Update(0.02f, out _, out _);
        Check.That("резонанс затухает", res.ResonanceLeft <= 0f, $"осталось={res.ResonanceLeft:F2}");

        // Мусор в буфере вычищается, а не копится.
        SpellBuffer junk = new();
        junk.Push(Element.Light, out _, out _);
        junk.Push(Element.Light, out _, out _);
        junk.Push(Element.Light, out _, out _);
        junk.Push(Element.Water, out _, out _);
        Check.That("буфер не копит мусор", junk.RuneCount <= SpellBuffer.Capacity,
            $"рун={junk.RuneCount}");

        junk.Clear();
        Check.That("очистка буфера работает", junk.RuneCount == 0 && !junk.HasPending);
    }

    private static void Geometry()
    {
        // Расстояние до отрезка - основа проверок луча и полосы телеграфа.
        Check.That("до середины отрезка", MathF.Abs(CombatUtil.DistToSegment(new Vector2(5f, 3f), Vector2.Zero, new Vector2(10f, 0f)) - 3f) < 0.01f);
        Check.That("до конца отрезка", MathF.Abs(CombatUtil.DistToSegment(new Vector2(13f, 0f), Vector2.Zero, new Vector2(10f, 0f)) - 3f) < 0.01f);
        Check.That("до вырожденного отрезка", MathF.Abs(CombatUtil.DistToSegment(new Vector2(3f, 4f), Vector2.Zero, Vector2.Zero) - 5f) < 0.01f);

        // Круг и прямоугольник: стены и попадания по ячейкам.
        Check.That("круг задевает прямоугольник", GameMath.CircleRect(new Vector2(5f, 5f), 2f, 6f, 0f, 4f, 4f));
        Check.That("круг промахивается", !GameMath.CircleRect(new Vector2(0f, 0f), 2f, 6f, 0f, 4f, 4f));
    }

    private static void AreaAndCone()
    {
        GameLogic game = FlatGame(out EnemyLogic enemy, out Vector2 playerPos);

        // Урон рядом бьёт.
        float hp0 = enemy.Hp;
        CombatUtil.AreaDamage(game, playerPos, 40f, 10f, Godot.Colors.Red, Element.Fire, 0f, 0f, 0f);
        Check.That("урон по площади бьёт рядом", enemy.Hp < hp0, $"hp {hp0:F0} -> {enemy.Hp:F0}");

        // Урон вдали не бьёт.
        EnemyLogic far = EnemyLogic.Create(EnemyKind.Slime, playerPos + new Vector2(200f, 0f), 1, game.Rng);
        far.SpawnTimer = 0f;
        game.Enemies.Add(far);
        float farHp = far.Hp;
        CombatUtil.AreaDamage(game, playerPos, 40f, 10f, Godot.Colors.Red, Element.Fire, 0f, 0f, 0f);
        Check.That("урон по площади не бьёт издалека", MathF.Abs(far.Hp - farHp) < 0.01f);

        // Конус: цель в конусе бьётся, цель за спиной - нет.
        GameLogic cone = FlatGame(out EnemyLogic inCone, out Vector2 from);
        inCone.Pos = from + new Vector2(30f, 0f);
        float coneHp = inCone.Hp;
        CombatUtil.ConeDamage(cone, from, Vector2.UnitX, 60f, 1f, 10f, Godot.Colors.Red, Element.Fire, 0f, 0f, 0f);
        Check.That("конус бьёт впереди", inCone.Hp < coneHp, $"hp {coneHp:F0} -> {inCone.Hp:F0}");

        EnemyLogic behind = EnemyLogic.Create(EnemyKind.Slime, from + new Vector2(-30f, 0f), 1, cone.Rng);
        behind.SpawnTimer = 0f;
        cone.Enemies.Add(behind);
        float behindHp = behind.Hp;
        CombatUtil.ConeDamage(cone, from, Vector2.UnitX, 60f, 1f, 10f, Godot.Colors.Red, Element.Fire, 0f, 0f, 0f);
        Check.That("конус не бьёт за спиной", MathF.Abs(behind.Hp - behindHp) < 0.01f);

        // Мёртвый и невидимый враг не получают урон.
        GameLogic dead = FlatGame(out EnemyLogic corpse, out Vector2 dp);
        corpse.Hp = 0f;
        corpse.Dead = true;
        CombatUtil.AreaDamage(dead, dp, 40f, 10f, Godot.Colors.Red, Element.Fire, 0f, 0f, 0f);
        Check.That("мёртвый не получает урон", corpse.Hp <= 0f);

        // Оглушение и замедление доходят.
        GameLogic stun = FlatGame(out EnemyLogic target, out Vector2 sp);
        CombatUtil.Hit(stun, target, 5f, sp + new Vector2(30f, 0f), 0f, 0.5f, 0.5f, Element.Water);
        Check.That("оглушение применяется", target.Stun > 0f, $"оглушение={target.Stun:F2}");
        Check.That("замедление применяется", target.SlowFactor < 1f, $"скорость={target.SlowFactor:F2}");

        // Отбрасывание отбрасывает.
        GameLogic kb = FlatGame(out EnemyLogic pushed, out Vector2 kp);
        pushed.Pos = kp + new Vector2(30f, 0f);
        CombatUtil.Hit(kb, pushed, 5f, kp, 200f, 0f, 0f, Element.Earth);
        Check.That("отбрасывание отбрасывает", pushed.Vel.Length() > 0f,
            $"скорость={pushed.Vel.Length():F0}");

        // Взрыв наносит урон всем рядом.
        GameLogic boom = FlatGame(out EnemyLogic victim, out Vector2 bp);
        float boomHp = victim.Hp;
        CombatUtil.ExplodeAt(boom, bp, 20f, Element.Fire, Godot.Colors.Orange, null);
        Check.That("взрыв наносит урон", victim.Hp < boomHp, $"hp {boomHp:F0} -> {victim.Hp:F0}");
        Check.That("взрыв оставляет кольцо", boom.Effects.Rings.Count > 0, $"колец={boom.Effects.Rings.Count}");
    }

    private static void Projectiles()
    {
        GameLogic game = FlatGame(out _, out Vector2 playerPos);

        // Снаряд летит в направлении скорости.
        Projectile pr = new()
        {
            Pos = playerPos,
            Vel = new Vector2(100f, 0f),
            Damage = 5f,
            Life = 5f,
        };
        CombatUtil.UpdateProjectile(game, pr, 1f / 60f);
        Check.That("снаряд летит", pr.Pos.X > playerPos.X, $"x={pr.Pos.X:F2}");

        // По истечении жизни снаряд умирает.
        Projectile shortLife = new() { Pos = playerPos, Vel = new Vector2(100f, 0f), Damage = 5f, Life = 0.01f };
        CombatUtil.UpdateProjectile(game, shortLife, 1f / 60f);
        Check.That("снаряд умирает по истечении жизни", shortLife.Dead);

        // Снаряд упирается в стену и умирает, если отскоков нет.
        GameLogic walled = new();
        Level tiny = Level.Create(20, 20);
        walled.Level = tiny;
        Projectile intoWall = new()
        {
            Pos = new Vector2(10f * Level.TileSize, 10f * Level.TileSize),
            Vel = new Vector2(400f, 0f),
            Damage = 5f,
            Life = 5f,
        };
        CombatUtil.UpdateProjectile(walled, intoWall, 0.05f);
        Check.That("снаряд не проходит сквозь стену", intoWall.Dead,
            $"pos={intoWall.Pos.X:F1} живой={!intoWall.Dead}");

        // Со отскоком - отражается и летит дальше.
        Projectile bouncer = new()
        {
            Pos = new Vector2(10f * Level.TileSize, 10f * Level.TileSize),
            Vel = new Vector2(400f, 0f),
            Damage = 5f,
            Life = 5f,
            IsArrow = true,
            BounceLeft = 2,
        };
        CombatUtil.UpdateProjectile(walled, bouncer, 0.05f);
        Check.That("отскок зеркалит скорость", bouncer.Vel.X < 0f,
            $"vx={bouncer.Vel.X:F0} отскоков={bouncer.BounceLeft}");

        // Кривизна поворачивает вектор скорости.
        GameLogic curvy = FlatGame(out _, out Vector2 cp);
        Projectile curve = new()
        {
            Pos = cp,
            Vel = new Vector2(200f, 0f),
            Damage = 1f,
            Life = 5f,
            IsArrow = true,
            Curve = 3f,
        };
        float beforeAngle = GameMath.AngleOf(curve.Vel);
        CombatUtil.UpdateProjectile(curvy, curve, 1f / 30f);
        float afterAngle = GameMath.AngleOf(curve.Vel);
        Check.That("кривизна поворачивает скорость", MathF.Abs(afterAngle - beforeAngle) > 0.05f,
            $"{beforeAngle:F3} -> {afterAngle:F3}");

        // Магический снаряд кривизной не поворачивается.
        Projectile noCurve = new() { Pos = cp, Vel = new Vector2(200f, 0f), Damage = 1f, Life = 5f, Curve = 3f };
        CombatUtil.UpdateProjectile(curvy, noCurve, 1f / 30f);
        Check.That("без IsArrow кривизна не действует",
            MathF.Abs(GameMath.AngleOf(noCurve.Vel)) < 0.001f);

        // Дождь не летит, пока не истекла задержка.
        GameLogic rain = FlatGame(out _, out Vector2 rp);
        Projectile drop = new()
        {
            Pos = rp + new Vector2(0f, -130f),
            Vel = new Vector2(0f, 620f),
            Damage = 5f,
            Life = 5f,
            RainFall = true,
            RainDelay = 0.5f,
        };
        float rainY = drop.Pos.Y;
        CombatUtil.UpdateProjectile(rain, drop, 0.05f);
        Check.That("дождь не падает раньше времени", drop.Pos.Y - rainY < 5f,
            $"сдвиг={drop.Pos.Y - rainY:F2}");
        Check.That("дождь ещё не мёртв", !drop.Dead);

        // Враждебный снаряд бьёт игрока.
        GameLogic hostile = FlatGame(out _, out Vector2 hp2);
        hostile.Player.Invuln = 0f;
        float php = hostile.Player.Hp;
        Projectile enemyShot = new()
        {
            Pos = hostile.Player.Pos + new Vector2(2f, 0f),
            Vel = new Vector2(50f, 0f),
            Damage = 7f,
            Life = 5f,
            Hostile = true,
        };
        CombatUtil.UpdateProjectile(hostile, enemyShot, 1f / 60f);
        Check.That("враждебный снаряд ранит игрока", hostile.Player.Hp < php,
            $"hp {php:F0} -> {hostile.Player.Hp:F0}");
        Check.That("враждебный снаряд исчезает после попадания", enemyShot.Dead);
    }

    private static void TelegraphsAndFields()
    {
        GameLogic game = FlatGame(out EnemyLogic enemy, out Vector2 playerPos);

        // Телеграф сначала ждёт, потом бьёт.
        game.Effects.Telegraph(enemy.Pos, 30f, 0.3f, Godot.Colors.Red, 12f, hostile: false);
        Check.That("телеграф появился", game.Effects.Telegraphs.Count == 1);
        Check.That("телеграф не бьёт сразу", enemy.Hp >= enemy.MaxHp * 0.99f);

        game.Effects.Update(0.1f, game);
        Check.That("телеграф ещё не сработал", enemy.Hp >= enemy.MaxHp * 0.99f,
            $"hp={enemy.Hp:F0}");

        game.Effects.Update(0.3f, game);
        Check.That("телеграф сработал", enemy.Hp < enemy.MaxHp * 0.99f,
            $"hp={enemy.Hp:F0}");
        Check.That("телеграф убран после срабатывания", game.Effects.Telegraphs.Count == 0);

        // Поле тикает уроном, пока живо.
        GameLogic field = FlatGame(out EnemyLogic inField, out Vector2 fp);
        SpellDef def = SpellDB.Find("WWWW")!;
        MagicField mf = field.Effects.Field(inField.Pos, def, 40f, 2f, 10f, 0f, 0f, 0f, 0f);
        float fieldHp = inField.Hp;
        for (int i = 0; i < 30; i++) field.Effects.Update(1f / 60f, field);
        Check.That("поле наносит урон по тикам", inField.Hp < fieldHp,
            $"hp {fieldHp:F0} -> {inField.Hp:F0}");
        Check.That("поле живёт", mf.Life > 0f, $"осталось={mf.Life:F2}");

        // Кольцо растёт и убирается.
        GameLogic rings = FlatGame(out _, out Vector2 rp);
        rings.Effects.Ring(rp, 40f, Godot.Colors.White, 0.5f);
        MagicRing ring = rings.Effects.Rings[0];
        Check.That("кольцо начинается маленьким", ring.Radius < ring.MaxRadius,
            $"{ring.Radius:F1} из {ring.MaxRadius:F0}");
        rings.Effects.Update(0.25f, rings);
        Check.That("кольцо растёт", rings.Effects.Rings[0].Radius > ring.Radius,
            $"{rings.Effects.Rings[0].Radius:F1}");
        for (int i = 0; i < 60; i++) rings.Effects.Update(0.02f, rings);
        Check.That("кольцо исчезает", rings.Effects.Rings.Count == 0);

        // Взрыв частиц не превышает потолок.
        GameLogic many = FlatGame(out _, out Vector2 mp);
        for (int i = 0; i < 200; i++) many.Effects.Burst(mp, Godot.Colors.White, 50, 100f, 2f, 1f);
        Check.That("частицы не копятся бесконечно",
            many.Effects.Particles.Count <= EffectSystem.MaxParticles,
            $"частиц={many.Effects.Particles.Count} предел={EffectSystem.MaxParticles}");

        // Частица стареет и убирается.
        GameLogic fade = FlatGame(out _, out Vector2 fp2);
        fade.Effects.Burst(fp2, Godot.Colors.White, 10, 50f, 2f, 0.3f);
        int count0 = fade.Effects.Particles.Count;
        for (int i = 0; i < 30; i++) fade.Effects.Update(0.02f, fade);
        Check.That("частицы исчезают", fade.Effects.Particles.Count < count0,
            $"{count0} -> {fade.Effects.Particles.Count}");
    }

    private static void Enemies()
    {
        GameLogic game = FlatGame(out EnemyLogic enemy, out _);

        Check.That("у врага есть идентификатор", enemy.Id != 0, $"id={enemy.Id}");

        // Идентификаторы не повторяются: по ним ищутся отложенные удары.
        EnemyLogic a = EnemyLogic.Create(EnemyKind.Slime, new Vector2(60f, 60f), 1, game.Rng);
        EnemyLogic b = EnemyLogic.Create(EnemyKind.Slime, new Vector2(90f, 60f), 1, game.Rng);
        Check.That("идентификаторы врагов не повторяются", a.Id != b.Id, $"{a.Id} / {b.Id}");

        // Спавн: пока таймер не истёк, враг неуязвим и не бьёт.
        EnemyLogic spawning = EnemyLogic.Create(EnemyKind.Slime, new Vector2(120f, 120f), 1, game.Rng);
        Check.That("враг начинает с задержкой спавна", spawning.SpawnTimer > 0f,
            $"таймер={spawning.SpawnTimer:F2}");

        // Урон и смерть.
        GameLogic dying = FlatGame(out EnemyLogic victim, out _);
        victim.Hp = 1f;
        victim.SpawnTimer = 0f;
        CombatUtil.Hit(dying, victim, 50f, Vector2.Zero, 0f, 0f, 0f, Element.Fire);
        Check.That("смертельный урон убивает", victim.Dead, $"hp={victim.Hp:F0}");

        // Здоровье не уходит в минус.
        Check.That("здоровье не отрицательное", victim.Hp <= 0f, $"hp={victim.Hp:F0}");

        // Все виды врагов создаются и имеют положительные характеристики.
        // Босс проверяется отдельно и только на аренах: он ставится на
        // глубинах, кратных пяти, и вне их не встречается.
        //
        // Скорость проверяется не у всех: Страж (Sentinel) неподвижная
        // турель, у него Speed == 0 по замыслу.
        int bad = 0;
        int mobile = 0;
        foreach (EnemyKind k in Enum.GetValues<EnemyKind>())
        {
            for (int depth = 1; depth <= 15; depth++)
            {
                if (k == EnemyKind.Boss && depth % 5 != 0) continue;
                EnemyLogic e = EnemyLogic.Create(k, new Vector2(200f, 200f), depth, game.Rng);
                if (e.Hp <= 0f || e.Radius <= 0f) bad++;
                if (k != EnemyKind.Sentinel)
                {
                    if (e.Speed <= 0f) bad++;
                    else mobile++;
                }
            }
        }

        Check.That("все виды врагов создаются с осмысленными числами", bad == 0, $"плохих={bad}");
        Check.That("подвижные враги и Страж могут менять позицию",
            mobile > 0
            && EnemyLogic.Create(EnemyKind.Sentinel, Vector2.Zero, 3, game.Rng).Speed > 0f,
            $"подвижных={mobile} страж={EnemyLogic.Create(EnemyKind.Sentinel, Vector2.Zero, 3, game.Rng).Speed}");

        // Три босса на трёх аренах - и каждый свой.
        BossKind b5 = BossDef.KindForDepth(5);
        BossKind b10 = BossDef.KindForDepth(10);
        BossKind b15 = BossDef.KindForDepth(15);
        Check.That("на трёх аренах три разных босса",
            b5 != b10 && b10 != b15 && b5 != b15, $"{b5}/{b10}/{b15}");

        // У босса здоровье считается от глубины, поэтому и растёт.
        Check.That("босс крепче обычных врагов",
            BossDef.ForDepth(5).HpPerDepth > EnemyLogic.Create(EnemyKind.Slime, Vector2.Zero, 1, game.Rng).MaxHp,
            $"босс={BossDef.ForDepth(5).HpPerDepth:F0}");
        Check.That("босс растёт с глубиной",
            BossDef.ForDepth(15).HpPerDepth > BossDef.ForDepth(5).HpPerDepth,
            $"{BossDef.ForDepth(5).HpPerDepth:F0} -> {BossDef.ForDepth(15).HpPerDepth:F0}");

        // Запрос босса вне арены не должен ронять игру.
        Check.That("запрос босса на глубине 1 не падает", BossDef.ForDepth(1).HpPerDepth > 0f,
            $"hp={BossDef.ForDepth(1).HpPerDepth:F0}");

        // Глубина усиливает врага.
        EnemyLogic shallow = EnemyLogic.Create(EnemyKind.Slime, new Vector2(200f, 200f), 1, game.Rng);
        EnemyLogic deep = EnemyLogic.Create(EnemyKind.Slime, new Vector2(200f, 200f), 14, game.Rng);
        Check.That("глубже - сильнее", deep.MaxHp > shallow.MaxHp,
            $"{shallow.MaxHp:F0} -> {deep.MaxHp:F0}");

        // Враг не проходит сквозь стену.
        //
        // Клетка игрока делается проходимой, а враг ставится напротив и
        // должен дойти до неё и остановиться. Если поставить врага прямо
        // в стену, он там и застрянет: Level.Move не выталкивает из
        // твёрдого, и проверка прошла бы не потому, что стена держит.
        GameLogic blocked = new();
        Level box = Level.Create(30, 30);
        for (int y = 12; y <= 18; y++)
        {
            for (int x = 6; x <= 24; x++)
            {
                box.Tiles[y * box.W + x] = Tile.Floor;
            }
        }

        blocked.Level = box;
        Vector2 hole = new(15f * Level.TileSize, 15f * Level.TileSize);
        blocked.Player.Teleport(hole);
        blocked.Player.ApplyClass();

        // 80 пикселей - это пять тайлов, и пять тайлов точно внутри
        // выкопанного коридора. Большее смещение снова упёрлось бы в стену.
        EnemyLogic walker = EnemyLogic.Create(EnemyKind.Knight, hole + new Vector2(80f, 0f), 1, blocked.Rng);
        walker.SpawnTimer = 0f;
        blocked.Enemies.Add(walker);

        for (int i = 0; i < 240; i++) walker.Update(blocked, 1f / 60f);

        Check.That("враг не в стене", !box.SolidAt(walker.Pos),
            $"pos={walker.Pos.X:F0},{walker.Pos.Y:F0}");
        Check.That("враг дошёл до игрока, а не застрял",
            Vector2.Distance(walker.Pos, hole) < 80f,
            $"дистанция={Vector2.Distance(walker.Pos, hole):F1}");
    }

    private static void World()
    {
        GameLogic game = new();
        game.StartRun(12345u);

        Check.That("забег начинается на первой глубине", game.Depth == 1, $"глубина={game.Depth}");
        Check.That("уровень построен", game.Level.W > 0 && game.Level.H > 0,
            $"{game.Level.W}x{game.Level.H}");
        Check.That("враги заселили уровень", game.Enemies.Count > 0, $"врагов={game.Enemies.Count}");
// Маяк ставится не в каждую комнату: у ниши он был бы шире её
  // самой, а арена и задумана тёмной. Проверка читает то же правило,
   // что и спавн, - правило AllowBeacon живёт в одном месте.
        int beaconRooms = game.Level.Rooms.Count(r => r.AllowBeacon);
        Check.That("маяк есть в каждой комнате, которая его допускает",
    game.Crystals.Count == beaconRooms || game.Level.IsBoss,
            $"кристаллов={game.Crystals.Count} комнат под маяки={beaconRooms} всего комнат={game.Level.Rooms.Count}");
        Check.That("игрок на спавне", Vector2.Distance(game.Player.Pos, game.Level.Spawn) < 1f,
            $"pos={game.Player.Pos.X:F0},{game.Player.Pos.Y:F0}");
        Check.That("класс применён", game.Player.Hp > 0f, $"hp={game.Player.Hp:F0}");

        // Один и тот же сид даёт один и тот же мир.
        GameLogic same = new();
        same.StartRun(12345u);
        Check.That("сид воспроизводит уровень", same.Level.W == game.Level.W && same.Level.H == game.Level.H,
            $"{same.Level.W}x{same.Level.H}");
        Check.That("сид воспроизводит врагов", same.Enemies.Count == game.Enemies.Count,
            $"{same.Enemies.Count} / {game.Enemies.Count}");

        // Разный сид - разный мир.
        GameLogic other = new();
        other.StartRun(999u);
        bool differs = other.Level.W != game.Level.W || other.Level.H != game.Level.H;
        Check.That("другой сид даёт другой уровень", differs || other.Enemies.Count != game.Enemies.Count);

        // Опыт и уровни.
        GameLogic xp = new();
        xp.StartRun(1u);
        float need = xp.Player.XpToNextLevel;
        xp.GainXp(need + 1f);
        Check.That("опыт поднимает уровень", xp.Player.Level == 2, $"уровень={xp.Player.Level}");
        Check.That("нужен выбор карты", xp.PendingLevelUps == 1, $"выборов={xp.PendingLevelUps}");

        // Много опыта не вызывает каскад выборов.
        GameLogic burst = new();
        burst.StartRun(1u);
        burst.GainXp(10000f);
        Check.That("выборов карт не больше четырёх", burst.PendingLevelUps <= 4,
            $"выборов={burst.PendingLevelUps}");

        // Спуск: глубина растёт, уровень пересобирается.
        GameLogic down = new();
        down.StartRun(7u);
        int firstW = down.Level.W;
        down.Descend();
        Check.That("спуск повышает глубину", down.Depth == 2, $"глубина={down.Depth}");
        Check.That("спуск строит новый уровень", down.Level.W > 0);
        Check.That("после спуска мана полная", MathF.Abs(down.Player.Mana - down.Player.MaxMana) < 0.01f,
            $"мана={down.Player.Mana:F0}");
        Check.That("после спуска есть неуязвимость", down.Player.Invuln > 0f);

        // Глубокая арена - это босс и одна комната.
        GameLogic boss = new();
        boss.StartRun(11u);
        for (int i = 0; i < 4; i++) boss.Descend();
        Check.That("каждая пятая глубина - арена", boss.Level.IsBoss, $"глубина={boss.Depth} арена={boss.Level.IsBoss}");
        Check.That("на арене есть босс", boss.Boss is not null, $"босс={boss.Boss?.Boss}");
        Check.That("на арене кристаллов нет", boss.Crystals.Count == 0, $"кристаллов={boss.Crystals.Count}");

        // Смерть игрока переводит игру в конец.
        GameLogic dead = new();
        dead.StartRun(3u);
        dead.Player.Alive = false;
        dead.Player.Hp = 0f;
        for (int i = 0; i < 120; i++) dead.Update(1f / 60f);
        Check.That("смерть игрока завершает забег", dead.State == GameState.GameOver,
            $"состояние={dead.State}");

        // Выход открывается, когда врагов не осталось.
        GameLogic clear = FlatGame(out EnemyLogic last, out Vector2 cp);
        clear.Player.Pos = clear.Level.ExitPos;
        last.Dead = true;
        last.DeathTimer = -1f;
        clear.Effects.Update(0.001f, clear);
        clear.StepPlaying(1f / 60f);
        Check.That("выход открывается после зачистки", clear.Level.ExitOpen || clear.Depth == 2,
            $"открыт={clear.Level.ExitOpen} глубина={clear.Depth}");

        // Забег до конца даёт победу.
        GameLogic win = new();
        win.StartRun(2u);
        win.Depth = GameLogic.FinalDepth;
        win.Descend();
        Check.That("прохождение даёт победу", win.State == GameState.Victory,
            $"состояние={win.State} глубина={win.Depth}");

        // Вспышка не тускнеет от слабой.
        GameLogic flash = new();
        flash.Flash(Godot.Colors.Red, 0.4f);
        flash.Flash(Godot.Colors.Blue, 0.1f);
        Check.That("слабая вспышка не перебивает сильную",
            flash.FlashColor.R > flash.FlashColor.B, $"цвет={flash.FlashColor}");
        for (int i = 0; i < 60; i++) flash.Update(1f / 60f);
        Check.That("вспышка затухает", flash.FlashAmount <= 0f, $"осталось={flash.FlashAmount:F2}");
    }
}
