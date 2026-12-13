using BoatsNBeasts.Core;
using Godot;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    Input.CursorShape cursor;
    public override void _Draw()
    {
        buttons.Clear();
        if (title && !help) Front();
        else if (Playing) Sailing();
        else
        {
            DrawRect(new(0, 0, 1440, 900), Alpha(Ink, .66f));
            if (help) Instructions();
            else if (paused) PauseMenu();
            else if (Run.Mode == VoyageMode.Draft) Draft();
            else if (Run.Mode == VoyageMode.Anchorage) Anchorage();
            else Result();
        }
        var desired = buttons.Any(b => b.Rect.HasPoint(pointer)) ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow;
        if (desired != cursor) Input.SetDefaultCursorShape(cursor = desired);
    }
    void Sailing()
    {
        if (Run.Tide == 3)
            for (int i = 0; i < 145; i++)
            {
                var at = new Vector2((i * 431 + 1440 - clock * 330 % 1440) % 1440, (i * i * 149 + clock * 839) % 900);
                Line(at, at + new Vector2(-7, 17), Alpha(Grey, .24f), 1);
            }
        if (ocean.Impact > 0) DrawRect(new(0, 0, 1440, 900), Alpha(Red, ocean.Impact * .22f));
        if (Run.Tutorial) Tutorial();
        if (Run.Guide is { } goal) Guide(goal);
        if (Run.Sailing && Run.Hauls > 0)
        {
            foreach (var island in Run.World.Places)
            {
                if (!Run.Unlit(island)) continue;
                var at = ocean.Screen(island.Position);
                if (!GetViewportRect().HasPoint(at)) continue;
                var marker = at - new Vector2(0,119 + 4 * Mathf.Sin(clock*3));
                if (marker.Y < 145 || marker.Y > 830 || route.Destination is { } aim && ocean.Screen(aim).DistanceTo(marker) < 45) continue;
                Disc(marker,16,Ink);
                Ring(marker,16,Gold);
                Star(marker,11,Gold);
            }
        }
        Course();
        if (!route.Drawing && Run.Sailing && Run.Cooldown == 0 && Run.Wake.Knot is { } knot)
        {
            var point = ocean.Screen(knot);
            Ring(point, 26 + 4 * Mathf.Sin(clock * 12), Gold, 3);
            Star(point, 18, Gold);
            var tag = point + new Vector2(0, 54);
            Frame(new(tag - new Vector2(66, 18), new Vector2(132, 36)), Ink, Gold, 9);
            Text("DASH   ×2", tag.X, tag.Y, 18, Gold);
        }
        Plate(new(26, 25, 277, 93));
        for (int i = 0; i < Run.Capacity; i++)
            Heart(new(64 + 39 * i, 56), 14, i < Run.Hull ? Red : Alpha(Grey, .28f));
        Text(Run.Gold > 0 ? "GOLD" : "DASH", 76, 91, 15, Run.Gold > 0 ? Gold : Ivory);
        var bar = new Rect2(117, 87, 156, 9);
        DrawRect(bar, Ink);
        bar.Size *= new Vector2(Run.Gold > 0 ? Run.Gold / Voyage.GoldDuration : 1 - Run.Cooldown / Run.DashDelay, 1);
        DrawRect(bar, Run.Gold > 0 ? Gold : Mint);
        Plate(new(535, 23, 370, 96));
        for(int i=0;i<3;i++)
        {
            var gem = new Vector2(720+(i-1)*27,120);
            Disc(gem,11,Ink);
            Ring(gem,10,i<Run.Tide?Gold:Grey,1);
            if (i < Run.Tide) Star(gem,7,Gold);
        }
        Text($"TIDE {Run.Tide}   /   {Run.Sea.ToUpperInvariant()}", 720, 51, 16, Mint);
        if (Run.Boss == null)
        {
            var pearl = new Vector2(622, 86);
            Pearl(pearl, 13);
            Ring(pearl, 19, Ink, 4);
            if (Run.Cargo > 0)
                DrawArc(pearl, 19, -Mathf.Pi/2, -Mathf.Pi/2 + Mathf.Tau * Run.Cargo / Run.Target, 48, Mint, 3, true);
            Text($"{Run.Cargo} / {Run.Target} pearls", 741, 85, 25, Ivory, true);
        }
        else
        {
            Text(Run.Guardian, 676, 85, 26, Gold, true);
            for (int i = 0; i < Run.Tide; ++i)
            {
                var at = new Vector2(830 + (i - (Run.Tide - 1) / 2f) * 30, 87);
                Ring(at, 10, Gold);
                if (i < Run.Knots) Star(at, 8, Gold);
            }
        }
        Plate(new(1116, 25, 210, 93));
        Text("A B O A R D", 1221, 51, 15, Mint);
        Text($"{Run.Score:N0}", 1221, 84, 31, Gold, true);
        Button(1378, 70, 68, "Ⅱ", Escape);
        if (Run.Chain > 0)
        {
            Frame(new(1128, 131, 186, 46), Ink, Gold);
            Text($"×{Run.Multiplier}   CHAIN   {Run.Chain}", 1221, 151, 17, Gold);
            Line(new(1142, 171), new(1142 + Run.ChainLeft / Run.ChainWindow * 158, 171), Mint, 3);
        }
        int n = 0;
        foreach (var charm in Run.Charms) Seal(new(57 + n++ * 62, 159), 23, charm);
        foreach (var (ev, time) in notices)
        {
            if (ev.Kind == "boss")
            {
                if (Run.Boss != null)
                {
                    float age = clock - time;
                    var mark = ocean.Screen(ev.Position);
                    mark.X = Math.Clamp(mark.X, 156, 1284);
                    mark.Y = Math.Clamp(mark.Y - 129 - age * 21, 193, 746);
                    Text(Run.Guardian, mark.X, mark.Y, 31, Gold, true, 3);
                }
                continue;
            }
            var pos = ocean.Screen(ev.Position);
            if (ev.Kind == "steal") pos.Y -= 42;
            if (ev.Kind == "lantern")
            {
                pos.X = Math.Clamp(pos.X, 141, 1299);
                pos.Y = Math.Clamp(pos.Y - 55, 325, 817);
            }
            float t = clock - time;
            var label = ev.Kind switch { "lantern" => $"Shrine lit   +{ev.Value}", "finish" => $"Dash ×2   +{ev.Value:N0}", "net" => "Empty net", "block" => "Blocked", "steal" => $"Stolen   +{ev.Value * 2}", "hurt" => "−1", _ => $"+{ev.Value:N0}" };
            Text(label, pos.X, pos.Y - 122 - t * 63, 32, Alpha(ev.Kind == "hurt" ? Red : Gold, (1.5f - t) * 2), true, 3);
        }
        string hint = route.Drawing ? route.Blocked ? "Course blocked   /   Draw around the shore" :
            route.Loop is { } preview ? Forecast(preview) : "Bring the line back across your wake" :
            route.Destination != null && Run.Finishes == 0 && Run.Cooldown == 0 && route.Closed ? "Dash across your wake for double points   •   Space or right-click" :
            Run.Hauls == 0 ? "Drag a loop around the pearls   •   Or steer with WASD and cross your wake" :
            Run.Gold > 0 ? "Golden wake   •   Invincible" :
            Run.Boss != null ? "Loop the guardian   •   Dash through danger with Space" :
            Run.Dangers.Count > 0 && Run.Stolen == 0 ? "Include a red center in your catch to steal 2 pearls" :
            Run.Lit == 0 && Run.World.Places.Any(p => p.Shrine && V2.Distance(p.Position,Run.Position)<610) ? $"Circle the star shrine   •   Repair a heart and collect {Voyage.ShrinePearls} pearls" :
            Run.Hauls < 3 ? $"Chain {(Run.Charms.Contains(Charm.Surge) ? 2 : 3)} catches for invincibility   •   Space or right-click to dash" : "";
        if (hint != "")
        {
            float w = sans.GetStringSize(hint, fontSize: 20).X + 70;
            Frame(new(720 - w / 2, 799, w, 61), Alpha(Ink, .95f), route.Closed && route.Drawing ? Gold : Mint);
            Text(hint, 720, 829, 20, Ivory);
        }
    }
    string Forecast(V2[] loop)
    {
        int count = Run.Estimate(loop);
        return count == 0 ? "Empty loop   /   Redraw to catch a beast or pearl" :
            $"{count} {(count == 1 ? "pearl" : "pearls")} inside now   /   Release to sail";
    }
    void Guide(V2 goal)
    {
        var point = ocean.Screen(goal);
        if (new Rect2(50, 144, 1340, 661).HasPoint(point)) return;
        var dir = (point - new Vector2(720, 450)).Normalized();
        var edge = new Vector2(720,450) + dir * Math.Min(642 / Math.Max(.01f, Math.Abs(dir.X)), 279 / Math.Max(.01f, Math.Abs(dir.Y)));
        Disc(edge, 23, Ink);
        Ring(edge, 22, Gold);
        DrawColoredPolygon([edge + dir * 14, edge - dir * 8 + dir.Orthogonal() * 10, edge - dir * 8 - dir.Orthogonal() * 10], Gold);
    }
    void Tutorial()
    {
        if (route.Drawing || route.Destination != null) return;
        Vector2 At(float a) => ocean.Screen(Voyage.First + new V2(-Mathf.Cos(a), Mathf.Sin(a)) * 234);
        for (int i = 0; i < 40; i++)
        {
            float angle = Mathf.Tau * i / 40;
            Line(At(angle), At(angle + .083f), Alpha(Ivory, .85f), 3);
        }
        var p = clock * 1.62f;
        var dir = (At(p + .02f) - At(p)).Normalized();
        var center = At(p);
        for (int s = -1; s <= 1; s += 2)
            Line(center + dir * 9, center - dir * 8 + dir.Orthogonal() * s * 9, Ivory, 5);
    }
    void Course()
    {
        if (route.Destination is not { } end) return;
        if (route.Drawing && route.Loop is { } loop)
        {
            foreach (var shrine in Run.World.Places)
                if (Run.Unlit(shrine) && Wake.Contains(loop, shrine.Position, 0))
                    Ring(ocean.Screen(shrine.Position), 96, Gold, 2);
            foreach (var pearl in Run.Pearls)
                if (Wake.Contains(loop, pearl, Run.Margin)) Ring(ocean.Screen(pearl), 27, Gold, 2);
            foreach (var enemy in Run.Enemies)
                if (Wake.Contains(loop, enemy.Position, Run.Margin + enemy.Radius))
                    Ring(ocean.Screen(enemy.Position), enemy == Run.Boss ? 92 : 48, Gold, 2);
        }
        var previous = ocean.Screen(Run.Position);
        var c = route.Blocked ? Red : route.Closed ? Gold : Ivory;
        foreach (var point in route.Points)
        {
            var p = ocean.Screen(point);
            var to = route.Drawing ? p : previous.Lerp(p, .68f);
            Line(previous, to, Alpha(Ink, .44f), 6);
            Line(previous, to, Alpha(c, route.Drawing ? .98f : .84f), 3);
            previous = p;
        }
        Ring(ocean.Screen(end), 12, c, 3);
        if (route.Closed) Star(ocean.Screen(end), 8, c);
    }
}
