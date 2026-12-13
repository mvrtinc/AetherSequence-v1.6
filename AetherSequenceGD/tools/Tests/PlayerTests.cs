using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Проверки логики игрока.
///
/// Логика вынесена из узла именно ради этого файла: перемещение и урон
/// ломаются чаще всего, а в узле Godot их нельзя проверить, не запустив
/// движок. Числа проверяются те же, что в старой версии, - если рывок
/// или неуязвимость поедут, это должно быть видно здесь, а не в игре.
/// </summary>
internal static class PlayerTests
{
    public static void Run()
    {
        Check.Group("игрок: движение");
        Movement();
        Check.Group("игрок: рывок");
        Dash();
        Check.Group("игрок: урон и лечение");
        Damage();
        Check.Group("игрок: классы");
        Classes();
    }

    /// <summary>Ровная площадка из пола, чтобы стены не мешали замеру.</summary>
    private static Level FlatRoom()
    {
        Level level = Level.Create(40, 30);
        for (int y = 1; y < 29; y++)
        {
            for (int x = 1; x < 39; x++)
            {
                level.Tiles[y * level.W + x] = Tile.Floor;
            }
        }

        return level;
    }

    private static PlayerLogic NewPlayer(Level level)
    {
        PlayerLogic p = new();
        p.Teleport(new Vector2(level.W * Level.TileSize * 0.5f, level.H * Level.TileSize * 0.5f));
        return p;
    }

    private static void Movement()
    {
        Level level = FlatRoom();

        // Разгон: первые шаги игрок ещё не выходит на максимум, но
        // уже двигается в сторону нажатия.
        PlayerLogic p = NewPlayer(level);
        Vector2 start = p.Pos;
        for (int i = 0; i < 5; i++) p.Update(level, Vector2.UnitX, 0f, false, 1f / 60f);
        Check.That("рывок вправо сдвигает", p.Pos.X > start.X,
            $"<{start.X:F1} {start.Y:F1}> -> <{p.Pos.X:F1} {p.Pos.Y:F1}>");

        // Максимальная скорость ограничена сверху.
        for (int i = 0; i < 300; i++) p.Update(level, Vector2.UnitX, 0f, false, 1f / 60f);
        Check.That("скорость не выше 132", p.Vel.Length() <= MoveTuning.MaxSpeed + 0.5f,
            $"скорость={p.Vel.Length():F1}");

        // Без ввода игрок тормозит и останавливается, а не улетает.
        for (int i = 0; i < 120; i++) p.Update(level, Vector2.Zero, 0f, false, 1f / 60f);
        Check.That("без ввода останавливается", p.Vel.Length() < 1f,
            $"скорость={p.Vel.Length():F2}");

        // Инерция: при отпускании клавиши игрок ещёsome время едет.
        PlayerLogic coast = NewPlayer(level);
        for (int i = 0; i < 120; i++) coast.Update(level, Vector2.UnitX, 0f, false, 1f / 60f);
        float before = coast.Pos.X;
        coast.Update(level, Vector2.Zero, 0f, false, 1f / 60f);
        Check.That("после отпускания есть инерция", coast.Pos.X > before,
            $"сдвиг за кадр={coast.Pos.X - before:F2}");

        // Стена держит.
        //
        // Ставим игрока в проходимый тайл, а не вплотную к стене: если
        // точка окажется внутри стены, Level.Move не сдвинет игрока вообще,
        // и проверка пройдёт не потому, что стена его держит, а потому
        // что он застрял.
        Level boxed = FlatRoom();
        PlayerLogic wall = NewPlayer(boxed);
        wall.Teleport(new Vector2(
            (boxed.W - 3) * Level.TileSize,
            boxed.H * Level.TileSize * 0.5f));
        for (int i = 0; i < 400; i++) wall.Update(boxed, Vector2.UnitX, 0f, false, 1f / 60f);
        float limit = (boxed.W - 1) * Level.TileSize - wall.Radius;
        Check.That("стена не пускает за периметр", wall.Pos.X <= limit + 0.5f,
            $"<{wall.Pos.X:F1}> предел={limit:F1}");

        // Ман�� восстанавливается после задержки.
        PlayerLogic mana = NewPlayer(level);
        mana.Mana = 10f;
        mana.ManaRegenDelay = 0f;
        for (int i = 0; i < 60; i++) mana.Update(level, Vector2.Zero, 0f, false, 1f / 60f);
        Check.That("мана регенерирует", mana.Mana > 10f, $"мана={mana.Mana:F1}");
        Check.That("мана не выше потолка", mana.Mana <= mana.MaxMana, $"мана={mana.Mana:F1}");
    }

