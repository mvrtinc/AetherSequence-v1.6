using Godot;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using System.IO;
using System.Threading.Tasks;
using File = System.IO.File;

namespace AetherSequence.Game;

/// <summary>Интеграционные проверки настоящих экранов и InputMap. Запуск: --test-ui.</summary>
public partial class World
{
    private static readonly string UiCheckProfile = Path.Combine(Path.GetTempPath(), $"aether-ui-{Guid.NewGuid():N}.cfg");
    private static bool _uiReloadVerified;
    private static int _uiCheckCount;

    private void CheckUi(string label, bool ok)
    {
        if (!ok) throw new InvalidOperationException(label);
        _uiCheckCount++;
        Console.WriteLine($"[ui-check] OK {label}");
    }

    private async Task UiFrames(int count = 3)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task UiKey(Key key, bool rapid = false, Key physical = Key.None)
    {
        using (var press = new InputEventKey { PhysicalKeycode = physical == Key.None ? key : physical, Keycode = key, Pressed = true }) Input.ParseInputEvent(press);
        if (!rapid) await UiFrames();
        using (var release = new InputEventKey { PhysicalKeycode = physical == Key.None ? key : physical, Keycode = key, Pressed = false }) Input.ParseInputEvent(release);
        await UiFrames();
    }

    private async Task CaptureUi(string name)
    {
        await UiFrames();
        string? option = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--review-output="));
        if (option is null || DisplayServer.GetName() == "headless") return;
        string dir = option[16..];
        Directory.CreateDirectory(dir);
        using Image image = GetViewport().GetTexture().GetImage();
        if (image.SavePng(Path.Combine(dir, name + ".png")) != Error.Ok) throw new IOException("Не удалось записать кадр " + name);
    }

