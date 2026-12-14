using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class IslandSong
{
    static readonly int[] Notes=[0,3,7,10,12];
    float angle,previous,low,high;
    int notes;
    public string? Island {get;private set;}
    public float Start=>low;
    public float Span=>high-low;
    public int Note=>Notes[Math.Max(0,notes-1)];
    public bool Resolved {get;private set;}
    public bool Harmony {get;private set;}
    public bool Awake {get;private set;}
    public float WokeAt {get;private set;}=-10;
    public float Focus {get;private set;}

    public void Join()=>Awake=true;

    internal void Tune(Place place,Vector2 at)
    {
        Island=place.Id;
        Resolved=false;
        notes=0;
        var start=at-place.Position;
        previous=angle=low=high=MathF.Atan2(start.Y,start.X);
    }
    internal Maneuver Listen(Sailing boat)
    {
        if (Resolved) Focus=Math.Clamp(1-(boat.Time-WokeAt)*.32f,0,1);
        if (Resolved && boat.Time-WokeAt<1.65f) return Maneuver.None;
        var places=boat.World.Islands;
        if (Island!=null && (!places.TryGetValue(Island,out var active) ||
            Vector2.Distance(boat.Position,active.Position)>active.Radius+870))
        {
            Island=null;
            Resolved=false;
            notes=0;
            low=high=0;
        }
        if (Resolved) return Maneuver.None;
        if (Island==null)
        {
            float gap=575;
            foreach(var place in places.Values)
            {
                if (!place.Sings) continue;
                float distance=Vector2.Distance(boat.Position,place.Position)-place.Radius;
                if (distance>=gap) continue;
                gap=distance;
                Tune(place,boat.Position);
            }
        }
        Focus=Island==null?0:Math.Clamp(Span/2,0,1);
        if (Island==null) return Maneuver.None;
        var delta=boat.Position-places[Island].Position;
        float heading=MathF.Atan2(delta.Y,delta.X);
        angle+=MathF.IEEERemainder(heading-previous,MathF.Tau);
        previous=heading;
        low=Math.Min(low,angle);
        high=Math.Max(high,angle);
        if (Span>=MathF.Tau-.16f)
        {
            Harmony=Awake;
            Resolved=true;
            Awake=!boat.Solo;
            WokeAt=boat.Time;
            return Maneuver.Awaken;
        }
        if (notes>=Notes.Length || Span<.48f+notes*1.18f) return Maneuver.None;
        notes++;
        return Maneuver.Chorus;
    }
}
