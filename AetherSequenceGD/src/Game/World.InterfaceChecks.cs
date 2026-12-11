using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Godot;
using N = System.Numerics.Vector2;

namespace AetherSequence.Game;

public partial class World
{
    private async void RunInterfaceChecks()
    {
        try
        {
            await UiFrames();
            var spells = SpellDB.All.Concat(SpellDB.Fusions.Values).ToArray();
            CheckUi("53 заклинания и слияния имеют разные ключи нового арта", spells.Length == 53 && spells.Select(s => s.SheetKey).Distinct().Count() == 53);
            CheckUi("все 212 кадров магии загружаются", spells.All(s => Enumerable.Range(0, 4).All(i => SpellSheets.Frame(s.SheetKey, i / 3f) is not null)));
            CheckUi("новая кожа интерфейса загружается", new[] { "panel", "slot", "slot-active", "health", "mana", "experience", "map", "medallion" }.All(k => CursedUi.Texture("cursed/" + k) is not null));
            CheckUi("иконки стихий доступны", new[] { "fire", "wind", "water", "earth", "dark", "light" }.All(k => CursedUi.Texture("cursed/icon-" + k) is not null));

            ShowSettings(false); await UiFrames();
            float volume = _settings.SfxVolume;
            // Actual viewport mouse events target the visible right arrow of the first row.
            Vector2 size = GetViewport().GetVisibleRect().Size;
            float fit = GameMath.UniformUiScale(size.X, size.Y);
            Vector2 arrow = new Vector2(450, 145) * fit;
            using (var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = arrow }) GetViewport().PushInput(down, true);
            await UiFrames();
            CheckUi("настройка не меняется до отпускания мыши", _settings.SfxVolume == volume);
            using (var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = arrow }) GetViewport().PushInput(up, true);
            await UiFrames();
            CheckUi("стрелка мышью меняет реальную громкость", _settings.SfxVolume > volume);
            CheckUi("значение сохраняется в профиле", SettingsStore.Load(_settings.StoragePath).SfxVolume == _settings.SfxVolume);
            await CaptureUi("11-settings-pointer");

            _menu.Close(); _paused = true; _sim.State = GameState.Paused;
            _sim.Enemies.Clear();
            var player = _sim.Player;
            player.Class = _playerClass = PlayerClass.Mage;
            var room = _level.Rooms.OrderByDescending(r => r.W * r.H).First();
            var center = new N((room.X + room.W * .5f) * AetherSequence.World.Level.TileSize, (room.Y + room.H * .5f) * AetherSequence.World.Level.TileSize);
            if (!_level.SolidAt(center)) player.Teleport(center);
            player.Invuln = 1000; player.AimAngle = .63f;
            _sim.FlashAmount = _sim.BannerTimer = 0;
            _player.SyncVisual(0);
            var cameraSize = GetViewport().GetVisibleRect().Size / Zoom;
            _sim.Camera.SnapTo(player.Pos, new N(cameraSize.X, cameraSize.Y), _sim.Level.PixelSize);
            SyncCamera();
            var failures = new List<string>();
            foreach (var spell in spells)
            {
                _sim.Effects.Clear(); _sim.Projectiles.Clear(); player.Mana = player.MaxMana;
                CombatUtil.Cast(_sim, player, spell, spell.Fusion);
                bool ok = spell.Kind switch
                {
                    SpellKind.Bolt => _sim.Projectiles.Count > 0 && _sim.Projectiles.All(p => p.VisualKey == spell.SheetKey),
                    SpellKind.Field => _sim.Effects.Fields.Any(f => f.Sheet == spell.SheetKey && f.Radius == spell.Radius),
                    SpellKind.Beam => _sim.Effects.Beams.Any(b => b.Sheet == spell.SheetKey),
                    SpellKind.Rain => _sim.Effects.Telegraphs.Count > 0 && _sim.Effects.Telegraphs.All(t => t.Sheet == spell.SheetKey),
                    _ => _sim.Effects.CastSprites.Any(c => c.Sheet == spell.SheetKey),
                };
                if (!ok) failures.Add(spell.Name);
            }
            CheckUi("все 53 способности передают свой арт настоящему боевому эффекту: " + string.Join(", ", failures), failures.Count == 0);
            foreach (string combo in new[] { "FFF", "FFWW", "AAAA", "AALL", "FFFF", "DDD" })
            {
                _sim.Effects.Clear(); _sim.Projectiles.Clear(); player.Mana = player.MaxMana; player.AimAngle = 0;
                CombatUtil.Cast(_sim, player, SpellDB.Find(combo)!, false);
                player.RememberCast(SpellDB.Find(combo)!, false);
                _sim.FlashAmount = 0;
                _sim.Score = 0;
                player.Hp = player.MaxHp;
                _sim.Effects.Update(.17f, _sim);
                foreach (var pr in _sim.Projectiles) pr.Age = .17f;
                await CaptureUi("magic-" + combo.ToLowerInvariant());
            }
            CheckUi("слой магии имеет собственный материал без засветки скрытых тел", _renderer.GetNode<Node2D>("MageEffects").Material is CanvasItemMaterial material && material.LightMode == CanvasItemMaterial.LightModeEnum.Unshaded);
            CheckUi("магия на земле не перекрывает героя", _renderer.ZIndex + _renderer.GetNode<Node2D>("MageEffects").ZIndex < _player.GetNode<Sprite2D>("Body").ZIndex);
            _sim.Effects.Clear(); _sim.Projectiles.Clear();
            player.Class = PlayerClass.Samurai; _player.SyncVisual(0); ApplyWallVeil();
            await CaptureUi("12-samurai-hud");
            CheckUi("Самурай сохранил свой класс и отдельный HUD", _sim.Player.Class == PlayerClass.Samurai);
            _sim.State = GameState.GameOver;
            using (var heldAttack = new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space, Pressed = true }) Input.ParseInputEvent(heldAttack);
            _end.Refresh(); await UiFrames();
            CheckUi("зажатая атака не пропускает окно смерти", _end.IsOpen);
            using (var releaseAttack = new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space, Pressed = false }) Input.ParseInputEvent(releaseAttack);
            await UiFrames();
            Vector2 menuButton = new Vector2(680, 465) * fit;
            using (var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = menuButton }) GetViewport().PushInput(down, true);
            await UiFrames();
            CheckUi("кнопка итогов не срабатывает на нажатии", _end.IsOpen);
            using (var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = menuButton }) GetViewport().PushInput(up, true);
            await UiFrames();
            CheckUi("мышь возвращает из итогов в главное меню", !_end.IsOpen && _menu.IsOpen && _menu.CurrentMode == MenuScreen.Mode.Main);
            CheckUi("панель завершённого забега скрылась", !_end.GetNode<Node2D>("Panel").Visible);
            Console.WriteLine($"[interface-check] PASSED {_uiCheckCount}");
            RequestQuit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[interface-check] FAILED " + e);
            _exitCode = 1; RequestQuit();
        }
    }
}
