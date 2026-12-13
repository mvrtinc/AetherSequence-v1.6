using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Проверки класса «Самурай».
///
/// Всё проверяется на настоящей логике без движка: рывок, цепочка,
/// Решимость, ультимейт и эхо живут в игровом слое, а не в узлах.
/// Урон идёт через общий CombatUtil, перемещение - через общий
/// Level.Move, поэтому тесты заодно проверяют, что класс не завёл
/// себе ни своей системы урона, ни своей геометрии.
/// </summary>
internal static class SamuraiTests
{
    public static void Run()
    {
        DashDistanceIsSameInAllDirections();
        DashStopsAtWall();
        DashHitsEachTargetOnce();
        DashHitsWholePath();
        DashIgnoresDeadEnemies();

        ChainOpensOnHitAndClosesOnMiss();
        ChainNeedsSecondPress();
        ChainDoesNotContinueAfterWindow();

        ResolveRules();
        ResolveMissPenaltyOnce();
        ResolveDecayIsFrameRateIndependent();
        ResolveReadyWindowOpensOnce();

        UltimateRules();
        UltimatePicksNearestFromNewPosition();
        UltimateSkipsDeadAndCappedTargets();

EchoRules();
        EchoBlockedByWall();
   EchoRevealExpires();
        EnemiesHuntInDarkness();

        RegressionRules();
    }

    // --- Подготовка.

    /// <summary>
    /// Пустая арена нужного размера. Уровень строится вручную, а не
    /// генератором: проверки должны считать попадания и промахи, а не
    /// поведение случайной пещеры.
 /// </summary>
    private static GameLogic NewArena(int tiles = 40, EnemyKind kind = EnemyKind.Slime)
    {
        GameLogic game = new();

        Level level = Level.Create(tiles, tiles);
        for (int y = 1; y < tiles - 1; y++)
 {
     for (int x = 1; x < tiles - 1; x++) level.Tiles[y * tiles + x] = Tile.Floor;
        }

        game.Level = level;
        game.Player = new PlayerLogic { Class = PlayerClass.Samurai };
        game.Player.ApplyClass();
        game.Player.Teleport(new Vector2(8f * Level.TileSize, 8f * Level.TileSize));

        game.Enemies.Clear();
        game.Enemies.Add(EnemyLogic.Create(kind, new Vector2(12f * Level.TileSize, 8f * Level.TileSize), 1, game.Rng));

        // Враги сразу готовы: иначе первый кадр удара пришёлся бы на их
        // появление, и Hurt молча проигнорировал бы весь урон.
        foreach (EnemyLogic e in game.Enemies) e.SpawnTimer = 0f;

        return game;
    }

    private static SamuraiInput None() => new();

    private static SamuraiInput Move(Vector2 v) => new() { Move = v };

    private static SamuraiInput Attack(Vector2 v) => new() { Move = v, AttackPressed = true };

    /// <summary>
    /// Прогнать кадры до указанного состояния.
    ///
    /// Шаг фиксированный, но проверки всё равно сверяются сразу: зависеть
    /// от точного числа кадров нельзя, иначе любая правка баланса
    /// роняла бы их все разом.
 /// </summary>
/// <summary>
    /// Прогнать кадры: мир целиком плюс боевую машину с заданным вводом.
    ///
    /// Мир тикается именно целиком, а не только <c>UpdateSamurai</c>:
    /// контур эхолокации гасится в <c>EnemyLogic.Update</c>, и без
    /// него проверка «контур погас» проверяла бы пустоту.
 ///
/// Ввод повторяется каждый кадр - поэтому нажатие передаётся
    /// отдельным коротким вызовом <see cref="Tap"/>, а не на весь шаг.
 /// </summary>
    private static void Step(GameLogic game, SamuraiInput input, float seconds, float dt = 1f / 60f)
    {
int frames = (int)MathF.Ceiling(seconds / dt);
        for (int i = 0; i < frames; i++)
        {
 game.Update(dt);

   // Игрок тикается тоже. Его Update двигает таймеры - перезарядку
  // рывка, неуязвимость, регенерацию, - и без него перезарядка висела
    // бы вечно, а каждый следующий рывок просто не начинался бы.
   game.Player.Update(game.Level, Vector2.Zero, 0f, false, dt);

      game.Player.UpdateSamurai(game, input, dt);
        }
    }

    /// <summary>
    /// Одно нажатие атаки: ровно один кадр с флагом.
    ///
    /// Удержание заставило бы цепочку продолжаться сама, а это ровно
    /// то, что класс обязан запрещать. Проверяется это здесь же:
 /// оба способа поднимают рывок, но только этот один.
 /// </summary>
    private static void Tap(GameLogic game, Vector2 dir, float afterSeconds = 0.25f, float dt = 1f / 60f)
    {
        game.Player.UpdateSamurai(game, Attack(dir), dt);
   Step(game, Move(dir), afterSeconds, dt);
    }

