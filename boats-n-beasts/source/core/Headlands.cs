using System.Numerics;
namespace BoatsNBeasts.Core;

public readonly record struct Terrace(Vector2 Center, float Radius, float Height);
public enum Trail { Bridge, Ridge, Ladder, Lift, Suspension, Arch }
public readonly record struct Crossing(int From, int To, Vector2 Start, Vector2 End, float Bottom, float Top, float Width, Trail Kind, float Shoulder)
{
    public float Length => Vector2.Distance(Start,End);
    public bool Ridge => Kind==Trail.Ridge;
    public bool Ladder => Kind==Trail.Ladder;
    public bool Lift => Kind==Trail.Lift;
    public bool Suspended => Kind==Trail.Suspension;
    public bool Arched => Kind==Trail.Arch;
    public const float Anchorage = 175;
    public const float LadderSpan = 107;
    public float LadderStart => Length*.44f;
    public int Rungs => (int)MathF.Round((Top-Bottom)/27);
    public float ClimbSpeed => Math.Min(83,7.5f*LadderSpan/Rungs);
    public float UpperStation => 1-188/Length;
    public float Progress(Vector2 point) => Math.Clamp(Vector2.Dot(point - Start, End - Start) / Vector2.DistanceSquared(Start, End), 0, 1);
    public float WidthAt(float t)
    {
        float arc = 4*t*(1-t);
        return Width + Shoulder*arc*arc;
    }
    public float Rise(float progress)
    {
        if (Lift) return float.Lerp(Bottom,Top,Math.Min(1,progress/UpperStation));
        float distance = progress*Length;
        if (Suspended || Arched)
        {
            float t = Math.Clamp((distance-Anchorage)/(Length-2*Anchorage),0,1);
            return float.Lerp(Bottom,Top,t) + (Arched ? 115 : -136)*4*t*(1-t);
        }
        float start = Ladder ? LadderStart : Top<Bottom ? 174 : 94;
        float end = Ladder ? start+LadderSpan : Length-(Top<Bottom ? 94 : 174);
        return float.Lerp(Bottom,Top,Math.Clamp((distance-start)/(end-start),0,1));
    }
    public Vector2 Nearest(Vector2 point) => Vector2.Lerp(Start, End, Progress(point));
}

public sealed class Headlands
{
    public float MidpointX { get; }
    public float Peak => Areas[5].Height;
    public static readonly Vector2 Port = new(0, 2640), Jetty = Port + new Vector2(0,475);
    readonly (Vector2 Center, float Radius)[] buildings;
    readonly (Vector2 Center, float Radius)[] landmarks;
    public readonly Terrace[] Areas;
    public readonly Crossing[] Trails;
    public readonly (int Area, Terrace Hill)[] Slopes;

    readonly int[] ascent, uphill, downhill, shrine, loom, watch, trawl;
    public Vector2 Pine { get; }

    readonly int sign;
    public Vector2? PortSite(Stop stop) => stop switch
    {
        Stop.Cook => Port + new Vector2(sign*183,-29),
        Stop.Inn => Port + new Vector2(-sign*176,-88),
        Stop.Angler => Areas[2].Center + new Vector2(0,278),
        Stop.Rigger => Areas[4].Center + new Vector2(0,-42),
        _ => null
    };

