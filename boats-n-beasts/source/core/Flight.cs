using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    Vector2 launch;
    float flight, launchHeight;
    public bool ToPort { get; private set; }
    Terrace Landing => Map.Areas[risky ? 4 : ToPort ? 0 : Chorus ? 1 : 2];
    Vector2 Destination => risky ? Map.RunnerEnd : Landing.Center;
    public bool Sliding => risky && Flying;
    float Progress => risky ? flight*flight*(2-flight) : flight;
    public bool Flying => flight > 0;
    public float FlightHeight => risky ? Map.LineHeight(Progress) : float.Lerp(launchHeight,Landing.Height,flight) + (Chorus ? 690 : ToPort ? 558 : 390)*MathF.Sin(flight*MathF.PI);

    public void TakeFlight(bool toPort = false)
    {
        ToPort = toPort;
        launch = risky ? Map.RunnerStart : Position;
        launchHeight = Elevation;
        Heading = Angle(Destination-launch);
        Velocity = default;
        DashTime = dashBuffer = 0;
        flight = .001f;
        events.Add(new(risky ? "runner" : Chorus ? "signal" : "kite",Position));
    }

    void Glide(float dt)
    {
        flight = Math.Min(1,flight+dt/(risky ? 3.3f : 5.6f));
        Position = Vector2.Lerp(launch,Destination,Progress);
        if (flight<1) return;
        flight = 0;
        events.Add(new(risky ? "moor" : "landed",Position));
    }
}
