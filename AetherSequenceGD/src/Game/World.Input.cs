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

// Input: отдельная обязанность корневого узла.

public partial class World : Node2D
{

    private bool _escapeHeld;

    /// <summary>
    /// Escape нажат именно сейчас.
    ///
    /// Состояние прошлого кадра хранится в поле узла: иначе при
    /// удержании клавиши пауза включалась бы и выключалась каждый кадр,
    /// и игра выглядела бы зависшей.
    /// </summary>
private bool IsEscapePressed()
    {
 bool now = Input.IsKeyPressed(Key.Escape);
        bool before = _escapeHeld;
        _escapeHeld = now;
        return !_confirm.IsOpen && (UiInput.Consume(Key.Escape) || (now && !before));
    }

    private void HandleEscape()
    {
        if (_confirm.IsOpen) return; // Диалог сам обрабатывает Escape.
        if (_keys.IsOpen) { _keys.Close(); return; }
        if (_quiver.IsOpen) { _quiver.Close(); return; }
        if (_end.IsOpen) { _end.Close(); ShowMainMenu(); return; }
        if (_menu.IsOpen)
        {
            if (_menu.CurrentMode == MenuScreen.Mode.Settings) BackFromSettings(_settingsFromPause);
            else if (_menu.CurrentMode == MenuScreen.Mode.Pause) ResumeRun();
            return;
        }
        TogglePause();
    }

    /// <summary>Собирает ввод, передаёт кадр симуляции и обновляет вид игрока.</summary>
    private void StepSimulation(float dt)
    {
        if (_cards.IsOpen) { _cards.ReadInput(); return; }
        if (_showCards && _sim.State == GameState.Playing)
        {
            _showCards = false;
            _sim.OfferCards();
            _sim.State = GameState.LevelUp;
            return;
        }
        Vector2 move = ReadMove();
        GameInput input = new()
        {
            Move = move,
            MouseWorld = ReadMouseWorld(),
            MouseInside = GetViewport().GetVisibleRect().HasPoint(GetViewport().GetMousePosition()),
            DashPressed = Input.IsActionJustPressed("dash"),
            ChargeHeld = Input.IsActionPressed("charge"),
            FlushPressed = Input.IsActionJustPressed("flush"),
            RepeatPressed = _settings.QuickCast && Input.IsActionJustPressed("quickcast"),
            Bow = _sim.Player.Class == PlayerClass.Archer ? ReadBowInput() : null,
            Samurai = ReadSamuraiInput(move),
            AutoFight = _autoFight,
            AutoCast = _autoCast,
        };
        for (int slot = 0; slot < 6; slot++)
            if (Input.IsActionJustPressed($"rune{slot + 1}")) input.RuneMask |= 1 << slot;
        if (_runPilot is not null) input = _runPilot.Read(_sim);
        if (_effectStress) input = default;
        _sim.Step(dt, input);
        _player.SyncVisual(dt);
    }

/// <summary>
    /// Собрать ввод стрелка на кадр.
    ///
 /// Один объект на кадр, а не чтение клавиш по месту: логика лука
    /// проверяется headless, и она не должна знать про InputMap.
 ///
    /// Ячейки колчана стоят на нижнем ряду клавиатуры (Z X C), а руны
    /// мага - на верхнем (1-6). Раньше ячейки висели на 1-3, то есть
    /// ровно на рунах мага: один и тот же класс нажимал бы две разные
    /// механики одними и теми же клавишами.
    /// </summary>
    private BowInput ReadBowInput()
    {
        BowInput input = BowInput.Empty();

  for (int slot = 0; slot < 6; slot++)
        {
 input.RunePressed[slot] = Input.IsActionJustPressed($"rune{slot + 1}");
        }

        input.QuiverPressed[0] = Input.IsActionPressed("quiver1");
        input.QuiverPressed[1] = Input.IsActionPressed("quiver2");
input.QuiverPressed[2] = Input.IsActionPressed("quiver3");

        input.FireDown = Input.IsMouseButtonPressed(MouseButton.Left);

  return input;
    }

    /// <summary>
    /// Ввод Самурая на текущий кадр.
    ///
    /// Нажатие читается через JustPressed, а не IsActionPressed: цепочка
    /// требует повторного нажатия в окне, и удержание сделало бы её
 /// автоматической.
    /// </summary>
    private static Entities.Samurai.SamuraiInput ReadSamuraiInput(System.Numerics.Vector2 move)
        => new()
  {
      Move = move,
            AttackPressed = Input.IsActionJustPressed("dash"),
  EchoPressed = Input.IsActionJustPressed("samurai_echo"),
            UltPressed = Input.IsActionJustPressed("samurai_ultimate"),
        };

    private Vector2 ReadMove()
    {
        GVector2 raw = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        Vector2 v = new(raw.X, raw.Y);
        return v.LengthSquared() > 1f ? GameMath.Normalized(v) : v;
    }

    /// <summary>Мировая позиция курсора: через камеру, иначе на краях мира врёт.</summary>
    private Vector2 ReadMouseWorld()
    {
        GVector2 mouse = GetViewport().GetMousePosition();
        return _camera is null
            ? GameMath.FromGodot(mouse)
            : GameMath.FromGodot(GetViewport().GetCanvasTransform().AffineInverse() * mouse);
    }
}
