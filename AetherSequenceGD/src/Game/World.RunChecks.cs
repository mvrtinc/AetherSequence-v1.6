using Godot;
using AetherSequence.Simulation;

namespace AetherSequence.Game;

public partial class World : Node2D
{
    private DiagnosticPilot? _runPilot;
    private int _probeFrame, _probeDepth;
    private int _probeLimit = 108000;
    private int _probeStopDepth=15;
    private double _probeDeltaSum;
    private readonly System.Diagnostics.Stopwatch _probeWatch = new();
    private double _probeLastWallTime;
    private readonly List<double> _probeFrameSamples = new();

    private void StartRunProbe()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (!args.Contains("--probe-run")) return;
        if (_reviewCombat || _autoFight || _autoCast)
            throw new InvalidOperationException("--probe-run нельзя сочетать с диагностическим усилением/автобоем");
        string? value = args.FirstOrDefault(x => x.StartsWith("--probe-frames="));
        if (value is not null) _probeLimit = Math.Clamp(int.Parse(value[15..]), 60, 108000);
        string? stop=args.FirstOrDefault(x=>x.StartsWith("--probe-stop-depth="));
        if(stop is not null)_probeStopDepth=Math.Clamp(int.Parse(stop[19..]),1,15);
        _runPilot = new DiagnosticPilot();
        ResumeRun();
        _probeWatch.Restart();
        Console.WriteLine($"[run-probe] native class={_sim.Player.Class} seed={_sim.Seed}; input-only, omniscient navigation");
    }

    private void UpdateRunProbe(double delta)
    {
        if (_runPilot is null) return;
        _probeFrame++;
        double wallTime = _probeWatch.Elapsed.TotalSeconds;
        if (_probeFrame > 60)
        {
            double interval = wallTime - _probeLastWallTime;
            _probeDeltaSum += interval;
            _probeFrameSamples.Add(interval * 1000);
        }
        _probeLastWallTime = wallTime;
        if (_probeDepth != _sim.Depth)
        {
            _probeDepth = _sim.Depth;
            Console.WriteLine($"[run-probe] depth={_sim.Depth} hp={_sim.Player.Hp:F1} kills={_sim.Kills} elapsed={_sim.Elapsed:F1}");
            if (_sim.Depth is 1 or 5 or 6 or 10 or 11 or 15)
                _ = CaptureUi($"run-{_sim.Player.Class.ToString().ToLowerInvariant()}-{_sim.Depth:00}");
        }
        if (_probeFrame % 6000 == 0)
        {
            Console.WriteLine($"[run-probe-progress] frame={_probeFrame} depth={_sim.Depth} hp={_sim.Player.Hp:F1} remaining={_sim.EnemiesLeft} pos={_sim.Player.Pos} exit={_sim.Level.ExitPos} pickups={_sim.Pickups.Count}");
            var p=_sim.Player;
            Console.WriteLine("[run-probe-detail] "+System.Text.Json.JsonSerializer.Serialize(new{p.Mana,p.ManaRegenDelay,p.AimAngle,buffer=p.Buffer?.ComboText,pending=p.Buffer?.PendingSpell?.Combo,blocked=p.Buffer?.PaymentBlocked,last=p.LastCast?.Combo,
                enemies=_sim.Enemies.Where(e=>!e.Dead && e.CountsForClear).Take(3).Select(e=>new{kind=e.Kind.ToString(),e.Hp,e.Pos.X,e.Pos.Y,e.State,e.Awakened,e.LightLevel,clear=_sim.Level.LineClear(p.Pos,e.Pos)})}));
        }
        if (_cards.IsOpen) _cards.Choose(DiagnosticPilot.ChooseCard(_sim));
        bool cleared=_sim.Depth>=_probeStopDepth && _sim.EnemiesLeft==0;
        bool stopAtMilestone=_probeStopDepth<GameLogic.FinalDepth && cleared;
        if (!stopAtMilestone && _sim.State is not (GameState.Victory or GameState.GameOver) && _probeFrame < _probeLimit) return;
        _probeFrameSamples.Sort();
        double p95 = _probeFrameSamples.Count == 0 ? 0 : _probeFrameSamples[(int)((_probeFrameSamples.Count - 1) * .95)];
        Console.WriteLine("[run-probe-result] " + System.Text.Json.JsonSerializer.Serialize(new
        {
            cls = _sim.Player.Class.ToString(), seed = _sim.Seed, state = _sim.State.ToString(),
            stopDepth=_probeStopDepth,milestoneCleared=cleared,
            _sim.Depth, _sim.Kills, _sim.Score, _sim.DamageDealt, _sim.UpgradesTaken, _sim.Elapsed,
            hp = _sim.Player.Hp, remaining = _sim.EnemiesLeft, frames = _probeFrame,
            measuredFrames = _probeFrameSamples.Count, avgFps = _probeDeltaSum <= 0 ? 0 : _probeFrameSamples.Count / _probeDeltaSum,
            p95Ms = p95, wallSeconds = wallTime,
            caveat = "input-only pilot with omniscient navigation; no stat overrides; wall-clock timings; headless FPS does not measure rendering performance",
        }));
        RequestQuit();
    }
}
