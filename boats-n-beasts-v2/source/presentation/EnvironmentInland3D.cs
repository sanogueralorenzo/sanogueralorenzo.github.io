using BoatsNBeasts.Core;
using Godot;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void CoastalSites(Sculptor art, float radius, uint seed, LandmarkKind main)
    {
        if (radius < 4.2f) return;
        var rng = new SeedRandom(seed ^ 0x8534u);
        var shore = art.Footprint!.Shore;
        int count = radius < 7.5f ? 1 : radius < 11 ? 2 : 3;
        LandmarkKind[] options = [LandmarkKind.Watchtower, LandmarkKind.AncientArch, LandmarkKind.MarketStall, LandmarkKind.Tavern];
        int index = rng.Index(options.Length);
        for (int i = 0; i < count; i++)
        {
            var kind = options[index++ % options.Length];
            if (kind == main) kind = options[index++ % options.Length];
            float scale = rng.Range(.69f,.85f);
            float footprint = FootprintRadius(kind) * scale;
            Vector2 best = default;
            float score = 0;
            int start = rng.Index(shore.Length);
            for (int j = 0; j < 32; j++)
            {
                var point = NauticalPalette.G(shore[(start + j * 7) % shore.Length]) * rng.Range(.0054f,.0076f);
                if (art.Occupied(point, footprint + .8f) || LandmarkRoom(art,point) < footprint + .15f) continue;
                float reach = point.Length() * rng.Range(.78f,1);
                if (reach <= score) continue;
                score = reach;
                best = point;
            }
            if (score == 0) continue;
            var old = art.BeginWorldProp();
            art.Transform = new(new Basis(Vector3.Up, rng.Range(-.6f,.6f)).Scaled(Vector3.One * scale), P(best.X,.202f,best.Y));
            BuildLandmark(art, kind, seed + (uint)i + 1);
            art.EndProp(old);
            art.Landmarks.Add((best,footprint));
        }
    }

    static void InlandGroves(Sculptor art, float radius, uint seed)
    {
        if (radius <= 3) return;
        var rng = new SeedRandom(seed ^ 0xf1a5u);
        int groups = (int)MathF.Ceiling((radius * radius - 9) * .52f);
        var old = art.BeginWorldProp();
        for (int i = 0; i < groups; i++)
        {
            float angle = i * 2.39996f + rng.Range(-.21f,.21f);
            var center = NauticalPalette.G(art.Footprint!.Point(angle)) * rng.Range(.0022f,.0075f);
            if (art.Occupied(center,1.12f) || LandmarkRoom(art,center) < .85f) continue;
            var ground = P(center.X,.17f,center.Y);
            var flank = P(MathF.Cos(angle),0,MathF.Sin(angle));
            float height = rng.Range(.38f,1.50f);
            Rock(art,ground,P(1.16f,height,1.08f),rng.Next(),true);
            TreeAt(art,ground + flank * .54f, rng.Range(.96f,1.83f),rng.Next());
            TreeAt(art,ground - flank * .48f, rng.Range(.73f,1.30f),rng.Next());
            Shrub(art,ground + Vector3.Back * .50f,.40f,rng.Next());
        }
        art.EndProp(old);
    }
}
