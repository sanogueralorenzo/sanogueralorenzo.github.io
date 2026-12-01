using Godot;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    private static ArrayMesh? cottageMesh;
    private static readonly Color Wood = new("87513c"), Brass = new("eec276"), Ink = new("24424a"),
        Roof = new("d97144"), Rust = new("a24538"), Violet = new("67546c"), Plank = new("b67649");

    private static Vector3 P(float x, float y, float z) => new(x, y, z);
    private static void Box(ActorGeometry b, Vector3 at, float x, float y, float z, Color color) =>
        b.RoundBox(at, new(x, y, z), Mathf.Min(.06f, Mathf.Min(x, Mathf.Min(y, z)) * .15f), color);

    private static void AddCottage(Sculptor art, Vector3 origin, float scale, float yaw) =>
        art.Append(cottageMesh ??= BuildCottage(), new(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * (scale * .60f)), origin));

    private static ArrayMesh BuildCottage()
    {
        var b = new ActorGeometry();
        Box(b, P(0, .61f, 0), 1.71f, 1.22f, 1.20f, new Color("e5bb9a"));
        Box(b, P(0, .071f, 0), 1.80f, .15f, 1.27f, Ochre);
        Box(b, P(0, .39f, .61f), .31f, .78f, .04f, Wood);
        b.Sphere(P(0, .74f, .61f), P(.155f, .154f, .058f), Wood, 8, 5);
        foreach (int sign in new[] { -1, 1 })
        {
            Box(b, P(sign * .57f, .75f, .613f), .234f, .30f, .037f, Violet);
            Box(b, P(sign * .57f, .75f, .636f), .173f, .237f, .034f, Ink);
            Box(b, P(sign * .57f, .59f, .64f), .28f, .078f, .092f, Linen);
            var a = P(-.99f, 1.14f, sign * .73f);
            var d = P(.99f, 1.14f, sign * .73f);
            var e = P(.99f, 1.72f, 0);
            var f = P(-.99f, 1.72f, 0);
            b.Polygon([a, d, e, f], Roof, Vector3.Up);
            b.Polygon([P(sign * .854f, 1.21f, -.60f), P(sign * .854f, 1.21f, .60f), P(sign * .854f, 1.68f, 0)], new("ddaf91"), Vector3.Right * sign);
            for (int i = 0; i < 5; i++)
            {
                float v = i / 5f;
                for (int tile = 0; tile < 12; tile++)
                {
                    float u = tile / 12f;
                    var pa = a.Lerp(d, u).Lerp(f.Lerp(e, u), v) + Vector3.Up * .009f;
                    var pb = a.Lerp(d, (tile + 1) / 12f).Lerp(f.Lerp(e, (tile + 1) / 12f), v);
                    var next = pa.Lerp(f.Lerp(e, u), .18f);
                    b.Polygon([pa, pb + Vector3.Up * .016f, pb.Lerp(f.Lerp(e, (tile + 1) / 12f), .18f)+Vector3.Up * .011f, next],
                        Roof.Lerp(i % 2 == 0 ? Rust : Brass, (tile % 4 + 1) * .052f), Vector3.Up);
                }
            }
        }
        b.Tube([P(-1.00f, 1.73f, 0), P(1.00f, 1.73f, 0)], .057f, Rust, 7);
        Box(b, P(-.58f, 1.65f, -.25f), .195f, .53f, .23f, Ochre);
        Box(b, P(-.58f, 1.95f, -.25f), .255f, .102f, .28f, Pale);
        return b.Mesh(DioramaSurface.Material);
    }

    private static void Dock(Sculptor art, float radius)
    {
        var b = new ActorGeometry();
        float length = radius * 1.04f, width = radius * .46f;
        var rng = new Random(256);
        Box(b, P(0, -.137f, 0), length, .18f, width *.86f, Wood.Darkened(.20f));
        int boards = Mathf.CeilToInt(length / .17f);
        float gap = length / boards;
        for (int i = 0; i < boards; i++)
        {
            var at = P(-length * .5f + gap * (i + .5f), -.031f, 0);
            Box(b, at, gap - .009f, .087f, width + rng.NextSingle() * .066f, Plank.Lerp(Brass, rng.NextSingle() * .27f));
            Brush(b, at + P(-.052f, .049f, (rng.NextSingle() - .5f) * width * .88f), rng, Wood);
        }
        for (int i = 0; i < 3; i++)
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var foot = P((i - 1) * (length * .5f - .18f), -.51f, sign * width * .51f);
            Box(b, foot + P(0, .415f, 0), .11f, .83f, .11f, Wood);
            Box(b, foot + P(0, .83f, 0), .155f, .098f, .155f, Brass);
            for (int j = 0; j < 3; j++)
                b.Ring(foot + Vector3.Up * (.55f + j * .037f), .086f, .014f, Linen);
        }
        var placement = new Transform3D(new Basis(Vector3.Up, -Mathf.Pi / 2), P(radius * .56f, .178f, radius * .875f));
        art.Append(b.Mesh(DioramaSurface.Material), placement);
    }

    private static void Brush(ActorGeometry b, Vector3 at, Random rng, Color color)
    {
        float length = .026f + rng.NextSingle() * .16f;
        var end = at + P(length, 0, -length * .46f);
        b.Polygon([at, at.Lerp(end, .37f) + Vector3.Back * .021f, end, at.Lerp(end, .41f) + Vector3.Forward * .012f], color, Vector3.Up);
    }

    private static void MarketStall(Sculptor art)
    {
        Color wood = new("88523a"), edge = new("c28c56"), canvas = new("f1d6a6"), teal = new("ce6450");
        for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2)
        {
            art.RoundedBox(new(x * .64f, z < 0 ? .80f : .69f, z * .37f), new(.075f, z < 0 ? 1.60f : 1.38f, .075f), .009f, wood);
            art.RoundedBox(new(x * .64f, .07f, z * .37f), new(.10f, .14f, .10f), .012f, wood.Darkened(.15f));
        }
        for (int side = -1; side <= 1; side += 2)
        {
            art.Tube(new(-.72f, side < 0 ? 1.58f : 1.36f, side * .41f), new(.72f, side < 0 ? 1.58f : 1.36f, side * .41f), .036f, .036f, edge, 5);
            art.Tube(new(side * .64f, 1.59f, -.43f), new(side * .64f, 1.35f, .43f), .028f, .028f, wood, 5);
        }
        // Broad stripes follow a sloping canvas awning; each has a rounded hanging hem.
        const float stripeWidth = 1.36f / 6;
        for (int stripe = 0; stripe < 6; stripe++)
        {
            float x = -.68f + stripe * stripeWidth;
            Color cloth = stripe % 2 == 0 ? teal : canvas;
            Vector3 P(float xx, float t) => new(xx, 1.59f - .25f * t - .025f * Mathf.Sin(t * Mathf.Pi), -.47f + t * 1.0f);
            for (int j = 0; j < 6; j++)
            {
                float a = j / 6f, b = (j + 1) / 6f;
                art.Quad(P(x, b), P(x + stripeWidth, b), P(x + stripeWidth, a), P(x, a), cloth);
            }
            for (int j = 0; j < 4; j++)
            {
                float a = j / 4f, b = (j + 1) / 4f;
                Vector3 Hem(float t) => new(x + t * stripeWidth, 1.19f - .04f * Mathf.Sin(t * Mathf.Pi), .535f);
                art.Quad(new(x + a * stripeWidth, 1.34f, .53f), Hem(a), Hem(b), new(x + b * stripeWidth, 1.34f, .53f), cloth.Darkened(.05f));
            }
        }
        for (int i = 0; i < 7; i++)
            art.RoundedBox(new(0, .59f, -.25f + i * .135f), new(1.40f, .065f, .129f), .008f, edge.Darkened(i % 2 * .06f));
        art.RoundedBox(new(0, .46f, .60f), new(1.38f, .21f, .055f), .008f, wood);
        // Produce trays, bottles and spare crates make the stall read as a shop.
        for (int side = -1; side <= 1; side += 2)
        {
            if (side < 0) art.RoundedBox(new(side * .40f, .64f, .43f), new(.37f, .08f, .30f), .009f, wood);
            else art.Tube(new(.40f, .62f, .43f), new(.40f, .72f, .43f), .12f, .19f, canvas, 10);
            for (int i = 0; i < 6; i++)
                art.Ellipsoid(new(side * .40f + (i % 3 - 1) * .09f, side < 0 ? .73f : .76f, .345f + i / 3 * .10f), new(.057f, .056f, .053f), side < 0 ? new("c39545") : new("86a54c"), 7, 4);
        }
        for (int i = 0; i < 3; i++)
        {
            float x = -.13f + i * .13f;
            art.Tube(new(x, .63f, .22f), new(x, .83f, .22f), .043f, .033f, new("629092"), 8);
            art.Tube(new(x, .83f, .22f), new(x, .91f, .22f), .018f, .018f, new("629092"), 6);
        }
        SupplyCrate(art, new(-.44f, .14f, .57f), .25f);
        SupplyCrate(art, new(-.32f, .14f, -.52f), .27f);
        Barrel(art, new(.84f, .02f, -.15f), .23f);
    }

    private static void SupplyCrate(Sculptor art, Vector3 at, float size)
    {
        Color wood = new("89643d"), trim = new("b08752");
        art.RoundedBox(at, new(size, size, size), .008f, wood);
        for (int side = -1; side <= 1; side += 2)
        {
            art.RoundedBox(at + new Vector3(0, side * size * .35f, size * .51f), new(size * .98f, size * .12f, .025f), .003f, trim);
            art.RoundedBox(at + new Vector3(side * size * .35f, 0, size * .51f), new(size * .12f, size, .025f), .003f, trim);
        }
        art.Tube(at + new Vector3(-size * .38f, -size * .35f, size * .52f), at + new Vector3(size * .38f, size * .35f, size * .52f), .016f, .016f, trim, 4);
    }

    private static void Windmill(Sculptor art)
    {
        Color plaster = new("edc9a5"), wood = new("86553c"), cut = new("c19261"), cloth = new("f3dcb4");
        art.Tube(new(0, 0, 0), new(0, .13f, 0), .47f, .44f, new("9f9e88"), 8);
        art.Tube(new(0, .10f, 0), new(0, 1.57f, 0), .41f, .27f, plaster, 8);
        art.Tube(new(0, 1.54f, 0), new(0, 2.05f, 0), .43f, .018f, new("c45f41"), 8);
        art.Tube(new(0, 1.54f, 0), new(0, 1.59f, 0), .43f, .42f, wood, 8);
        art.RoundedBox(new(0, .29f, .392f), new(.17f, .32f, .036f), .009f, cut);
        art.RoundedBox(new(0, .29f, .414f), new(.12f, .27f, .016f), .004f, new("3d5960"));
        Window(art, new(0, .81f, .347f), .085f, .17f, new("35545b"), new("aaa486"));
        var mill = art.Transform;
        // Four framed canvas vanes, attached to a single visible axle.
        art.Tube(new(0, 1.58f, .21f), new(0, 1.58f, .58f), .09f, .09f, wood, 8);
        for (int blade = 0; blade < 4; blade++)
        {
            art.Transform = mill * new Transform3D(Basis.FromEuler(new(0, 0, Mathf.Pi / 4 + blade * Mathf.Pi / 2)), new(0, 1.58f, .59f));
            art.RoundedBox(new(0, .71f, 0), new(.047f, 1.32f, .045f), .006f, wood);
            art.RoundedBox(new(.36f, .94f, 0), new(.04f, .81f, .045f), .006f, wood);
            for (int panel = 0; panel < 2; panel++)
            {
                float y = .55f + panel * .39f;
                art.Quad(new(.025f, y, .02f), new(.34f, y, .02f), new(.34f, y + .38f, .04f), new(.025f, y + .38f, .04f), cloth.Darkened(panel % 2 * .035f));
                art.RoundedBox(new(.18f, y, .04f), new(.43f, .026f, .035f), .004f, cut);
            }
            art.RoundedBox(new(.18f, 1.33f, .025f), new(.43f, .04f, .055f), .005f, cut);
        }
        art.Transform = mill;
        art.Tube(new(0, 1.58f, .60f), new(0, 1.58f, .69f), .14f, .12f, new("4e5450"), 10);
        art.Ellipsoid(new(0, 1.58f, .70f), new(.055f, .055f, .025f), cut, 8, 4);
        art.Boulder(new(-.43f, .08f, .25f), new(.30f, .30f, .32f), Stone, 37);
        Shrub(art, new(.39f, .02f, .17f), .17f, 36);
    }
}
