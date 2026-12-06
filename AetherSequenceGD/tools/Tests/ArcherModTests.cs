using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Progression;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Карты-модификаторы техник Стрелка (ECHOES).
///
/// Три карты, каждая меняет ровно один приём колчана: ПРОБОЙ получает
/// огненный след, ЗАЛП - лишнюю стрелу за повышенную цену, БЫСТРЫЙ -
/// урон по раненым целям. Проверяется не только то, что карта
/// применилась (флаг = true), но и то, что:
///
/// 1. меняется поведение нужной техники, а не соседней;
/// 2. цена растёт вместе с силой - карта не бесплатна;
/// 3. бонус работает только по условию на цель, а не по копящемуся
///    стаку (иначе это был бы цикл срабатываний, запрещённый ТЗ).
/// </summary>
internal static class ArcherModTests
{
    private static readonly string[] CardNames =
    {
        "Раскалённый пробой", "Щедрый залп", "Добивание",
    };

    public static void Run()
    {
        CardsPresent();
        VolleyCard();
        TrailCard();
        FinishCard();
    }

    // --- Состав.

    /// <summary>Карт ровно три, все три только для Стрелка.</summary>
    private static void CardsPresent()
    {
        Check.Group("модификаторы техник: состав");

        foreach (string name in CardNames)
        {
            int found = 0;
            bool onlyArcher = false;
            foreach (CardDef c in Cards.All)
            {
                if (c.Name != name) continue;
                found++;
                onlyArcher = c.Only == PlayerClass.Archer;
            }

            Check.That($"карта «{name}» ровно одна", found == 1, $"найдено={found}");
            Check.That($"карта «{name}» только для Стрелка", onlyArcher);
        }
    }

    // --- Щедрый залп.

    /// <summary>
    /// Четвёртая стрела идёт вместе с ростом цены натяжения.
    ///
    /// Если выстрелы считать при разном запасе натяжения, цена
    /// совпала бы с нехваткой ресурса (слабый выстрел стоит всё
    /// оставшееся), поэтому запас в обоих случаях полный.
    /// </summary>
    private static void VolleyCard()
    {
        Check.Group("модификаторы техник: Щедрый залп");

        GameLogic plain = FlatGame();
        plain.Player.Quiver[plain.Player.QuiverSlot] = 3;
        plain.Player.QuiverSlot = 0;
        plain.Player.AimAngle = 0f;
        float tensionBefore = plain.Player.Tension;
        plain.Player.FireArrow(plain, 0.4f, perfect: false, allowLevel: true);
        int arrowsPlain = plain.Projectiles.Count;
        float costPlain = tensionBefore - plain.Player.Tension;

        GameLogic rich = FlatGame();
        rich.Player.Quiver[rich.Player.QuiverSlot] = 3;
        rich.Player.QuiverSlot = 0;
        rich.Player.AimAngle = 0f;
        CardDef? volley = Cards.All.Find(c => c.Name == "Щедрый залп");
        Check.That("карта «Щедрый залп» найдена в базе", volley is not null);
        if (volley is null) return;
        volley.Apply(rich.Player);

        float tensionBefore2 = rich.Player.Tension;
        rich.Player.FireArrow(rich, 0.4f, perfect: false, allowLevel: true);
        int arrowsRich = rich.Projectiles.Count;
        float costRich = tensionBefore2 - rich.Player.Tension;

        Check.That("обычный залп - три стрелы", arrowsPlain == 3, $"стрел={arrowsPlain}");
        Check.That("закартованный залп - на стрелу больше", arrowsRich == arrowsPlain + 1,
            $"стрел={arrowsRich}");
        Check.That("цена выстрела выросла", costRich > costPlain * 1.3f,
            $"цена={costRich:F1} было={costPlain:F1}");

        // Множитель цены действует только на ЗАЛП: остальные приёмы
        // платят по-прежнему.
        GameLogic other = FlatGame();
        other.Player.Quiver[other.Player.QuiverSlot] = 0;
        other.Player.QuiverSlot = 0;
        other.Player.AimAngle = 0f;
        volley.Apply(other.Player);
        float tensionBefore3 = other.Player.Tension;
        other.Player.FireArrow(other, 0.4f, perfect: false, allowLevel: true);
        float costOther = tensionBefore3 - other.Player.Tension;

        GameLogic otherPlain = FlatGame();
        otherPlain.Player.Quiver[otherPlain.Player.QuiverSlot] = 0;
        otherPlain.Player.QuiverSlot = 0;
        otherPlain.Player.AimAngle = 0f;
        float tensionBefore4 = otherPlain.Player.Tension;
        otherPlain.Player.FireArrow(otherPlain, 0.4f, perfect: false, allowLevel: true);
        float costOtherPlain = tensionBefore4 - otherPlain.Player.Tension;

        Check.That("чужой приём платит прежнюю цену",
            MathF.Abs(costOther - costOtherPlain) < 0.01f,
            $"цена={costOther:F1} контроль={costOtherPlain:F1}");
    }

    // --- Раскалённый пробой.