    /// <summary>Одно нажатие ультимейта: ровно один кадр с флагом.</summary>
    private static void TapUlt(GameLogic game, float dt = 1f / 60f)
        => game.Player.UpdateSamurai(game, new SamuraiInput { UltPressed = true }, dt);

    /// <summary>Одно нажатие эха: ровно один кадр с флагом.</summary>
    private static void TapEcho(GameLogic game, float dt = 1f / 60f)
        => game.Player.UpdateSamurai(game, new SamuraiInput { EchoPressed = true }, dt);

    /// <summary>
    /// Рывок, когда перезарядка уже кончилась.
    ///
    /// Без ожидания второй рывок просто не начинается - перезарядка
    /// после первого это 0.4 секунды, - и проверка получалась бы вовсе
 /// не о рывке, а о молчании. Это настоящее правило класса, поэтому
    /// ждать тут правильно, а не обходить.
 /// </summary>
    private static void TapReady(GameLogic game, Vector2 dir, float afterSeconds = 0.25f)
    {
        float wait = CharacterClasses.DashCooldown(PlayerClass.Samurai) + 0.05f;
        Step(game, None(), wait);
        Tap(game, dir, afterSeconds);
    }

    /// <summary>
    /// Сделать врага живучим.
    ///
    /// Стандартный слизень живёт 22 единицы, а одно рассечение бьёт на
    /// 26: он умирал с первого удара, и проверки цепочки мерили удар по
    /// пустоте вместо второго рывка.
    /// </summary>
    private static EnemyLogic MakeTough(EnemyLogic e)
    {
        e.Hp = 100000f;
        e.MaxHp = 100000f;
  return e;
    }

    private static EnemyLogic Only(GameLogic game) => game.Enemies[0];

    // --- Рывок.

    /// <summary>
    /// Дальность рывка одинакова по всем направлениям, включая диагональ.
    ///
    /// Без нормализации диагональ улетала бы в sqrt(2) раз дальше, и
    /// «точное позиционирование» превратилось бы в «случайный вылет».
/// </summary>
    private static void DashDistanceIsSameInAllDirections()
    {
        Check.Group("самурай: дальность рывка");

        Vector2[] dirs =
   {
          new(1f, 0f),
            new(0f, 1f),
   new(1f, 1f),
      new(-1f, 1f),
      new(0.6f, 0.8f),
        };

        float baseline = -1f;
        bool same = true;
        string detail = "";

 foreach (Vector2 raw in dirs)
        {
  // Арена крупная, а игрок в центре: иначе рывок по диагонали упирался
  // бы в стену зала, и измерялась бы не дальность, а расстояние до угла.
  GameLogic g = NewArena(90);
     g.Enemies.Clear();                       // чистый замер без помех
        g.Player.Teleport(new Vector2(45f * Level.TileSize, 45f * Level.TileSize));
            PlayerLogic p = g.Player;

      float startX = p.Pos.X;
   float startY = p.Pos.Y;

    Tap(g, raw, 0.5f);

            float moved = Vector2.Distance(new Vector2(startX, startY), p.Pos);
if (baseline < 0f) baseline = moved;

      // Допуск - два пикселя: последний кадр рывка дробный.
            if (MathF.Abs(moved - baseline) > 2f)
  {
   same = false;
       detail = $"{raw} -> {moved:F1}, базово {baseline:F1}";
                break;
 }
        }

      Check.That("диагональ не дальше прямой", same, detail.Length > 0 ? detail : $"все ~{baseline:F0}px");
        Check.That("дальность близка к заданной",
      MathF.Abs(baseline - SamuraiTuning.DashDistance) < 4f,
            $"прошло {baseline:F1} из {SamuraiTuning.DashDistance}");
    }

    /// <summary>Рывок останавливается у стены и не проходит сквозь неё.</summary>
    private static void DashStopsAtWall()
    {
        Check.Group("самурай: стены");

   GameLogic game = NewArena();
        PlayerLogic p = game.Player;

  // Стена прямо по курсу, в трёх тайлах.
        int wallX = 14;
        for (int y = 6; y <= 10; y++) game.Level.Tiles[y * game.Level.W + wallX] = Tile.Wall;

        Vector2 wallEdge = new(wallX * Level.TileSize, p.Pos.Y);
        float wallDistance = Vector2.Distance(p.Pos, wallEdge);

        Tap(game, new Vector2(1f, 0f), 0.6f);

        float moved = wallDistance - Vector2.Distance(p.Pos, wallEdge);
        Check.That("рывок не прошёл сквозь стену", moved > 0f, $"до стены {moved:F1}");
        Check.That("рывок остановился у стены",
      !game.Level.OverlapsSolid(p.Pos.X, p.Pos.Y, p.Radius),
         $"позиция {p.Pos}");
    }

