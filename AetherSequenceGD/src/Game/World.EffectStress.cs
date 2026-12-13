using Godot;
using AetherSequence.Combat;
using AetherSequence.Core;
using NVector2 = System.Numerics.Vector2;

namespace AetherSequence.Game;

public partial class World : Node2D
{
    private bool _effectStress, _denseStress;
    private double _stressSeconds = 30, _stressPreviousWall;
    private readonly System.Diagnostics.Stopwatch _stressWatch = new();
    private readonly List<double> _stressIntervals = new();
    private readonly Dictionary<string, int> _stressPeaks = new();
    private long _stressMemoryStart, _stressMemoryPeak;
    private int _stressPhase;

    private void StartEffectStress()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (!args.Contains("--stress-effects")) return;
        if (_runPilot is not null || _reviewCombat || _autoFight || _autoCast)
            throw new InvalidOperationException("--stress-effects является отдельной синтетической фикстурой");
        _effectStress = true;
        _denseStress = args.Contains("--stress-dense");
        string? duration = args.FirstOrDefault(x => x.StartsWith("--stress-seconds="));
        if (duration is not null) _stressSeconds = Math.Clamp(int.Parse(duration[17..]), 5, 120);
        // Это проверка рендера, не боевой забег: враги удалены, эффекты создаются явно.
        _sim.Enemies.Clear();
        ResumeRun();
        SetupCurrentStress();
        _stressMemoryStart = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
        _stressMemoryPeak = _stressMemoryStart;
        _stressWatch.Restart();
        Console.WriteLine($"[effects-stress] synthetic profile={(_denseStress ? "dense" : "combat")} duration={_stressSeconds}s; AI fixture; generated effects are not gameplay input");
    }

    private void FillStressEffects()
    {
        if (!_effectStress) return;
        TickCurrentStress((float)GetProcessDeltaTime());
        var fx = _sim.Effects;
        int particles = _denseStress ? EffectSystem.MaxParticles : 300;
        int fields = _denseStress ? 12 : 4;
        int rings = _denseStress ? 24 : 8;
        int telegraphs = _denseStress ? 36 : 12;
        int beams = _denseStress ? 12 : 4;
        int sprites = _denseStress ? 48 : 8;
        var center = _sim.Player.Pos;
        var color = Elements.Color((Element)(_stressPhase++ % 6));
        fx.Burst(center, color, Math.Max(0, particles - fx.Particles.Count), 120f, 2.5f, 1.2f);
        while (fx.Fields.Count < fields)
        {
            int i = fx.Fields.Count;
            var def = SpellDB.Find(i % 2 == 0 ? "DDD" : "FWW")!;
            fx.Field(StressPosition(center, i), def, 46f, 2.6f, 0f, 0f, 0f, 0f, 0f);
        }
        while (fx.Rings.Count < rings)
            fx.Ring(StressPosition(center, fx.Rings.Count), 55f, color, .8f, 2f, true);
        while (fx.Telegraphs.Count < telegraphs)
            fx.Telegraph(StressPosition(center, fx.Telegraphs.Count), 26f, 1.1f, color, 0f, sheet: _currentStress ? SpellDB.Find("FFFF")!.SheetKey : "comet-rain", hostile: false);
        while (fx.Beams.Count < beams)
        {
            var dir = GameMath.FromAngle(fx.Beams.Count * .59f + _sim.Time);
            fx.Beams.Add(new BeamFx { Start = center - dir * 100f, End = center + dir * 100f,
                Perpendicular = new NVector2(-dir.Y, dir.X), Color = color, Life = .4f, MaxLife = .4f });
        }
        while (fx.CastSprites.Count < sprites)
            fx.CastSpriteAt(StressPosition(center, fx.CastSprites.Count),
                _currentStress ? SpellDB.Find(fx.CastSprites.Count % 2 == 0 ? "FFWW" : "FFFF")!.SheetKey : fx.CastSprites.Count % 2 == 0 ? "void-field" : "comet-rain", 100f, .8f);
        ObserveStressPeaks();
    }

    private static NVector2 StressPosition(NVector2 center, int index)
        => center + GameMath.FromAngle(index * 2.399963f) * (25f + index % 5 * 26f);

    private void ObserveStressPeaks()
    {
        var f = _sim.Effects;
        foreach (var (key, value) in new[] { ("particles", f.Particles.Count), ("fields", f.Fields.Count),
            ("rings", f.Rings.Count), ("telegraphs", f.Telegraphs.Count), ("beams", f.Beams.Count),
            ("castSprites", f.CastSprites.Count), ("actors", _sim.Enemies.Count), ("projectiles", _sim.Projectiles.Count) })
            _stressPeaks[key] = Math.Max(_stressPeaks.GetValueOrDefault(key), value);
    }

    private void EndStressFrame()
    {
        if (!_effectStress) return;
        double wall = _stressWatch.Elapsed.TotalSeconds;
        if (_stressPreviousWall >= 2) _stressIntervals.Add((wall - _stressPreviousWall) * 1000);
        _stressPreviousWall = wall;
        ObserveStressPeaks();
        if (_stressPhase % 60 == 0)
            _stressMemoryPeak = Math.Max(_stressMemoryPeak, System.Diagnostics.Process.GetCurrentProcess().WorkingSet64);
        if (wall < _stressSeconds) return;
        _stressIntervals.Sort();
        double mean = _stressIntervals.Count == 0 ? 0 : _stressIntervals.Average();
        double Percentile(double p) => _stressIntervals.Count == 0 ? 0 : _stressIntervals[(int)((_stressIntervals.Count - 1) * p)];
        Console.WriteLine("[effects-stress-result] " + System.Text.Json.JsonSerializer.Serialize(new
        {
            artwork = _currentStress ? "current" : "legacy", resolution = GetWindow().Size.ToString(), graphicsQuality = _settings.GraphicsQuality,
            profile = _denseStress ? "dense" : "combat", wallSeconds = wall, frames = _stressPhase,
            measuredFrames = _stressIntervals.Count, avgFps = mean <= 0 ? 0 : 1000 / mean,
            p95Ms = Percentile(.95), p99Ms = Percentile(.99), peaks = _stressPeaks,
            memoryStartMiB = _stressMemoryStart / 1048576d, memoryPeakMiB = _stressMemoryPeak / 1048576d,
            renderer = DisplayServer.GetName(), caveat = _currentStress ? "synthetic current-art workload; actors animated but AI paused; not a natural combat or balance verdict" : "synthetic render workload; no enemies; not a natural combat or balance result",
        }));
        string? output = OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--review-output="));
        if (output is not null && DisplayServer.GetName() != "headless")
        {
            System.IO.Directory.CreateDirectory(output[16..]);
            using Image image = GetViewport().GetTexture().GetImage();
            if (image.SavePng(System.IO.Path.Combine(output[16..], $"effects-{(_denseStress ? "dense" : "combat")}.png")) != Error.Ok)
                throw new System.IO.IOException("Не удалось записать снимок нагрузки эффектов");
        }
        RequestQuit();
    }
}
