using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    const float DryCoast = .965f, Plateau = .20f;
    static readonly Color Sand = new("f6ca8a"), Pale = new("ffe5ac"), Ochre = new("cb7952"),
        Linen = new("fff0c8"), Moss = new("76b449"), Meadow = new("b0cd5b");

    static void Headland(Sculptor art, float radius, uint seed, IslandShape? shape, bool seaStack = false)
    {
        const int n = IslandShape.Sides;
        var rng = new SeedRandom(seed ^ 0x4ee7u);
        var beach = new Vector3[n];
        var strand = new Vector3[n];
        var grass = new Vector3[n];
        var lip = new Vector3[n];
        var shelf = new Vector3[n];
        float width = Mathf.Clamp(radius * .86f, .49f, 2.32f);
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.Tau / n;
            var outline = shape is { } island
                ? NativeStage3D.Plan(island.Shore[i]) * .01f
                : Vector2.FromAngle(a) * (radius * Coast(a, seed));
            var coast = new Vector3(outline.X, 0, outline.Y) * DryCoast;
            float coves = .56f + .18f * Mathf.Sin(3 * a + seed % 13) + .12f * Mathf.Sin(7 * a) + .06f * Mathf.Sin(17 * a);
            float tide = Mathf.Clamp(.95f - Mathf.Sin(a) * .095f - coves * .13f, .68f, .95f);
            beach[i] = coast + Vector3.Up * .02f;
            strand[i] = coast * .969f + Vector3.Up * .065f;
            lip[i] = coast * tide + Vector3.Up * .176f;
            grass[i] = coast * (tide - .052f) + Vector3.Up * Plateau;
            shelf[i] = coast + coast.Normalized() * width;
        }
        using var shelfTool = new SurfaceTool();
        shelfTool.Begin(Mesh.PrimitiveType.Triangles);
        shelfTool.SetMaterial(DioramaSurface.Water);
        void Water(Vector3 p, float distance)
        {
            shelfTool.SetUV(new(distance, distance * width));
            shelfTool.SetNormal(Vector3.Up);
            shelfTool.AddVertex(p with { Y = .002f + .011f * (1 - distance) });
        }
        void Gradient(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color from, Color to)
        {
            art.Triangle(a,b,c,from,from,to,Vector3.Up,Vector3.Up,Vector3.Up);
            art.Triangle(a,c,d,from,to,to,Vector3.Up,Vector3.Up,Vector3.Up);
        }
        for (int i = 0; i < n; ++i)
        {
            int j = (i + 1) % n;
            var a = beach[i]; var b = beach[j];
            Water(a, 0); Water(b, 0); Water(shelf[i], 1);
            Water(shelf[i], 1); Water(b, 0); Water(shelf[j], 1);
            if (seaStack) continue;
            var shore = Sand.Lerp(Pale, rng.Range(.25f, .7f));
            Gradient(a, b, strand[j], strand[i], Ochre, shore);
            Gradient(strand[i], strand[j], lip[j], lip[i], shore, Sand);
            Gradient(lip[i], lip[j], grass[j], grass[i], new("ceaa58"), Meadow);
            art.Triangle(grass[i], grass[j], Vector3.Up * Plateau, Meadow, Meadow, Moss,
                Vector3.Up,Vector3.Up,Vector3.Up);
            if (i % 3 != 0) continue;
            var speck = strand[i].Lerp(lip[i], rng.Range(.05f,.87f)) + Vector3.Up * .011f;
            var tangent = (b - a).Normalized() * rng.Range(.02f,.074f);
            art.Face(speck - tangent, speck + tangent, speck + tangent.Cross(Vector3.Up) * .5f, Linen);
        }
        art.Reef = shelfTool.Commit();
    }

    static void CoastRock(Sculptor art, Vector3 size, Color color, ref SeedRandom rng)
    {
        const int sides = 7;
        float turn = rng.Range(0, 2);
        var bands = new Vector3[5, sides];
        var offset = new Vector3(-size.X * .065f, 0, size.Z * .065f);
        for (int i = 0; i < sides; i++)
        {
            float t = i * Mathf.Tau / sides + turn;
            var d = new Vector3(Mathf.Cos(t), 0, Mathf.Sin(t)) * size * rng.Range(.45f, .61f);
            float h = rng.Range(.79f, .98f) * size.Y;
            bands[0,i] = d * 1.06f;
            bands[1,i] = d + Vector3.Up * h * .29f;
            bands[2,i] = d * .88f + Vector3.Up * h * .34f;
            bands[3,i] = d * .86f + Vector3.Up * h * .87f + offset;
            bands[4,i] = d * .65f + Vector3.Up * h + offset;
        }
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            float tone = rng.Range(.03f, .22f);
            var side = color.Lightened(tone);
            art.Quad(bands[0,i], bands[1,i], bands[1,j], bands[0,j], side.Darkened(.36f));
            art.Quad(bands[1,i], bands[2,i], bands[2,j], bands[1,j], side.Lightened(.19f));
            art.Quad(bands[2,i], bands[3,i], bands[3,j], bands[2,j], side);
            art.Quad(bands[3,i], bands[4,i], bands[4,j], bands[3,j], side.Lightened(.21f));
            art.Face(bands[4,j], bands[4,i], offset + Vector3.Up * size.Y, side.Lerp(Pale,.36f));
        }
    }
}
