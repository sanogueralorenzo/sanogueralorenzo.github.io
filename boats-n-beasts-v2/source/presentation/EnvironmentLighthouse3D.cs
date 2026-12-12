using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    private const float LighthouseFootprint = .86f;
    private static readonly Color Terracotta = new("c65941");
    private static ArrayMesh? lighthouseMesh;

    private readonly record struct LighthouseSite(Vector2 Center, Vector2 Seaward, float Scale, bool Cove);

    private static IslandScenery? PlaceLighthouse(Sculptor art, float radius, uint seed)
    {
        var rng = new SeedRandom(seed ^ 0x6841u);
        if (FindLighthouseSite(art, radius, ref rng) is not { } site) return null;

        var facing = new Basis(Vector3.Up, Mathf.Clamp(Mathf.Atan2(site.Seaward.X, site.Seaward.Y), -.65f, .65f));
        var placement = new Transform3D(facing.Scaled(Vector3.One * site.Scale), P(site.Center.X, .205f, site.Center.Y));
        art.Append(lighthouseMesh ??= BuildLighthouse(), placement);
        art.LandmarkSpace = (site.Center, LighthouseFootprint * site.Scale);
        LighthouseGrounds(art, site, radius, ref rng);
        return new(site.Cove ? "Cove lighthouse" : "Headland lighthouse", LandmarkKind.Lighthouse, site.Scale);
    }

    private static LighthouseSite? FindLighthouseSite(Sculptor art, float radius, ref SeedRandom rng)
    {
        const int sectors = 32, shoulder = 4;
        var shape = art.Footprint!;
        var coast = new Vector2[sectors];
        for (int i = 0; i < sectors; i++)
        {
            var point = shape.Shore[i * IslandShape.Sides / sectors] * (.01f * DryCoast);
            coast[i] = new(point.X, point.Y);
        }

        float preferred = art.Sizes.ForKind(LandmarkKind.Lighthouse);
        float minimum = MathF.Min(preferred, .58f);
        float target = MathF.Min(preferred, .96f);
        (Vector2 Center, Vector2 Water, float Scale, float Score) headland = default, cove = default;

        for (int i = 0; i < sectors; i++)
        {
            var tip = coast[i];
            var outward = tip.Normalized();
            var left = coast[(i + sectors - shoulder) % sectors];
            var right = coast[(i + shoulder) % sectors];
            float lip = ((left + right) * .5f).Dot(outward);
            float recess = lip - tip.Length();
            float variation = rng.Range(0, .14f);
            for (int step = 0; step < 5; step++)
            {
                float distance = .86f - step * .18f;
                Rate(ref headland, tip * distance, tip + outward * .5f,
                    (tip.Length() * .30f - recess * .35f) / radius + variation);
            }

            var mouth = outward * (lip + radius * .06f);
            if (recess < MathF.Max(.36f, radius * .09f) ||
                shape.Overlap(new(mouth.X * 100, mouth.Y * 100), 36, out _, out _)) continue;
            foreach (var bank in new[] { left, right })
                for (int step = 0; step < 3; step++)
                    Rate(ref cove, bank * (.82f - step * .13f), tip, recess / radius + rng.Range(0, .14f));
        }

        bool sheltered = cove.Scale > 0;
        var site = sheltered ? cove : headland;
        return site.Scale == 0 ? null : new LighthouseSite(site.Center, (site.Water - site.Center).Normalized(), site.Scale, sheltered);

        void Rate(ref (Vector2 Center, Vector2 Water, float Scale, float Score) choice, Vector2 center, Vector2 water, float character)
        {
            float scale = MathF.Min(preferred, LandmarkRoom(art, center) / LighthouseFootprint);
            if (scale < minimum) return;
            float score = center.Length() / radius + MathF.Min(1, scale / target) * .85f + character;
            if (score > choice.Score) choice = (center, water, scale, score);
        }
    }

    private static void LighthouseGrounds(Sculptor art, LighthouseSite site, float radius, ref SeedRandom rng)
    {
        var tower = site.Center;
        var seaward = site.Seaward;
        var inland = (-tower.Normalized() - seaward * .55f).Normalized();
        var flank = inland.Orthogonal() * (rng.Unit() < .5f ? -1 : 1);
        float spacing = Math.Clamp(radius * .28f, .66f, 1.35f);
        float baseRadius = LighthouseFootprint * site.Scale;
        var grove = tower;
        float best = 0;
        for (int side = -1; side <= 1; side += 2)
        for (int depth = 0; depth < 3; depth++)
        {
            var at = tower + inland * (baseRadius + spacing * (.70f + depth * .43f)) + flank * (side * spacing * .63f);
            float room = MathF.Min(LandmarkRoom(art, at), tower.DistanceTo(at) - baseRadius);
            float score = room - depth * .08f + rng.Range(0, .08f);
            if (score <= best) continue;
            best = score;
            grove = at;
        }

        for (int i = 0; i < 3; i++)
        {
            var at = grove + flank * (spacing * (i - 1) * .54f) + inland * (i == 1 ? spacing * -.19f : 0);
            Palm(art, P(at.X, .19f, at.Y), radius * rng.Range(.48f, .71f), rng.Next(), worldSpace: true);
        }

        var rock = grove + inland * spacing * .70f;
        Rock(art, P(rock.X, .19f, rock.Y), new Vector3(.36f, .18f, .29f) * radius, rng.Next(), worldSpace: true);
        if (!site.Cove) return;

        var facing = new Basis(Vector3.Up, Mathf.Atan2(seaward.X, seaward.Y));
        for (int i = 0; i < 4; i++)
        {
            var at = tower + seaward * (baseRadius + .21f + i * .22f) + flank * rng.Range(-.04f, .04f);
            if (LandmarkRoom(art, at) < .19f) break;
            var old = art.BeginWorldProp();
            art.Transform = new Transform3D(facing, P(at.X, .219f, at.Y));
            art.RoundedBox(Vector3.Zero, new(.32f, .043f, .17f), .017f, Ochre.Lerp(Pale, i * .09f));
            art.EndProp(old);
        }
    }

    private static ArrayMesh BuildLighthouse()
    {
        var b = new ActorGeometry();
        Vector3[] Rim(float radius, float height) => Enumerable.Range(0, 12).Select(i =>
        {
            float a = (i + .5f) * Mathf.Tau / 12;
            return P(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius);
        }).ToArray();
        b.Loft([Rim(LighthouseFootprint, 0), Rim(.78f, .19f), Rim(.69f, .35f), Rim(.65f, .78f), Rim(.59f, 1.28f),
            Rim(.54f, 1.75f), Rim(.48f, 2.22f), Rim(.65f, 2.24f), Rim(.68f, 2.37f)],
            [Ochre, Sand, Terracotta, Linen, Terracotta, Linen, Wood, Brass]);
        b.Polygon(Rim(.68f, 2.37f), Wood, Vector3.Up);
        b.Loft([Rim(.46f, 2.36f), Rim(.46f, 2.92f), Rim(.57f, 2.96f), Rim(.31f, 3.24f), Rim(.14f, 3.29f)],
            [new Color("64c6b4"), Brass, Terracotta, Roof]);
        b.Polygon(Rim(.14f, 3.29f), Roof, Vector3.Up);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.Tau / 8;
            var beam = P(Mathf.Cos(a), 0, Mathf.Sin(a)) * .448f;
            b.Tube([beam + P(0, 2.38f, 0), beam + P(0, 2.94f, 0)], .033f, Ink, 6);
            var balcony = beam * 1.38f;
            b.Tube([balcony + P(0, 2.37f, 0), balcony + P(0, 2.52f, 0)], .022f, Wood, 5);
        }
        b.ClosedTube(Rim(.63f, 2.52f), .025f, Brass, 6);
        Box(b, P(.021f, .36f, .655f), .27f, .54f, .092f, Ink);
        b.Sphere(P(.021f, .62f, .622f), P(.137f, .144f, .055f), Ink, 10, 5);
        Box(b, P(-.13f, 1.53f, .522f), .13f, .28f, .065f, Ink);
        b.Tube([P(0, 3.25f, 0), P(0, 3.78f, 0)], .028f, Wood, 6);
        b.Polygon([P(0, 3.76f, 0), P(.31f, 3.78f, .07f), P(.64f, 3.64f, .025f),
            P(.26f, 3.54f, .082f), P(0, 3.56f, 0)], Terracotta, Vector3.Back);
        return b.Mesh(DioramaSurface.Material);
    }
}
