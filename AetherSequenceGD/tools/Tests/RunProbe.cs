using System.Diagnostics;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class RunProbe
{
    public static int Run(string[] args)
    {
        uint seed = uint.Parse(args.FirstOrDefault(x => x.StartsWith("--seed="))?[7..] ?? "42");
        int frames = int.Parse(args.FirstOrDefault(x => x.StartsWith("--frames="))?[9..] ?? "108000");
        var cls = Enum.Parse<PlayerClass>(args.FirstOrDefault(x => x.StartsWith("--class="))?[8..] ?? "Mage", true);
        var g = new GameLogic();
        g.StartRun(seed, cls);
        g.Player.Buffer = new SpellBuffer();
        var pilot = new DiagnosticPilot();
        var watch = Stopwatch.StartNew();
        int depth = 0, frame;
        // Консольная симуляция: LightProbe=null будит всех. Рендер/свет проверяются Godot отдельно.
        EnemyLogic.LightProbe = cls == PlayerClass.Samurai ? _ => 0f : null;
        for (frame = 0; frame < frames && g.State is not (GameState.GameOver or GameState.Victory); frame++)
        {
            if (g.Depth != depth)
            {
                depth = g.Depth;
                Console.WriteLine($"[run-probe] class={cls} seed={seed} depth={depth} hp={g.Player.Hp:F1} kills={g.Kills} elapsed={g.Elapsed:F1}");
            }
            if (g.State == GameState.LevelUp)
            {
                g.TakeCard(DiagnosticPilot.ChooseCard(g));
                g.State = GameState.Playing;
            }
            g.Step(1f / 60f, pilot.Read(g));
        }
        if (g.State == GameState.Playing)
        {
            Console.WriteLine($"[run-probe-stuck-player] class={g.Player.Class} state={g.Player.Samurai.State} vel={g.Player.Vel} slow={g.Player.SlowFactor}");
            foreach (var e in g.Enemies.Where(e => !e.Dead && e.CountsForClear).Take(3))
            {
                Console.WriteLine($"[run-probe-stuck] kind={e.Kind} vel={e.Vel} slow={e.SlowFactor} stun={e.Stun} cd={e.AttackCd} direction={g.EnemyNavigation.Direction(g.Level, e.Pos, g.Player.Pos, e.Radius, g.Time)} clear={g.Level.LineClear(e.Pos, g.Player.Pos)} bodyClear={EnemyNavigation.WalkClear(g.Level,e.Pos,g.Player.Pos,e.Radius)}");
                int cx = (int)(e.Pos.X / 16), cy = (int)(e.Pos.Y / 16);
                for (int y = cy - 5; y <= cy + 5; y++)
                    Console.WriteLine(string.Concat(Enumerable.Range(cx - 5, 18).Select(x => g.Level.Solid(x,y) ? '#' : '.')));
            }
        }
        Console.WriteLine("[run-probe-result] " + System.Text.Json.JsonSerializer.Serialize(new
        {
            cls = cls.ToString(), seed, frames = frame, state = g.State.ToString(), g.Depth,
            hp = g.Player.Hp, g.Kills, g.Score, g.DamageDealt, g.UpgradesTaken, g.Elapsed,
            remaining = g.EnemiesLeft, wallSeconds = watch.Elapsed.TotalSeconds,
            position = new { g.Player.Pos.X, g.Player.Pos.Y },
            enemies = g.Enemies.Where(e => !e.Dead).Take(8).Select(e => new { kind = e.Kind.ToString(), e.Hp, e.Pos.X, e.Pos.Y, e.State }),
            caveat = "input-only pilot; omniscient navigation; headless enemies fully awake; not a human balance verdict",
        }));
        return 0;
    }
}
