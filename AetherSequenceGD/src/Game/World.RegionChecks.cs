using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Godot;
using System.Security.Cryptography;
using System.Text.Json;
using N = System.Numerics.Vector2;

namespace AetherSequence.Game;

public partial class World
{
    private async void RunRegionChecks()
    {
        var records = new List<object>();
        try
        {
            _menu.Close(); _sim.State = GameState.Paused; _paused = true;
            var hashes = new HashSet<string>();
            for (int depth = 1; depth <= 15; depth++)
            {
                _sim.Depth = depth; _sim.BuildLevel();
                _sim.State = GameState.Paused;
                Level level = _sim.Level;
                Tile[] before = (Tile[])level.Tiles.Clone();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                using ImageTexture? texture = RegionalTerrain.Build(level, 1);
                watch.Stop();
                CheckUi($"этаж {depth}: новый атлас полностью подключён", texture is not null);
                using Image image = texture!.GetImage();
                string? output = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--review-output="));
                if (output is not null)
                {
                    System.IO.Directory.CreateDirectory(output[16..]);
                    image.SavePng(System.IO.Path.Combine(output[16..], $"terrain-{depth:00}.png"));
                }
                string hash = Convert.ToHexString(SHA256.HashData(image.GetData()));
                CheckUi($"этаж {depth}: отдельное оформление", hashes.Add(hash));
                CheckUi($"этаж {depth}: оформление не меняет коллизии", before.SequenceEqual(level.Tiles));
                using ImageTexture? repeat = RegionalTerrain.Build(level, 1);
                using Image repeated = repeat!.GetImage();
                CheckUi($"этаж {depth}: повторная запеканка детерминирована", hash == Convert.ToHexString(SHA256.HashData(repeated.GetData())));
                EnsureLevelView();
                _sim.FlashAmount = _sim.BannerTimer = 0;
                foreach (var e in _sim.Enemies) e.SpawnTimer = 0;
                var room = level.Rooms.FirstOrDefault(r => r.W >= 7 && r.H >= 7);
                if (room.W > 0) _sim.Player.Teleport(new N((room.X + room.W / 2) * Level.TileSize + 8, (room.Y + room.H / 2) * Level.TileSize + 8));
                _player.SyncVisual(0);
                var visible = GetViewport().GetVisibleRect().Size / Zoom;
                _sim.Camera.SnapTo(_sim.Player.Pos, new N(visible.X, visible.Y), level.PixelSize);
                SyncCamera(); await UiFrames(5);
                await CaptureUi($"floor-{depth:00}-{DepthVisualProfiles.ForDepth(depth).Id}");
                // A second frame uses real charged beacons to review materials in light.
                foreach (var crystal in _sim.Crystals) { crystal.Activated = true; crystal.Charge = Crystal.ChargeSeconds; }
                await UiFrames(3);
                await CaptureUi($"lit-{depth:00}-{DepthVisualProfiles.ForDepth(depth).Id}");
                if (depth is 1 or 5 or 6 or 10 or 11 or 15)
                {
                    _light.SetDarkness(false);
                    await CaptureUi($"materials-{depth:00}");
                    _light.SetDarkness(true);
                }
                records.Add(new { depth, region = RegionalTerrain.RegionId(level.Theme), title = DepthVisualProfiles.ForDepth(depth).Title, hash, bake_ms = watch.ElapsedMilliseconds });
            }
            // Return to the first atlas after loading the other two: catches stale caches.
            Level first = Level.Generate(new Rng(1234), 1);
            using (ImageTexture? restored = RegionalTerrain.Build(first, 1))
                CheckUi("возврат в первый регион после пятнадцатого", restored is not null);
            foreach (int depth in new[] { 5, 10, 15 })
            {
                _sim.Depth = depth; _sim.BuildLevel(); _sim.State = GameState.Paused;
                _sim.Player.Class = _playerClass = PlayerClass.Samurai;
                EnsureLevelView(); _player.SyncVisual(0); ApplyWallVeil();
                _sim.FlashAmount = _sim.BannerTimer = 0;
                foreach (var e in _sim.Enemies) { e.EchoReveal = 0; e.SpawnTimer = 0; }
                await UiFrames(5);
                var core = _light.GetNode<PointLight2D>("BossCore");
                CheckUi($"Самурай: регион {depth}, свет босса выключен", !core.Visible);
                CheckUi($"Самурай: регион {depth}, нет обнаруженных тел", !_renderer.GetChildren().OfType<Sprite2D>().Any(n => n.Name.ToString() == "Enemy" && n.Visible));
                await CaptureUi($"samurai-region-{depth}");
            }
            Assets.ProceduralOnly = true;
            CheckUi("режим без ассетов сохраняет старый рендерер", RegionalTerrain.Build(first, 1) is null && LevelTexture.Build(first, 1) is not null);
            Assets.ProceduralOnly = false;
            string? option = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--review-output="));
            if (option is not null) System.IO.File.WriteAllText(System.IO.Path.Combine(option[16..], "validation.json"), JsonSerializer.Serialize(new { passed = _uiCheckCount, floors = records }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"[region-check] PASSED {_uiCheckCount}"); GetTree().Quit(0);
        }
        catch (Exception e) { Console.Error.WriteLine("[region-check] FAILED " + e); GetTree().Quit(1); }
    }
}
