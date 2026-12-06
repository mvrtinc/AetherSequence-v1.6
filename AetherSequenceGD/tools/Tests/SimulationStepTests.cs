using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class SimulationStepTests
{
    private static GameLogic Arena(PlayerClass cls)
    {
        var g = new GameLogic();
        g.Level = Level.Create(60, 40);
        Array.Fill(g.Level.Tiles, Tile.Floor);
        g.Player.Class = cls;
        g.Player.ApplyClass();
        g.Player.Teleport(new Vector2(240, 240));
        g.Player.Buffer = new SpellBuffer();
        return g;
    }

    public static void Run()
    {
        Check.Group("полный игровой шаг: единое время и ввод");
        var g = Arena(PlayerClass.Archer);
        g.HitStopTimer = 0.5f;
        g.Player.Invuln = 1f;
        var pr = new Projectile { Pos = new Vector2(400, 240), Vel = new Vector2(100, 0), Life = 2f };
        g.Projectiles.Add(pr);
        var bow = BowInput.Empty();
        bow.FireDown = true;
        g.Step(0.1f, new GameInput { Move = Vector2.UnitX, Bow = bow });
        Check.That("таймер игрока использует замедленное время", Check.Near(g.Player.Invuln, 0.992f));
        Check.That("натяжение использует то же время", Check.Near(g.Player.BowHeld, 0.008f));
        Check.That("снаряд использует то же время", Check.Near(pr.Pos.X, 400.8f));
        Check.That("мир использует то же время", Check.Near(g.Elapsed, 0.008f));
        Check.That("сам hit-stop считает обычное время", Check.Near(g.HitStopTimer, 0.4f));
        Check.That("движение применяется один раз", g.Player.Pos.X > 240f && g.Player.Pos.X < 241f);

        foreach (var state in new[] { GameState.Paused, GameState.LevelUp })
        {
            float time = g.Time, invuln = g.Player.Invuln;
            Vector2 pos = g.Player.Pos;
            g.State = state;
            g.Step(0.1f, new GameInput { Move = Vector2.UnitX, DashPressed = true, Bow = bow });
            Check.That($"{state}: мир и игрок стоят", g.Time == time && g.Player.Invuln == invuln && g.Player.Pos == pos);
        }
        var cards = Arena(PlayerClass.Mage);
        cards.PendingLevelUps = 1;
        cards.Step(0.1f, new GameInput { Move = Vector2.UnitX, RuneMask = 1, FlushPressed = true });
        Check.That("карта останавливает движение до шага", cards.State == GameState.LevelUp && cards.Player.Pos.X == 240f && cards.Elapsed == 0f);
        Check.That("при выборе карты заклинания не запускаются", cards.Projectiles.Count == 0 && cards.Player.Buffer?.RuneCount == 0);

        var mage = Arena(PlayerClass.Mage);
        mage.HitStopTimer = 1f;
        var mageBuffer = mage.Player.Buffer ?? throw new InvalidOperationException("Буфер не создан");
        mageBuffer.Push(Element.Fire, out _, out _);
        mageBuffer.Push(Element.Fire, out _, out _);
        Check.That("проверка таймера мага начинается с незавершённой комбинации", mageBuffer.HasPending);
        float commit = mageBuffer.CommitLeft;
        mage.Step(0.1f, new GameInput());
        Check.That("буфер мага использует игровое время", Check.Near(mageBuffer.CommitLeft, MathF.Max(0, commit - 0.008f)));
        mage.Step(0.1f, new GameInput { FlushPressed = true });
        Check.That("маг колдует через общий ввод", mage.Player.LastCast is not null);

        var samurai = Arena(PlayerClass.Samurai);
        samurai.Step(1f / 60f, new GameInput { DashPressed = true, Samurai = new SamuraiInput { AttackPressed = true, Move = Vector2.UnitX } });
        Check.That("самурай запускает атаку через общий ввод", samurai.Player.Samurai.State == SamuraiState.Dashing);
        Check.That("самурай не запускает второй обычный рывок", !samurai.Player.Dashing);

        var dead = Arena(PlayerClass.Archer);
        dead.Player.Alive = false;
        dead.Step(0.1f, new GameInput { Move = Vector2.UnitX, Bow = bow });
        Check.That("после смерти движение и натяжение стоят", dead.Player.Pos.X == 240f && dead.Player.BowHeld == 0f);
        Check.That("анимация смерти продолжает считаться", dead.Player.DeathTimer > 0f);
    }
}
