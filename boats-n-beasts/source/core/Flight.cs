using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    public Vector2 Launch { get; private set; }
    float flight, launchHeight;
    public bool ToPort { get; private set; }
    Terrace Landing => Map.Areas[ToPort ? 0 : Chorus ? 12 : 2];
    public Vector2 Destination => risky ? Map.RunnerEnd : Landing.Center;
    public bool Sliding => risky && Flying;
    float Boarding => Math.Min(1,flight*10);
    float Progress
    {
        get
        {
            float t = Math.Max(0,(flight-.1f)/.9f);
            return t*t*(3-2*t);
        }
    }
    public float PlatformHeight => Map.LineHeight(Progress);
    public Vector2 Platform => Vector2.Lerp(Map.RunnerStart,Map.RunnerEnd,Progress);
    public bool Flying => flight > 0;
    public float FlightHeight => risky ? PlatformHeight + 96*Boarding*(1-Boarding) : float.Lerp(launchHeight,Landing.Height,flight) + (Chorus ? 690 : ToPort ? 558 : 390)*MathF.Sin(flight*MathF.PI);

    public void TakeFlight(bool toPort = false)
    {
        ToPort = toPort;
        Launch = Position;
        launchHeight = Elevation;
        Heading = Angle(Destination-(risky ? Map.RunnerStart : Launch));
        Velocity = default;
        DashTime = dashBuffer = 0;
        flight = .001f;
        events.Add(new(risky ? "runner" : Chorus ? "songflight" : "kite",Position));
    }

    void Glide(float dt)
    {
        flight = Math.Min(1,flight+dt/(risky ? 3.3f : 5.6f));
        Position = risky ? Vector2.Lerp(Launch,Platform,Boarding) : Vector2.Lerp(Launch,Destination,flight);
        if (flight<1) return;
        flight = 0;
        events.Add(new(risky ? "moor" : "landed",Position));
    }
}