    /// <summary>
    /// ПРОБОЙ калит огненную дорожку прямо в полёте, до попадания.
    ///
    /// Проверка снимается в полёте, а не после: в точке попадания и так
    /// лежит след руны, и постфактум карта неотличима от обычного
    /// поведения огненной стрелы.
    /// </summary>
    private static void TrailCard()
    {
        Check.Group("модификаторы техник: Раскалённый пробой");

        int plainMarks = FlightMarks(withCard: false);
        int richMarks = FlightMarks(withCard: true);

        Check.That("без карты в полёте следов нет", plainMarks == 0, $"следов={plainMarks}");
        Check.That("с картой дорожка кладётся в полёте", richMarks >= 2,
            $"следов={richMarks}");
    }

    /// <summary>Выстрелить ПРОБОЙ, прогнать полёт и вернуть число следов.</summary>
    private static int FlightMarks(bool withCard)
    {
        GameLogic game = FlatGame();
        PlayerLogic p = game.Player;

        p.Quiver[p.QuiverSlot] = 1;
        p.QuiverSlot = 0;
        p.AimAngle = 0f;

        if (withCard)
        {
            CardDef? card = Cards.All.Find(c => c.Name == "Раскалённый пробой");
            if (card is not null) card.Apply(p);
        }

        p.FireArrow(game, 0.4f, perfect: false, allowLevel: true);

        // 0.45 с полёта: стрела преодолела ~130 пикселей и ещё не долетела
        // ни до цели, ни до стены - следы в эти секунды могут быть только
        // от карточного таймера.
        for (int i = 0; i < 27; i++) game.Update(1f / 60f);

        int n = 0;
        foreach (ArrowMark m in p.Marks.Marks)
        {
            if (m.Kind == MarkKind.Fire) n++;
        }

        return n;
    }

    // --- Добивание.

    /// <summary>
    /// БЫСТРЫЙ бьёт раненую цель ровно в полтора раза сильнее.
    ///
    /// Два прогона с одним сидом отличаются только здоровьем цели, поэтому
    /// криты, разброс и поведение врага совпадают, и разница в уроне -
    /// это чистая работа карты. Крит отключён: он удвоил бы оба прогона
    /// одинаково, но проверку сделало бы хрупкой на границе порога.
    /// </summary>
    private static void FinishCard()
    {
        Check.Group("модификаторы техник: Добивание");

        float wounded = HitOnEnemy(lowHp: true, withCard: true);
        float healthy = HitOnEnemy(lowHp: false, withCard: true);
        float control = HitOnEnemy(lowHp: true, withCard: false);

        Check.That("выстрел вообще попал (контроль без карты)", control > 0f,
            $"урон={control:F1}");
        Check.That("по раненой цели урон выше", wounded > 0f, $"урон={wounded:F1}");
        Check.That("бонус ровно +50%", Check.Near(wounded, healthy * 1.5f, 0.05f),
            $"раненый={wounded:F2} полный={healthy:F2}");

        // Контроль без карты: раненая цель не получает бонус сама по себе -
        // урон равен урону по полной цели, как и до взятия карты.
        Check.That("без карты раненая цель не добивается",
            Check.Near(control, healthy, 0.05f),
            $"без карты={control:F2} полная цель={healthy:F2}");

        // Флаг относится к технике: ПРОБОЙ с этой же картой не добивает.
        GameLogic game = FlatGame();
        game.Player.QuickFinish = true;
        game.Player.Quiver[game.Player.QuiverSlot] = 1;
        game.Player.QuiverSlot = 0;
        game.Player.AimAngle = 0f;
        game.Player.FireArrow(game, 0.4f, perfect: false, allowLevel: true);
        bool onPierce = game.Projectiles.Count > 0 && game.Projectiles[0].QuickFinish;
        Check.That("ПРОБОЙ картой «Добивание» не помечается", !onPierce,
            $"флаг={onPierce}");
    }

    /// <summary>
    /// Нанести урон цели одним выстрелом БЫСТРЫГО и вернуть урон.
    ///
    /// Начальное здоровье фиксировано (100 или 30), поэтому урон -
    /// это просто разница между ним и остатком.
    /// </summary>
    private static float HitOnEnemy(bool lowHp, bool withCard)
    {
        GameLogic game = FlatGame();
        PlayerLogic p = game.Player;
        p.CritChance = 0f;

        EnemyLogic e = EnemyLogic.Create(EnemyKind.Slime,
            p.Pos + new Vector2(70f, 0f), 1, game.Rng);
        e.SpawnTimer = 0f;
        e.MaxHp = 100f;
        e.Hp = lowHp ? 30f : 100f;
        game.Enemies.Add(e);

        p.Quiver[p.QuiverSlot] = 0;
        p.QuiverSlot = 0;
        p.AimAngle = 0f;
        game.MouseInside = true;
        game.MouseWorld = e.Pos;

        if (withCard)
        {
            CardDef? card = Cards.All.Find(c => c.Name == "Добивание");
            if (card is not null) card.Apply(p);
        }

        float initial = e.Hp;
        p.FireArrow(game, 0.4f, perfect: false, allowLevel: true);

        for (int i = 0; i < 90 && game.Projectiles.Count > 0 && e.Hp >= initial; i++)
        {
            game.Update(1f / 60f);
        }

        return initial - e.Hp;
    }

    // --- Общая обвязка.

    /// <summary>
    /// Плоская комната без врагов и настроек мира: промах в ней означал
    /// бы поломку луковой механики, а не рельеф.
    /// </summary>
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
}
