using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class Wake
{
    readonly List<Vector2> points = new(200);
    float length;
    public Vector2? Knot { get; private set; }
    public IReadOnlyList<Vector2> Points => points;
    public void Reset(Vector2 start)
    {
        Knot = null;
        points.Clear();
        points.Add(start);
        length = 0;
    }
    public Wake Copy()
    {
        var copy = new Wake { length = length };
        copy.points.AddRange(points);
        return copy;
    }
    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    public Vector2[]? Extend(Vector2 end, float limit, float approach = 0)
    {
        float step = Vector2.Distance(points[^1], end);
        if (step < 11) return null;
        var forward = (end - points[^1]) / step;
        Knot = null;
        points.Add(end);
        length += step;
        while (length > limit && points.Count > 2)
        {
            length -= Vector2.Distance(points[0], points[1]);
            points.RemoveAt(0);
        }
        float area = 0, travel = 0, closest = 68;
        int start = -1;
        for (int i = points.Count - 2; i >= 0; --i)
        {
            var a = points[i] - end;
            var b = points[i + 1] - end;
            area += Cross(a, b);
            travel += (a - b).Length();
            if (travel < 395 || MathF.Abs(area) < 22000) continue;
            float gap = a.Length();
            if (gap < approach && Vector2.Dot(a, forward) > .55f * gap && travel + gap - 68 <= limit)
            {
                Knot = points[i];
                approach = gap;
            }
            if (gap >= closest) continue;
            closest = gap;
            start = i;
        }
        if (start < 0) return null;
        var loop = points.GetRange(start, points.Count - start).ToArray();
        Reset(end);
        return loop;
    }
    public static bool Contains(Vector2[] loop, Vector2 p, float margin)
    {
        bool inside = false;
        var a = loop[^1] - p;
        foreach (var point in loop)
        {
            var b = point - p;
            if ((a.Y > 0) != (b.Y > 0) && Cross(a, b) / (b.Y - a.Y) > 0) inside = !inside;
            var edge = b - a;
            float t = Math.Clamp(-Vector2.Dot(a, edge) / Math.Max(.01f, edge.LengthSquared()), 0, 1);
            if ((a + edge * t).LengthSquared() <= margin * margin) return true;
            a = b;
        }
        return inside;
    }
}
