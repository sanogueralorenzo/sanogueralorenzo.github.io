using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public bool Answered { get; private set; }
    public bool CanAnswer => Stage == 0 && !SeaClear && !Answered &&
        (Vector2.DistanceSquared(Position,StartingArea.Spawn) < 360*360 ||
         Position.X >= StartingArea.Spawn.X && Position.X <= StartingArea.Chimes[0].X && Math.Abs(Position.Y-StartingArea.Chimes[0].Y)<90);
    public Vector2 ReplyFrom { get; private set; }
    public float ReplyAge { get; private set; }
    int chimes;
    public int Notes => BitOperations.PopCount((uint)chimes);
    public bool MarasPulse { get; private set; }
    public bool ChimeActive(int index) => Stage==0 && !SeaClear && ReplyAge >= .48f*(index+1) && (chimes & 1<<index)==0;

    void Departure(float dt, bool interact)
    {
        if (interact && CanAnswer)
        {
            Answered = true;
            ReplyFrom = Position;
            Events.Add(new("answer",Position));
        }
        if (!Answered) return;
        bool near = ReplyAge < .48f && Vector2.DistanceSquared(Position,StartingArea.Chimes[0]) <= 140*140;
        ReplyAge += near ? 3*dt : dt;
        for (int i=0;i<StartingArea.Chimes.Length;i++)
        {
            var note = StartingArea.Chimes[i];
            if (!ChimeActive(i) || Vector2.DistanceSquared(Position,note)>140*140) continue;
            chimes |= 1<<i;
            Events.Add(new("chime",note,Notes));
            if (Notes==StartingArea.Chimes.Length)
            {
                MarasPulse = true;
                PulseCooldown = 0;
            }
        }
    }

    const float ChannelGap = 101, CellSize = 240;
    static readonly Dictionary<ChunkKey,List<Place>> chart = Chart();
    static ChunkKey Cell(Vector2 point) => new((int)MathF.Floor(point.X/CellSize),(int)MathF.Floor(point.Y/CellSize));

    static Dictionary<ChunkKey,List<Place>> Chart()
    {
        var cells = new Dictionary<ChunkKey,List<Place>>();
        foreach (var place in StartingArea.Places.Where(OceanWorld.IsSolid))
        {
            float extent = place.Kind==PlaceKind.Harbor ? OceanWorld.ChunkSize : place.Shape?.Bounds ?? place.Radius;
            var reach = new Vector2(extent+ChannelGap);
            var low = Cell(place.Position-reach);
            var high = Cell(place.Position+reach);
            for (int x=low.X;x<=high.X;x++)
            for (int y=low.Y;y<=high.Y;y++)
            {
                var key = new ChunkKey(x,y);
                if (!cells.TryGetValue(key,out var coast)) cells[key] = coast = [];
                coast.Add(place);
            }
        }
        return cells;
    }

    readonly List<Place> offshore = [];
    readonly Dictionary<Vector2,bool> water = new();
    readonly Dictionary<Vector2,(Vector2 From,Vector2 Turn)> bearings = new();
    readonly PriorityQueue<Vector2,float> frontier = new();
    readonly Dictionary<Vector2,(Vector2 Previous,float Cost)> route = new();

    public Vector2 Channel => Bearing(Dock);
    public Vector2 CourseTurn(Vector2 target)
    {
        if (target != Dock) return target == SignalPoint && PipTarget is Vector2 next ? next : target;
        if (Stage==0 && Wave==0 && Answered && Notes<3)
        {
            for (int i=0;i<StartingArea.Chimes.Length;i++)
            {
                var note = StartingArea.Chimes[i];
                if (note.X<=Position.X || (chimes & 1<<i)!=0) continue;
                if (Math.Abs(note.Y-Position.Y) is >60 and <600 && Position.X>0) return note;
                break;
            }
        }
        return Channel;
    }

    Vector2 Bearing(Vector2 target)
    {
        if (Vector2.DistanceSquared(Position,target)<275*275) return target;
        if (!bearings.TryGetValue(target,out var course) || Vector2.DistanceSquared(Position,course.From)>72*72)
            bearings[target] = course = (Position,PlotChannel(target));
        return course.Turn;
    }

    Vector2 PlotChannel(Vector2 target)
    {
        offshore.Clear();
        foreach (var chunk in World.Loaded.Values)
        {
            if (StartingArea.Contains(chunk.Key)) continue;
            foreach (var place in chunk.Places)
                if (OceanWorld.IsSolid(place)) offshore.Add(place);
        }
        static bool Passable(List<Place> coast,Vector2 point,float gap)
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
            if (!chart.TryGetValue(Cell(point),out var coast)) return Passable(offshore,point,gap);
            if (gap!=ChannelGap) return Passable(coast,point,gap) && Passable(offshore,point,gap);
            if (!water.TryGetValue(point,out bool clear)) water[point] = clear = Passable(coast,point,gap);
            return clear && Passable(offshore,point,gap);
        }
        bool Clear(Vector2 end)
        {
            float length = Vector2.Distance(Position,end);
            for (float d=30;d<length;d+=30)
                if (!Open(Vector2.Lerp(Position,end,d/length),Math.Min(100,27+d*.42f))) return false;
            return true;
        }
        if (Clear(target)) return target;
        frontier.Clear();
        route.Clear();
        const float step = 105;
        var origin = Vector2.Round(Position/step)*step;
        route[origin] = (origin,0);
        frontier.Enqueue(origin,0);
        while (frontier.TryDequeue(out var point,out _) && route.Count<3000)
        {
            if (Vector2.DistanceSquared(point,target)<155*155)
            {
                while (route[point].Previous!=origin && !Clear(point)) point = route[point].Previous;
                return point;
            }
            float traveled = route[point].Cost;
            for (int x=-1;x<=1;x++)
            for (int y=-1;y<=1;y++)
            {
                if (x==0 && y==0) continue;
                var next = point + new Vector2(x,y)*step;
                float distance = traveled+(x*y==0 ? step : step*MathF.Sqrt(2));
                if (route.TryGetValue(next,out var known) && known.Cost<=distance) continue;
                if (!Open(next,point==origin ? 64 : ChannelGap) || point==origin && !Clear(next)) continue;
                route[next] = (point,distance);
                frontier.Enqueue(next,distance+Vector2.Distance(next,target));
            }
        }
        return target;
    }
}