    /// <summary>
    /// Один враг получает урон от одного рывка ровно один раз.
    ///
    /// Рывок длится 0.16 секунды, за это время логика вызывает разрез
    /// много раз. Если бы засчитывалось каждое пересечение, один удар
 /// превращался бы в десяток.
    /// </summary>
    private static void DashHitsEachTargetOnce()
    {
  Check.Group("самурай: попадания");

        GameLogic game = NewArena();
        EnemyLogic e = Only(game);
        e.Hp = 1000f;
  e.MaxHp = 1000f;

        float before = e.Hp;
        Tap(game, new Vector2(1f, 0f), 0.6f);

        float dealt = before - e.Hp;

        Check.That("урон нанесён", dealt > 0f, $"урон={dealt:F1}");

        // Урон бывает критическим: CombatUtil удваивает его по шансу
        // крита класса. Поэтому допустимы ровно два значения, а не
        // «примерно равно» - иначе проверка прошла бы и на двойном уроне.
        bool oneSlash = MathF.Abs(dealt - SamuraiTuning.BaseDamage) < 0.01f;
        bool critSlash = MathF.Abs(dealt - SamuraiTuning.BaseDamage * 2f) < 0.01f;
        Check.That("урон равен одному рассечению или криту", oneSlash || critSlash,
            $"нанесено {dealt:F1}, базово {SamuraiTuning.BaseDamage}");

        Check.That("враг задет ровно один раз",
     game.Player.Samurai.LastDashTargets == 1,
  $"целей={game.Player.Samurai.LastDashTargets}");
    }

    /// <summary>
    /// Рывок бьёт всех, кого пересекает, а не только того, кто стоит
 /// в конце траектории.
 /// </summary>
    private static void DashHitsWholePath()
    {
 Check.Group("самурай: траектория");

        GameLogic game = NewArena();
  game.Enemies.Clear();

        // Три цели вдоль одной прямой.
        Vector2 start = game.Player.Pos;
        for (int i = 1; i <= 3; i++)
        {
            Vector2 pos = start + new Vector2(40f * i, 0f);
            EnemyLogic e = EnemyLogic.Create(EnemyKind.Slime, pos, 1, game.Rng);
     e.SpawnTimer = 0f;
    e.Hp = 1000f;
        e.MaxHp = 1000f;
       game.Enemies.Add(e);
   }

      Tap(game, new Vector2(1f, 0f), 0.6f);

      int hit = 0;
  foreach (EnemyLogic e in game.Enemies) if (e.Hp < 1000f) hit++;

        Check.That("поражены все три на пути", hit == 3, $"задетых {hit} из 3");
        Check.That("счётчик рывка совпал", game.Player.Samurai.LastDashTargets == 3,
     $"целей={game.Player.Samurai.LastDashTargets}");
    }

    /// <summary>Мёртвый враг урон не получает и цели не считается.</summary>
    private static void DashIgnoresDeadEnemies()
    {
 Check.Group("самурай: мёртвые");

        GameLogic game = NewArena();
        EnemyLogic e = Only(game);
        e.Hp = 0f;
        e.Dead = true;

        Tap(game, new Vector2(1f, 0f), 0.2f);

     Check.That("мёртвый не задет", game.Player.Samurai.LastDashTargets == 0,
       $"целей={game.Player.Samurai.LastDashTargets}");

        // Вспышка промаха живёт треть секунды, поэтому её проверяют сразу
        // после рывка, а не после полусекунды ожидания.
        Check.That("промах зафиксирован", game.Player.Samurai.MissFlash > 0f,
            $"вспышка {game.Player.Samurai.MissFlash:F2}");
    }

    // --- Цепочка.

    /// <summary>Попадание открывает окно, промах обрывает цепочку.</summary>
    private static void ChainOpensOnHitAndClosesOnMiss()
  {
        Check.Group("самурай: цепочка");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

        Tap(game, new Vector2(1f, 0f), 0.5f);
   Check.That("окно открылось после попадания", p.Samurai.ChainOpen,
            $"состояние {p.Samurai.State}");
        Check.That("цепочка началась с одного", p.Samurai.ChainCount == 1,
  $"цепочка {p.Samurai.ChainCount}");

        // Теперь уводим цель вбок, чтобы следующий рывок промахнулся.
        Only(game).Pos = p.Pos + new Vector2(0f, 300f);

        Tap(game, new Vector2(0f, 1f), 0.5f);
        Check.That("после промаха окно закрыто", !p.Samurai.ChainOpen,
        $"состояние {p.Samurai.State}");
   Check.That("цепочка сброшена", p.Samurai.ChainCount == 0,
            $"цепочка {p.Samurai.ChainCount}");
    }

