using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public bool Answered { get; private set; }
    public bool CanAnswer => Stage == 0 && Wave == 0 && !Answered && Vector2.DistanceSquared(Position,StartingArea.Spawn) < 260*260;
    public Vector2 ReplyFrom { get; private set; }
    public float ReplyAge { get; private set; }
    int echoes;
    public bool ChimeActive(int index) => Stage==0 && !SeaClear && index<echoes && Position.X<StartingArea.Chimes[index].X+180;

    void Departure(float dt, bool interact)
    {
        if (interact && CanAnswer)
        {
            Answered = true;
            ReplyFrom = Position;
            Events.Add(new("answer",Position));
        }
        if (!Answered) return;
        ReplyAge += dt;
        if (echoes < StartingArea.Chimes.Length && ReplyAge >= .48f + echoes*.48f)
        {
            Events.Add(new("lantern",StartingArea.Chimes[echoes],echoes+1));
            echoes++;
        }
    }

    static readonly Dictionary<ChunkKey,Place[]> chart = StartingArea.Places.Where(OceanWorld.IsSolid)
        .GroupBy(p=>OceanWorld.KeyAt(p.Position)).ToDictionary(g=>g.Key,g=>g.ToArray());

    Vector2 plottedFrom, plottedTarget, turn;

    public Vector2 Channel => Bearing(Dock);

    Vector2 Bearing(Vector2 target)
    {
        if (Vector2.DistanceSquared(Position,target)<275*275) return target;
        if (plottedTarget!=target || Vector2.DistanceSquared(Position,plottedFrom)>72*72)
        {
            plottedFrom = Position;
            plottedTarget = target;
            turn = PlotChannel(target);
        }
        return turn;
    }

    Vector2 PlotChannel(Vector2 target)
    {
        var offshore = World.Loaded.Values.Where(c=>!StartingArea.Contains(c.Key))
            .SelectMany(c=>c.Places).Where(OceanWorld.IsSolid).ToArray();
        static bool Passable(Place[] coast,Vector2 point,float gap)
        {
            foreach (var p in coast)
            {
                float r=(p.Shape?.Bounds ?? p.Radius)+gap;
                if ((p.Kind == PlaceKind.Harbor || Vector2.DistanceSquared(point,p.Position)<r*r) && OceanWorld.Overlap(p,point,gap,out _,out _)) return false;
            }
            return true;
        }
        bool Open(Vector2 point,float gap)
        {
            var key = OceanWorld.KeyAt(point);
            for (int y=key.Y-1;y<=key.Y+1;y++)
            for (int x=key.X-1;x<=key.X+1;x++)
                if (chart.TryGetValue(new(x,y),out var coast) && !Passable(coast,point,gap)) return false;
            return Passable(offshore,point,gap);
        }
        bool Clear(Vector2 end)
        {
            float length = Vector2.Distance(Position,end);
            for (float d=30;d<length;d+=30)
                if (!Open(Vector2.Lerp(Position,end,d/length),Math.Min(100,27+d*.42f))) return false;
            return true;
        }
        if (Clear(target)) return target;
        var queue = new PriorityQueue<Vector2,float>();
        var previous = new Dictionary<Vector2,Vector2>();
        const float step = 105;
        var origin = Vector2.Round(Position/step)*step;
        var cost = new Dictionary<Vector2,float> { [origin]=0 };
        queue.Enqueue(origin,0);
        while (queue.TryDequeue(out var point,out _) && cost.Count<3000)
        {
            if (Vector2.DistanceSquared(point,target)<155*155)
            {
                while (previous[point]!=origin && !Clear(point)) point = previous[point];
                return point;
            }
            for (int x=-1;x<=1;x++)
            for (int y=-1;y<=1;y++)
            {
                if (x==0 && y==0) continue;
                var next = point + new Vector2(x,y)*step;
                float distance = cost[point]+(x*y==0 ? step : step*MathF.Sqrt(2));
                if (cost.TryGetValue(next,out float known) && known<=distance) continue;
                if (!Open(next,point==origin ? 64 : 101) || point==origin && !Clear(next)) continue;
                previous[next] = point;
                cost[next] = distance;
                queue.Enqueue(next,distance+Vector2.Distance(next,target));
            }
        }
        return target;
    }
}
