using System.Numerics;
using AetherSequence.World;

namespace AetherSequence.Entities.Samurai;

/// <summary>Память геометрии, а не свет: эхо знает только достигнутые поверхности.</summary>
internal sealed class SamuraiSenses
{
    internal sealed class Edge
    {
        public Vector2 A, B, Sample;
        public int X, Y;
        public float Until;
    }
    private Level? _level;
    private int _lastTile=-1;
    public float Clock { get; private set; }
    public float MapLeft { get; private set; }
    public float MapAlpha => Math.Clamp(MapLeft/.45f,0f,1f);
    public List<Edge> Edges { get; } = new();
    public void Reset() { _level=null;Edges.Clear();_lastTile=-1;Clock=MapLeft=0; }
    public void Tick(Level level,Vector2 player,float dt)
    {
        if(!ReferenceEquals(_level,level))
        {
            Reset();_level=level;
            for(int y=0;y<level.H;y++)for(int x=0;x<level.W;x++)
            {
                if(!level.Solid(x,y))continue;
                float l=x*Level.TileSize,t=y*Level.TileSize,r=l+Level.TileSize,b=t+Level.TileSize;
                void Add(int nx,int ny,Vector2 a,Vector2 z,Vector2 sample)
                { if(!level.Solid(nx,ny))Edges.Add(new Edge{X=x,Y=y,A=a,B=z,Sample=sample}); }
                Add(x,y-1,new(l,t),new(r,t),new((l+r)/2,t-1));
                Add(x,y+1,new(l,b),new(r,b),new((l+r)/2,b+1));
                Add(x-1,y,new(l,t),new(l,b),new(l-1,(t+b)/2));
                Add(x+1,y,new(r,t),new(r,b),new(r+1,(t+b)/2));
            }
        }
        Clock+=dt;MapLeft=MathF.Max(0,MapLeft-dt);
        int tile=(int)(player.Y/Level.TileSize)*level.W+(int)(player.X/Level.TileSize);
        if(tile!=_lastTile) { Discover(level,player,0,40);_lastTile=tile; }
    }
    public void Pulse() => MapLeft=2.8f;
    public void Expand(Level level,Vector2 origin,float previous,float radius)
    {
        Discover(level,origin,previous,radius);
        foreach(var edge in Edges)
        {
            float d=Vector2.Distance(origin,edge.Sample);
            if(d<=previous || d>radius || !level.LineClear(origin,edge.Sample))continue;
            edge.Until=Clock+2.4f;level.DiscoverTile(edge.X,edge.Y);
        }
    }
    public float EdgeAlpha(Edge edge,Vector2 player)
    {
        float echo=Math.Clamp((edge.Until-Clock)/2.4f,0,1);
        float d=Vector2.Distance(player,edge.Sample);
        float nearby=d<48 && _level!.LineClear(player,edge.Sample) ? .13f*(1-d/48) : 0;
        return MathF.Max(echo,nearby);
    }
    private static void Discover(Level level,Vector2 origin,float previous,float radius)
    {
        int x0=Math.Max(0,(int)((origin.X-radius)/Level.TileSize));
        int x1=Math.Min(level.W-1,(int)((origin.X+radius)/Level.TileSize));
        int y0=Math.Max(0,(int)((origin.Y-radius)/Level.TileSize));
        int y1=Math.Min(level.H-1,(int)((origin.Y+radius)/Level.TileSize));
        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
        {
            if(level.Solid(x,y))continue;
            Vector2 point=new((x+.5f)*Level.TileSize,(y+.5f)*Level.TileSize);
            float d=Vector2.Distance(point,origin);
            if(d<previous || d>radius || !level.LineClear(origin,point))continue;
            level.DiscoverTile(x,y);
        }
    }
}