    private static void Dash()
    {
        Level level = FlatRoom();

        // Рывок по нажатию.
        //
        // Порядок в Update повторяет старый: сначала считается скорость,
        // потом TryDash, потом движение. Поэтому в самом кадре нажатия
        // скорость ещё ходовая - рывок разгоняется со следующего кадра.
        // Проверять нужно второй кадр, иначе проверка врала бы.
        PlayerLogic p = NewPlayer(level);
        p.Mana = 100f;
        p.Update(level, Vector2.UnitX, 0f, true, 1f / 60f);
        Check.That("рывок стартует", p.Dashing, $"рывок={p.Dashing}");
        Check.That("рывок тратит ману", p.Mana <= 100f - 1f,
            $"мана={p.Mana:F1}");

        p.Update(level, Vector2.UnitX, 0f, false, 1f / 60f);
        Check.That("рывок быстрее ходьбы", p.Vel.Length() >= MoveTuning.DashSpeed - 1f,
            $"скорость={p.Vel.Length():F1}");

        // Рывок даёт неуязвимость.
        Check.That("рывок даёт неуязвимость", p.Invuln >= MoveTuning.DashInvuln - 0.01f,
            $"неуязвимость={p.Invuln:F2}");

        // Рывок заканчивается сам. Ждём 0.23 с: рывок длится 0.18 с, а
        // перезарядка 0.40 с - этого хватает, чтобы рывок уже кончился,
        // но ещё не истёк откат. 30 кадров ждать нельзя: это 0.5 с,
        // откат успел бы пройти и проверка стала бы бессмысленной.
        for (int i = 0; i < 14; i++) p.Update(level, Vector2.UnitX, 0f, false, 1f / 60f);
        Check.That("рывок заканчивается", !p.Dashing, $"рывок={p.Dashing}");

        // Перезарядка не даёт рывнуть второй раз сразу.
        float manaAfter = p.Mana;
        p.Update(level, Vector2.UnitX, 0f, true, 1f / 60f);
        Check.That("рывок на перезарядке не срабатывает", !p.Dashing, $"рывок={p.Dashing}");
        Check.That("перезарядка не тратит ману", MathF.Abs(p.Mana - manaAfter) < 5f,
            $"мана {manaAfter:F1} -> {p.Mana:F1}");

        // Без клавиш движения рывок идёт в сторону прицела.
        // Прицел -PI/2 смотрит вверх, потому что Y растёт вниз.
        PlayerLogic aimed = NewPlayer(level);
        aimed.Mana = 100f;
        aimed.Update(level, Vector2.Zero, -MathF.PI * 0.5f, true, 1f / 60f);
        Check.That("рывок без движения идёт по прицелу", aimed.DashDir.Y < -0.9f,
            $"направление=<{aimed.DashDir.X:F2} {aimed.DashDir.Y:F2}>");

        // Разгон после рывка не остаётся: игрок возвращается к обычному движению.
        for (int i = 0; i < 60; i++) aimed.Update(level, Vector2.Zero, -MathF.PI * 0.5f, false, 1f / 60f);
        Check.That("после рывка скорость обычная", aimed.Vel.Length() < MoveTuning.DashSpeed,
            $"скорость={aimed.Vel.Length():F1}");
    }

