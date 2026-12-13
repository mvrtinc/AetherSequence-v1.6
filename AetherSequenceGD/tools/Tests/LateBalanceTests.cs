using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.Simulation;

namespace AetherSequence.Tests;

internal static class LateBalanceTests
{
    public static void Run()
    {
        Check.Group("поздние этажи: читаемый прицел и групповое давление");
        var g=ResourceRhythmTests.Arena(PlayerClass.Mage);
        EnemyLogic.LightProbe=null;
        var e=EnemyLogic.Create(EnemyKind.Sentinel,g.Player.Pos+new Vector2(150,0),6,new Rng(1));
        e.SpawnTimer=0;e.AttackCd=0;e.Awakened=true;g.Enemies.Add(e);
        e.Update(g,.001f);
        Check.That("начало прицела направлено на игрока",MathF.Abs(MathF.Abs(e.Angle)-MathF.PI)<.01f);
        e.Update(g,.36f);float aim=e.Angle;
        g.Player.Teleport(e.Pos+new Vector2(0,150));e.Update(g,.15f);
        Check.That("выпуск не доворачивается после фиксации линии",g.Projectiles.Count==3 && Vector2.Dot(Vector2.Normalize(g.Projectiles[1].Vel),GameMath.FromAngle(aim))>.999f);
        Check.That("после ухода с линии болты не читают новое направление ввода",MathF.Abs(g.Projectiles[1].Vel.Y)<.01f);
        g=ResourceRhythmTests.Arena(PlayerClass.Mage);
        for(int i=0;i<4;i++)
        {
            e=EnemyLogic.Create(EnemyKind.Sentinel,g.Player.Pos+new Vector2(100+i*10,20),9,new Rng((uint)i+1));
            e.SpawnTimer=0;e.AttackCd=0;e.Awakened=true;g.Enemies.Add(e);
        }
        foreach(var sentry in g.Enemies)sentry.Update(g,.001f);
        Check.That("в одной группе одновременно прицеливаются только двое",g.Enemies.Count(x=>x.State==1)==2);
        Check.That("ожидающие стрелки не расходуют предупреждение впустую",g.Enemies.Skip(2).All(x=>x.State==0));

        Check.Group("Тень: отмена замаха не оставляет вечную неуязвимость");
        var oldProbe=EnemyLogic.LightProbe;
        try
        {
            foreach(float light in new[]{0f,1f})
            {
                g=ResourceRhythmTests.Arena(PlayerClass.Archer);
                e=EnemyLogic.Create(EnemyKind.Shade,g.Player.Pos+new Vector2(50,0),11,new Rng(1));
                e.SpawnTimer=0;e.State=1;e.StateTimer=.5f;e.Intangible=true;e.Awakened=false;
                EnemyLogic.LightProbe=_=>light;e.Update(g,.016f);
                Check.That($"Тень при свете{light}: сон/страх отменяет призрачный замах",e.State==0 && !e.Intangible);
                float before=e.Hp;e.Hurt(g,1,g.Player.Pos,Element.Fire,0,0);
                Check.That($"Тень при свете{light}: отменённый замах не блокирует попадание",e.Hp<before);
            }
        }
        finally { EnemyLogic.LightProbe=oldProbe; }

        Check.Group("поздние этажи: вход в регион и возврат давления");
        Check.That("первый регион сохраняет прежний бюджет",LevelThemes.EnemyBudget(1)==7 && LevelThemes.EnemyBudget(4)==13);
        Check.That("катакомбы постепенно поднимают бюджет",new[]{6,7,8,9}.Select(LevelThemes.EnemyBudget).SequenceEqual(new[]{13,16,19,22}));
        Check.That("кузня наращивает давление к финалу",new[]{11,12,13,14}.Select(LevelThemes.EnemyBudget).SequenceEqual(new[]{18,20,22,24}));
        Check.That("входы регионов содержат лёгкую цель и стрелка",new[]{6,11}.All(d=>LevelThemes.EnemyPool(d).Contains(EnemyKind.Slime) && LevelThemes.EnemyPool(d).Contains(EnemyKind.Sentinel)));

        Check.Group("поздние этажи: передышка только за снятую печать");
        foreach(var cls in new[]{PlayerClass.Mage,PlayerClass.Archer,PlayerClass.Samurai})
        foreach(int depth in new[]{5,10})
        {
            g=ResourceRhythmTests.Arena(cls);g.Depth=depth;g.Level.IsBoss=true;
            var p=g.Player;p.Hp=10;p.Mana=0;p.Tension=0;
            typeof(SamuraiLogic).GetProperty(nameof(SamuraiLogic.Breath))!.SetValue(p.Samurai,0f);
            p.Samurai.AddResolve(40);
            float hpMax=p.MaxHp;g.Descend();
            Check.That($"{cls} после {depth}: здоровье70% и полный запас класса",Check.Near(p.Hp,hpMax*.7f) && p.Mana==p.MaxMana && p.Tension==p.TensionMax && p.Samurai.Breath==100);
            Check.That($"{cls} после {depth}: Решимость не подарена/потеряна",p.Samurai.Resolve==40 && g.Depth==depth+1);
        }
        g=ResourceRhythmTests.Arena(PlayerClass.Mage);g.Depth=6;g.Player.Hp=10;g.Descend();
        Check.That("обычный этаж не даёт бесплатного лечения",g.Player.Hp==10);
        g=ResourceRhythmTests.Arena(PlayerClass.Mage);g.Depth=5;g.Level.IsBoss=true;g.Player.Hp=10;
        g.Enemies.Add(EnemyLogic.Create(EnemyKind.Boss,new Vector2(500,500),5,new Rng(1)));g.Descend();
        Check.That("пропуск живого босса не выдаёт передышку",g.Player.Hp==10);
        g=ResourceRhythmTests.Arena(PlayerClass.Samurai);g.Depth=10;g.Level.IsBoss=true;g.Player.Hp=g.Player.MaxHp;g.Descend();
        Check.That("здоровый герой не теряет здоровье из-за порога70%",g.Player.Hp==g.Player.MaxHp);
    }
}
