using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Terrace(Vector2 Center, float Radius, float Height);
public readonly record struct Crossing(int From, int To, Vector2 Start, Vector2 End, float Bottom, float Top, float Width)
{
    public float Length => Vector2.Distance(Start,End);
    public bool Ridge => From==0 && To==1 || From==1 && To==3 || From is 3 or 4 or 7 or 9 || From==6 && To==7;
    public bool Ladder => From==2;
    public float Progress(Vector2 point) => Math.Clamp(Vector2.Dot(point - Start, End - Start) / Vector2.DistanceSquared(Start, End), 0, 1);
    public float Rise(float progress)
    {
        float distance = progress*Length;
        float start = Ladder ? Length*.44f : 94;
        float end = Ladder ? start+107 : Length-174;
        return float.Lerp(Bottom,Top,Math.Clamp((distance-start)/(end-start),0,1));
    }
    public Vector2 Nearest(Vector2 point) => Vector2.Lerp(Start, End, Progress(point));
}

public sealed class Headlands
{
    public const float Peak = 480;
    public static readonly Vector2 Port = new(0, 2640), Jetty = Port + new Vector2(0,475);
    readonly (Vector2 Center, float Radius)[] buildings;
    public readonly Terrace[] Areas;
    public readonly Crossing[] Trails;

    public Headlands(uint style)
    {
        int sign = style is 1 or 3 ? -1 : 1;
        Vector2 turn = style switch { 0 => new(315,1370), 1 => new(-210,1330), 2 => new(470,1250), _ => new(-380,1440) };
        Areas = [
            new(Port, 588, 0),
            new(turn, 530, 205),
            new(new(-sign*1120, style == 2 ? 2240 : 2420), 395, 55),
            new(new(-sign*(style==1 ? 940 : style==3 ? 960 : 1240), style == 1 ? 710 : 980), 421, 340),
            new(new(sign*(style==3 ? 1040 : 1270), style == 3 ? 2520 : 2320), 404, 158),
            new(Vector2.Zero, 552, Peak),
            .. style==0 ? new Terrace[] {
                new(new(-2340,295),457,520),
                new(new(-2100,-1120),443,875),
                new(new(-3340,-2020),489,635),
                new(new(-3650,-475),440,212)
            } : []
        ];
        buildings = [
            (Port + new Vector2(-sign*232,-250),106),
            (Port + new Vector2(sign*275,-207),73),
            (Areas[2].Center + new Vector2(-sign*127,-195),86),
            (Areas[3].Center + new Vector2(0,-271),91),
            (Areas[4].Center + new Vector2(sign*114,-187),61),
            (turn + new Vector2(sign*244,-233),style==1 ? 116 : 55),
            .. style==0 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(222,-189),89),
                (Areas[8].Center+new Vector2(0,-305),116),
                (Areas[9].Center+new Vector2(-278,-69),53),
                (Areas[9].Center+new Vector2(-222,-145),53),
                (Areas[9].Center+new Vector2(-166,-221),53)
            } : []
        ];
        Crossing Join(int from, int to, float width)
        {
            var a = Areas[from]; var b = Areas[to];
            var along = Vector2.Normalize(b.Center - a.Center);
            return new(from, to, a.Center + along * (a.Radius - 142), b.Center - along * (b.Radius - 142), a.Height, b.Height, width);
        }
        Trails = [Join(0,1,94),Join(1,5,85),Join(0,2,68),Join(2,3,60),Join(1,3,63),Join(0,4,71),Join(4,1,64),
            .. style==0 ? new[] { Join(3,6,84),Join(6,7,93),Join(6,9,70),Join(9,8,80),Join(7,8,75) } : []];
    }

    public Crossing Ladder => Trails[3];
    public bool Climbing(Vector2 position)
    {
        var point = Ladder.Nearest(position);
        float height = Ladder.Rise(Ladder.Progress(point));
        return Vector2.Distance(point,position)<Ladder.Width && height>Ladder.Bottom && height<Ladder.Top;
    }

    public Vector2 Guide(Vector2 point,bool back)
    {
        int area = 0;
        float best = float.MaxValue;
        for (int i=0;i<Areas.Length;i++)
        {
            float d = Vector2.Distance(point,Areas[i].Center) - Areas[i].Radius;
            if (d >= best) continue;
            area = i;
            best = d;
        }
        if (best > -80)
        {
            foreach (var crossing in Trails)
            {
                if (Vector2.Distance(point,crossing.Nearest(point)) > crossing.Width) continue;
                bool forward = crossing.From switch { >= 6 or 3 => false, 0 => crossing.To==1 && !back, 1 => crossing.To==5 && !back, _ => !back };
                return Areas[forward ? crossing.To : crossing.From].Center;
            }
        }
        if (area==0 && back) return Jetty;
        if (area==5 && !back) return Vector2.Zero;
        int next = area switch { 0 or 5 or 3 => 1, 1 => back ? 0 : 5, 2 => back ? 0 : 3, 6 => 3, 7 or 9 => 6, 8 => 7, _ => back ? 0 : 1 };
        var center = Areas[area].Center;
        var destination = Areas[next].Center;
        var axis = Vector2.Normalize(destination-center);
        float off = MathF.Abs(Vector2.Dot(point-center,new Vector2(-axis.Y,axis.X)));
        return off>70 && Vector2.Distance(point,center)>100 ? center + axis * 135 : destination;
    }

    public Vector2 Walk(Vector2 point)
    {
        var result = point;
        float best = float.MaxValue;
        void Limit(Vector2 center, float radius)
        {
            var d = point - center;
            float gap = d.Length() - radius;
            if (gap >= best) return;
            best = gap;
            result = gap <= 0 ? point : center + Vector2.Normalize(d) * radius;
        }
        foreach (var area in Areas) Limit(area.Center, area.Radius - 59);
        foreach (var path in Trails) Limit(path.Nearest(point), path.Width - 17);
        foreach (var (center,radius) in buildings)
        {
            var delta = result-center;
            if (delta.LengthSquared()<radius*radius) result = center+OceanWorld.Unit(delta,Vector2.UnitY)*radius;
        }
        return result;
    }

    public float Height(Vector2 point)
    {
        foreach (var path in Trails)
            if (Vector2.DistanceSquared(path.Nearest(point), point) < path.Width * path.Width)
                return path.Rise(path.Progress(point));
        foreach (var area in Areas)
            if (Vector2.DistanceSquared(area.Center, point) <= area.Radius * area.Radius) return area.Height;
        return 0;
    }
}