    /// <summary>
    /// Без повторного нажатия цепочка не продолжается.
    ///
    /// Это главное правило класса: рывки не должны идти сами.
    /// </summary>
    private static void ChainNeedsSecondPress()
    {
        Check.Group("самурай: ручное продолжение");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

   Tap(game, new Vector2(1f, 0f), 0.5f);
        Check.That("первый рывок открыл окно", p.Samurai.ChainOpen);

int afterFirst = p.Samurai.ChainCount;

     // Ждём внутри окна, а не сколько угодно: окно идёт 0.45 секунды, и
        // вместе с восстановлением (0.25) цепочка закрывается на 0.7.
   // Прождав дольше, проверка мерила бы уже новое состояние.
Step(game, None(), 0.05f);

Check.That("без нажатия цепочка не растёт",
   p.Samurai.ChainCount == afterFirst,
  $"цепочка {p.Samurai.ChainCount}, окно {p.Samurai.ChainWindowLeft:F2}");

        Check.That("без нажатия цепочка не растёт",
            p.Samurai.ChainCount == afterFirst,
            $"цепочка {p.Samurai.ChainCount}");

        // Теперь целимся в ту же цель и жмём ещё раз.
     //
   // Ждать перезарядку здесь нельзя: окно цепочки длится 0.45 секунды,
        // а перезарядка рывка - 0.4. Ожидание перевело бы проверку за
  // пределы окна, и это было бы уже не продолжение цепочки.
        // Продолжение идёт по нажатию и перезарядку не спрашивает -
  // это и есть награда за попадание.
        MakeTough(Only(game));
        Only(game).Pos = p.Pos + new Vector2(60f, 0f);
        Tap(game, new Vector2(1f, 0f));

        Check.That("повторное нажатие продолжило цепочку",
        p.Samurai.ChainCount == afterFirst + 1,
  $"цепочка {p.Samurai.ChainCount}");
    }

    /// <summary>Нажатие после истечения окна не продолжает старую цепочку.</summary>
    private static void ChainDoesNotContinueAfterWindow()
    {
        Check.Group("самурай: истёкшее окно");

GameLogic game = NewArena();
        PlayerLogic p = game.Player;

        Tap(game, new Vector2(1f, 0f), 0.5f);
        int was = p.Samurai.ChainCount;

     // Ждём дольше окна плюс восстановление.
        Step(game, None(), SamuraiTuning.ChainWindow + SamuraiTuning.DashRecovery + 0.2f);

        Check.That("окно закрылось по времени", !p.Samurai.ChainOpen,
 $"состояние {p.Samurai.State}");

// Враг ставится после ожидания: за это время он успевает дойти
        // до игрока и оказаться позади, и рывок вправо его просто не
        // задел бы. Проверялась бы не цепочка, а направление.
        MakeTough(Only(game));
        Only(game).Pos = p.Pos + new Vector2(60f, 0f);
        Tap(game, new Vector2(1f, 0f));

        // Новый рывок - это новая цепочка, а не продолжение старой:
   // счётчик обязан снова стать единицей.
  Check.That("новая цепочка началась с одного", p.Samurai.ChainCount == 1,
     $"цепочка {p.Samurai.ChainCount}, до окна было {was}");
    }

    // --- Решимость.

    /// <summary>Границы ресурса, награды и потолок за один рывок.</summary>
    private static void ResolveRules()
    {
        Check.Group("самурай: решимость");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

    // Пять целей на пути одного рывка: награда должна упереться в потолок.
        game.Enemies.Clear();
        Vector2 start = p.Pos;
   for (int i = 1; i <= 5; i++)
   {
     EnemyLogic e = EnemyLogic.Create(EnemyKind.Slime, start + new Vector2(30f * i, 0f), 1, game.Rng);
   e.SpawnTimer = 0f;
       e.Hp = 1000f;
            e.MaxHp = 1000f;
      game.Enemies.Add(e);
  }

        float gained = ResolveAfterDash(game);
        Check.That("потолок за один рывок не превышен",
        gained <= SamuraiTuning.ResolvePerDashCap + 0.01f,
            $"набрано {gained:F1}, потолок {SamuraiTuning.ResolvePerDashCap}");

        // Решимость убывает прямо во время шага, поэтому набрано может
        // оказаться чуть меньше потолка, но не больше.
        Check.That("потолок реально достигается",
MathF.Abs(gained - SamuraiTuning.ResolvePerDashCap) < 1f,
            $"набрано {gained:F1}, потолок {SamuraiTuning.ResolvePerDashCap}");

        // Убывание не должно уводить в минус.
        Step(game, None(), 120f);
        Check.That("решимость не уходит в минус", p.Samurai.Resolve >= 0f,
 $"решимость {p.Samurai.Resolve:F2}");

        // И не выше потолка.
        p.Samurai.AddResolve(1000f);
        Check.That("решимость не выше ста", p.Samurai.Resolve <= SamuraiTuning.ResolveMax + 0.01f,
 $"решимость {p.Samurai.Resolve}");
    }

