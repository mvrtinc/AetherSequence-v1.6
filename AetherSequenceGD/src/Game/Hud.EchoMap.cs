using AetherSequence.Core;
using AetherSequence.Art;
using AetherSequence.Entities;
using AetherSequence.World;
using Godot;

namespace AetherSequence.Game;

internal partial class Hud
{
    internal bool EchoMapVisible => ShowMinimap && _sim.Player.Samurai.Senses.MapAlpha>0;
    private void DrawEchoMemory()
    {
        float alpha=_sim.Player.Samurai.Senses.MapAlpha;
        if(alpha<=0)return;
        Level level=_sim.Level;
        const float w=172,h=124;
        float x=ViewW-w-24,y=66;
        Color Fade(Color c)=>GameMath.Fade(c,alpha*c.A);
        DrawRect(new Rect2(x-10,y-12,w+20,h+24),Fade(new Color(.025f,.045f,.055f,.9f)));
        DrawRect(new Rect2(x-10,y-12,w+20,h+24),Fade(new Color(.25f,.42f,.43f,.6f)),false);
        Text(new Vector2(x+4,y-16),"ПАМЯТЬ ЭХА",Fade(new Color(.45f,.8f,.76f)),8);
        float tile=MathF.Min(w/level.W,h/level.H);
        Vector2 origin=new(x+(w-level.W*tile)/2,y+(h-level.H*tile)/2);
        Vector2 At(System.Numerics.Vector2 p)=>origin+new Vector2(p.X,p.Y)/Level.TileSize*tile;
        for(int ty=0;ty<level.H;ty++)for(int tx=0;tx<level.W;tx++)
        {
            if(!level.IsExplored(tx,ty))continue;
            Color ink=level.Solid(tx,ty) ? new(.35f,.7f,.66f,.65f) : new(.2f,.34f,.38f,.4f);
            DrawRect(new Rect2(origin+new Vector2(tx,ty)*tile,new Vector2(tile,tile)),Fade(ink));
        }
        int ex=(int)(level.ExitPos.X/Level.TileSize),ey=(int)(level.ExitPos.Y/Level.TileSize);
        if(level.IsExplored(ex,ey))DrawCircle(At(level.ExitPos),2.5f,Fade(level.ExitOpen?Palette.ExitOpen:Palette.Muted));
        foreach(var enemy in _sim.Enemies)
        {
            if(enemy.Dead || enemy.EchoReveal<=0 || !level.IsExplored((int)(enemy.Pos.X/Level.TileSize),(int)(enemy.Pos.Y/Level.TileSize)))continue;
            DrawCircle(At(enemy.Pos),1.5f,Fade(EnemyMapColor(enemy)));
        }
        DrawCircle(At(_sim.Player.Pos),2.5f,Fade(Palette.Flow));
    }
}
