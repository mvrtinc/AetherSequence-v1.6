using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class ResourceRhythmTests
{
    internal static GameLogic Arena(PlayerClass cls)
    {
        var g = new GameLogic { Level = Level.Create(120, 80), State = GameState.Playing };
        Array.Fill(g.Level.Tiles, Tile.Floor);
        g.Player.Class = cls; g.Player.ApplyClass();
        g.Player.Teleport(new Vector2(400, 400));
        g.Player.Buffer = new SpellBuffer();
        g.Player.ManaRegenDelay = 0;
        return g;
    }

    public static void Run()
    {
        Check.Group("v3: атомарная оплата и буфер Мага");
        var g = Arena(PlayerClass.Mage);var p = g.Player;
        var strong = SpellDB.Find("FFF")!;
        int paid = 0;
        for (int i=0;i<10;i++) if(CombatUtil.Cast(g,p,strong,false))paid++;
        Check.That("полного запаса хватает ровно на четыре FFF без регена",paid==4 && Check.Near(p.Mana,4));
        float hp=p.Hp;int score=g.Score,shots=g.Projectiles.Count,casts=g.Effects.CastSprites.Count;
        Check.That("неоплаченный каст отклонён",!CombatUtil.Cast(g,p,strong,false));
        Check.That("отказ не меняет HP, очки, снаряды и эффекты",p.Hp==hp && g.Score==score && g.Projectiles.Count==shots && g.Effects.CastSprites.Count==casts);
        p.Update(g.Level,Vector2.Zero,0,false,1f);
        Check.That("первая секунда после каста без регена",Check.Near(p.Mana,4));
        p.Update(g.Level,Vector2.Zero,0,false,.5f);
        Check.That("реген учитывает только время после задержки",Check.Near(p.Mana,6));

        g=Arena(PlayerClass.Mage);p=g.Player;p.Mana=1;p.ManaRegenDelay=100;
        for(int i=0;i<4;i++)g.Step(.01f,new GameInput{RuneMask=1});
        Check.That("отказ полного комбо сохраняет четыре руны",p.Buffer!.ComboText=="FFFF" && p.Buffer.PaymentBlocked);
        Check.That("отказ не создаёт резонанс или последнее заклинание",p.Buffer.LastElement is null && p.LastCast is null && g.Score==0);
        p.Mana=100;
        g.Step(.01f,new GameInput{FlushPressed=true});
        Check.That("после восстановления тот же буфер выпускается",p.Buffer.RuneCount==0 && p.LastCast?.Combo=="FFFF" && g.Score>0);
        Check.That("успех снимает пометку нехватки маны",!p.Buffer.PaymentBlocked && p.Mana<100);

        g=Arena(PlayerClass.Mage);p=g.Player;p.Mana=0;p.ManaRegenDelay=100;
        g.Step(.01f,new GameInput{RuneMask=1});g.Step(.2f,default);
        Check.That("истечение задержки не теряет неоплаченную короткую руну",p.Buffer!.ComboText=="F" && p.Buffer.PaymentBlocked);
        p.Mana=100;g.Step(.01f,new GameInput{FlushPressed=true});
        Check.That("короткая руна после отказа оплачивается один раз",p.LastCast?.Combo=="F" && Check.Near(p.Mana,96));

        var buffer=new SpellBuffer();buffer.Push(Element.Fire,out _,out _);buffer.Flush(out _,out _);
        var last=buffer.LastElement;float resonance=buffer.ResonanceLeft;
        buffer.CanCommit=(_,_)=>false;buffer.Push(Element.Wind,out _,out _);
        Check.That("отказ слияния не меняет резонанс",!buffer.Flush(out _,out _) && buffer.LastElement==last && buffer.ResonanceLeft==resonance && buffer.RuneCount==1);
        buffer.CanCommit=(_,_)=>true;
        Check.That("сохранённая руна может завершить слияние",buffer.Flush(out var fusion,out bool fused) && fused && fusion is not null && buffer.RuneCount==0);

        Check.Group("v3: Дыхание отдельно от Решимости");
        g=Arena(PlayerClass.Samurai);p=g.Player;var s=p.Samurai;
        Check.That("новый Самурай имеет запас рывков, но не ультимейт",s.Breath==100 && s.Resolve==0 && !s.UltReady);
        void Step(float seconds,bool attack=false)
        {
            int frames=(int)MathF.Ceiling(seconds*60);
            for(int i=0;i<frames;i++)g.Step(1f/60,new GameInput{Samurai=new SamuraiInput{AttackPressed=attack&&i==0,Move=Vector2.UnitX}});
        }
        Step(.5f,true);Step(.5f,true);
        Check.That("два пустых рывка истощают доступный запас",!s.CanDash && s.Breath<36 && s.Breath>=0);
        var position=p.Pos;Step(.1f,true);
        Check.That("третье нажатие без запаса не запускает рывок",p.Pos==position && s.State!=SamuraiState.Dashing);
        float low=s.Breath;Step(2f);
        Check.That("после паузы Дыхание возвращается",s.Breath>low && s.CanDash && s.Breath<=100);
        Step(20f);
        Check.That("ожидание не заряжает ультимейт",s.Breath==100 && s.Resolve==0 && !s.UltReady);

        g=Arena(PlayerClass.Samurai);s=g.Player.Samurai;
        var enemy=EnemyLogic.Create(EnemyKind.Knight,g.Player.Pos+new Vector2(30,0),1,g.Rng);
        enemy.Hp=enemy.MaxHp=1000;enemy.SpawnTimer=0;g.Enemies.Add(enemy);
        s.Update(g,new SamuraiInput{AttackPressed=true,Move=Vector2.UnitX},0);
        for(int i=0;i<12;i++)s.Update(g,default,1f/60);
        Check.That("фикстура открыла окно цепочки попаданием",s.ChainOpen);
        typeof(SamuraiLogic).GetProperty(nameof(SamuraiLogic.Breath))!.SetValue(s,0f);
        for(int i=0;i<35;i++)s.Update(g,new SamuraiInput{AttackPressed=true},1f/60);
        Check.That("спам неоплаченных нажатий не замораживает окно цепочки",!s.ChainOpen);
    }
}
