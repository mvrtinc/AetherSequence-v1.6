using Godot;
using System;
using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;
using NVector2 = System.Numerics.Vector2;
using GVector2 = Godot.Vector2;
using Vector2 = System.Numerics.Vector2;

namespace AetherSequence.Game;

// Lifecycle: отдельная обязанность корневого узла.

public partial class World : Node2D
{

    private bool _quitting;
    private int _exitCode;
    private int _shutdownAfterFrames;

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) RequestQuit();
    }

    private async void RequestQuit()
    {
        if (_quitting) return;
        _quitting = true;
        ReportReviewMetrics();
        _audio?.Shutdown();
        // Stop передаёт команду аудиопотоку. Дать ему завершить playback до выгрузки движка.
        SceneTree tree = GetTree();
        // --fixed-fps ускоряет игровое время, но аудиопоток работает по реальным часам.
        ulong deadline = Time.GetTicksMsec() + 100;
        while (Time.GetTicksMsec() < deadline)
            await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit(_exitCode);
    }
}
