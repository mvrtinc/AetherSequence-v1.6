using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Godot;
using N = System.Numerics.Vector2;

namespace AetherSequence.Game;

public partial class World
{
    private async void RunFinalAnimationChecks()
    {
        try
        {
            _menu.Close(); _paused = true; _sim.State = GameState.Paused;
            string[] keys = { "mage","archer","samurai","slime","minislime","knight","shade","sentinel","warden","rotking","golem" };
            foreach (string key in keys)
            {
                bool boss = key is "warden" or "rotking" or "golem";
                int size = boss ? 192 : 96;
                CheckUi($"{key}: 48 полных кадров тела", Enumerable.Range(0,48).All(i=>CursedArt.FacingFrame(key,i)?.GetSize()==new Vector2(size,size)));
                if (key is not ("mage" or "archer" or "samurai"))
                    CheckUi($"{key}: 48 эхо-контуров с той же опорой", Enumerable.Range(0,48).All(i=>CursedArt.FacingFrame(key,i,true)?.GetSize()==new Vector2(size,size)));
            }
            foreach (int depth in new[] {5,10,15})
            {
                _sim.Depth=depth;_sim.BuildLevel();_sim.State=GameState.Paused;EnsureLevelView();
                var boss=_sim.Enemies.First(e=>e.IsBoss);boss.SpawnTimer=0;
                var center=boss.Pos;
                _sim.Player.Teleport(center+new N(-100,55));
                _sim.FlashAmount=_sim.BannerTimer=0;
                var view=GetViewport().GetVisibleRect().Size/Zoom;
                _sim.Camera.SnapTo(center+new N(0,-25),new N(view.X,view.Y),_sim.Level.PixelSize);SyncCamera();
                _sim.Player.Class=_playerClass=PlayerClass.Mage;_player.SyncVisual(0);ApplyWallVeil();
                _light.SetDarkness(false);
                var seen=new HashSet<ulong>();
                for(int d=0;d<4;d++)
                {
                    boss.State=0;boss.Vel=GameMath.FromAngle(d*MathF.PI/2)*50;
                    var texture=CursedArt.EnemyFrame(boss,depth,_sim.Player.Pos,false,out bool flip);
                    CheckUi($"босс {depth}, направление {d}: без зеркальной подмены",texture is not null&&!flip);
                    seen.Add(texture!.GetInstanceId());
                    await CaptureUi($"boss-{depth}-{d}");
                }
                CheckUi($"босс {depth}: четыре независимых вида",seen.Count==4);
                _sim.Player.Class=_playerClass=PlayerClass.Samurai;_player.SyncVisual(0);ApplyWallVeil();
                foreach(var e in _sim.Enemies)e.EchoReveal=0;
                _light.SetDarkness(true);await UiFrames();
                CheckUi($"слепота {depth}: тела не раскрылись",!_renderer.GetChildren().OfType<Sprite2D>().Any(n=>n.Name.ToString()=="Enemy"&&n.Visible));
                boss.EchoReveal=1.5f;await CaptureUi($"echo-{depth}");
                CheckUi($"эхо {depth}: обычный свет выключен",_light.ProbeAt(boss.Pos)==0);
            }
            var player=_sim.Player;
            foreach(var cls in new[]{PlayerClass.Mage,PlayerClass.Archer,PlayerClass.Samurai})
            for(int d=0;d<4;d++)
            {
                player.Class=cls;player.ApplyClass();player.Dashing=false;player.Samurai.Reset();
                player.AimAngle=d*MathF.PI/2;player.Vel=N.Zero;
                player.CastFlash=cls==PlayerClass.Mage?.7f:0;player.BowHeld=cls==PlayerClass.Archer?.5f:0;
                if(cls==PlayerClass.Samurai)
                {
                    player.DashCooldownTimer=0;
                    player.Samurai.Update(_sim,new AetherSequence.Entities.Samurai.SamuraiInput{AttackPressed=true,Move=GameMath.FromAngle(player.AimAngle)},.001f);
                }
                int pose=CursedArt.HeroPose(player,999);
                var attack=CursedArt.HeroFrame(player,999,out bool flip);
                CheckUi($"{cls} атака {d}: полный направленный кадр",!flip&&attack==CursedArt.FacingFrame(CursedArt.HeroKey(cls),d*12+pose));
                if(cls!=PlayerClass.Samurai)
                {
                    player.Dashing=true;player.DashTimer=MoveTuning.DashTime*.5f;
                    player.Vel=GameMath.FromAngle(d*MathF.PI/2)*100;
                    player.AimAngle=(d+2)*MathF.PI/2;
                    var dodge=CursedArt.HeroFrame(player,999,out flip);
                    CheckUi($"{cls} рывок {d}: направление движения важнее прицела",!flip&&dodge==CursedArt.FacingFrame(CursedArt.HeroKey(cls),d*12+10));
                }
            }
            var sentry=EnemyLogic.Create(EnemyKind.Sentinel,new N(200,200),6,new Rng(1));
            sentry.State=1;sentry.Angle=0;sentry.Vel=N.Zero;
            var locked=CursedArt.EnemyFrame(sentry,6,sentry.Pos+new N(0,100),false,out bool lockedFlip);
            CheckUi("Дозорный целится телом по зафиксированной линии",!lockedFlip && locked==CursedArt.FacingFrame("sentinel",18));
            var lockedEcho=CursedArt.EnemyFrame(sentry,6,sentry.Pos+new N(0,-100),true,out lockedFlip);
            CheckUi("эхо Дозорного сохраняет то же направление прицела",!lockedFlip && lockedEcho==CursedArt.FacingFrame("sentinel",18,true));
            Assets.ProceduralOnly=true;
            CheckUi("новые полные клипы сохраняют fallback",CursedArt.FacingFrame("mage",0) is null);
            Assets.ProceduralOnly=false;
            Console.WriteLine($"[final-animation-check] PASSED {_uiCheckCount}");GetTree().Quit(0);
        }
        catch(Exception e){Console.Error.WriteLine("[final-animation-check] FAILED "+e);GetTree().Quit(1);}
    }
}
