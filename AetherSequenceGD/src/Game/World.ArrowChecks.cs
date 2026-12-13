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
    private async void RunArrowChecks()
    {
        try
        {
            _menu.Close(); _paused = true; _sim.State = GameState.Paused;
            var p = _sim.Player;
            p.Class = _playerClass = PlayerClass.Archer; p.ApplyClass();
            _sim.Enemies.Clear(); _sim.Projectiles.Clear(); _sim.Effects.Clear();
            var room = _level.Rooms.OrderByDescending(r => r.Area).First();
            var center = room.CenterPx;
            p.Teleport(center); p.Invuln = 0; _sim.FlashAmount = _sim.BannerTimer = 0;
            _sim.Camera.SnapTo(center, _sim.ViewSize, _level.PixelSize);
            SyncCamera(); _light.SetDarkness(false);
            for (int e = 0; e < 6; e++)
            {
                var element = (Element)e;
                CheckUi($"{element}: четыре полных кадра полёта и попадания", Enumerable.Range(0, 4).All(i => ArrowSheets.Frame(element, "flight", i)?.GetSize() == new Vector2(48,24) && ArrowSheets.Frame(element, "impact", i)?.GetSize() == new Vector2(64,64)));
                var pos = center + new N((e%3-1)*65,(e/3)*55-20);
                _sim.Projectiles.Add(new Projectile { IsArrow = true, Element = element, ArrowForm = e == 1 ? ArrowForm.Sniper : e == 2 ? ArrowForm.Bounce : ArrowForm.Single, Pos = pos, Vel = new N(200, 0), Age = .1f, Life = 10 });
                _sim.Effects.CastSpriteAt(pos + new N(0,22), "arrow-" + Elements.FileTag(element), 28, .5f);
            }
            _player.SyncVisual(0); await UiFrames();
            CheckUi("новые стрелы отображаются через существующий пул", _renderer.GetChildren().OfType<Sprite2D>().Count(n => n.Texture?.GetSize() == new Vector2(48,24) && n.Visible) == 6);
            CheckUi("земля стрел находится ниже тела", _renderer.ZIndex + _renderer.GetNode<Node2D>("ArrowGround").ZIndex < _player.GetNode<Sprite2D>("Body").ZIndex);
            await CaptureUi("01-elemental-arrows");
            foreach (var shot in _sim.Projectiles) { shot.Age = .26f; shot.Vel = new N(0,-200); }
            foreach (var cast in _sim.Effects.CastSprites) cast.Age = .35f;
            await CaptureUi("02-arrow-turn-and-decay");
            CheckUi("стрелы поворачиваются по действительной скорости", _renderer.GetChildren().OfType<Sprite2D>().Where(n=>n.Texture?.GetSize() == new Vector2(48,24) && n.Visible).All(n=>MathF.Abs(n.Rotation+MathF.PI/2)<.001f));
            _sim.Effects.Clear();
            var target = EnemyLogic.Create(EnemyKind.Slime, center + new N(30,0), 1, new Rng(7));
            target.SpawnTimer = 0; _sim.Enemies.Add(target);
            float hpBefore = target.Hp;
            var hit = new Projectile { IsArrow = true, Shooter = p, Pos = target.Pos, Vel = N.Zero, Damage = 5, Element = Element.Fire, Life = 1 };
            CombatUtil.UpdateProjectile(_sim, hit, .001f);
            CheckUi("настоящее попадание сохраняет урон", target.Hp < hpBefore);
            CheckUi("попадание создаёт новый эффект без подмены боя", _sim.Effects.CastSprites.Any(c=>c.Sheet == "arrow-fire" && c.Size == 24));
            await CaptureUi("04-real-arrow-hit");
            _sim.Enemies.Clear();
            _sim.Projectiles.Clear(); _sim.Effects.Clear();

            foreach (PlayerClass cls in new[] { PlayerClass.Mage, PlayerClass.Archer, PlayerClass.Samurai })
            {
                p.Class = _playerClass = cls; p.ApplyClass(); p.Teleport(center);
                p.Dashing = false; p.CastFlash = p.BowHeld = 0; p.Vel = N.Zero;
                p.Buffer?.Clear();
                var textures = new HashSet<ulong>();
                for (int direction = 0; direction < 4; direction++)
                {
                    float angle = direction * MathF.PI / 2;
                    p.AimAngle = angle; p.Vel = GameMath.FromAngle(angle) * 50;
                    p.WalkPhase = 0; _player.SyncVisual(0);
                    var body = _player.GetNode<Sprite2D>("Body");
                    textures.Add(body.Texture!.GetInstanceId());
                    CheckUi($"{cls}: направление {direction}, постоянная опора", body.Texture.GetSize() == new Vector2(96,96) && body.Offset == new Vector2(-48,-72) && !body.FlipH);
                    ApplyWallVeil(); await CaptureUi($"walk-{cls.ToString().ToLowerInvariant()}-{direction}");
                }
                CheckUi($"{cls}: четыре нарисованных направления", textures.Count == 4);
                p.Vel = N.Zero;
                for (int direction = 1; direction <= 3; direction += 2)
                {
                    p.AimAngle = direction*MathF.PI/2;
                    if (cls == PlayerClass.Archer) p.BowHeld = .5f;
                    else if (cls == PlayerClass.Mage) p.CastFlash = .7f;
                    else
                    {
                        p.Samurai.Reset(); p.DashCooldownTimer = 0;
                        p.Samurai.Update(_sim, new AetherSequence.Entities.Samurai.SamuraiInput { AttackPressed = true, Move = GameMath.FromAngle(p.AimAngle) }, .001f);
                        p.Samurai.Update(_sim, default, .08f);
                    }
                    _player.SyncVisual(0); ApplyWallVeil(); await CaptureUi($"attack-{cls.ToString().ToLowerInvariant()}-{direction}");
                }
                p.BowHeld = p.CastFlash = 0;
            }
            _light.SetDarkness(true); p.Class = _playerClass = PlayerClass.Samurai;
            p.Vel = new N(0,-50); _player.SyncVisual(0); ApplyWallVeil(); await UiFrames();
            CheckUi("Самурай: новые кадры не включают обычное освещение", _light.ProbeAt(p.Pos) == 0);
            await CaptureUi("03-samurai-darkness");
            Assets.ProceduralOnly = true;
            CheckUi("старые эффекты доступны в режиме без ассетов", ArrowSheets.Frame(Element.Fire,"flight",0) is null && CursedArt.HeroFrame(p,999,out _) is null);
            Assets.ProceduralOnly = false;
            Console.WriteLine($"[arrow-check] PASSED {_uiCheckCount}"); GetTree().Quit(0);
        }
        catch (Exception e) { Console.Error.WriteLine("[arrow-check] FAILED " + e); GetTree().Quit(1); }
    }
}