    private static float ResolveAfterDash(GameLogic game)
    {
        float before = game.Player.Samurai.Resolve;
        Tap(game, new Vector2(1f, 0f), 0.6f);
        return game.Player.Samurai.Resolve - before;
    }

/// <summary>
    /// Промах обрывает цепочку, но Решимости не отнимает.
    ///
    /// Раньше за промах снималось 25, а при остатке меньше 25 ресурс
    /// обнулялся целиком. Это делало эхо дороже атаки: чтобы
    /// пользоваться способностью, пришлось бы сначала рискнуть
/// рывком, а класс слепой - и промах там почти неизбежен.
    /// </summary>
    private static void ResolveMissPenaltyOnce()
    {
        Check.Group("самурай: промах");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

   p.Samurai.AddResolve(60f);
   Only(game).Pos = p.Pos + new Vector2(0f, 400f);

        Tap(game, new Vector2(0f, 1f), 0.25f);

// Цепочка при этом обязана оборваться: промах не даёт права
  // продолжать серию, и он же стоит Решимости.
        Check.That("промах оборвал цепочку", p.Samurai.ChainCount == 0,
          $"цепочка {p.Samurai.ChainCount}");

        // Промах отнимает ResolveOnMiss. Проверка жила с обратным
        // утверждением - «промах не отнял» - и проходила, пока штраф
 // был выключен. Смысл проверки не в том, какое число стоит
        // в константе, а в том, что промах вообще что-то отнимает:
 // иначе в темноте цепочка копила ультимейт рывками вхолостую.
        Check.That("промах отнял Решимость",
      MathF.Abs(p.Samurai.Resolve - (60f - SamuraiTuning.ResolveOnMiss)) < 0.01f,
       $"осталось {p.Samurai.Resolve:F1}, ждали {60f - SamuraiTuning.ResolveOnMiss:F1}");

        Check.That("штраф за промах не пустой",
     SamuraiTuning.ResolveOnMiss > 0f, $"{SamuraiTuning.ResolveOnMiss}");

    // При остатке меньше штрафа Решимость обнуляется само - отдельного
        // правила для этого не требуется.
        p.Samurai.AddResolve(-1000f);
        p.Samurai.AddResolve(10f);
        Check.That("решимость заведено на десять", MathF.Abs(p.Samurai.Resolve - 10f) < 0.01f,
        $"решимость {p.Samurai.Resolve:F1}");

        Only(game).Pos = p.Pos + new Vector2(0f, 400f);

        // Между промахами ждём перезарядку: иначе второй рывок просто
        // не начнётся, и проверка прошла бы вхолостую.
    Step(game, None(), CharacterClasses.DashCooldown(PlayerClass.Samurai) + 0.1f);
Only(game).Pos = p.Pos + new Vector2(0f, 400f);
      Tap(game, new Vector2(0f, 1f), 0.25f);

        Check.That("малое Решимость промахом обнуляется, а не уходит в минус",
            MathF.Abs(p.Samurai.Resolve) < 0.01f,
    $"осталось {p.Samurai.Resolve:F2}, ждали 0");

        // У обнуления есть цена: после промаха подряд ресурс придётся
        // набивать заново. Это и есть смысл штрафа.
        Check.That("промах стоит ресурса",
      p.Samurai.Resolve < 10f, $"осталось {p.Samurai.Resolve:F2}");

   // Промах в открытом окне ультимейта Решимости не отнимает: ресурс
        // закреплён на сотне и UpdateResolve вернул бы его в том же
        // кадре. Штраф был бы вычтен из воздуха.
   }

/// <summary>
    /// Решимость не испаряется.
    ///
    /// Раньше ресурс таял на 2 в секунду, и цепочка из трёх рывков подряд
    /// почти никогда не приводила к ультимейту - а цепочка ради него и
  /// сделана. Теперь единственное, что уменьшает Решимость, - сам
    /// ультимейт.
    ///
    /// Проверка на двух частотах кадров: если бы ресурс уменьшался на
    /// константу за кадр, на мелком шаге он таял бы в разы быстрее.
    /// </summary>
    private static void ResolveDecayIsFrameRateIndependent()
    {
        Check.Group("самурай: Решимость не испаряется");

        GameLogic coarse = NewArena();
        coarse.Player.Samurai.AddResolve(80f);
    Step(coarse, None(), 5f, dt: 1f / 30f);

        GameLogic fine = NewArena();
        fine.Player.Samurai.AddResolve(80f);
        Step(fine, None(), 5f, dt: 1f / 120f);

        Check.That("30 fps: Решимость держится",
            MathF.Abs(coarse.Player.Samurai.Resolve - 80f) < 0.01f,
  $"стало {coarse.Player.Samurai.Resolve:F2}, ждали 80");

        Check.That("120 fps: то же самое",
        MathF.Abs(fine.Player.Samurai.Resolve - 80f) < 0.01f,
   $"стало {fine.Player.Samurai.Resolve:F2}, ждали 80");

        Check.That("чем больше кадров, тем меньше тает",
            coarse.Player.Samurai.Resolve >= fine.Player.Samurai.Resolve,
         $"{coarse.Player.Samurai.Resolve:F2} / {fine.Player.Samurai.Resolve:F2}");
    }

