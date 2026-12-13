using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    public Vector2 Launch { get; private set; }
    float flight, launchHeight;
    static readonly Vector2 Bay = new(4*1860,0);
    public bool FromLoft => ToPort && launchHeight < Map.Peak;
    float Lift => Chorus ? 690 : !ToPort ? 390 : FromLoft ? 1040 : 558;
    public bool ToPort { get; private set; }
    Terrace Landing => Map.Areas[ToPort ? 0 : Chorus ? 12 : 2];
    public Vector2 Destination => risky ? Map.RunnerEnd : Landing.Center;
    public bool AtSong => Chorus && Nearby is Stop.Shell or Stop.Conch or Stop.Pearl;
    public bool AtKite => Delivering && Nearby==Stop.Kite;
    public Stop ChartDelivery => AtKite ? Stop.Cook : DeliveryStop;
    public Vector2 TrailStart => Flying || AtSong ? Destination :
        AtKite ? Map.Areas[2].Center : Position;
    public bool Sliding => risky && Flying;
    float Boarding => Math.Min(1,flight*10);
    static float Ease(float t) => t*t*(3-2*t);
    float Travel => island==0 ? Ease(flight) : flight;
    float Progress => UsedLine && !Flying ? 1 : Ease(Math.Max(0,(flight-.1f)/.9f));
    public float PlatformHeight => Map.LineHeight(Progress);
    public Vector2 Platform => FlightPoint(Progress);
    public static Vector2 LoftFlight(Vector2 start,float t) => Vector2.Lerp(start,Headlands.Port,t) + Bay*(t*(1-t));
    public Vector2 FlightPoint(float t)
    {
        if (risky) return Vector2.Lerp(Map.RunnerStart,Map.RunnerEnd,t);
        return FromLoft ? LoftFlight(Launch,t) : Vector2.Lerp(Launch,Destination,t);
    }
    public bool Flying => flight > 0;
    public float FlightHeight => risky ? PlatformHeight + 96*Boarding*(1-Boarding) : float.Lerp(launchHeight,Landing.Height,FromLoft ? flight : Travel) + Lift*MathF.Sin(flight*MathF.PI);

    public void TakeFlight(bool toPort = false)
    {
        ToPort = toPort;
        Launch = Position;
        launchHeight = Elevation;
        Heading = Angle(Destination-(risky ? Map.RunnerStart : Launch) + (FromLoft ? Bay : default));
        Velocity = default;
        DashTime = dashBuffer = 0;
        flight = .001f;
        events.Add(new(risky ? "runner" : Chorus ? "songflight" : "kite",Position));
    }

    void Glide(float dt)
    {
        flight = Math.Min(1,flight+dt/(risky ? 3.3f : FromLoft ? 6.8f : 5.6f));
        Position = risky ? Vector2.Lerp(Launch,Platform,Boarding) : FlightPoint(Travel);
        if (FromLoft) Heading = Angle(Destination-Launch + Bay*(1-2*Travel));
        if (flight<1) return;
        flight = 0;
        events.Add(new(risky ? "moor" : "landed",Position));
    }
}
