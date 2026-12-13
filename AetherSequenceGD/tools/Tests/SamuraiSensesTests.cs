using System.Numerics;
using AetherSequence.Entities;
using AetherSequence.Entities.Samurai;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class SamuraiSensesTests
{
    public static void Run()
    {
        Check.Group("слепой Самурай: память, границы и эпизодическая карта");
        var level=Level.Create(30,20);Array.Fill(level.Tiles,Tile.Floor);
        for(int y=0;y<level.H;y++)level.Tiles[y*level.W+10]=Tile.Wall;
        level.Rooms.Add(new RoomRect(1,1,8,18));
        Vector2 pos=new(96,96);var senses=new SamuraiSenses();senses.Tick(level,pos,0);
        Check.That("до импульса карта не показана",senses.MapAlpha==0);
        Check.That("близкая пройденная область запоминается",level.IsExplored(6,6));
        Check.That("дальняя часть комнаты не открыта автоматически",!level.IsExplored(6,14));
        level.VisitRoom(0,false);
        Check.That("посещение Самураем не раскрывает комнату целиком",level.IsRoomVisited(0) && !level.IsRoomRevealed(0) && !level.IsExplored(6,14));
        senses.Pulse();senses.Expand(level,pos,0,260);
        Check.That("импульс открывает карту на время",senses.MapAlpha==1);
        Check.That("эхо запоминает достижимый пол",level.IsExplored(6,14));
        Check.That("неизвестный пол за стеной остаётся скрытым",!level.IsExplored(12,6));
        Check.That("ближняя грань стены проявляется",senses.Edges.Any(e=>e.X==10 && e.Sample.X<160 && e.Until>0));
        Check.That("дальняя грань не просвечивает стену",senses.Edges.Where(e=>e.X==10 && e.Sample.X>176).All(e=>e.Until==0));
        senses.Tick(level,pos,3);
        Check.That("карта гаснет без потери памяти",senses.MapAlpha==0 && level.IsExplored(6,14));
        Check.That("дальние контуры тоже затухают",senses.Edges.All(e=>e.Until<=senses.Clock));
        var next=Level.Create(30,20);Array.Fill(next.Tiles,Tile.Floor);senses.Tick(next,pos,0);
        Check.That("новый этаж не получает память старого",senses.Edges.Count==0 && !next.IsExplored(6,14) && senses.MapAlpha==0);
        var normal=Level.Create(30,20);normal.Rooms.Add(new RoomRect(1,1,8,18));normal.VisitRoom(0);
        Check.That("обычное посещение остальных классов сохранено",normal.IsRoomRevealed(0) && normal.IsExplored(6,14));

        var game=ResourceRhythmTests.Arena(PlayerClass.Samurai);
        var enemy=Entities.EnemyLogic.Create(Entities.EnemyKind.Knight,game.Player.Pos+new Vector2(30,0),1,game.Rng);
        enemy.SpawnTimer=0;enemy.Hp=enemy.MaxHp=1000;game.Enemies.Add(enemy);
        game.Player.Samurai.Update(game,default,.1f);
        Check.That("без рывка рядом с врагом нет бесплатного урона",enemy.Hp==1000 && game.Player.Samurai.Resolve==0);
        game.Player.Samurai.Update(game,new SamuraiInput{AttackPressed=true,Move=Vector2.UnitX},0);
        for(int i=0;i<12;i++)game.Player.Samurai.Update(game,default,1f/60);
        Check.That("оплаченный рывок остаётся атакой",enemy.Hp<1000 && game.Player.Samurai.Breath<100 && game.Player.Samurai.SlashLeft>0);
    }
}