    private static void Damage()
    {
        Level level = FlatRoom();

        // Обычный урон.
        //
        // Invuln обязательно снимаем: Teleport ставит 0.6 с неуязвимости
        // на спавне, чтобы игрок не получил урон в первый же кадр, и без
        // этого урон проходил бы только на третий вызов - проверка
        // врала бы ровно настолько, что ошибку в уроне не заметить.
        PlayerLogic p = NewPlayer(level);
        p.ApplyClass();
        p.Invuln = 0f;
        float hp0 = p.Hp;
        p.TakeDamage(10f, p.Pos + new Vector2(10f, 0f));
        Check.That("урон снимает здоровье", MathF.Abs(p.Hp - (hp0 - 10f)) < 0.01f,
            $"hp {hp0:F0} -> {p.Hp:F0}");
        Check.That("урон даёт вспышку", p.HitFlash > 0f, $"вспышка={p.HitFlash:F2}");

        // Неуязвимость после попадания.
        float hp1 = p.Hp;
        p.TakeDamage(10f, p.Pos + new Vector2(10f, 0f));
        Check.That("второй урон в неуязвимости не проходит", MathF.Abs(p.Hp - hp1) < 0.01f,
            $"hp={p.Hp:F0}");

        // Неуязвимость кончилась - урон снова проходит.
        p.Invuln = 0f;
        float hp2 = p.Hp;
        p.TakeDamage(10f, p.Pos + new Vector2(10f, 0f));
        Check.That("после неуязвимости урон проходит", p.Hp < hp2, $"hp {hp2:F0} -> {p.Hp:F0}");

        // Отбрасывание от источника.
        PlayerLogic kb = NewPlayer(level);
        kb.Teleport(new Vector2(400f, 240f));
        kb.Invuln = 0f;
        kb.TakeDamage(5f, new Vector2(300f, 240f));
        Check.That("отбрасывание от источника удара", kb.Vel.X > 0f,
            $"скорость=<{kb.Vel.X:F1} {kb.Vel.Y:F1}>");

        // Свой урон игнорирует неуязвимость.
        PlayerLogic self = NewPlayer(level);
        self.Invuln = 5f;
        float hp3 = self.Hp;
        self.TakeDamage(5f, self.Pos, selfInflicted: true);
        Check.That("свой урон проходит сквозь неуязвимость", self.Hp < hp3,
            $"hp {hp3:F0} -> {self.Hp:F0}");

        // Смерть.
        PlayerLogic dead = NewPlayer(level);
        dead.Hp = 5f;
        dead.Invuln = 0f;
        bool died = false;
        dead.Callbacks = new PlayerLogic.Hooks { Died = _ => died = true };
        dead.TakeDamage(50f, dead.Pos + new Vector2(5f, 0f));
        Check.That("смерть при нуле здоровья", !dead.Alive && dead.Hp <= 0f,
            $"hp={dead.Hp:F0} жив={dead.Alive}");
        Check.That("о смерти сообщено", died);

        // Мёртвый не получает урон.
        float hp4 = dead.Hp;
        dead.TakeDamage(50f, dead.Pos + new Vector2(5f, 0f));
        Check.That("мёртвый не получает урон", MathF.Abs(dead.Hp - hp4) < 0.01f);

        // Лечение не выше потолка.
        PlayerLogic heal = NewPlayer(level);
        heal.Hp = 10f;
        heal.Heal(999f);
        Check.That("лечение не выше максимума", MathF.Abs(heal.Hp - heal.MaxHp) < 0.01f,
            $"hp={heal.Hp:F0} максимум={heal.MaxHp:F0}");

        // Оплата: хватает ману - урон не проходит.
        PlayerLogic pay = NewPlayer(level);
        pay.Mana = 100f;
        pay.Pay(30);
        Check.That("оплата списывает ману", MathF.Abs(pay.Mana - 70f) < 0.01f,
            $"мана={pay.Mana:F0}");
        Check.That("полная оплата без голода", pay.Hp >= pay.MaxHp, $"hp={pay.Hp:F0}");

        // Оплата: не хватает - голодный урон, но не чаще раза в 0.5 с.
        PlayerLogic broke = NewPlayer(level);
        broke.Mana = 5f;
        float hp5 = broke.Hp;
        bool paid = broke.Pay(30);
        Check.That("нехватка маны отклоняет оплату без урона", !paid && broke.Hp == hp5,
            $"hp {hp5:F0} -> {broke.Hp:F0}");
        Check.That("отказ сохраняет ману и не даёт голодания", broke.Mana == 5 && broke.StarvationCd == 0f,
            $"откат={broke.StarvationCd:F2}");
    }

