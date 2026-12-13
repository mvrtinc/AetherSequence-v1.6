using System.Numerics;
using AetherSequence.Audio;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class RunLifecycleTests
{
    // Проверяет цепочку состояний, а не баланс: зачистка и путь до портала — фикстуры.
    public static void Run()
    {
        Check.Group("забег: настоящая цепочка переходов 1–15");
        foreach (var cls in Enum.GetValues<PlayerClass>())
        {
            var g = new GameLogic();
            g.StartRun(42);
            g.Player.Class = cls;
            g.Player.ApplyClass();
            g.Player.Buffer = new SpellBuffer();
            g.BuildLevel();
            var player = g.Player;
            int bosses = 0;
            for (int depth = 1; depth <= GameLogic.FinalDepth; depth++)
            {
                Check.That($"{cls}: глубина {depth}, босс по расписанию",
                    g.Depth == depth && g.Level.IsBoss == (depth % 5 == 0)
                    && (g.Boss is not null) == g.Level.IsBoss);
                if (g.Boss is not null) bosses++;
                // Урон идёт через обычный обработчик смерти, включая распад слизней и награды.
                while (g.Enemies.Any(e => !e.Dead))
                    foreach (var e in g.Enemies.Where(e => !e.Dead).ToArray())
                    {
                        e.SpawnTimer = 0f;
                        e.Intangible = false;
                        e.Hurt(g, 100000f, player.Pos, Element.Fire, 0f, 0f);
                    }
                g.HitStopTimer = 0f;
                DrainCards(g);
                g.Step(1f / 60f, default);
                Check.That($"{cls}: выход с {depth} открывается после зачистки", g.Level.ExitOpen);
                int kills = g.Kills, score = g.Score;
                var previous = g.Level;
                player.Mana = 1f;
                player.Teleport(previous.ExitPos);
                while (g.PendingLevelUps > 0)
                {
                    g.Step(1f / 60f, default);
                    g.TakeCard(0);
                    g.State = GameState.Playing;
                }
                g.Step(1f / 60f, default);
                Check.That($"{cls}: переход {depth} сохраняет игрока и статистику",
                    ReferenceEquals(player, g.Player) && g.Kills == kills && g.Score == score);
                if (depth < GameLogic.FinalDepth)
                    Check.That($"{cls}: новый этаж {depth + 1} чист и готов",
                        g.Depth == depth + 1 && g.State == GameState.Playing
                        && !ReferenceEquals(previous, g.Level) && g.Projectiles.Count == 0
                        && g.PendingHits.Count == 0 && !g.ChargeActive && g.Charging is null
                        && player.Mana == player.MaxMana && player.Pos == g.Level.Spawn
                        && (cls != PlayerClass.Samurai || g.Crystals.Count == 0));
            }
            Check.That($"{cls}: три босса и победа на глубине 15",
                bosses == 3 && g.State == GameState.Victory && g.Depth == GameLogic.FinalDepth);
            float elapsed = g.Elapsed;
            g.Step(1f, default);
            Check.That($"{cls}: после победы забег не продолжается", g.Elapsed == elapsed && g.Depth == 15);
            g.StartRun(43);
            Check.That($"{cls}: новый забег сбрасывает прогресс",
                g.Depth == 1 && g.State == GameState.Playing && g.Kills == 0 && g.Score == 0
                && g.DamageDealt == 0 && g.UpgradesTaken == 0 && g.PendingLevelUps == 0
                && g.Choices.Count == 0 && g.Elapsed == 0);
        }

        Check.Group("забег: пограничные события в кадре выхода");
        var death = Arena();
        death.Depth = 15;
        death.Level.IsBoss = true;
        death.Player.Hp = 1f;
        death.Player.Invuln = 0f;
        death.BannerTimer = death.SpellTimer = 10f;
        death.Projectiles.Add(new Projectile { Pos = death.Player.Pos, Hostile = true,
            Damage = 100f, Radius = 5f, Life = 1f });
        death.Step(1f / 60f, default);
        Check.That("смерть у финального портала не превращается в победу",
            !death.Player.Alive && death.State != GameState.Victory && death.Depth == 15);
        for (int i = 0; i < 100; i++) death.Step(1f / 60f, default);
        Check.That("смерть у портала завершается поражением", death.State == GameState.GameOver);
        var delayedDeath = Arena();
        delayedDeath.Depth = 15;
        delayedDeath.Level.IsBoss = true;
        delayedDeath.Player.Hp = 1;
        delayedDeath.Player.Invuln = 0;
        delayedDeath.Effects.Telegraph(delayedDeath.Player.Pos, 30, .001f, Godot.Colors.Red, 100);
        delayedDeath.Step(1f / 60f, default);
        Check.That("детонация телеграфа в кадре финального портала не даёт победу",
            !delayedDeath.Player.Alive && delayedDeath.State != GameState.Victory && delayedDeath.Depth == 15);
        Check.That("поражение убирает застывшие боевые надписи", death.BannerTimer == 0f && death.SpellTimer == 0f);

        var transition = Arena();
        transition.Player.Class = PlayerClass.Samurai;
        transition.Player.ApplyClass();
        transition.Player.UpdateSamurai(transition, new SamuraiInput { AttackPressed = true, Move = Vector2.UnitX }, 1f / 60f);
        transition.Player.Pos = transition.Level.ExitPos;
        transition.Player.Samurai.EchoActive = true;
        transition.Player.Samurai.AddResolve(50f);
        transition.Step(1f / 60f, default);
        Check.That("переход сбрасывает рывок и эхо внутри симуляции, сохраняя Решимость",
            transition.Depth == 2 && !transition.Player.Samurai.DrivesMovement
            && !transition.Player.Samurai.EchoActive && transition.Player.Samurai.Resolve == 50f);

        var restart = Arena();
        restart.PendingLevelUps = 1;
        restart.OfferCards();
        restart.HitStopTimer = 1f;
        restart.Banner = "СТАРЫЙ ЗАБЕГ";
        restart.BannerTimer = 3f;
        restart.StartRun(123);
        Check.That("StartRun не сохраняет старые карты и визуальную заморозку",
            restart.Choices.Count == 0 && restart.HitStopTimer == 0f && restart.BannerTimer == 0f);

        int wins = 0;
        var old = AudioHooks.Victory;
        try
        {
            AudioHooks.Victory = () => wins++;
            var final = Arena();
            final.Depth = 15;
            final.Level.IsBoss = true;
            final.SpellTimer = 10f;
            final.Step(1f / 60f, default);
            Check.That("победа убирает баннер открытия портала и название заклинания",
                final.BannerTimer == 0f && final.SpellTimer == 0f);
            final.Descend();
            Check.That("повторный запрос спуска после победы не меняет финал",
                final.Depth == 15 && final.State == GameState.Victory && wins == 1);
        }
        finally { AudioHooks.Victory = old; }

        Check.Group("условия открытия портала");
        foreach (var (bossArena, bossDead, optional, expectedDepth) in new[]
        {
            (false, false, false, 1), (false, false, true, 2),
            (true, false, false, 5), (true, true, false, 6),
        })
        {
            var gate = Arena();
            gate.Depth = bossArena ? 5 : 1;
            gate.Level.IsBoss = bossArena;
            var enemy = EnemyLogic.Create(bossArena ? EnemyKind.Boss : EnemyKind.MiniSlime,
                new Vector2(400, 300), gate.Depth, gate.Rng);
            enemy.Dead = bossDead;
            enemy.CountsForClear = !optional;
            gate.Enemies.Add(enemy);
            if (bossDead) gate.Enemies.Add(EnemyLogic.Create(EnemyKind.MiniSlime,
                new Vector2(450, 300), gate.Depth, gate.Rng));
            gate.Step(1f / 60f, default);
            Check.That($"портал: босс={bossArena}, убит={bossDead}, необязательный={optional}",
                gate.Depth == expectedDepth);
        }
    }

    private static GameLogic Arena()
    {
        var g = new GameLogic { Level = Level.Create(40, 30) };
        Array.Fill(g.Level.Tiles, Tile.Floor);
        g.Level.ExitPos = new Vector2(240, 240);
        g.Player.Teleport(g.Level.ExitPos);
        return g;
    }

    private static void DrainCards(GameLogic g)
    {
        while (g.PendingLevelUps > 0)
        {
            g.Step(1f / 60f, default);
            g.TakeCard(0);
            g.State = GameState.Playing;
        }
    }
}
