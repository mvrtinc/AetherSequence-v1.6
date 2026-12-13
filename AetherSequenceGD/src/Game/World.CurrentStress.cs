using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Godot;
using N = System.Numerics.Vector2;

namespace AetherSequence.Game;

public partial class World
{
    private bool _currentStress;
    private float _currentStressTime;

    private void SetupCurrentStress()
    {
        _currentStress=OS.GetCmdlineUserArgs().Contains("--stress-current");
        if(!_currentStress)return;
        // Explicit render fixture: real combat and enemy AI are not advanced.
        _sim.State=GameState.Paused;
        var rng=new Rng(1234);var center=_sim.Level.Rooms[0].CenterPx;
        _sim.Player.Teleport(center);_player.SyncVisual(0);
        var view=GetViewport().GetVisibleRect().Size/Zoom;
        _sim.Camera.SnapTo(center,new N(view.X,view.Y),_sim.Level.PixelSize);SyncCamera();
        int count=_denseStress?64:20;
        for(int i=0;i<count;i++)
        {
            var e=EnemyLogic.Create(i<3?EnemyKind.Boss:(EnemyKind)(i%5),StressPosition(center,i),i<3?(i+1)*5:_sim.Depth,rng);
            e.SpawnTimer=0;_sim.Enemies.Add(e);
        }
        Console.WriteLine($"[effects-stress] current artwork fixture; actors={count}; AI paused; no player stat overrides");
    }

    private void TickCurrentStress(float dt)
    {
        if(!_currentStress)return;
        dt=Math.Clamp(dt,0,.1f);_currentStressTime+=dt;
        _sim.Effects.Update(dt,_sim);_sim.Player.AnimTime+=dt;
        foreach(var e in _sim.Enemies)
        {
            e.AnimTime+=dt;e.Vel=GameMath.FromAngle(_currentStressTime*.4f+e.Id)*25;
        }
        int count=_denseStress?96:32;
        while(_sim.Projectiles.Count<count)
        {
            int i=_sim.Projectiles.Count;Element element=(Element)(i%6);
            _sim.Projectiles.Add(new Projectile{IsArrow=i%2==0,ArrowForm=(ArrowForm)(i%13),Element=element,
                Pos=StressPosition(_sim.Player.Pos,i),Vel=GameMath.FromAngle(i*.7f)*100,Life=100,
                VisualKey=i%2==0?"":SpellDB.Find("F")!.SheetKey,VisualSize=24});
        }
        foreach(var p in _sim.Projectiles){p.Age+=dt;p.Vel=GameMath.FromAngle(p.Age*.5f+p.ArrowSlot)*100;}
    }
}