    public Headlands(uint style)
    {
        sign = style is 1 or 3 ? -1 : 1;
        Vector2 turn = style switch { 0 => new(315,1370), 1 => new(-48,1330), 2 => new(470,1250), _ => new(-380,1440) };
        Areas = [
            new(Port, 588, 0),
            new(turn, 530, 205),
            new(new(-sign*1120, style == 2 ? 2240 : 2420), 395, 55),
            new(new(-sign*(style==1 ? 940 : style==3 ? 960 : 1240), style == 1 ? 710 : 980), 421, 340),
            new(new(sign*(style==3 ? 1040 : 1270), style == 3 ? 2520 : 2320), 404, 158),
            new(Vector2.Zero, 552, style==0 ? 1190 : style==1 ? 1460 : style==2 ? 1510 : 1710),
            .. Backcountry(style)
        ];
        MidpointX = (Areas.Min(a=>a.Center.X-a.Radius)+Areas.Max(a=>a.Center.X+a.Radius))*.5f;
        Slopes = style==0 ? [
            (0,new(new(-529,1720),553,179)),
            (1,new(new(694,1770),471,158)),
            (10,new(new(-776,-213),768,495)),
            (11,new(new(-653,-1454),1050,698)),
            (12,new(new(326,-1005),843,801)),
            (13,new(new(788,-108),872,863)),
            (14,new(new(1149,326),665,723)),
            (6,new(new(-1939,-295),842,452)),
            (7,new(new(-2331,-1107),844,550)),
            (8,new(new(-3098,-1362),696,302)),
            (3,new(new(-684,1094),497,149)),
            (16,new(new(-2740,1460),686,93)),
            (17,new(new(-3280,403),680,197)),
            (18,new(new(-4220,1630),748,139)),
            (19,new(new(-4930,1050),825,234)),
            (20,new(new(-4760,130),687,377))
        ] : style==1 ? [
            (6,new(new(2250,321),492,365)),
            (7,new(new(1320,-82),644,521)),
            (10,new(new(806,-905),635,962)),
            (11,new(new(-59,-691),704,1090)),
            (12,new(new(-684,-531),543,1030)),
            (13,new(new(-686,183),632,844)),
            (8,new(new(-883,817),541,530)),
            (9,new(new(-847,1427),437,281)),
            (14,new(new(2680,-660),528,690)),
            (15,new(new(1865,-1740),525,1050))
        ] : style==2 ? [
            (6,new(new(-1590,-422),722,336)),
            (8,new(new(-2550,-1515),829,388)),
            (9,new(new(-1350,-1220),824,677)),
            (10,new(new(-122,-1630),874,814)),
            (11,new(new(335,-2870),827,981)),
            (12,new(new(1310,-1670),995,974)),
            (13,new(new(1330,-78),842,905))
        ] : [
            (6,new(new(1850,286),799,382)),
            (7,new(new(2410,-817),742,658)),
            (8,new(new(3850,-1407),665,818)),
            (10,new(new(1870,-1880),876,883)),
            (11,new(new(993,-2250),942,1110)),
            (12,new(new(-187,-1688),911,1260)),
            (13,new(new(-964,-1046),805,1360)),
            (14,new(new(-867,-119),716,1180))
        ];
        Pine = new(style==0 ? 195 : style==1 ? -119 : style==2 ? 110 : 0,-271);
        buildings = [
            (Port + new Vector2(-211,374),46),
            (Port + new Vector2(211,374),46),
            (Port + new Vector2(-sign*232,-250),106),
            (Port + new Vector2(sign*275,-207),73),
            (Areas[2].Center + new Vector2(-sign*127,-195),86),
            (Areas[3].Center + Pine,91),
            (Areas[4].Center + new Vector2(sign*114,-187),61),
            (turn + new Vector2(sign*244,-233),style==1 ? 116 : 55),
            .. style==0 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(222,-189),89),
                (Areas[8].Center+new Vector2(0,-305),116),
                (Areas[11].Center+new Vector2(-95,-236),91),
                (Areas[15].Center+new Vector2(0,-208),83),
                (Areas[16].Center+new Vector2(85,-251),86),
                (Areas[17].Center+new Vector2(-36,-187),86),
                (Areas[18].Center+new Vector2(-92,-243),92),
                (Areas[19].Center+new Vector2(-200,-151),85),
                (Areas[20].Center+new Vector2(-103,-223),90)
            } : style==1 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(168,-141),68),
                (Areas[7].Center+new Vector2(-193,86),68),
                (Areas[8].Center+new Vector2(168,-141),68),
                (Areas[9].Center+new Vector2(-168,-141),68),
                (Areas[10].Center+new Vector2(-80,-220),100),
                (Areas[11].Center+new Vector2(0,-200),90),
                (Areas[12].Center+new Vector2(-165,-124),86),
                (Areas[14].Center+new Vector2(193,-143),98),
                (Areas[15].Center+new Vector2(-132,-203),91)
            } : style==2 ? new (Vector2,float)[] {
                (Areas[6].Center+new Vector2(206,-145),65),
                (Areas[8].Center+new Vector2(0,-196),62),
                (Areas[9].Center+new Vector2(164,-218),64),
                (Areas[10].Center+new Vector2(174,-115),76),
                (Areas[11].Center+new Vector2(-106,-184),60),
                (Areas[12].Center+new Vector2(98,-445),320),
                (Areas[13].Center+new Vector2(245,-45),76)
            } : new (Vector2,float)[] {
                (Areas[7].Center+new Vector2(-264,71),69),
                (Areas[8].Center+new Vector2(0,-303),112),
                (Areas[9].Center+new Vector2(290,99),105),
                (Areas[10].Center+new Vector2(91,-220),71),
                (Areas[11].Center+new Vector2(-48,-175),105),
                (Areas[12].Center+new Vector2(0,-232),84),
                (Areas[13].Center+new Vector2(-166,-147),76),
                (Areas[15].Center+new Vector2(89,-166),47)
            }
        ];
        landmarks = buildings;
        if (style==0)
        {
            landmarks = [.. buildings, (Areas[9].Center+new Vector2(-222,-145),147)];
            buildings = [.. buildings,
                (Areas[9].Center+new Vector2(-278,-69),53),
                (Areas[9].Center+new Vector2(-222,-145),53),
                (Areas[9].Center+new Vector2(-166,-221),53),
            ];
        }
        Crossing Join(int from, int to, float width,Trail kind=Trail.Bridge,float shoulder=0)
        {
            var a = Areas[from]; var b = Areas[to];
            var along = Vector2.Normalize(b.Center - a.Center);
            return new(from, to, a.Center + along * (a.Radius - 142), b.Center - along * (b.Radius - 142), a.Height, b.Height, width,kind,shoulder);
        }
        Crossing[] spur = style switch
        {
            0 => [Join(3,6,80,Trail.Ridge),Join(6,7,93,Trail.Ridge),Join(6,9,70),Join(9,8,80,Trail.Ridge),Join(7,8,75,Trail.Ridge,195),Join(7,11,73),
                  Join(3,10,89,Trail.Ridge,328),Join(10,11,83,Trail.Ladder),Join(11,12,98,Trail.Ridge,240),Join(12,13,85),Join(13,14,90,Trail.Ridge),
                  Join(8,15,87,Trail.Ridge,207),Join(15,12,78,Trail.Suspension),
                  Join(2,16,82),Join(16,17,82,Trail.Ladder),Join(17,6,88,Trail.Ridge,145),
                  Join(16,18,97,Trail.Ridge,164),Join(18,19,88,Trail.Ridge,240),Join(19,20,91,Trail.Ridge,214),
                  Join(20,17,82,Trail.Suspension),Join(9,20,81)],
            1 => [Join(3,6,108,Trail.Arch),Join(6,7,87,Trail.Ridge,174),Join(7,10,79,Trail.Lift),Join(10,11,90,Trail.Ridge,220),Join(11,12,84),Join(12,13,90,Trail.Ridge,128),
                  Join(13,8,71),Join(8,9,72),Join(9,4,81),Join(7,14,87,Trail.Ridge,173),Join(14,15,87,Trail.Ladder),Join(15,10,76)],
            2 => [Join(3,6,91,Trail.Ridge,211),Join(6,7,76,Trail.Ridge,225),Join(7,8,62),Join(6,9,85,Trail.Ridge,250),Join(9,8,70),
                  Join(9,10,94),Join(10,11,82,Trail.Ladder),Join(11,12,95,Trail.Ridge,345),Join(12,13,91),
                  Join(8,14,84,Trail.Ladder),Join(14,11,80)],
            _ => [Join(3,6,85,Trail.Ridge,214),Join(6,7,91,Trail.Ridge),Join(7,8,68),Join(9,8,73,Trail.Ridge,250),Join(6,9,72),
                  Join(7,10,87,Trail.Ladder),Join(10,11,91,Trail.Ridge,225),Join(11,12,87),Join(12,13,94,Trail.Ridge),Join(13,14,92),Join(14,15,85,Trail.Ladder)]
        };
        ascent = style switch
        {
            0 => [0,1,3,10,11,12,13,14,5],
            1 => [0,1,3,6,7,10,11,12,13,5],
            2 => [0,1,3,6,9,10,11,12,13,5],
            _ => [0,1,3,6,7,10,11,12,13,14,5]
        };
        int approach = ascent[^2];
        float meadow = style switch { 0 => 338, 1 => 127, 2 => 310, _ => 212 };
        Trails = [Join(0,1,94,Trail.Ridge,style==0 ? 172 : 0),Join(approach,5,85),Join(0,2,68),Join(2,3,60,Trail.Ladder),
                  Join(1,3,87,Trail.Ridge,meadow),Join(0,4,71),Join(4,1,64,style==1 ? Trail.Bridge : Trail.Ridge),.. spur];
        if (style==3) BellSpan = Trails.Single(t=>t.From==13 && t.To==14);
        if (style==1) Cable = Trails.Single(t=>t.Lift);
        uphill = new int[Areas.Length];
        downhill = new int[Areas.Length];
        void Junction(int area,int up,int down)
        {
            uphill[area] = up;
            downhill[area] = down;
        }
        Junction(2,3,0);
        Junction(3,1,1);
        Junction(4,1,0);
        if (style==1)
        {
            Junction(8,13,9);
            Junction(9,8,4);
            Junction(14,15,7);
            Junction(15,10,14);
        }
        else
        {
            if (style==3) Junction(15,14,14);
            if (style==0)
            {
                Junction(15,12,12);
                Junction(16,17,2);
                Junction(17,6,16);
                Junction(18,19,16);
                Junction(19,20,18);
                Junction(20,17,19);
            }
            if (style==2) Junction(14,11,8);
            Junction(6,7,3);
            Junction(7,style==0 ? 11 : 8,6);
            Junction(8,style==2 ? 9 : 7,7);
            Junction(9,8,6);
        }
        for (int i=1;i<ascent.Length;i++)
        {
            uphill[ascent[i-1]] = ascent[i];
            downhill[ascent[i]] = ascent[i-1];
        }
        if (style==1) downhill[13] = 8;
        watch = style==3 ? [.. uphill] : [];
        if (style==3) watch[14] = 15;
        loom = style==1 ? [.. downhill] : [];
        if (style==1) loom[7] = 14;
        shrine = style==0 ? [.. uphill] : [];
        trawl = style==0 ? [.. uphill] : [];
        if (style==0)
        {
            shrine[7] = 8;
            trawl[0] = 2;
            trawl[2] = 16;
        }
    }

    static Terrace[] Backcountry(uint style) => style switch
    {
        0 => [new(new(-2340,295),457,520),new(new(-2100,-1120),443,875),
              new(new(-3340,-2020),489,635),new(new(-3650,-475),440,212),
              new(new(-1130,-550),315,590),new(new(-1110,-2030),355,800),
              new(new(235,-1630),370,950),new(new(1120,-745),305,1030),new(new(1370,645),325,1090),
              new(new(-910,-3890),417,1080),
              new(new(-2420,2045),435,108),new(new(-3420,1045),433,485),
              new(new(-3960,2290),460,172),new(new(-5400,1660),420,280),new(new(-5290,268),409,632)],
        1 => [new(new(2510,712),396,485),new(new(1950,-314),338,645),
              new(new(-1150,935),286,857),new(new(-964,1640),287,455),
              new(new(1055,-1290),355,1210),new(new(-36,-1135),323,1380),
              new(new(-849,-793),301,1400),new(new(-1030,138),343,1425),
              new(new(3000,-820),367,974),new(new(1890,-2030),378,1340)],
        2 => [new(new(-1900,-180),389,447),new(new(-3210,-480),451,91),
              new(new(-2800,-1980),478,584),new(new(-1420,-1510),405,870),
              new(new(-200,-1930),365,1020),new(new(180,-3190),368,1350),
              new(new(1610,-1880),420,1390),new(new(1710,235),390,1430),
              new(new(-1450,-3330),377,1250)],
        _ => [new(new(2220,535),453,485),new(new(2770,-880),384,810),
              new(new(4040,-1770),432,1060),new(new(4080,130),503,420),
              new(new(2410,-2220),374,1180),new(new(1180,-2680),360,1330),
              new(new(-150,-2170),409,1480),new(new(-1240,-1190),355,1570),
              new(new(-1220,120),370,1640),new(new(-2210,-1010),310,2050)]
    };

    public Vector2 RunnerStart => Areas[13].Center+new Vector2(123,215);
    public Vector2 RunnerEnd => Areas[4].Center+new Vector2(-84,-203);
    public float LineHeight(float t)
    {
        float level = float.Lerp(Areas[13].Height,Areas[4].Height,Math.Clamp((t-.10f)/.79f,0,1));
        return level + 80*Math.Min(1,Math.Min(t/.10f,(1-t)/.11f));
    }
    public Crossing? BellSpan { get; }
    public static float BellProgress(int index) => .29f+.21f*index;
    public Crossing? Cable { get; }
    public Crossing Summit => Trails[1];
    public bool BeaconTrail(Crossing trail)
    {
        int i = Array.IndexOf(ascent,trail.From);
        return i>=0 && i+1<ascent.Length && ascent[i+1]==trail.To;
    }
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

    (int Area, bool OnTrail) Locate(Vector2 point, int[] next)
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
        if (next==shrine && area==6)
        {
            var west = Vector2.Normalize(Areas[9].Center-Areas[6].Center);
            var offset = point-Areas[6].Center;
            if (Vector2.Dot(offset,west)>155 && MathF.Abs(Vector2.Dot(offset,new Vector2(-west.Y,west.X)))<95)
                return (9,true);
        }
        if (best > -80)
        {
            foreach (var crossing in Trails)
            {
                if (Vector2.Distance(point,crossing.Nearest(point)) > crossing.WidthAt(crossing.Progress(point))) continue;
                bool forward = next[crossing.From]==crossing.To ||
                    next==shrine && crossing is { From:6, To:9 } ||
                    next!=downhill && crossing is ({ From:2, To:16 } or { From:16, To:18 }) ||
                    next==uphill && (crossing.Ladder && crossing.From!=14 || crossing is { From:8, To:15 });
                return (forward ? crossing.To : crossing.From,true);
            }
        }
        return (area,false);
    }

    public int UphillArea(Vector2 point) => Locate(point,uphill).Area;
    public bool OnOverlookTrail(Vector2 point) => Locate(point,watch).Area==15;
    public int LoomArea(Vector2 point) => Locate(point,loom).Area;

    public Stop CrewTrail(Vector2 point) => Locate(point,downhill).Area switch
    {
        7 => Stop.Diver,
        9 when UphillArea(point)!=10 => Stop.Hunter,
        _ => Stop.None
    };

    int[] Route(bool back,Stop delivery) => delivery switch
    {
        Stop.Vista => watch,
        Stop.WestRope or Stop.EastRope => trawl,
        Stop.Letter => shrine,
        Stop.Weaver => loom,
        Stop.Kite or Stop.Silk => uphill,
        _ => back ? downhill : uphill
    };

    public IEnumerable<Vector2> WalkingRoute(Shore shore)
    {
        var delivery = shore.ChartDelivery;
        var stop = delivery==Stop.Market ? delivery : shore.LocalGoal;
        if (stop!=Stop.None)
        {
            yield return shore.Site(stop);
            yield break;
        }
        if (shore.Searching && shore.Secret==Secret.Relay)
        {
            yield return shore.SearchPoint;
            yield break;
        }
        if (shore.Seeking)
        {
            yield return shore.Relic;
            yield break;
        }
        var point = shore.FlagExit ?? shore.TrailStart;
        bool back = shore.BeaconLit || delivery is Stop.Cook or Stop.Weaver;
        var next = Route(back,delivery);
        var (area,onTrail) = Locate(point,next);
        int end = delivery switch { Stop.WestRope or Stop.EastRope => 17, Stop.Letter => 8, Stop.Kite => 7, Stop.Canvas => 12, Stop.Weaver => 14, Stop.Silk or Stop.Vista => 15, _ => back ? 0 : 5 };
        while (area != end)
        {
            if (area==12 && shore.GuideToLoft || area==Summit.From && shore.GuideToLine)
            {
                if (onTrail) yield return Areas[area].Center;
                yield return shore.GuideToLine ? RunnerStart : shore.Site(Stop.Canvas);
                yield break;
            }
            if (area==Summit.From && !back && delivery!=Stop.Vista)
            {
                if (onTrail) yield return Areas[area].Center;
                if (shore.GuideToOverlook(back)) yield return shore.Site(Stop.Vista);
                yield return Summit.Start;
            }
            else yield return Areas[area].Center;
            area = next[area];
            onTrail = true;
        }
        if (onTrail) yield return Areas[end].Center;
        yield return delivery!=Stop.None ? shore.Site(delivery) : back ? Jetty : Shore.Beacon;
    }

    public Vector2 Guide(Vector2 point,bool back,bool cargoLine,Stop delivery)
        => Guide(point,TrailGoal(point,back || delivery is Stop.Cook or Stop.Weaver,cargoLine,delivery));

    internal Vector2 Guide(Vector2 point,Vector2 goal)
    {
        var direction = OceanWorld.Unit(goal-point);
        foreach (var (center,radius) in landmarks)
        {
            var offset = center-point;
            if (offset.LengthSquared() > (radius+65)*(radius+65)) continue;
            var face = OceanWorld.Unit(offset);
            if (Vector2.Dot(direction,face)<.5f) continue;
            var tangent = new Vector2(-face.Y,face.X);
            var side = tangent*MathF.CopySign(50,Vector2.Dot(direction,tangent));
            var detour = point + side;
            return Vector2.DistanceSquared(detour,Walk(point,detour))>45*45 ? point-side : detour;
        }
        return goal;
    }

    Vector2 TrailGoal(Vector2 point,bool back,bool cargoLine,Stop delivery)
    {
        var next = Route(back,delivery);
        var (area,onTrail) = Locate(point,next);
        if (onTrail) return Areas[area].Center;
        if (cargoLine && area==Summit.From) return RunnerStart;
        if (area==0 && back) return Jetty;
        if (area==5 && !back) return Vector2.Zero;
        var center = Areas[area].Center;
        var destination = Areas[next[area]].Center;
        var axis = Vector2.Normalize(destination-center);
        float off = MathF.Abs(Vector2.Dot(point-center,new Vector2(-axis.Y,axis.X)));
        if (area==4 || off<=42) return destination;
        float along = Vector2.Dot(point-center,axis);
        return center + axis*Math.Clamp(along+95,95,Areas[area].Radius-75);
    }

    public Vector2 FollowTrail(Vector2 position, Vector2 move)
    {
        float speed = move.Length();
        if (speed == 0) return move;
        move /= speed;
        var result = move;
        float alignment = 0;
        foreach (var path in Trails)
        {
            var nearest = path.Nearest(position);
            var offset = nearest-position;
            var axis = Vector2.Normalize(path.End-path.Start);
            float forward = Vector2.Dot(move,axis);
            if (MathF.Abs(forward)<=alignment) continue;
            if (path.Shoulder>0 && MathF.Abs(forward)>.65f)
            {
                var area = Areas[forward>0 ? path.From : path.To];
                var radial = position-area.Center;
                float distance = radial.Length();
                float edge = distance-(area.Radius-59);
                if (edge is > -45 and <= 1 && Vector2.Dot(move,radial)>.5f*distance &&
                    Vector2.Dot(radial,axis)*MathF.Sign(forward)>.66f*distance)
                {
                    var turn = offset - move*Vector2.Dot(offset,move);
                    alignment = MathF.Abs(forward);
                    result = Vector2.Lerp(move,OceanWorld.Unit(move+turn*.009f,move),Math.Min(1,1+edge/45));
                    continue;
                }
            }
            if (MathF.Abs(forward)<.88f || Vector2.Dot(move,offset)<-45) continue;
            if (path.Kind is Trail.Bridge or Trail.Suspension or Trail.Arch && Vector2.DistanceSquared(position,forward>0 ? path.Start : path.End)<270*270)
            {
                alignment = MathF.Abs(forward);
                result = OceanWorld.Unit(axis*MathF.Sign(forward)+offset*.005f,move);
                continue;
            }
            if (offset.LengthSquared()>155*155) continue;
            var side = offset-axis*Vector2.Dot(offset,axis);
            float correction = Math.Clamp(side.Length()/path.WidthAt(path.Progress(position))-.35f,0,1);
            alignment = MathF.Abs(forward);
            result = Vector2.Lerp(move,OceanWorld.Unit(move+side*.009f,move),correction);
        }
        return result*speed;
    }

    public Vector2 Walk(Vector2 origin, Vector2 point)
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
        foreach (var path in Trails) Limit(path.Nearest(point), path.WidthAt(path.Progress(point)) - 17);
        if (best>0 && Vector2.DistanceSquared(origin,result)>Vector2.DistanceSquared(origin,point))
            result = origin + Vector2.Normalize(result-origin)*Vector2.Distance(origin,point);
        foreach (var (center,radius) in buildings)
        {
            var delta = result-center;
            if (delta.LengthSquared()<radius*radius) result = center+OceanWorld.Unit(delta,Vector2.UnitY)*radius;
        }
        return result;
    }

    public float Height(Vector2 point, float? carPosition = null)
    {
        foreach (var path in Trails)
        {
            float t = path.Progress(point);
            float width = path.WidthAt(t);
            if (Vector2.DistanceSquared(Vector2.Lerp(path.Start,path.End,t), point) < width*width) return path.Rise(path.Lift ? carPosition ?? t : t);
        }
        foreach (var area in Areas)
            if (Vector2.DistanceSquared(area.Center, point) <= area.Radius * area.Radius) return area.Height;
        return 0;
    }
}
