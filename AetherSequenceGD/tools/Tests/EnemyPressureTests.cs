using System.Numerics;
using AetherSequence.Core;
using AetherSequence.Entities;

namespace AetherSequence.Tests;

internal static class EnemyPressureTests
{
    public static void Run()
    {
        Check.Group("v3: враги опаснее, предупреждения сохранены");
        var slime=EnemyLogic.Create(EnemyKind.Slime,Vector2.Zero,1,new Rng(1));
        Check.That("слизень первого этажа: HP33, скорость69",Check.Near(slime.Hp,33) && Check.Near(slime.Speed,69));
        Check.That("контакт слизня усилен",Check.Near(slime.ContactDamage,10.85f));
        var knight=EnemyLogic.Create(EnemyKind.Knight,Vector2.Zero,1,new Rng(1));
        Check.That("рыцарь: HP84, скорость78",Check.Near(knight.Hp,84) && Check.Near(knight.Speed,78));
        var shade=EnemyLogic.Create(EnemyKind.Shade,Vector2.Zero,1,new Rng(1));
        Check.That("Тень быстрее, но не ускорена как рыцарь",Check.Near(shade.Speed,99.9f));
        var boss=EnemyLogic.Create(EnemyKind.Boss,Vector2.Zero,5,new Rng(1));
        Check.That("Страж пятой глубины имеет1107HP",Check.Near(boss.Hp,1107,.01f));
        Check.That("предупреждения рыцаря и дозорного сохранены",EnemyLogic.KnightWindup==.62f && EnemyLogic.SentinelAimSeconds==.5f);
        var g=ResourceRhythmTests.Arena(PlayerClass.Mage);
        var e=EnemyLogic.Create(EnemyKind.Sentinel,g.Player.Pos+new Vector2(150,0),1,g.Rng);
        e.SpawnTimer=0;e.AttackCd=0;e.Awakened=true;g.Enemies.Add(e);
        EnemyLogic.LightProbe=null;
        e.Update(g,.001f);
        Check.That("дозорный сперва целится, не стреляет сразу",e.State==1 && g.Projectiles.Count==0);
        e.Update(g,.45f);
        Check.That("предупреждение не сокращено усилением",g.Projectiles.Count==0);
        e.Update(g,.06f);
        Check.That("настоящий залп выпускает три снаряда",g.Projectiles.Count==3);
        Check.That("скорость и урон снарядов действительно усилены",g.Projectiles.All(p=>Check.Near(p.Speed,184.8f,.01f) && Check.Near(p.Damage,15.5f)));
        float cd=e.AttackCd;
        e.Update(g,.1f);
        Check.That("восстановление дозорного идёт быстрее, не замах",Check.Near(cd-e.AttackCd,.18f,.001f));
    }
}
