using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    Vector2 launch;
    float flight, launchHeight;
    Terrace Landing => Map.Areas[Chorus ? 1 : 2];
    public bool Flying => flight > 0;
    public float FlightHeight => float.Lerp(launchHeight,Landing.Height,flight) + (Chorus ? 690 : 390)*MathF.Sin(flight*MathF.PI);

    public void TakeFlight()
    {
        launch = Position;
        launchHeight = Elevation;
        Heading = Angle(Landing.Center-launch);
        Velocity = default;
        DashTime = dashBuffer = 0;
        flight = .001f;
        events.Add(new(Chorus ? "signal" : "kite",Position));
    }

    void Glide(float dt)
    {
        flight = Math.Min(1,flight+dt/5.6f);
        Position = Vector2.Lerp(launch,Landing.Center,flight);
        if (flight<1) return;
        flight = 0;
        events.Add(new("landed",Position));
    }
}
