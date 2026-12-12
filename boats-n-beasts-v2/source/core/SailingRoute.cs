using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class SailingRoute
{
    readonly Queue<Vector2> course = new();
    float stalled, lastDistance;
    public Vector2? Destination => course.Count == 0 ? null : course.Last();
    public void Clear()
    {
        course.Clear();
        stalled = 0;
        lastDistance = float.PositiveInfinity;
    }
    public Vector2 Steer(Vector2 position, float dt)
    {
        while (course.TryPeek(out var next))
        {
            var offset = next - position;
            float distance = offset.Length();
            if (distance < (course.Count > 1 ? 60 : 42))
            {
                course.Dequeue();
                lastDistance = float.PositiveInfinity;
                continue;
            }
            if (distance < lastDistance - 3) { lastDistance = distance; stalled = 0; }
            else stalled += dt;
            if (stalled < 1.2f) return offset;
            Clear();
        }
        return Vector2.Zero;
    }
    public void Plot(OceanWorld sea, Vector2 from, Vector2 goal)
    {
        Clear();
        const int step = 80;
        goal = sea.Slide(from, goal, 78);
        bool ClearLine(Vector2 a, Vector2 b)
        {
            int n = (int)Math.Ceiling(Vector2.Distance(a, b) / 32);
            for (int i = 1; i <= n; i++)
                if (!sea.IsWater(Vector2.Lerp(a, b, (float)i / n), 74)) return false;
            return true;
        }
        if (ClearLine(from, goal)) { course.Enqueue(goal); return; }
        var open = new PriorityQueue<Vector2, float>();
        var cost = new Dictionary<Vector2, float> { [Vector2.Zero] = 0 };
        var previous = new Dictionary<Vector2, Vector2>();
        open.Enqueue(Vector2.Zero, 0);
        while (open.Count > 0 && previous.Count < 1500)
        {
            var point = open.Dequeue();
            var at = from + point;
            if (Vector2.Distance(at, goal) < 125 && ClearLine(at, goal))
            {
                var path = new Stack<Vector2>();
                path.Push(goal);
                for (var p = point; p != Vector2.Zero; p = previous[p]) path.Push(from + p);
                var anchor = from;
                while (path.Count > 0)
                {
                    var via = path.Pop();
                    while (path.Count > 0 && ClearLine(anchor, path.Peek())) via = path.Pop();
                    course.Enqueue(via);
                    anchor = via;
                }
                return;
            }
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                var delta = new Vector2(x, y) * step;
                var next = point + delta;
                float length = cost[point] + delta.Length();
                if (cost.TryGetValue(next, out float known) && known <= length) continue;
                if (!sea.IsWater(from + next, 96) || (point != Vector2.Zero && !sea.IsWater(at + delta / 2, 85))) continue;
                cost[next] = length;
                previous[next] = point;
                open.Enqueue(next, length + Vector2.Distance(from + next, goal));
            }
        }
    }
}