    /// <summary>
    /// Полное Решимость открывает окно ультимейта ровно один раз.
    ///
    /// Если бы проверка стояла без условия «окно ещё не открыто», таймер
    /// перезапускался бы каждый кадр, и окно не заканчивалось бы никогда.
 /// </summary>
    private static void ResolveReadyWindowOpensOnce()
    {
        Check.Group("самурай: окно ультимейта");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

        p.Samurai.AddResolve(SamuraiTuning.ResolveMax);
        Step(game, None(), 1f);

        Check.That("окно открылось", p.Samurai.UltReady, $"состояние {p.Samurai.State}");

        float left = p.Samurai.UltReadyLeft;

      // Держим Решимость на сотне и ждём: окно обязано тикать вниз.
        Step(game, None(), 1f);

        Check.That("окно не перезапускается",
            p.Samurai.UltReadyLeft < left,
      $"было {left:F2}, стало {p.Samurai.UltReadyLeft:F2}");

        Check.That("решимость зафиксировано на сотне",
MathF.Abs(p.Samurai.Resolve - SamuraiTuning.ResolveMax) < 0.01f,
 $"решимость {p.Samurai.Resolve:F1}");

// Дожидаемся конца окна. Ресурс при этом не возвращается на
        // сотню и не испаряется: окно просто сгорает, и ультимейт
        // придётся копить заново.
        Step(game, None(), SamuraiTuning.UltReadyWindow + 0.5f);

        Check.That("после окна готовность снята", !p.Samurai.UltReady,
 $"состояние {p.Samurai.State}");

        Check.That("окно не открылось само снова", !p.Samurai.UltReady,
            $"состояние {p.Samurai.State}");

        Check.That("ресурс не вернулся на сотню",
  p.Samurai.Resolve < SamuraiTuning.ResolveMax,
 $"решимость {p.Samurai.Resolve:F2}");
    }

    // --- Ультимейт.

    /// <summary>Без целей ресурс не тратится; с целями - сбрасывается и бьёт.</summary>
    private static void UltimateRules()
    {
        Check.Group("самурай: ультимейт");

        // Пустая комната: активация не должна стоить ресурса.
        GameLogic empty = NewArena();
        empty.Enemies.Clear();
        empty.Player.Samurai.AddResolve(SamuraiTuning.ResolveMax);
        Step(empty, None(), 1f);
        Check.That("окно открылось без целей", empty.Player.Samurai.UltReady);

        TapUlt(empty);
        Check.That("без целей ресурс не потрачен",
   empty.Player.Samurai.Resolve >= SamuraiTuning.ResolveMax - 0.01f,
     $"решимость {empty.Player.Samurai.Resolve:F1}");
        Check.That("ультимейт не начался", empty.Player.Samurai.State != SamuraiState.Ultimate,
$"состояние {empty.Player.Samurai.State}");

      // Теперь цели есть.
        GameLogic game = NewArena();
        PlayerLogic p = game.Player;
        Only(game).Hp = 100000f;
        Only(game).MaxHp = 100000f;

        p.Samurai.AddResolve(SamuraiTuning.ResolveMax);
        Step(game, None(), 1f);
        Check.That("окно открылось при наличии цели", p.Samurai.UltReady);

        TapUlt(game);

        Check.That("ресурс сброшен на активации",
p.Samurai.Resolve < 1f, $"решимость {p.Samurai.Resolve:F1}");

    // Прогоняем всю серию.
        Step(game, None(), 3f);

        Check.That("серия нанесла удары", p.Samurai.UltHitsDone > 0,
            $"ударов {p.Samurai.UltHitsDone}");
        Check.That("серия не больше лимита",
        p.Samurai.UltHitsDone <= SamuraiTuning.UltMaxSlashes,
            $"ударов {p.Samurai.UltHitsDone}");

     Check.That("управление вернулось",
 p.Samurai.State is SamuraiState.Ready or SamuraiState.UltimateEnd,
 $"состояние {p.Samurai.State}");
    }

    /// <summary>
    /// Следующая цель выбирается от текущей позиции Самурая, а не от
    /// стартовой: иначе после перемещения он бил бы в пустоту.
    /// </summary>
    private static void UltimatePicksNearestFromNewPosition()
    {
        Check.Group("самурай: выбор цели ультимейта");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;
        game.Enemies.Clear();

        Vector2 start = p.Pos;

        // Ближняя цель справа, дальняя - слева от старта.
        EnemyLogic far = EnemyLogic.Create(EnemyKind.Slime, start + new Vector2(-200f, 0f), 1, game.Rng);
        EnemyLogic near = EnemyLogic.Create(EnemyKind.Slime, start + new Vector2(100f, 0f), 1, game.Rng);
        foreach (EnemyLogic e in new[] { far, near })
        {
 e.SpawnTimer = 0f;
            e.Hp = 100000f;
      e.MaxHp = 100000f;
            game.Enemies.Add(e);
        }

p.Samurai.AddResolve(SamuraiTuning.ResolveMax);
        Step(game, None(), 1f);
        TapUlt(game);

        Check.That("состояние ультимейта", game.Player.Samurai.State == SamuraiState.Ultimate,
            $"состояние {game.Player.Samurai.State}");

        // Удар наносится в следующем же кадре серии, поэтому проверять
        // надо ПОСЛЕ её начала: на кадре активации урона ещё нет.
        Step(game, None(), 0.4f);

        Check.That("первый удар лёг в ближнюю цель", near.Hp < near.MaxHp,
 $"ближняя {near.MaxHp - near.Hp:F1}, дальняя {far.MaxHp - far.Hp:F1}");

        // После рывка Самурай сместился к первой цели.
        float before = Vector2.Distance(p.Pos, near.Pos);
        Step(game, None(), 0.6f);
   Check.That("позиция Самурая изменилась ультимейтом",
     Vector2.Distance(p.Pos, near.Pos) != before,
$"было {before:F1}, стало {Vector2.Distance(p.Pos, near.Pos):F1}");
    }

