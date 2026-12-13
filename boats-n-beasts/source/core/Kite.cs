using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    Vector2 launch;
    float flight;
    public bool Flying => flight > 0;
    public float FlightHeight => float.Lerp(Map.Areas[7].Height, Map.Areas[2].Height, flight) + 390*MathF.Sin(flight*MathF.PI);

    public void LaunchKite()
    {
        launch = Position;
        Heading = Angle(Map.Areas[2].Center-launch);
        Velocity = default;
        DashTime = dashBuffer = 0;
        flight = .001f;
    }

    void Glide(float dt)
    {
        flight = Math.Min(1, flight+dt/5.6f);
        Position = Vector2.Lerp(launch,Map.Areas[2].Center,flight);
        if (flight<1) return;
        flight = 0;
        events.Add(new("landed",Position));
    }
}
