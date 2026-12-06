using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Godot;
using N = System.Numerics.Vector2;

namespace AetherSequence.Game;

public partial class World
{
    /// <summary>Проверка настоящих слоёв нового арта, света босса и слепого класса.</summary>
    private async void RunCursedChecks()
    {
        try
        {
            _menu.Close(); _sim.State = GameState.Paused;
            EnemyLogic boss = _sim.Enemies.First(e => e.IsBoss);
            // Снимок делается после появления, без замороженной вспышки перехода.
            _sim.FlashAmount = _sim.BannerTimer = 0f;
            foreach (EnemyLogic enemy in _sim.Enemies) enemy.SpawnTimer = 0f;
            _sim.Player.Teleport(boss.Pos + new N(-90, 30));
            var visible = GetViewport().GetVisibleRect().Size / Zoom;
            _sim.Camera.SnapTo(boss.Pos + new N(0, -45), new N(visible.X, visible.Y), _sim.Level.PixelSize);
            SyncCamera(); await UiFrames(6);
            var light = _light.GetNode<PointLight2D>("BossCore");
            CheckUi("ядро босса действительно освещает свой силуэт", light.Visible
                && _light.ProbeAt(GameMath.FromGodot(light.Position)) > .95f);
            CheckUi("новый свет сохраняет тени стен", light.ShadowEnabled);
            CheckUi("Страж получил отдельный спрайт", _renderer.GetChildren().OfType<Sprite2D>()
                .Any(n => n.Visible && n.Texture?.GetWidth() == 192));
            await CaptureUi("cursed16-warden-game");
            _sim.Player.CastFlash = 1f; _player.SyncVisual(0f);
            await CaptureUi("cursed16-mage-release");

            _sim.Player.Class = _playerClass = PlayerClass.Samurai;
            _player.SyncVisual(0f); ApplyWallVeil();
            foreach (EnemyLogic enemy in _sim.Enemies) enemy.EchoReveal = 0f;
            await UiFrames(6);
            CheckUi("у Самурая выключено даже ядро босса", !light.Visible && _light.ProbeAt(boss.Pos) == 0f);
            CheckUi("необнаруженные тела не рисуются", !_renderer.GetChildren().OfType<Sprite2D>()
                .Any(n => n.Name.ToString() == "Enemy" && n.Visible));
            await CaptureUi("cursed16-samurai-unseen");
            boss.EchoReveal = 1.5f;
            await UiFrames(3);
            CheckUi("эхо не включает обычное тело врага", !_renderer.GetChildren().OfType<Sprite2D>()
                .Any(n => n.Name.ToString() == "Enemy" && n.Visible));
            await CaptureUi("cursed16-samurai-outline");
            Console.WriteLine($"[cursed-check] PASSED {_uiCheckCount}");
            RequestQuit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[cursed-check] FAILED " + e);
            _exitCode = 1; RequestQuit();
        }
    }
}