    private static void Classes()
    {
        PlayerLogic mage = new() { Class = PlayerClass.Mage };
        PlayerLogic archer = new() { Class = PlayerClass.Archer };

        mage.ApplyClass();
        archer.ApplyClass();

        Check.That("класс задаёт здоровье и здоровье заполнено",
            mage.MaxHp == 120f && MathF.Abs(mage.Hp - mage.MaxHp) < 0.01f,
            $"маг={mage.Hp:F0}/{mage.MaxHp:F0}");
        Check.That("стрелок живучесть ниже",
            archer.MaxHp == 108f && archer.MaxHp < mage.MaxHp,
            $"стрелок={archer.Hp:F0}/{archer.MaxHp:F0}");

        Check.That("у стрелка рывок быстрее перезаряжается",
            archer.DashCooldown < mage.DashCooldown,
            $"маг={mage.DashCooldown:F2} стрелок={archer.DashCooldown:F2}");
        Check.That("стрелок чаще критует",
            archer.CritChance > mage.CritChance,
            $"маг={mage.CritChance:F2} стрелок={archer.CritChance:F2}");
        Check.That("у классов разная регенерация маны",
            MathF.Abs(archer.ManaRegen - mage.ManaRegen) > 0.01f,
            $"маг={mage.ManaRegen:F0} стрелок={archer.ManaRegen:F0}");

        // Множитель урона растёт с уровнем.
        PlayerLogic lv = new() { Level = 1 };
        float at1 = lv.DamageMultiplier;
        lv.Level = 5;
        Check.That("множитель урона растёт с уровнем", lv.DamageMultiplier > at1,
            $"ур.1={at1:F3} ур.5={lv.DamageMultiplier:F3}");

        // Поток усиливает урон и затухает со временем.
        PlayerLogic flow = new() { Flow = 1f };
        float withFlow = flow.DamageMultiplier;
        for (int i = 0; i < 120; i++) flow.Update(FlatRoom(), Vector2.Zero, 0f, false, 1f / 60f);
        Check.That("поток усиливает урон", withFlow > 1f, $"множитель={withFlow:F3}");
        Check.That("поток затухает", flow.Flow < 1f, $"поток={flow.Flow:F3}");

        // Опыт до следующего уровня растёт.
        PlayerLogic xp = new() { Level = 1 };
        float need1 = xp.XpToNextLevel;
        xp.Level = 4;
        Check.That("опыта нужно больше с уровнем", xp.XpToNextLevel > need1,
            $"ур.1={need1:F0} ур.4={xp.XpToNextLevel:F0}");

// Стихии различаются по цвету и имени.
    //
        // Считаем по самим таблицам, а не константой «шесть»: в перечислении
        // появилась Neutral для клинка Самурая. Проверка должна следить за тем,
        // что таблицы полны и различаются, а не за их длиной.
        int elementCount = Enum.GetValues<Element>().Length;

        Check.That("у каждого значения свой цвет",
        Elements.Colors.Length == elementCount
        && Elements.Colors.Distinct().Count() == elementCount,
            $"цветов={Elements.Colors.Length} из {elementCount}");
        Check.That("у каждого значения своё имя",
   Elements.Names.Length == elementCount
        && Elements.Names.Distinct().Count() == elementCount,
            $"имён={Elements.Names.Length} из {elementCount}");
        Check.That("порядок рун совпадает со списком",
            Runes.Order.Length == 6 && Runes.Order[0] == Element.Fire && Runes.Order[5] == Element.Light);
        Check.That("символы рун не повторяются",
            Runes.Order.Select(Runes.Glyph).Distinct().Count() == 6);
        Check.That("строка рун собирается из символов",
            Runes.AsString(new[] { Element.Fire, Element.Water }) == "FA",
            Runes.AsString(new[] { Element.Fire, Element.Water }));
    }
}
