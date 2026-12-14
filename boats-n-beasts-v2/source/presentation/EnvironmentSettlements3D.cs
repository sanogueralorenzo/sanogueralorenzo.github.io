using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    // Seeded landmarks share the coast-independent placement and clearance rules.
    internal static LandmarkKind SelectLandmark(float radius, uint seed)
    {
        float r = radius * .01f;
        return new SeedRandom(seed ^ 0xa43fu).Index(8) switch
        {
            0 when OceanWorld.IsPrisonIsland(r * 100, seed) => LandmarkKind.Prison,
            1 when r >= 1.4f => LandmarkKind.Watchtower,
            2 when r >= 2.0f => LandmarkKind.Tavern,
            4 when r >= 2.0f => LandmarkKind.SeaCave,
            5 when r >= 2.0f => LandmarkKind.AncientArch,
            6 when r >= 2.0f && seed % 3 != 0 => seed % 2 == 0 ? LandmarkKind.Lighthouse : LandmarkKind.MarketStall,
            7 when r >= 2.0f && seed % 3 == 0 => LandmarkKind.Windmill,
            _ => LandmarkKind.None
        };
    }

    private static string LandmarkName(LandmarkKind kind) => kind switch
    {
        LandmarkKind.Tavern => "Pirate tavern",
        LandmarkKind.SeaCave => "Sea cave",
        LandmarkKind.AncientArch => "Ancient arch",
        LandmarkKind.MarketStall => "Market stall",
        _ => kind.ToString()
    };

    private static float LandmarkRoom(Sculptor art, Vector2 center)
    {
        float room = InlandClearance(art.Footprint!, center) - art.BeachReserve;
        if (art.JettySpace is { } jetty)
            room = MathF.Min(room, center.DistanceTo(Geometry2D.GetClosestPointToSegment(center, jetty.Start, jetty.End)) - jetty.Width);
        return art.TreasureSpace is { } treasure
            ? MathF.Min(room, new Vector2(treasure.X, treasure.Y).DistanceTo(center) - .48f)
            : room;
    }

    static float FootprintRadius(LandmarkKind kind) => kind switch
    {
        LandmarkKind.Prison => 1.70f,
        LandmarkKind.Watchtower => .82f,
        LandmarkKind.Tavern => 1.65f,
        LandmarkKind.SeaCave => 1.50f,
        LandmarkKind.AncientArch => 1.20f,
        LandmarkKind.MarketStall => 1.10f,
        LandmarkKind.Windmill => 1.55f,
        _ => 1.0f
    };

    static ArrayMesh? towerMesh, stallMesh;

    static ArrayMesh LandmarkMesh(Action<Sculptor> build)
    {
        var model = new Sculptor(DefaultLandmarkSizes);
        build(model);
        return model.Mesh();
    }

    static void BuildLandmark(Sculptor art, LandmarkKind kind, uint seed)
    {
        switch (kind)
        {
            case LandmarkKind.Prison: Prison(art); break;
            case LandmarkKind.Watchtower: art.Append(towerMesh ??= LandmarkMesh(Watchtower),art.Transform); break;
            case LandmarkKind.Tavern: LanternTavern(art); break;
            case LandmarkKind.SeaCave: SeaCave(art, seed); break;
            case LandmarkKind.AncientArch: AncientArch(art, seed); break;
            case LandmarkKind.MarketStall: art.Append(stallMesh ??= LandmarkMesh(MarketStall),art.Transform); break;
            case LandmarkKind.Windmill: Windmill(art); break;
        }
    }

    private static float? SettlementInterior(Sculptor art, float r, uint seed, LandmarkKind kind)
    {
        if (kind == LandmarkKind.None || art.Footprint == null) return null;
        // Find room using the actual coast, not a shape-specific placement rule.
        Vector3 anchor = Vector3.Zero;
        float best = 0;
        for (int i = 0; i < 49; i++)
        {
            float angle = i * Mathf.Tau / 16;
            float reach = i == 0 ? 0 : (.20f + (i - 1) / 16 * .20f) * r;
            var candidate = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach;
            var placed = art.Footprint.PlaceOnLand(new(candidate.X * 100, candidate.Y * 100)) * .01f;
            float room = LandmarkRoom(art, new(placed.X, placed.Y));
            if (room <= best) continue;
            best = room; anchor = new(candidate.X, .16f, candidate.Y);
        }
        // If the island cannot carry a readable landmark, retain its natural interior.
        if (best < .50f) return null;
        // New landmarks include visible floors; keep them above the terrain's .20 cap.
        if (kind is not (LandmarkKind.Prison or LandmarkKind.Watchtower)) anchor.Y = .205f;
        // Include the projecting gate, wall buttresses and steps in the fitted footprint.
        float footprint = FootprintRadius(kind);
        // The former prison could reach at most 1.245 world scale. Scale 4
        // gives over 10x its footprint area; never shrink a destination into a prop.
        const float prisonScale = 4f;
        if (kind == LandmarkKind.Prison && best < footprint * prisonScale) return null;
        float vegetationScale = art.HeightScale;
        art.HeightScale = 1;
        float scale = kind switch
        {
            LandmarkKind.Prison => prisonScale,
            LandmarkKind.Watchtower => MathF.Min(.78f, best / footprint),
            _ => MathF.Min(art.Sizes.ForKind(kind), best / footprint)
        };
        var old = art.PlaceProp(anchor, footprint * scale);
        float yaw = kind switch { LandmarkKind.Prison => -.32f, LandmarkKind.Windmill => .12f, LandmarkKind.Tavern => -.31f, _ => -.55f };
        art.Transform *= new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale), Vector3.Zero);
        var building = art.Transform;
        BuildLandmark(art,kind,seed);
        art.EndProp(old);
        art.HeightScale = vegetationScale;
        float size = building.Basis.X.Length();
        art.Landmarks.Add((new(building.Origin.X, building.Origin.Z), footprint * size));
        if (kind == LandmarkKind.Prison) PrisonJetty(art, building);
        CoastalSites(art, r, seed, kind);

        var rng = new SeedRandom(seed + 117);
        int groups = Math.Clamp((int)(r * 3), 6, 16);
        for (int i = 0; i < groups; i++)
        {
            float angle = i * 2.39996f + rng.Range(-.18f, .18f);
            float reach = r * (i % 2 == 0 ? .55f : .72f);
            var at = new Vector3(MathF.Cos(angle) * reach, .14f, MathF.Sin(angle) * reach);
            Rock(art, at, new(r * .27f, r * (i % 3 == 0 ? .85f : .25f), r * .25f), rng.Next(), moss: true);
            if (i % 2 == 0) TreeAt(art, at + new Vector3(-r * .07f, 0, -r * .06f), r * .46f, rng.Next());
        }
        return size;
    }

    private const float PrisonGateOffset = .40f;

    private static void Prison(Sculptor art)
    {
        // Muted slate and a lighter courtyard separate the towers from the walls.
        Color stone = new("77828c"), trim = new("a0a7ad"), iron = new("343b45");
        var building = art.Transform;
        // Retain Impel Down's circular enclosure, but give its walls a substantial
        // base, deep parapet and buttresses instead of a thin decorative ring.
        art.Tube(new(0, .015f, 0), new(0, .10f, 0), 1.38f, 1.38f, new("96998f"), 16);
        WallBand(1.36f, 1.11f, .10f, .23f, trim);
        WallBand(1.32f, 1.13f, .23f, .80f, stone);
        WallBand(1.35f, 1.09f, .80f, .88f, trim);
        // A continuous outer parapet protects the recessed wall walk behind it.
        WallBand(1.35f, 1.24f, .88f, .97f, stone);
        for (int i = 0; i < 28; i++)
        {
            float angle = Mathf.Pi / 8 + (i + .5f) * Mathf.Pi / 16;
            art.Transform = building * new Transform3D(Basis.FromEuler(new(0, angle, 0)),
                new(Mathf.Sin(angle) * 1.295f, 1.02f, Mathf.Cos(angle) * 1.295f));
            art.RoundedBox(Vector3.Zero, new(.12f, .12f, .12f), .008f, trim);
        }
        art.Transform = building;
        for (int i = 1; i < 8; i++)
        {
            float angle = i * Mathf.Tau / 8;
            Buttress(new(Mathf.Sin(angle) * 1.29f, 0, Mathf.Cos(angle) * 1.29f), .75f, angle);
        }

        // A connected, tiered prison complex replaces the three isolated cylinders.
        // It sits at the rear, preserving a broad front yard and side passages.
        art.RoundedBox(new(0, .14f, -.37f), new(1.45f, .16f, .75f), .025f, trim);
        art.RoundedBox(new(0, .61f, -.38f), new(1.24f, .88f, .48f), .018f, stone);
        art.RoundedBox(new(0, 1.06f, -.38f), new(1.32f, .09f, .56f), .012f, trim);
        art.Transform = building * new Transform3D(Basis.Identity, new(0, 0, -.38f));
        HipRoof(art, new(.69f, 1.11f, .30f), 1.37f, .46f, new("786166"));
        art.Transform = building;
        PrisonTower(art, new(0, 0, -.48f), .35f, 1.65f, stone, trim);
        for (int side = -1; side <= 1; side += 2)
        {
            PrisonTower(art, new(side * .56f, 0, -.36f), .22f, 1.20f, stone, trim);
            // Smaller sentries belong to the perimeter, not the middle of the yard.
            PrisonTower(art, new(side * 1.14f, 0, .17f), .16f, .99f, stone, trim);
            Buttress(new(side * .29f, 0, -.12f), .91f, 0);
        }
        Arch(art, new(0, .20f, -.12f), .25f, .47f, .05f, new("59636c"), trim);
        // Solid iron inner doors: seams, straps and hinge plates, never window slots.
        art.RoundedBox(new(0, .42f, -.083f), new(.008f, .41f, .014f), .002f, iron.Darkened(.3f));
        foreach (float y in new[] { .31f, .49f })
        {
            art.RoundedBox(new(0, y, -.077f), new(.22f, .018f, .016f), .002f, new("67727b"));
            for (int side = -1; side <= 1; side += 2)
                art.RoundedBox(new(side * .10f, y, -.07f), new(.023f, .055f, .018f), .003f, new("67727b"));
        }
        // Broad masonry courses replace the old rows of black facade cutouts.
        foreach (float y in new[] { .39f, .70f })
            art.RoundedBox(new(0, y, -.131f), new(1.22f, .025f, .020f), .003f, stone.Lightened(.08f));
        for (int i = 0; i < 3; i++)
            art.RoundedBox(new(0, .17f - i * .045f, -.035f + i * .08f), new(.34f, .06f, .09f), .008f, trim);

        // Windowless service buildings flank the open courtyard.
        for (int side = -1; side <= 1; side += 2)
        {
            var wing = building * new Transform3D(Basis.FromEuler(new(0, side * Mathf.Pi / 2, 0)), new(side * .82f, 0, -.04f));
            art.Transform = wing;
            art.RoundedBox(new(0, .28f, 0), new(.56f, .36f, .25f), .014f, stone);
            art.RoundedBox(new(0, .48f, 0), new(.62f, .05f, .30f), .008f, trim);
            HipRoof(art, new(.33f, .51f, .18f), .69f, .18f, new("786166"));
            art.RoundedBox(new(0, .16f, 0), new(.58f, .07f, .27f), .008f, trim);
            // Closed service door at yard level, flush with the inward-facing wall.
            art.RoundedBox(new(0, .23f, -.145f), new(.12f, .25f, .02f), .003f, new("59636c"));
            art.RoundedBox(new(.035f, .23f, -.158f), new(.012f, .035f, .012f), .002f, iron);
            art.Transform = building;
            for (int i = 0; i < 3; i++)
                art.RoundedBox(new(side * .76f, .15f, .32f + i * .16f), new(.26f, .08f, .06f), .009f, trim);
        }
        // A broad stone route connects both gates, with large restrained pavers.
        for (int i = 0; i < 7; i++) for (int side = -1; side <= 1; side += 2)
            art.RoundedBox(new(side * .092f, .112f, .25f + i * .13f), new(.175f, .018f, .12f), .004f,
                new Color("a1a49a").Lightened(i % 3 * .015f));

        // Projecting gatehouse with a deep portcullis and stone battlements.
        var gate = building * new Transform3D(Basis.Identity, new(0, 0, PrisonGateOffset));
        art.Transform = gate;
        for (int side = -1; side <= 1; side += 2)
        {
            art.RoundedBox(new(side * .405f, .44f, .835f), new(.25f, .72f, .28f), .018f, stone);
            art.RoundedBox(new(side * .405f, .13f, .84f), new(.28f, .14f, .30f), .012f, trim);
            art.RoundedBox(new(side * .405f, .84f, .84f), new(.29f, .10f, .32f), .014f, trim);
            NavyBanner(art, new(side * .38f, .805f, 1.007f), .17f, .56f);
        }
        art.RoundedBox(new(0, .855f, .82f), new(1.02f, .15f, .26f), .012f, stone);
        for (int i = -2; i <= 2; i++)
            art.RoundedBox(new(i * .21f, .965f, .82f), new(.12f, .13f, .24f), .010f, trim);
        const float gateBase = .10f, gateSpring = .49f, gateRadius = .26f;
        Arch(art, new(0, gateBase, .86f), gateRadius * 2, gateSpring + gateRadius - gateBase, .065f, iron.Darkened(.35f), trim);
        for (int i = 0; i <= 8; i++)
        {
            float angle = i * Mathf.Pi / 8;
            art.Transform = gate * new Transform3D(Basis.FromEuler(new(0, 0, angle - Mathf.Pi / 2)),
                new(Mathf.Cos(angle) * .30f, gateSpring + Mathf.Sin(angle) * .30f, .93f));
            art.RoundedBox(Vector3.Zero, new(.12f, .09f, .13f), .009f, trim);
        }
        art.Transform = gate;
        GateEmblem(art, new(0, .89f, 1.01f));
        for (int side = -1; side <= 1; side += 2)
            art.RoundedBox(new(side * .30f, .295f, .93f), new(.09f, .39f, .13f), .009f, trim);
        for (int i = -3; i <= 3; i++)
        {
            float x = i * .068f;
            float top = gateSpring + Mathf.Sqrt(gateRadius * gateRadius - x * x) - .025f;
            art.Tube(new(x, gateBase, .91f), new(x, top, .91f), .013f, .013f, iron, 5);
        }
        foreach (float y in new[] { .27f, .48f })
            art.RoundedBox(new(0, y, .925f), new(.51f, .027f, .027f), .003f, iron);
        for (int i = 0; i < 2; i++)
            art.RoundedBox(new(0, .10f - i * .035f, .99f + i * .07f), new(.55f, .06f, .09f), .010f, trim);
        art.Transform = building;

        for (int side = -1; side <= 1; side += 2)
            Buttress(new(side * .53f, 0, .975f + PrisonGateOffset), .81f, 0);

        void WallBand(float outer, float inner, float bottom, float top, Color color)
        {
            // Leave forty-five degrees open, keeping the gate width independent of the larger yard.
            for (int i = 1; i < 15; i++)
            {
                float a = i * Mathf.Tau / 16, b = (i + 1) * Mathf.Tau / 16;
                Vector3 Point(float angle, float radius, float y) => new(Mathf.Sin(angle) * radius, y, Mathf.Cos(angle) * radius);
                Vector3 obA = Point(a, outer, bottom), obB = Point(b, outer, bottom);
                Vector3 otA = Point(a, outer, top), otB = Point(b, outer, top);
                Vector3 ibA = Point(a, inner, bottom), ibB = Point(b, inner, bottom);
                Vector3 itA = Point(a, inner, top), itB = Point(b, inner, top);
                art.Quad(obA, obB, otB, otA, color);
                art.Quad(ibB, ibA, itA, itB, color.Darkened(.08f));
                art.Quad(otA, otB, itB, itA, color.Lightened(.05f));
                if (bottom > .2f && top < .81f)
                {
                    float angle = (a + b) * .5f;
                    art.Transform = building * new Transform3D(Basis.FromEuler(new(0, angle, 0)), Vector3.Zero);
                    art.RoundedBox(new(0, .53f, outer * .983f), new(.50f, .024f, .025f), .003f, trim.Darkened(.13f));
                    art.Transform = building;
                }
                if (i == 1) art.Quad(ibA, obA, otA, itA, color);
                if (i == 14) art.Quad(obB, ibB, itB, otB, color);
            }
        }

        void Buttress(Vector3 at, float height, float yaw)
        {
            art.Transform = building * new Transform3D(Basis.FromEuler(new(0, yaw, 0)), at);
            Vector3 a = new(-.08f, .09f, -.04f), b = new(.08f, .09f, -.04f);
            Vector3 c = new(.08f, .09f, .18f), d = new(-.08f, .09f, .18f);
            Vector3 e = new(-.05f, height, -.04f), f = new(.05f, height, -.04f);
            Vector3 g = new(.05f, height, .035f), h = new(-.05f, height, .035f);
            art.Quad(d, c, g, h, trim);
            art.Quad(c, b, f, g, stone);
            art.Quad(a, d, h, e, stone);
            art.Quad(e, h, g, f, trim);
            art.Transform = building;
        }
    }

    private static void PrisonTower(Sculptor art, Vector3 at, float radius, float height, Color stone, Color trim)
    {
        var building = art.Transform;
        art.Transform = building * new Transform3D(Basis.Identity, at);
        art.Tube(new(0, .10f, 0), new(0, height, 0), radius, radius * .95f, stone, 12);
        art.Tube(new(0, height - .07f, 0), new(0, height + .035f, 0), radius * 1.09f, radius * 1.09f, trim, 12);
        if (height > 1.5f)
            art.Tube(new(0, 1.26f, 0), new(0, 1.32f, 0), radius * 1.01f, radius * 1.01f, trim, 12);
        // Explicit sloped face normals make the roof read as a cone in the
        // elevated camera; Tube's radial normals are intended for shafts.
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.Tau / 12, b = (i + 1) * Mathf.Tau / 12;
            art.Face(new(Mathf.Sin(a) * radius, height + .035f, Mathf.Cos(a) * radius),
                new(Mathf.Sin(b) * radius, height + .035f, Mathf.Cos(b) * radius),
                new(0, height + radius * 1.15f, 0), new("786166"));
        }
        if (radius > .3f)
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.Tau / 8;
                art.Transform = building * new Transform3D(Basis.FromEuler(new(0, angle, 0)), at);
                art.RoundedBox(new(0, height + .07f, radius), new(.10f, .12f, .09f), .008f, trim);
            }
        // Closed stone towers read through restrained masonry courses, not openings.
        art.Transform = building * new Transform3D(Basis.Identity, at);
        for (float y = .42f; y < height - .13f; y += .30f)
        {
            float r = Mathf.Lerp(radius, radius * .95f, (y - .10f) / (height - .10f)) + .004f;
            art.Tube(new(0, y, 0), new(0, y + .016f, 0), r, r, stone.Lightened(.08f), 12);
        }
        art.Transform = building;
    }

    private static void Watchtower(Sculptor art)
    {
        Color wood = new("87613b"), cut = new("b18a52"), dark = new("60472f"), roof = new("b47b41");
        const float deck = 2.25f, eaves = 2.90f;
        // Tall open legs, horizontal ties and an open-sided lookout.
        // All access details are deliberately omitted from this decorative landmark.
        for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2)
        {
            var foot = new Vector3(x * .44f, 0, z * .44f);
            var landing = new Vector3(x * .28f, deck, z * .28f);
            art.RoundedBox(foot + new Vector3(0, .05f, 0), new(.23f, .10f, .23f), .025f, Stone);
            art.Tube(foot, landing, .068f, .050f, wood, 5);
            art.Tube(landing, new(x * .28f, eaves, z * .28f), .050f, .042f, wood, 5);
        }
        // Keep the base open: horizontal collars only, with no diagonal braces.
        for (int side = -1; side <= 1; side += 2)
        {
            foreach (float y in new[] { deck * .20f, deck * .48f })
            {
                float half = Mathf.Lerp(.44f, .28f, y / deck);
                art.RoundedBox(new(0, y, side * half), new(half * 2, .075f, .065f), .009f, cut);
                art.RoundedBox(new(side * half, y, 0), new(.065f, .075f, half * 2), .009f, wood);
            }
            art.RoundedBox(new(side * .285f, deck - .09f, 0), new(.095f, .13f, .83f), .012f, dark);
        }
        for (int i = 0; i < 7; i++)
            art.RoundedBox(new(0, deck, -.345f + i * .115f), new(.83f, .075f, .11f), .009f, cut.Lightened(i % 3 * .025f));
        for (int side = -1; side <= 1; side += 2)
        {
            art.RoundedBox(new(side * .315f, deck + .12f, 0), new(.065f, .07f, .70f), .01f, cut);
            art.RoundedBox(new(0, deck + .12f, side * .315f), new(.70f, .07f, .065f), .01f, cut);
        }
        HipRoof(art, new(.49f, eaves, .49f), 3.32f, 0, roof);
        var tower = art.Transform;
        art.Transform = tower * new Transform3D(Basis.Identity, new(0, deck + .10f, .43f));
        WatchtowerBanner(art, .43f, 1.48f);
        art.Transform = tower * new Transform3D(Basis.FromEuler(new(0, Mathf.Pi / 2, 0)), new(.44f, eaves - .08f, -.04f));
        WatchtowerBanner(art, .40f, 1.65f);
        art.Transform = tower;
    }

    private static void WatchtowerBanner(Sculptor art, float width, float height)
    {
        Color navy = new("34406f"), ivory = new("eee2b6");
        float half = width * .5f;
        // Long cloth with a notched hem, hanging from a visible timber crossbar.
        art.Tube(new(-half - .025f, .025f, 0), new(half + .025f, .025f, 0), .021f, .021f, new("87613b"), 5);
        Vector3 left = new(-half, -height * .82f, .015f), right = new(half, -height * .82f, .015f);
        Vector3 Cloth(float x, float t) => new(x, -height * .82f * t, .015f * t + .018f * Mathf.Sin(t * Mathf.Pi) * (1 - MathF.Abs(x / half)));
        for (int row = 0; row < 4; row++) for (int column = 0; column < 2; column++)
        {
            float x = -half + column * half, a = row / 4f, b = (row + 1) / 4f;
            art.Quad(Cloth(x, a), Cloth(x, b), Cloth(x + half, b), Cloth(x + half, a), navy.Lightened(column * .035f));
        }
        var notch = new Vector3(0, -height * .84f, .015f);
        art.Face(left, notch, right, navy);
        art.Face(left, new(-half, -height, .025f), notch, navy);
        art.Face(notch, new(half, -height, .025f), right, navy);
        var skull = new Vector3(0, -height * .38f, .049f);
        art.Ellipsoid(skull, new(width * .27f, width * .30f, .023f), ivory, 8, 5);
        art.RoundedBox(skull + new Vector3(0, -width * .25f, .008f), new(width * .31f, width * .24f, .025f), .006f, ivory);
        for (int side = -1; side <= 1; side += 2)
            art.Ellipsoid(skull + new Vector3(side * width * .105f, .005f, .023f), new(width * .070f, width * .09f, .005f), navy, 6, 4);
        for (int i = -1; i <= 1; i++)
            art.RoundedBox(skull + new Vector3(i * width * .09f, -width * .31f, .024f), new(.008f, width * .13f, .008f), .001f, navy);
    }

    private static void HipRoof(Sculptor art, Vector3 eaves, float peak, float ridge, Color color)
    {
        Vector3 a = new(-eaves.X, eaves.Y, eaves.Z), b = new(eaves.X, eaves.Y, eaves.Z);
        Vector3 c = new(eaves.X, eaves.Y, -eaves.Z), d = new(-eaves.X, eaves.Y, -eaves.Z);
        Vector3 left = new(-ridge, peak, 0), right = new(ridge, peak, 0);
        art.Quad(a, b, right, left, color);
        art.Face(b, c, right, color.Lightened(.10f));
        art.Quad(c, d, left, right, color.Darkened(.06f));
        art.Face(d, a, left, color.Lightened(.04f));
        Vector3[] edge = [a, b, c, d];
        for (int i = 0; i < 4; i++) art.Tube(edge[i], edge[(i + 1) % 4], .025f, .025f, color.Darkened(.17f), 4);
        if (ridge > 0) art.Tube(left, right, .03f, .03f, color.Lightened(.09f), 5);
    }

    private static void NavyBanner(Sculptor art, Vector3 at, float width, float height)
    {
        Color navy = new("3d496d"), ivory = new("eee3c5");
        float half = width * .5f, body = height * .82f;
        // Suspended cloth with a shallow fold and a long, pointed hem.
        Vector3 Cloth(float x, float y) => at + new Vector3(x, -y,
            .007f * Mathf.Sin(y / height * Mathf.Pi) * (1 - MathF.Abs(x / half)));
        for (int row = 0; row < 4; row++) for (int column = 0; column < 2; column++)
        {
            float x = -half + column * half, top = row * body / 4, bottom = (row + 1) * body / 4;
            art.Quad(Cloth(x, top), Cloth(x, bottom), Cloth(x + half, bottom), Cloth(x + half, top), navy);
        }
        art.Face(Cloth(-half, body), Cloth(0, height), Cloth(0, body), navy);
        art.Face(Cloth(0, body), Cloth(0, height), Cloth(half, body), navy);
        Color brass = new("a78b56");
        art.Tube(at + new Vector3(-half - .017f, .006f, 0), at + new Vector3(half + .017f, .006f, 0), .006f, .006f, brass, 6);
        for (int side = -1; side <= 1; side += 2)
            art.Ellipsoid(at + new Vector3(side * (half + .017f), .006f, 0), new(.009f, .009f, .009f), brass, 6, 4);
        PrisonAnchor(art, at + new Vector3(0, -height * .61f, .016f), width * .70f, ivory);
    }

    private static void GateEmblem(Sculptor art, Vector3 at)
    {
        Color cream = new("d9cbaa");
        Vector2[] outline = [new(-.90f,.65f),new(-.98f,-.45f),new(-.50f,-.80f),new(0,-1),
            new(.50f,-.80f),new(.98f,-.45f),new(.90f,.65f),new(.40f,.85f),new(0,1),new(-.40f,.85f)];
        Vector3 Point(Vector2 p, float scale, float z) => at + new Vector3(p.X * .105f * scale, p.Y * .11f * scale, z);
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
            art.Quad(Point(a, 1, -.026f), Point(b, 1, -.026f), Point(b, 1, 0), Point(a, 1, 0), cream.Darkened(.16f));
            art.Quad(Point(a, 1, 0), Point(b, 1, 0), Point(b, .87f, .009f), Point(a, .87f, .009f), cream.Lightened(.08f));
            art.Face(at + new Vector3(0, 0, .009f), Point(a, .87f, .009f), Point(b, .87f, .009f), cream);
        }
        PrisonAnchor(art, at + new Vector3(0, -.003f, .017f), .13f, new("59616a"));
    }

    private static void PrisonAnchor(Sculptor art, Vector3 at, float size, Color color)
    {
        void Line(Vector2 a, Vector2 b) => art.Tube(at + new Vector3(a.X, a.Y, 0) * size,
            at + new Vector3(b.X, b.Y, 0) * size, size * .042f, size * .042f, color, 6);
        Line(new(0, .30f), new(0, -.40f));
        Line(new(-.23f, .18f), new(.23f, .18f));
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.Tau / 8, b = (i + 1) * Mathf.Tau / 8;
            Line(new(Mathf.Cos(a) * .075f, .39f + Mathf.Sin(a) * .075f),
                new(Mathf.Cos(b) * .075f, .39f + Mathf.Sin(b) * .075f));
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Line(new(0, -.36f), new(side * .24f, -.23f));
            Line(new(side * .24f, -.23f), new(side * .29f, .03f));
            Line(new(side * .20f, -.02f), new(side * .29f, .03f));
            Line(new(side * .29f, .03f), new(side * .34f, -.06f));
        }
    }

    private static void PrisonJetty(Sculptor art, Transform3D building)
    {
        float scale = building.Basis.X.Length(), halfWidth = scale * .29f;
        var start = building * new Vector3(0, 0, 1.08f + PrisonGateOffset);
        var basis = building.Basis.Orthonormalized();
        var direction = new Vector2(basis.Z.X, basis.Z.Z);
        float length = 0;
        // Stop within the dry coast: decorative timber never creates an invisible
        // obstacle in navigable water or requires a separate collision footprint.
        for (int i = 1; i <= 128; i++)
        {
            float next = i * .06f;
            var center = new Vector2(start.X, start.Z) + direction * next;
            if (InlandClearance(art.Footprint!, center) < halfWidth + .02f) break;
            if (art.TreasureSpace is { } treasure && center.DistanceTo(new(treasure.X, treasure.Y)) < halfWidth + .48f) break;
            length = next;
        }
        if (length < .12f) return;
        // Enter a fitted prop so mesh vertices retain their world-space positions.
        var old = art.BeginWorldProp();
        art.Transform = new Transform3D(basis, new(start.X, .25f, start.Z));
        int planks = Math.Max(2, (int)MathF.Ceiling(length / (.10f * scale)));
        for (int i = 0; i <= planks; i++)
            art.RoundedBox(new(0, 0, length * i / planks), new(halfWidth * 2, .065f, length / planks * .94f), .012f, new Color("795e49").Lightened(i % 3 * .025f));
        for (int side = -1; side <= 1; side += 2) for (int i = 0; i < 3; i++)
        {
            var foot = new Vector3(side * halfWidth * .88f, -.23f, length * i / 2);
            art.Tube(foot, foot + new Vector3(0, .27f + .16f * scale, 0), scale * .045f, scale * .040f, new("604a38"), 7);
        }
        art.EndProp(old);
        art.JettySpace = (new(start.X, start.Z), new Vector2(start.X, start.Z) + direction * length, halfWidth);
    }
}
