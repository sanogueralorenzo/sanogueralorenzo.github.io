using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public const float EscortRadius = 440;
    readonly List<Vector2> lanterns = new(3);
    bool departing;
    Vector2 SkiffBerth => Dock - new Vector2(224,0);
    public Vector2 Refuge => Stage == 1
        ? !Risky && Skiff?.X < 6530 ? new(6540,2400) : SkiffBerth
        : Risky ? new(9340,1050) : new(9220,1570);
    public IReadOnlyList<Vector2> Lanterns => lanterns;
    public Vector2? Skiff { get; private set; }
    public Vector2 SkiffVelocity { get; private set; }
    public bool Ambush => Stage == 2 && Wave == 2 && Skiff.HasValue && !departing;
    public bool PipsSupper { get; private set; }
    double cover;
    public float Cover => (float)cover;
    public Vector2? SignalPoint => lanterns.Count > 0
        ? lanterns.MinBy(p => Vector2.DistanceSquared(Position,p))
        : Stage==2 && !departing ? Skiff : null;
    public Vector2? PipTarget => SignalPoint is { } point ? Bearing(point) : null;

    void LightTheWay()
    {
        if (Risky)
        {
            Skiff = new(5200, -2210);
            lanterns.AddRange([new(5200, -820), new(5250, -1910), new(5990, -2700)]);
        }
        else
        {
            Skiff = new(4880, 2060);
            lanterns.AddRange([new(4440, 1610), new(5190, 1990), new(5940, 2170)]);
        }
    }

    void Signal(float dt)
    {
        SkiffVelocity = Vector2.Zero;
        if (Skiff is not { } boat) return;
        if (departing)
        {
            var port = Refuge;
            var toPort = port - boat;
            if (Stage == 1 && port == SkiffBerth && toPort.Length() < 95) Skiff = null;
            else if (toPort.Length() > 8)
            {
                float speed = Stage == 2 ? Math.Min(180, toPort.Length()*1.5f) : 180;
                SkiffVelocity = OceanWorld.Unit(toPort) * speed;
                Skiff = boat + SkiffVelocity * dt;
            }
            return;
        }
        if (Stage == 1)
        {
            for (int i = 0; i < lanterns.Count; i++)
            {
                var p = lanterns[i];
                if (Vector2.Distance(p, Position) > 120) continue;
                lanterns.RemoveAt(i);
                Events.Add(new("lantern", p, 3 - lanterns.Count));
                if (lanterns.Count == 0)
                {
                    departing = true;
                    float before = Health;
                    if (Risky) SilverEarned += 2;
                    else Heal(15);
                    Events.Add(new("pip", boat, Health - before));
                }
                break;
            }
        }
        if (Ambush && BesidePip) cover = Math.Min(1, cover + dt * .25);
    }

    public bool BesidePip => Skiff is { } p && Vector2.Distance(p, Position) <= EscortRadius;

    bool CanStartWave()
    {
        if (Stage == 0) return Wave > 0 || Vector2.DistanceSquared(Position,Dock) < 2800*2800;
        if (Stage == 1) return lanterns.Count == 0 || Wave == 0 && lanterns.Count < 3;
        if (Stage != 2) return true;
        if (Wave == 1) return BesidePip;
        return Wave < Waves - 1 || Vector2.Distance(Position, Dock) < 1100;
    }

    void CheckSkiff(int fallen)
    {
        if (Wave == 1 && Enemies.Count == 0)
        {
            departing = false;
            if (PipsSupper) cover = .25;
            Skiff = Risky ? new(9720,480) : new(8360,2320);
            waveDelay = 0;
            Events.Add(new("distress", Skiff.Value));
        }
        else if (Ambush)
        {
            if (BesidePip) cover = Math.Min(1, cover + fallen * .125);
            if (Enemies.Count > 0) return;
            if (Cover >= 1 && Health > 0) Heal(25);
            Events.Add(new("saved", Skiff!.Value, Cover >= 1 ? 1 : 0));
            departing = true;
        }
    }
}