    private async void RunUiChecks()
    {
        try
        {
            await UiFrames();
            if (_uiReloadVerified)
            {
                CheckUi("перезапуск сцены сбрасывает забег", _sim.Depth == 1 && _sim.Elapsed == 0f && !_runRecorded);
                CheckUi("настройки переживают перезапуск", MathF.Abs(_settings.SfxVolume - 0.31f) < 0.001f);
                CheckUi("привязки переживают перезапуск", InputMap.ActionGetEvents("move_up").OfType<InputEventKey>().Any(k => k.PhysicalKeycode == Key.Up));
                _menu.Close();
                _paused = false;
                _sim.Depth = GameLogic.FinalDepth;
                // Фикстура зачистки, но переход в Victory выполняет настоящий портал.
                _sim.BuildLevel();
                foreach (var enemy in _sim.Enemies) enemy.Dead = true;
                _sim.Player.Teleport(_sim.Level.ExitPos);
                await CaptureUi("10-victory");
                CheckUi("экран победы открыт", _end.IsOpen);
                CheckUi("финальный портал сохраняет глубину 15 в игре и рекорде",
                    _sim.State == GameState.Victory && _sim.Depth == GameLogic.FinalDepth
                    && _settings.BestDepth(_sim.Player.Class) == GameLogic.FinalDepth);
                await UiKey(Key.Escape);
                CheckUi("из победы можно вернуться в меню", !_end.IsOpen && _menu.IsOpen);
                Console.WriteLine($"[ui-check] PASSED {_uiCheckCount}");
                RequestQuit();
                return;
            }
            CheckUi("старт в главном меню", _menu.IsOpen && _menu.CurrentMode == MenuScreen.Mode.Main);
            await CaptureUi("01-menu");
            _menu.Force(2);
            await UiFrames();
            CheckUi("настройки открываются из главного меню", _menu.CurrentMode == MenuScreen.Mode.Settings && !_settingsFromPause);
            await CaptureUi("02-settings");
            await UiKey(Key.Escape);
            CheckUi("Escape из настроек возвращает в главное меню", _menu.IsOpen && _menu.CurrentMode == MenuScreen.Mode.Main);

            await UiKey(Key.Enter, rapid: true, physical: Key.Pause);
            CheckUi("запуск игры из меню", !_menu.IsOpen && !_paused && _sim.Time > 0f);
            _sim.Player.Invuln = 100f;
            var beforeMove = _sim.Player.Pos;
            await UiKey(Key.D);
            CheckUi("клавиша движения доходит до симуляции", System.Numerics.Vector2.Distance(beforeMove, _sim.Player.Pos) > 0.01f);
            CheckUi("обычная ходьба не запускает рывок", !_sim.Player.Dashing);
            await UiKey(Key.Shift);
            CheckUi("переназначаемый рывок запускается через InputMap", _sim.Player.Dashing);

            await CaptureUi("03-game");
            Vector2I initialSize = GetWindow().Size;
            foreach (bool fit in new[] { true, false })
            foreach (float scale in new[] { 0.8f, 1f, 1.4f })
            {
                _settings.UiScale = scale;
                _settings.NativeUi = fit;
                ApplySettings();
                await UiFrames();
                Vector2 corners = _hud.LayoutSize * _hud.Scale;
                Vector2 viewport = GetViewport().GetVisibleRect().Size;
                CheckUi($"HUD масштаб {scale} режим {fit}: края внутри viewport", corners.DistanceTo(viewport) < 0.1f);
                await CaptureUi($"hud-{(fit ? "fit" : "native")}-{(int)(scale * 100)}");
            }
            foreach (Vector2I size in new[] { new Vector2I(900, 800), new Vector2I(1440, 810) })
            {
                GetWindow().Size = size;
                await UiFrames(6);
                CheckUi($"изменение окна {size}: HUD обновил границы",
                    (_hud.LayoutSize * _hud.Scale).DistanceTo(GetViewport().GetVisibleRect().Size) < 0.1f);
            }
            GetWindow().Size = initialSize;
            _settings.UiScale = 1f;
            _settings.NativeUi = true;
            ApplySettings();
            await UiFrames();
            await UiKey(Key.Escape);
            CheckUi("Escape открывает паузу", _paused && _menu.CurrentMode == MenuScreen.Mode.Pause);
            float stopped = _sim.Time;
            await UiFrames(5);
            CheckUi("пауза останавливает мир", _sim.Time == stopped);
            await CaptureUi("04-pause");
            _menu.Force(1);
            await UiFrames();
            CheckUi("настройки из паузы помнят родителя", _menu.CurrentMode == MenuScreen.Mode.Settings && _settingsFromPause);
            await UiKey(Key.Escape);
            CheckUi("Escape из настроек возвращает в паузу", _paused && _menu.IsOpen && _menu.CurrentMode == MenuScreen.Mode.Pause && _sim.Time == stopped);

            OpenKeyBinds();
            await CaptureUi("05-keys");
            CheckUi("клавиши выше меню и блокируют его ввод", _keys.IsOpen && _keys.Layer > _menu.Layer && _menu.InputBlocked);
            await UiKey(Key.Enter);
            await UiKey(Key.P);
            CheckUi("переназначение через настоящий ввод", InputMap.ActionGetEvents("move_up").OfType<InputEventKey>().Any(k => k.PhysicalKeycode == Key.P));
            await UiKey(Key.Escape);
            CheckUi("закрытие клавиш возвращает в паузу", !_keys.IsOpen && _paused && _menu.IsOpen && !_menu.InputBlocked && _sim.Time == stopped);
            var reloaded = SettingsStore.Load(_settings.StoragePath);
            InputMap.LoadFromProjectSettings();
            KeyBindings.Apply(reloaded.Bindings);
            CheckUi("переназначение загружается с диска", InputMap.ActionGetEvents("move_up").OfType<InputEventKey>().Any(k => k.PhysicalKeycode == Key.P));
            _keys.ResetRowAt(0);
            OpenKeyBinds();
            _keys.Close();
            reloaded = SettingsStore.Load(_settings.StoragePath);
            InputMap.ActionEraseEvents("move_up");
            KeyBindings.Apply(reloaded.Bindings);
            CheckUi("стрелка восстанавливается клавишей, а не мышью", InputMap.ActionGetEvents("move_up").OfType<InputEventKey>().Any(k => k.PhysicalKeycode == Key.Up));
            CheckUi("штатная мышь переживает сохранение", InputMap.ActionGetEvents("dash").OfType<InputEventMouseButton>().Any(k => k.ButtonIndex == MouseButton.Right));
            await UiKey(Key.Up);
            CheckUi("отпущенная стрелка не залипает", !Input.IsActionPressed("move_up"));

            OpenQuiver();
            await CaptureUi("06-quiver");
            CheckUi("колчан выше меню и блокирует его ввод", _quiver.IsOpen && _quiver.Layer > _menu.Layer && _menu.InputBlocked);
            await UiKey(Key.Escape);
            CheckUi("колчан возвращает в паузу", !_quiver.IsOpen && _paused && !_menu.InputBlocked && _sim.Time == stopped);
            AskExitToMenu();
            await CaptureUi("07-confirm");
            CheckUi("подтверждение выхода открыто", _confirm.IsOpen && _menu.InputBlocked);
            await UiKey(Key.Escape);
            CheckUi("Escape отменяет подтверждение и сохраняет паузу", !_confirm.IsOpen && _menu.IsOpen && _paused && !_menu.InputBlocked);
            await UiKey(Key.Escape);
            CheckUi("Escape из паузы возобновляет мир", !_paused && !_menu.IsOpen && _sim.Time > stopped);

            _sim.PendingLevelUps = 1;
            await UiFrames();
            CheckUi("награда открывает экран карт", _cards.IsOpen);
            float cardTime = _sim.Time;
            await CaptureUi("08-cards");
            CheckUi("выбор карты останавливает мир", _sim.Time == cardTime);
            await UiKey(Key.Key1);
            CheckUi("карта выбирается клавишей", !_cards.IsOpen && _sim.PendingLevelUps == 0 && _sim.UpgradesTaken == 1);
            _settings.SfxVolume = 0.31f;
            _settings.Save();
            _sim.State = GameState.GameOver;
            await CaptureUi("09-defeat");
            CheckUi("экран поражения открыт", _end.IsOpen);
            int runs = _settings.Runs(_sim.Player.Class);
            await UiFrames(5);
            CheckUi("результат записывается один раз", _settings.Runs(_sim.Player.Class) == runs);
            await UiKey(Key.Escape);
            CheckUi("из поражения можно вернуться в меню", !_end.IsOpen && _menu.CurrentMode == MenuScreen.Mode.Main);
            _uiReloadVerified = true;
            RestartRun();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[ui-check] FAILED " + e);
            _exitCode = 1;
            RequestQuit();
        }
    }
}
