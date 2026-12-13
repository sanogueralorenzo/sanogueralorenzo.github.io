using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public const float EscortRadius = 440;
    readonly List<Vector2> lanterns = new(3);
    bool departing;
    public IReadOnlyList<Vector2> Lanterns => lanterns;
    public Vector2? Skiff { get; private set; }
    public bool Ambush => Stage == 2 && Wave == 2 && Skiff.HasValue && !departing;
    public float Cover { get; private set; }
    public Vector2? PipTarget => lanterns.Count > 0
        ? lanterns.MinBy(p => Vector2.DistanceSquared(Position, p))
        : Stage == 2 && !departing ? Skiff : null;

    void LightTheWay()
    {
        if (Risky)
        {
            Skiff = new(5440, -835);
            lanterns.AddRange([new(4840, -790), new(5380, -1370), new(5920, -590)]);
        }
        else
        {
            Skiff = new(5140, 1420);
            lanterns.AddRange([new(4440, 1610), new(5140, 1040), new(5810, 1720)]);
        }
    }

    void Signal(float dt)
    {
        if (Skiff is not { } boat) return;
        if (departing)
        {
            var port = Stage == 1 ? Dock : new Vector2(9410, 580);
            var toPort = port - boat;
            Skiff = toPort.Length() < 95 ? null : boat + OceanWorld.Unit(toPort) * (180 * dt);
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
                    if (Risky) SilverEarned += 2;
                    else Heal(15);
                    Events.Add(new("pip", boat));
                }
                break;
            }
        }
        if (Ambush && BesidePip) Cover = Math.Min(1, Cover + dt * .25f);
    }

    public bool BesidePip => Skiff is { } p && Vector2.Distance(p, Position) <= EscortRadius;

    bool CanStartWave()
    {
        if (Stage == 0) return Distance >= 300;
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
            var buoy = new Vector2(7750, -635);
            Skiff = Vector2.Distance(Position, buoy) < 1050 ? new(7870, 1485) : buoy;
            waveDelay = 0;
            Events.Add(new("distress", Skiff.Value));
        }
        else if (Ambush)
        {
            if (BesidePip) Cover = Math.Min(1, Cover + fallen * .125f);
            if (Enemies.Count > 0) return;
            if (Cover >= 1 && Health > 0) Heal(25);
            Events.Add(new("saved", Skiff!.Value, Cover >= 1 ? 1 : 0));
            departing = true;
        }
    }
}
