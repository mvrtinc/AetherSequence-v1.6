using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// D011: Regression tests for Archer economy & mechanics.
/// Uses existing Check.That and flat floor arena.
/// </summary>
internal static class ArcherEconomyTests
{
    public static void Run()
    {
        Check.Group("archer economy: zero tension");
        ZeroTensionEmitsNothingAndNoTechniqueShots();

        Check.Group("archer economy: double fire rate limit");
        DoubleFireSameInstantEmitsOneShotAndCooldown();

        Check.Group("archer economy: draw damage and cost scaling");
        FullyDrawnHasAtLeast3xTapDamageAndHigherCost();

        Check.Group("archer economy: overdraw actual angular dispersion");
        OverdrawIncreasesAngularDispersion();

        Check.Group("archer economy: volley shared budget and collision cap");
        VolleySharesResourceBudgetAndCollisionCap();

        Check.Group("archer economy: focus movement penalty");
        MovementLosesMoreFocusThanStationaryAfter1s();
    }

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

    private static void ZeroTensionEmitsNothingAndNoTechniqueShots()
    {
        GameLogic game = FlatGame(out _);
        PlayerLogic p = game.Player;
        p.Tension = 0f;
        int activeSlot = p.Quiver[p.QuiverSlot];
        int shotsBefore = p.TechniqueShots.GetValueOrDefault(activeSlot);
        int projBefore = game.Projectiles.Count;

        p.FireArrow(game, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);

        Check.That("zero tension emits no projectiles", game.Projectiles.Count == projBefore, $"projectiles={game.Projectiles.Count}");
        Check.That("zero tension does not increase TechniqueShots", p.TechniqueShots.GetValueOrDefault(activeSlot) == shotsBefore, $"shots={p.TechniqueShots.GetValueOrDefault(activeSlot)}");
    }

    private static void DoubleFireSameInstantEmitsOneShotAndCooldown()
    {
        GameLogic game = FlatGame(out _);
        PlayerLogic p = game.Player;
        p.Tension = 100f;
        int projBefore = game.Projectiles.Count;

        p.FireArrow(game, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);
        Check.That("first fire emits shot", game.Projectiles.Count > projBefore, $"proj={game.Projectiles.Count}");
        int projAfterFirst = game.Projectiles.Count;
        float cooldownAfterFirst = p.BowShotCooldown;

        Check.That("cooldown is active after fire", cooldownAfterFirst > 0f, $"cooldown={cooldownAfterFirst}");

        // Second fire at same instant (cooldown active) should be rejected
        p.FireArrow(game, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);
        Check.That("second fire same instant emits no extra shot", game.Projectiles.Count == projAfterFirst, $"proj={game.Projectiles.Count}");

        // Simulate 0.5s update with empty input
        BowInput input = BowInput.Empty();
        p.UpdateBow(game, input, 0.5f);

        Check.That("cooldown expired after 0.5s", p.BowShotCooldown <= 0f, $"cooldown={p.BowShotCooldown}");

        int projBeforeSecond = game.Projectiles.Count;
        p.FireArrow(game, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);
        Check.That("another paid shot emits successfully after 0.5s", game.Projectiles.Count > projBeforeSecond, $"proj={game.Projectiles.Count}");
    }

    private static void FullyDrawnHasAtLeast3xTapDamageAndHigherCost()
    {
        // Source reference: src/Entities/Bow/ArcherCombat.cs -> Resolve
        // tap held < TapSeconds vs DrawSeconds.
        TechniqueDef tech = TechniqueSet.Get(0);
        Element el = Element.Fire;
        int lvl = 0;

        ArrowShot tapShot = ArcherCombat.Resolve(tech, el, lvl, 0.05f, 0f, false);
        ArrowShot fullShot = ArcherCombat.Resolve(tech, el, lvl, ArcherCombat.DrawSeconds, 0f, false);

        Check.That("fully drawn shot has at least 3x tap damage", fullShot.Damage >= tapShot.Damage * 3f, $"tap={tapShot.Damage:F2}, full={fullShot.Damage:F2}");
        Check.That("fully drawn shot costs more tension than tap", fullShot.TensionCost > tapShot.TensionCost, $"tapCost={tapShot.TensionCost:F2}, fullCost={fullShot.TensionCost:F2}");
    }

