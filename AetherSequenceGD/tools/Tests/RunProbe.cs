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
        int stopDepth = int.Parse(args.FirstOrDefault(x => x.StartsWith("--stop-depth="))?[13..] ?? "15");
        var cls = Enum.Parse<PlayerClass>(args.FirstOrDefault(x => x.StartsWith("--class="))?[8..] ?? "Mage", true);
        var g = new GameLogic();
        g.StartRun(seed, cls);
        g.Player.Buffer = new SpellBuffer();
        var pilot = new DiagnosticPilot();
        var watch = Stopwatch.StartNew();
        var depthEvents=new List<object>();
        var selectedCards=new List<object>();
        var clearedDepths=new HashSet<int>();
        var damageByDepth=new Dictionary<int,float>();
        var bosses=new Dictionary<int,EnemyLogic>();
        var bossStart=new Dictionary<int,float>();
        var bossEnd=new Dictionary<int,float>();
        var patterns=new Dictionary<int,HashSet<int>>();
        g.Player.Callbacks ??= new PlayerLogic.Hooks();
        var oldDamage=g.Player.Callbacks.Damaged;
        g.Player.Callbacks.Damaged=(pos,amount,self)=>
        {
            oldDamage?.Invoke(pos,amount,self);
            damageByDepth[g.Depth]=damageByDepth.GetValueOrDefault(g.Depth)+amount;
        };
        int depth = 0, frame;
        // Консольная симуляция: LightProbe=null будит всех. Рендер/свет проверяются Godot отдельно.
        EnemyLogic.LightProbe = cls == PlayerClass.Samurai ? _ => 0f : null;
        for (frame = 0; frame < frames && g.State is not (GameState.GameOver or GameState.Victory); frame++)
        {
            if (g.Depth != depth)
            {
                depth = g.Depth;
                depthEvents.Add(new {kind="enter",depth,hp=g.Player.Hp,maxHp=g.Player.MaxHp,time=g.Elapsed});
                Console.WriteLine($"[run-probe] class={cls} seed={seed} depth={depth} hp={g.Player.Hp:F1} kills={g.Kills} elapsed={g.Elapsed:F1}");
            }
            if (g.State == GameState.LevelUp)
            {
                int choice=DiagnosticPilot.ChooseCard(g);
                selectedCards.Add(new{depth=g.Depth,name=g.Choices[choice].Name});
                g.TakeCard(choice);
                g.State = GameState.Playing;
            }
            g.Step(1f / 60f, pilot.Read(g));
            var boss=g.Enemies.FirstOrDefault(e=>e.IsBoss);
            if(boss is not null)
            {
                bosses[g.Depth]=boss;
                if(!patterns.ContainsKey(g.Depth))patterns[g.Depth]=new();
                if(boss.BossAttackCount>0)patterns[g.Depth].Add(boss.BossPattern);
                if(boss.BossAttackCount>0 && !bossStart.ContainsKey(g.Depth))bossStart[g.Depth]=g.Elapsed;
                if(boss.Dead && !bossEnd.ContainsKey(g.Depth))bossEnd[g.Depth]=g.Elapsed;
            }
            if(g.EnemiesLeft==0 && clearedDepths.Add(g.Depth))
                depthEvents.Add(new{kind="clear",depth=g.Depth,hp=g.Player.Hp,maxHp=g.Player.MaxHp,time=g.Elapsed});
            if(stopDepth<GameLogic.FinalDepth && g.Depth>=stopDepth && g.EnemiesLeft==0 && g.State==GameState.Playing)break;
        }
        if (g.State == GameState.Playing && !(g.Depth>=stopDepth && g.EnemiesLeft==0))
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
            stopDepth, milestoneCleared=g.Depth>=stopDepth && g.EnemiesLeft==0,
            hp = g.Player.Hp, g.Kills, g.Score, g.DamageDealt, g.UpgradesTaken, g.Elapsed,
            remaining = g.EnemiesLeft, wallSeconds = watch.Elapsed.TotalSeconds,
            position = new { g.Player.Pos.X, g.Player.Pos.Y },
            enemies = g.Enemies.Where(e => !e.Dead).Take(8).Select(e => new { kind = e.Kind.ToString(), e.Hp, e.Pos.X, e.Pos.Y, e.State }),
            depthEvents,selectedCards,damageByDepth,
            bosses=bosses.Select(pair=>new{depth=pair.Key,name=pair.Value.Boss.ToString(),pair.Value.MaxHp,pair.Value.Hp,pair.Value.BossAttackCount,phase=pair.Value.Phase,killed=pair.Value.Dead,patterns=patterns[pair.Key].Order().ToArray(),fightSeconds=bossStart.TryGetValue(pair.Key,out float start)?bossEnd.GetValueOrDefault(pair.Key,g.Elapsed)-start:0}),
            caveat = "input-only pilot; omniscient navigation; headless enemies fully awake; not a human balance verdict",
        }));
        return 0;
    }
}
