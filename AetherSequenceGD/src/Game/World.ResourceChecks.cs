using AetherSequence.Entities;
using Godot;

namespace AetherSequence.Game;

public partial class World
{
    private async void RunResourceInputChecks()
    {
        try
        {
            await UiFrames();
            CheckUi("новый ввод проверяется на Самурае",_sim.Player.Class==PlayerClass.Samurai);
            ResumeRun();_sim.Enemies.Clear();_hud.ShowMinimap=true;
            var guard=EnemyLogic.Create(EnemyKind.Knight,_sim.Player.Pos+new System.Numerics.Vector2(32,32),_sim.Depth,_sim.Rng);
            guard.Speed=0;guard.AttackCd=999;guard.SpawnTimer=0;guard.Hp=guard.MaxHp=10000;
            _sim.Enemies.Add(guard);
            var s=_sim.Player.Samurai;s.Reset();await UiFrames(2);
            CheckUi("начало: Дыхание полное, Решимость пуста",s.Breath==100 && s.Resolve==0);
            CheckUi("обычная атака удалена из InputMap и настроек",!InputMap.HasAction("samurai_basic") && !KeyBindScreen.Actions().Any(x=>x.Action=="samurai_basic"));
            CheckUi("текстурный уровень скрыт только для слепого класса",_map is {Visible:false} && _playerVeil is {Active:true} && _echoVeil is {Active:true});
            CheckUi("карта не висит постоянно",!_hud.EchoMapVisible);
            await CaptureUi("01-samurai-rest");
            typeof(Entities.Samurai.SamuraiLogic).GetProperty(nameof(s.Breath))!.SetValue(s,0f);
            var position=_sim.Player.Pos;
            using var down=new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=new Vector2(700,300)};
            Input.ParseInputEvent(down);await UiFrames(3);
            CheckUi("ЛКМ не создаёт удар или рывок",!s.DrivesMovement && _sim.Player.Pos==position && s.Resolve==0);
            using var up=new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=new Vector2(700,300)};
            Input.ParseInputEvent(up);
            await UiKey(Key.Space);
            CheckUi("при истощении рывок не бесплатный",!s.DrivesMovement && s.Breath<36);
            await UiFrames(180);
            CheckUi("после отхода запас снова позволяет атаку",s.CanDash && s.Resolve==0);
            await UiKey(Key.Space);
            CheckUi("обычный ввод запускает оплаченный рывок",s.DrivesMovement && s.Breath<64);
            await UiFrames(35);
            float earnedResolve=s.Resolve;
            int before=_sim.Level.Explored.Count(x=>x!=0);
            await UiKey(Key.R);await UiFrames(14);
            CheckUi("эхо временно открывает карту",_hud.EchoMapVisible);
            CheckUi("фронт эха добавляет только исследованные клетки",_sim.Level.Explored.Count(x=>x!=0)>before);
            CheckUi("стены представлены гранями с затуханием",s.Senses.Edges.Any(e=>e.Until>s.Senses.Clock));
            CheckUi("эхо не включает обычный свет",_light.ProbeAt(_sim.Player.Pos)==0 && !_map!.Visible);
            await CaptureUi("02-samurai-echo");
            await UiFrames(210);
            CheckUi("после импульса карта исчезает",!_hud.EchoMapVisible);
            CheckUi("память сохраняется после затухания",_sim.Level.Explored.Count(x=>x!=0)>before);
            CheckUi("ожидание не добавляет Решимость после попадания",s.Resolve<=earnedResolve+.001f && !s.UltReady);
            await CaptureUi("03-samurai-memory-faded");
            Console.WriteLine($"[resource-input-check] PASSED {_uiCheckCount}");RequestQuit();
        }
        catch(Exception e){Console.Error.WriteLine("[resource-input-check] FAILED "+e);_exitCode=1;RequestQuit();}
    }
}
