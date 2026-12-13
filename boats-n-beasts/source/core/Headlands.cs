using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Terrace(Vector2 Center, float Radius, float Height);
public readonly record struct Crossing(int From, int To, Vector2 Start, Vector2 End, float Bottom, float Top, float Width, bool Ridge)
{
    public float Length => Vector2.Distance(Start,End);
    public bool Ladder => From is 2 or 10;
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
    public float Peak => Areas[5].Height;
    public static readonly Vector2 Port = new(0, 2640), Jetty = Port + new Vector2(0,475);
    readonly (Vector2 Center, float Radius)[] buildings;
    public readonly Terrace[] Areas;
    public readonly Crossing[] Trails;

    readonly int[] downhill;
    public Vector2 Pine { get; }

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
            new(Vector2.Zero, 552, style==0 ? 1190 : 480),
            .. Backcountry(style)
        ];
        Pine = new(style==0 ? 195 : style==1 ? -119 : style==2 ? 110 : 0,-271);
        buildings = [
            (Port + new Vector2(-sign*232,-250),106),
            (Port + new Vector2(sign*275,-207),73),
            (Areas[2].Center + new Vector2(-sign*127,-195),86),
            (Areas[3].Center + Pine,91),
            (Areas[4].Center + new Vector2(sign*114,-187),61),
            (turn + new Vector2(sign*244,-233),style==1 ? 116 : 55),
            .. style==0 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(222,-189),89),
                (Areas[8].Center+new Vector2(0,-305),116),
                (Areas[9].Center+new Vector2(-278,-69),53),
                (Areas[9].Center+new Vector2(-222,-145),53),
                (Areas[9].Center+new Vector2(-166,-221),53),
                (Areas[11].Center+new Vector2(-95,-236),91)
            } : style==1 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(168,-141),68),
                (Areas[7].Center+new Vector2(-168,-141),68),
                (Areas[8].Center+new Vector2(168,-141),68),
                (Areas[9].Center+new Vector2(-168,-141),68)
            } : style==2 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(206,-145),65),
                (Areas[8].Center+new Vector2(0,-196),62),
                (Areas[9].Center+new Vector2(164,-218),64)
            } : []
        ];
        Crossing Join(int from, int to, float width,bool ridge=false)
        {
            var a = Areas[from]; var b = Areas[to];
            var along = Vector2.Normalize(b.Center - a.Center);
            return new(from, to, a.Center + along * (a.Radius - 142), b.Center - along * (b.Radius - 142), a.Height, b.Height, width,ridge);
        }
        Crossing[] spur = style switch
        {
            0 => [Join(3,6,80,true),Join(6,7,93,true),Join(6,9,70),Join(9,8,80,true),Join(7,8,75,true),
                  Join(3,10,89,true),Join(10,11,83),Join(11,12,98,true),Join(12,13,85),Join(13,14,90,true)],
            1 => [Join(3,6,78),Join(6,7,68),Join(7,8,79,true),Join(8,9,65),Join(9,4,81,true)],
            2 => [Join(3,6,80,true),Join(6,7,67),Join(7,8,62),Join(6,9,85,true),Join(9,8,70)],
            _ => [Join(3,6,85,true),Join(6,7,74,true),Join(7,8,64),Join(8,9,86,true),Join(9,6,72)]
        };
        int approach = style==0 ? 14 : 1;
        Trails = [Join(0,1,94,true),Join(approach,5,85),Join(0,2,68),Join(2,3,60),Join(1,3,style==0 ? 87 : 63,true),Join(0,4,71),Join(4,1,64,true),.. spur];
        downhill = style switch { 1 => [3,6,9,4], 3 => [3,6,9,6], _ => [3,6,7,6] };
    }

    static Terrace[] Backcountry(uint style) => style switch
    {
        0 => [new(new(-2340,295),457,520),new(new(-2100,-1120),443,875),
              new(new(-3340,-2020),489,635),new(new(-3650,-475),440,212),
              new(new(-1130,-550),315,590),new(new(-1110,-2030),355,800),
              new(new(235,-1630),370,950),new(new(1120,-745),305,1030),new(new(1370,645),325,1090)],
        1 => [new(new(1120,-360),270,510),new(new(335,-1000),270,690),
              new(new(-625,-905),305,610),new(new(-930,65),290,345)],
        2 => [new(new(-1900,-180),389,447),new(new(-3210,-480),451,91),
              new(new(-2800,-1980),478,584),new(new(-1420,-1510),405,870)],
        _ => [new(new(2220,535),453,485),new(new(2770,-880),384,810),
              new(new(4040,-1770),432,1060),new(new(4080,130),503,320)]
    };

    public Crossing Summit => Trails[1];
    public Crossing? LadderAt(Vector2 position)
    {
        foreach (var path in Trails)
        {
            if (!path.Ladder || Vector2.Distance(position,path.Nearest(position))>=path.Width) continue;
            float height = path.Rise(path.Progress(position));
            if (height>path.Bottom && height<path.Top) return path;
        }
        return null;
    }

    public Vector2 Guide(Vector2 point,bool back)
    {
        int Next(int from) => from switch
        {
            0 => back ? 0 : 1,
            1 => back ? 0 : Summit.From==14 ? 3 : 5,
            2 => back ? 0 : 3,
            3 => !back && Summit.From==14 ? 10 : 1,
            4 => back ? 0 : 1,
            5 => Summit.From,
            10 => back ? 3 : 11,
            14 => back ? 13 : 5,
            11 or 12 or 13 => back ? from-1 : from+1,
            _ => downhill[from-6]
        };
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
                bool forward = Next(crossing.From)==crossing.To;
                return Areas[forward ? crossing.To : crossing.From].Center;
            }
        }
        if (area==0 && back) return Jetty;
        if (area==5 && !back) return Vector2.Zero;
        var center = Areas[area].Center;
        var destination = Areas[Next(area)].Center;
        var axis = Vector2.Normalize(destination-center);
        float off = MathF.Abs(Vector2.Dot(point-center,new Vector2(-axis.Y,axis.X)));
        if (off<=70) return destination;
        float along = Vector2.Dot(point-center,axis);
        return center + axis*Math.Clamp(along+95,95,Areas[area].Radius-75);
    }

    public Vector2 FollowTrail(Vector2 position, Vector2 move)
    {
        foreach (var path in Trails)
        {
            var nearest = path.Nearest(position);
            var offset = nearest-position;
            if (offset.LengthSquared()>155*155) continue;
            var axis = Vector2.Normalize(path.End-path.Start);
            float forward = Vector2.Dot(move,axis);
            if (MathF.Abs(forward)<.88f || Vector2.Dot(move,offset)<-45) continue;
            var side = offset-axis*Vector2.Dot(offset,axis);
            float correction = Math.Clamp(side.Length()/path.Width-.35f,0,1);
            return Vector2.Lerp(move,OceanWorld.Unit(move+side*.009f,move),correction);
        }
        return move;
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