    private static void OverdrawIncreasesAngularDispersion()
    {
        // Source reference: src/Entities/Bow/ArcherCombat.cs -> OverdrawJitter / ShootArrow
        // Compare two arenas with identical Rng over multiple shots, fully drawn vs held 4 seconds.
        int samples = 50;
        float fullyDrawnSpreadSum = 0f;
        float overdrawnSpreadSum = 0f;

        for (int i = 0; i < samples; i++)
        {
            GameLogic game1 = FlatGame(out _);
            game1.Rng = new Rng((uint)(123 + i));
            game1.Player.AimAngle = 0f;
            game1.Player.Tension = 100f;
            game1.Player.FireArrow(game1, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);
            if (game1.Projectiles.Count > 0)
            {
                Vector2 vel = game1.Projectiles[0].Vel;
                fullyDrawnSpreadSum += MathF.Abs(MathF.Atan2(vel.Y, vel.X));
            }

            GameLogic game2 = FlatGame(out _);
            game2.Rng = new Rng((uint)(123 + i));
            game2.Player.AimAngle = 0f;
            game2.Player.Tension = 100f;
            // Held for 4 seconds (overdraw = 4.0 - OverdrawSeconds)
            game2.Player.FireArrow(game2, 4.0f, perfect: false, allowLevel: true);
            if (game2.Projectiles.Count > 0)
            {
                Vector2 vel2 = game2.Projectiles[0].Vel;
                overdrawnSpreadSum += MathF.Abs(MathF.Atan2(vel2.Y, vel2.X));
            }
        }

        Check.That("overdraw increases actual angular dispersion over shots",
            fullyDrawnSpreadSum > 0 && overdrawnSpreadSum > fullyDrawnSpreadSum * 2f,
            $"fullyDrawnAngleSum={fullyDrawnSpreadSum:F3}, overdrawnAngleSum={overdrawnSpreadSum:F3}");
    }

    private static void VolleySharesResourceBudgetAndCollisionCap()
    {
        // Source reference: src/Combat/CombatUtil.cs -> ShootArrow & OnArrowHit
        // All projectiles of a multi-arrow volley share one resource budget;
        // real multi-hit projectile collisions return at most 4 total Tension per volley (no UpdateBow regen during collision loop).
        GameLogic game = FlatGame(out Vector2 pos);
        PlayerLogic p = game.Player;
        p.Quiver[p.QuiverSlot] = 3; // Volley
        p.QuiverSlot = 0;
        p.AimAngle = 0f;
        p.Tension = 100f;

        p.FireArrow(game, ArcherCombat.DrawSeconds, perfect: false, allowLevel: true);
        Check.That("volley emits multiple arrows sharing resource budget", game.Projectiles.Count == 3, $"proj={game.Projectiles.Count}");

        ArrowResourceBudget? firstBudget = game.Projectiles[0].ResourceBudget;
        Check.That("all volley projectiles share same ResourceBudget instance",
            ReferenceEquals(firstBudget, game.Projectiles[1].ResourceBudget) && ReferenceEquals(firstBudget, game.Projectiles[2].ResourceBudget));

        Check.That("resource budget limits total tension refund to 4 per volley", firstBudget!.TensionLeft == 4f, $"tensionLeft={firstBudget.TensionLeft}");
        // Проходим настоящую коллизию нескольких целей каждым снарядом.
        p.CritChance=0;
        foreach(var pr in game.Projectiles)
        {
            pr.Pierce=8;
            for(int j=1;j<=2;j++)
            {
                var e=EnemyLogic.Create(EnemyKind.Knight,pos+Vector2.Normalize(pr.Vel)*(40+j*24),1,game.Rng);
                e.Hp=e.MaxHp=1000;e.SpawnTimer=0;game.Enemies.Add(e);
            }
        }
        float paidTension=p.Tension;
        for(int frame=0;frame<100;frame++)
            foreach(var pr in game.Projectiles)if(!pr.Dead)CombatUtil.UpdateProjectile(game,pr,1f/120);
        int hits=game.Projectiles.Sum(pr=>pr.Hits.Count);
        Check.That("collision fixture really hit at least three targets",hits>=3,$"hits={hits}");
        Check.That("actual collisions refund exactly four across the volley",Check.Near(p.Tension-paidTension,4),$"refund={p.Tension-paidTension}");
        var discounted=FlatGame(out _);discounted.Player.TensionCostMul=.1f;
        discounted.Player.FireArrow(discounted,ArcherCombat.DrawSeconds,false,true);
        float paid=100-discounted.Player.Tension;
        Check.That("discounted talent build cannot refund more than it paid",
            discounted.Projectiles.Count>0 && discounted.Projectiles[0].ResourceBudget!.TensionLeft<paid);
    }

    private static void MovementLosesMoreFocusThanStationaryAfter1s()
    {
        // Source reference: src/Entities/PlayerLogic.cs -> UpdateBow focusRate
        // Vel.LengthSquared() > 25f ? -14f : ArcherCombat.FocusIdle (-2f)
        // From 50 Focus, moving loses more than stationary after same 1s.
        GameLogic gameStat = FlatGame(out _);
        gameStat.Player.Focus = 50f;
        gameStat.Player.Vel = Vector2.Zero;

        GameLogic gameMove = FlatGame(out _);
        gameMove.Player.Focus = 50f;
        gameMove.Player.Vel = new Vector2(100f, 0f); // > 25 length squared

        BowInput input = BowInput.Empty();
        float dt = 1f / 60f;
        int steps = 60; // exactly 1 second

        for (int i = 0; i < steps; i++)
        {
            gameStat.Player.UpdateBow(gameStat, input, dt);
            gameMove.Player.UpdateBow(gameMove, input, dt);
        }

        float statFocus = gameStat.Player.Focus;
        float moveFocus = gameMove.Player.Focus;

        Check.That("from 50 Focus, moving loses more focus than stationary after same 1s",
            moveFocus < statFocus,
            $"stationaryFocus={statFocus:F2}, movingFocus={moveFocus:F2}");
    }
}
