using Godot;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using N = System.Numerics.Vector2;

namespace AetherSequence.Game;

/// <summary>Проверки пользовательского пути: выбор класса, новый забег, свет у стены.</summary>
public partial class World
{
    private static int _auditReloadStage;
    private async void RunAuditChecks()
    {
        try
        {
            await UiFrames();
            PlayerClass[] classes = { PlayerClass.Mage, PlayerClass.Samurai, PlayerClass.Archer };
            if (_auditReloadStage > 0)
            {
                PlayerClass expected = classes[_auditReloadStage - 1];
                CheckUi($"новый забег сохраняет выбранный класс {expected}",
                    _sim.Player.Class == expected && _playerClass == expected && _settings.Class == expected);
                CheckUi("новая сцена начинает чистый забег", _sim.Depth == 1 && !_sim.RunInProgress);
                if (expected == PlayerClass.Samurai)
                    CheckUi("у Самурая нет маяков после перезапуска", _sim.Crystals.Count == 0);
            }
            if (_auditReloadStage < classes.Length)
            {
                PlayerClass desired = classes[_auditReloadStage];
                for (int i = 0; i < 3 && _settings.Class != desired; i++) await UiKey(Key.Right);
                CheckUi($"меню действительно выбирает {desired}", _settings.Class == desired && _sim.Player.Class == desired);
                await UiFrames();
                CheckUi("смена класса не размножает спрайты", _player.GetChildren().OfType<Sprite2D>().Count() == 3);
                _sim.Score = 1;
                _auditReloadStage++;
                StartFromMenu();
                return;
            }
            _menu.Close(); _paused = false; _sim.State = GameState.Paused; _sim.Enemies.Clear();
            bool found = false;
            for (int y = 2; y < _sim.Level.H - 2 && !found; y++)
            for (int x = 2; x < _sim.Level.W - 2 && !found; x++)
            {
                N pos = new(x * 16 + 6, y * 16 + 8);
                if (!_sim.Level.Solid(x - 1, y) || _sim.Level.OverlapsSolid(pos.X, pos.Y, 5)) continue;
                if (pos.X < 330 || pos.Y < 190 || pos.X > _sim.Level.PixelSize.X - 330
                    || pos.Y > _sim.Level.PixelSize.Y - 190 || _sim.Level.OverlapsSolid(pos.X, pos.Y - 13, 5)) continue;
                _sim.Player.Teleport(pos); _sim.Player.AimAngle = MathF.PI; found = true;
            }
            CheckUi("воспроизведена позиция с факелом внутри стены", found
                && _sim.Level.SolidAt(_sim.Player.Pos + GameMath.FromAngle(_sim.Player.AimAngle) * 7));
            _sim.Camera.SnapTo(_sim.Player.Pos, _sim.ViewSize, _sim.Level.PixelSize);
            _player.SyncVisual(0f);
            SyncCamera(); await UiFrames(6);
            var glow = _light.GetNode<PointLight2D>("PlayerGlow");
            CheckUi("источник света вне стены и совпадает с логикой", glow.Position == GameMath.ToGodot(_sim.Player.Pos)
                && !_sim.Level.SolidAt(GameMath.FromGodot(glow.Position)) && _light.ProbeAt(_sim.Player.Pos) > .9f);
            CheckUi("исправление сохраняет тени стен", glow.ShadowEnabled);
            await CaptureUi("audit-light-fixed");
            _sim.State = GameState.Playing; _sim.Elapsed = 1;
            TogglePause(); AskExitToMenu();
            await CaptureUi("audit-confirm-fixed");
            CheckUi("подтверждение поверх заблокированного меню", _confirm.IsOpen && _menu.InputBlocked);
            Console.WriteLine($"[audit-check] PASSED {_uiCheckCount}");
            RequestQuit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[audit-check] FAILED " + e);
            _exitCode = 1; RequestQuit();
        }
    }
}
