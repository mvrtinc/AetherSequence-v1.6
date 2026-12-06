using System.Numerics;
using AetherSequence.Core;

namespace AetherSequence.World;

/// <summary>Общее поле расстояний до героя: один поиск на размер тела, а не на врага.</summary>
internal sealed class EnemyNavigation
{
    private Level? _level;
    private readonly Dictionary<int, Flow> _flows = new();
    private sealed class Flow
    {
        public int Goal = -1;
        public float BuiltAt = -999f;
        public bool[] Free = Array.Empty<bool>();
        public int[] Distance = Array.Empty<int>();
        public int[] Queue = Array.Empty<int>();
    }

    public Vector2 Direction(Level level, Vector2 from, Vector2 goal, float radius, float time)
    {
        if (WalkClear(level, from, goal, radius)) return GameMath.Normalized(goal - from);
        if (!ReferenceEquals(_level, level)) { _level = level; _flows.Clear(); }
        int key = (int)MathF.Ceiling(radius * 2f);
        if (!_flows.TryGetValue(key, out Flow? flow))
        {
            int n = level.W * level.H;
            flow = new Flow { Free = new bool[n], Distance = new int[n], Queue = new int[n] };
            for (int i = 0; i < n; i++)
            {
                Vector2 c = Center(level, i);
                flow.Free[i] = !level.OverlapsSolid(c.X, c.Y, radius);
            }
            _flows.Add(key, flow);
        }
        int target = Cell(level, goal), start = Cell(level, from);
        if (start < 0 || target < 0) return Vector2.Zero;
        if (flow.Goal != target && time - flow.BuiltAt >= 0.25f)
        {
            flow.Goal = target;
            flow.BuiltAt = time;
            Array.Fill(flow.Distance, -1);
            // Игрок может стоять у края клетки, непроходимой для большого тела.
            int end = target;
            if (!flow.Free[end])
            {
                float best = float.MaxValue;
                for (int i = 0; i < flow.Free.Length; i++)
                    if (flow.Free[i] && Vector2.DistanceSquared(Center(level, i), goal) < best)
                    { best = Vector2.DistanceSquared(Center(level, i), goal); end = i; }
            }
            int read = 0, write = 0;
            flow.Queue[write++] = end;
            flow.Distance[end] = 0;
            while (read < write)
            {
                int at = flow.Queue[read++];
                foreach (int next in Neighbors(level, at))
                    if (flow.Free[next] && flow.Distance[next] < 0)
                    { flow.Distance[next] = flow.Distance[at] + 1; flow.Queue[write++] = next; }
            }
        }
        int chosen = start;
        int distance = flow.Distance[start] < 0 ? int.MaxValue : flow.Distance[start];
        foreach (int next in Neighbors(level, start))
            if (flow.Distance[next] >= 0 && flow.Distance[next] < distance
                && WalkClear(level, from, Center(level, next), radius))
            { chosen = next; distance = flow.Distance[next]; }
        return GameMath.Normalized(Center(level, chosen) - from);
    }

    internal static bool WalkClear(Level level, Vector2 from, Vector2 to, float radius)
    {
        int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(from, to) / 4f));
        for (int i = 1; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
            if (level.OverlapsSolid(p.X, p.Y, radius)) return false;
        }
        return true;
    }

    private static Vector2 Center(Level l, int i) => new((i % l.W + .5f) * Level.TileSize, (i / l.W + .5f) * Level.TileSize);
    private static int Cell(Level l, Vector2 p)
    {
        int x = (int)MathF.Floor(p.X / Level.TileSize), y = (int)MathF.Floor(p.Y / Level.TileSize);
        return x >= 0 && y >= 0 && x < l.W && y < l.H ? y * l.W + x : -1;
    }
    private static IEnumerable<int> Neighbors(Level l, int i)
    {
        int x = i % l.W, y = i / l.W;
        if (x > 0) yield return i - 1;
        if (x + 1 < l.W) yield return i + 1;
        if (y > 0) yield return i - l.W;
        if (y + 1 < l.H) yield return i + l.W;
    }
}