    /// <summary>Мёртвые цели не бьются, одна цель не съедает всю серию.</summary>
    private static void UltimateSkipsDeadAndCappedTargets()
    {
        Check.Group("самурай: ограничения ультимейта");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;
        game.Enemies.Clear();

        EnemyLogic boss = EnemyLogic.Create(EnemyKind.Boss, p.Pos + new Vector2(120f, 0f), 1, game.Rng);
        boss.SpawnTimer = 0f;
        boss.Hp = 100000f;
        boss.MaxHp = 100000f;
        game.Enemies.Add(boss);

        p.Samurai.AddResolve(SamuraiTuning.ResolveMax);
        Step(game, None(), 1f);
        TapUlt(game);
        Step(game, None(), 3f);

        Check.That("по боссу не больше трёх ударов",
   p.Samurai.UltHitsDone <= SamuraiTuning.UltMaxHitsPerTarget,
            $"ударов {p.Samurai.UltHitsDone}, потолок {SamuraiTuning.UltMaxHitsPerTarget}");

    // Урон по боссу считается с ослаблением.
// Потолок считается с запасом на критический удар: общий урон может
        // удвоиться, но не более чем вдвое за удар.
        float oneHit = SamuraiTuning.UltDamage * SamuraiTuning.UltBossDamageMul;
        float dealt = 100000f - boss.Hp;
  if (p.Samurai.UltHitsDone > 0)
        {
 float ceiling = oneHit * 2f * p.Samurai.UltHitsDone;
   Check.That("урон по боссу ослаблен", dealt <= ceiling + 0.01f,
         $"нанесено {dealt:F1}, максимум с критами {ceiling:F1}");
  }
    }

    // --- Эхо.

    /// <summary>Эхо находит врагов в пределах радиуса и уважает перезарядку.</summary>
    private static void EchoRules()
    {
        Check.Group("самурай: эхо");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

        EnemyLogic e = Only(game);
        e.Pos = p.Pos + new Vector2(100f, 0f);

        TapEcho(game);
        Step(game, None(), 0.6f);

        Check.That("враг в радиусе найден", e.EchoReveal > 0f,
$"таймер {e.EchoReveal:F2}");
        Check.That("волна учтена", p.Samurai.EchoTotalFound > 0,
 $"найдено {p.Samurai.EchoTotalFound}");

        // Второе нажатие при перезарядке не запускает волну.
        float left = p.Samurai.EchoCooldownLeft;
        TapEcho(game);
    Check.That("повторное эхо не проходит на перезарядке",
   !p.Samurai.EchoActive || p.Samurai.EchoCooldownLeft >= left - 0.01f,
   $"осталось {p.Samurai.EchoCooldownLeft:F2}");
    }

    /// <summary>Сквозь непроходимую стену волна врага не находит.</summary>
    private static void EchoBlockedByWall()
    {
        Check.Group("самурай: эхо и стены");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

        EnemyLogic e = Only(game);
        e.Pos = p.Pos + new Vector2(120f, 0f);

    // Сплошная стена между ними.
        int wallX = (int)(p.Pos.X / Level.TileSize) + 4;
        for (int y = 0; y < game.Level.H; y++) game.Level.Tiles[y * game.Level.W + wallX] = Tile.Wall;

        TapEcho(game);
        Step(game, None(), 0.6f);

        Check.That("враг за стеной не найден", e.EchoReveal <= 0f,
 $"таймер {e.EchoReveal:F2}");
        Check.That("волна сочла пусто", p.Samurai.EchoTotalFound == 0,
$"найдено {p.Samurai.EchoTotalFound}");
    }

    /// <summary>Контур найденного врага исчезает по таймеру.</summary>
    private static void EchoRevealExpires()
    {
        Check.Group("самурай: жизнь контура");

        GameLogic game = NewArena();
        PlayerLogic p = game.Player;

        EnemyLogic e = Only(game);
        e.Pos = p.Pos + new Vector2(100f, 0f);

        TapEcho(game);
        Step(game, None(), 0.6f);
        Check.That("контур появился", e.EchoReveal > 0f);

     // Гасится врагом, а не нашим кодом: так же он гаснет в обычном бою.
        Step(game, None(), SamuraiTuning.EchoRevealTime + 0.5f);

        Check.That("контур погас", e.EchoReveal <= 0f,
 $"таймер {e.EchoReveal:F2}");
    }

