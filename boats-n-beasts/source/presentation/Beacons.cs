using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Beacons : Node3D
{
    readonly Node3D[] lanterns = new Node3D[3];
    Node3D village = null!, wreck = null!, pip = null!, chart = null!, mara = null!;

    public override void _Ready()
    {
        AddChild(village = SalvageArt.Signal(true));
        AddChild(wreck = SalvageArt.Signal(false));
        AddChild(pip = SalvageArt.Skiff());
        AddChild(chart = SalvageArt.Chart());
        AddChild(mara = SalvageArt.Mara());
        for (int i = 0; i < lanterns.Length; i++) AddChild(lanterns[i] = SalvageArt.Signal(false));
    }

    static void Float(Node3D root, V2 spot, float t, float heading = 0)
    {
        root.Position = NativeStage3D.Point(spot, .028f * Mathf.Sin(t * 2.1f));
        root.Rotation = new(.06f * Mathf.Sin(t * 2.5f), heading, .097f * Mathf.Sin(t * 2));
    }

    public void Sync(Voyage v, float t, float finale)
    {
        var signal = v.Beach?.Signal;
        wreck.Visible = v.Choosing || signal.HasValue && v.Risky;
        village.Visible = v.Choosing || signal.HasValue && !v.Risky;
        if (v.Choosing)
        {
            Float(village, Itinerary.Village, t);
            Float(wreck, Itinerary.Wreck, t + 1);
        }
        if (signal is { } atSignal)
        {
            var lantern = v.Risky ? wreck : village;
            lantern.Position = NativeStage3D.Point(v.Island.Position + atSignal, .23f);
            lantern.Rotation = Vector3.Zero;
        }
        pip.Visible = v.Skiff.HasValue;
        if (v.Skiff is { } position)
        {
            var to = (v.Stage == 1 ? v.Dock : new V2(9410,580)) - position;
            Float(pip, position, t, -MathF.Atan2(to.X,-to.Y));
        }
        for (int i = 0; i < lanterns.Length; i++)
        {
            lanterns[i].Visible = i < v.Lanterns.Count;
            if (lanterns[i].Visible) Float(lanterns[i], v.Lanterns[i], t + i * .56f);
        }
        chart.Visible = v.Beach is { Seeking: true };
        if (chart.Visible)
        {
            chart.Position = NativeStage3D.Point(v.Island.Position + v.Beach!.Relic, .60f + .085f * Mathf.Sin(t * 3));
            chart.Rotation = new(0, Mathf.Sin(t * 2) * .38f, 0);
        }
        mara.Visible = v.Mode == VoyageMode.Victory;
        if (mara.Visible)
        {
            var at = v.Island.Position + Shore.Beacon + new V2(86, 60);
            mara.Position = NativeStage3D.Point(at, .217f + .02f * Mathf.Sin(t * 4));
            mara.Rotation = new(0, 2.26f, .04f * Mathf.Cos(t * 4));
            mara.Scale = Vector3.One * Math.Max(.001f, Mathf.SmoothStep(.4f, 1.6f, finale));
        }
    }
}