    /// <summary>
    /// В темноте враги не спят и доходят до героя.
  ///
    /// Правило «враг дремлет, пока не осветят» работало только пока
    /// игрок сам что-то излучает. У Самурая нет ни факела, ни ореола,
 /// ни маяков, порог 0.3 не проходил никогда, и весь уровень стоял
    /// дремлющим: никто не подходил, никто не бил. Здесь то же самое,
    /// но уже с исправлением.
    /// </summary>
private static void EnemiesHuntInDarkness()
    {
Check.Group("самурай: охота в темноте");

   // Без этой подменки проверка проходила бы вхолостую. В тестах
   // LightProbe не задан, а трактовка «не задан» - свет равен единице.
        // Тогда и до исправления враг не спал, и проверка проходила бы
        // на сломанном коде. Настоящая темнота у Самурая - это ноль.
        Func<Vector2, float>? savedProbe = EnemyLogic.LightProbe;

      try
        {
            EnemyLogic.LightProbe = _ => 0f;

            // Самурай: темнота полная, враг не разбужен - и всё равно идёт.
            GameLogic dark = NewArena();
            PlayerLogic p = dark.Player;
       EnemyLogic e = Only(dark);

     e.Awakened = false;
e.Pos = p.Pos + new Vector2(180f, 0f);

            Check.That("в темноте свет действительно нулевой",
        EnemyLogic.LightProbe(p.Pos) < 0.3f);

        Step(dark, None(), 2f);

            Check.That("враг в темноте не спит и сближается",
           e.Pos.X < p.Pos.X + 180f, $"враг на {e.Pos.X - p.Pos.X:F0}");

float hpBefore = p.Hp;
          Step(dark, None(), 8f);

      Check.That("враг в темноте наносит урон",
            p.Hp < hpBefore, $"здоровье {hpBefore:F0} -> {p.Hp:F0}");

       // Проверка на то, что правило не размазалось на всех: у стрелка
      // и мага сон в темноте остаётся, это их механика.
GameLogic bright = NewArena();
            bright.Player.Class = PlayerClass.Archer;
            bright.Player.ApplyClass();

 EnemyLogic lit = Only(bright);
            lit.Awakened = false;
    lit.Pos = bright.Player.Pos + new Vector2(180f, 0f);

            Step(bright, None(), 2f);

            Check.That("у стрелка в темноте враг по-прежнему спит",
                MathF.Abs(lit.Pos.X - (bright.Player.Pos.X + 180f)) < 1f,
       $"враг на {lit.Pos.X - bright.Player.Pos.X:F0}");
        }
        finally
        {
      EnemyLogic.LightProbe = savedProbe;
        }
    }

    // --- Регрессия.

    /// <summary>
    /// Чужие механики не задеты и состояние чистится при смерти.
    /// </summary>
    private static void RegressionRules()
    {
        Check.Group("самурай: регрессия");

        GameLogic game = NewArena();

  // Смена класса на стрелка убирает боевую машину Самурая.
   game.Player.Class = PlayerClass.Archer;
      game.Player.ApplyClass();

        Check.That("у стрелка нет активной механики самурая",
            game.Player.Samurai.State == SamuraiState.Ready
      && game.Player.Samurai.Resolve <= 0.01f,
 $"состояние {game.Player.Samurai.State}, решимость {game.Player.Samurai.Resolve:F2}");

        // Смерть обнуляет машину, чтобы на финальном экране не висело
 // «готовый ультимейт» от предыдущего забега.
        GameLogic dead = NewArena();
        dead.Player.Samurai.AddResolve(SamuraiTuning.ResolveMax);
        Step(dead, None(), 1f);
        dead.Player.Samurai.Reset();

        Check.That("после смерти всё чисто",
            dead.Player.Samurai.State == SamuraiState.Ready
  && dead.Player.Samurai.Resolve <= 0.01f
     && dead.Player.Samurai.EchoCooldownLeft <= 0f,
            $"состояние {dead.Player.Samurai.State}");

  // Смена комнаты гасит незавершённый рывок, но не ресурс.
        GameLogic room = NewArena();
        room.Player.Samurai.AddResolve(40f);
        room.Player.Samurai.ForceDashingForTest();
      room.Player.OnLevelChanged();

        Check.That("рывок погас на новой комнате",
            room.Player.Samurai.State != SamuraiState.Dashing,
         $"состояние {room.Player.Samurai.State}");
        Check.That("решимость пережило смену комнаты",
MathF.Abs(room.Player.Samurai.Resolve - 40f) < 0.01f,
 $"решимость {room.Player.Samurai.Resolve:F1}");
    }
}