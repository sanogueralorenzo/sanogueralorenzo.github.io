using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    const float DryCoast = .965f, Plateau = .20f;
    static readonly Color Sand = new("edbf89"), Pale = new("f4cd95"), Ochre = new("c5815d"),
        Linen = new("f8e0b2"), Spray = new("83d7bf"), Deep = new("16888a"), DeepLight = new("219997"),
        Shallow = new("2fac9a"), ShallowLight = new("43b8a0");
    static readonly Color[] RockFaces = [Ochre, new("a66059"), new("dc9069"), new("b17868"), new("c27960")];

    static void Headland(Sculptor art, float radius, uint seed, IslandShape? shape, bool seaStack = false)
    {
        const int count = IslandShape.Sides;
        const float sandRim = 1.048f;
        var rng = new SeedRandom(seed ^ 0x4ee7u);
        var rim = new Vector3[5][];
        var surf = new Vector3[count];
        for (int band = 0; band < rim.Length; band++) rim[band] = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.Tau / count;
            Vector2 outline = shape is { } island
                ? NativeStage3D.Plan(island.Shore[i]) * .01f
                : Vector2.FromAngle(angle) * (radius * Coast(angle, seed));
            Vector2 line = outline * (DryCoast / sandRim);
            Vector3 Rim(float ratio, float y) => new(line.X * ratio, y, line.Y * ratio);
            rim[0][i] = Rim(1.18f, .012f);
            rim[1][i] = Rim(1.108f, .014f);
            rim[2][i] = Rim(1.048f, .019f);
            rim[3][i] = Rim(1.012f, .042f + .015f * Mathf.Sin(angle * 9));
            rim[4][i] = Rim(.976f, Plateau);
            surf[i] = rim[2][i].Lerp(rim[1][i], .28f + .17f * Mathf.Sin(angle * 8)) + Vector3.Up * .008f;
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 normal) =>
            art.Triangle(a, b, c, color, color, color, normal, normal, normal);
        void Strip(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color) =>
            art.Quad(a, b, c, d, color, Vector3.Up);

        const int stride = count / 64;
        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count, facet = i / stride;
            float pigment = rng.Unit();
            Strip(rim[0][i], rim[0][next], rim[1][next], rim[1][i], Deep.Lerp(DeepLight, pigment * .55f));
            Strip(rim[1][i], rim[1][next], rim[2][next], rim[2][i], Shallow.Lerp(ShallowLight, pigment * .69f));
            if (facet % 5 != 0)
            {
                var d = rim[1][i] - rim[2][i];
                Strip(surf[i], surf[next], surf[next] + Vector3.Up * .002f + d * .088f,
                    surf[i] + Vector3.Up * .002f + d * .05f, Linen.Lerp(Spray, pigment * .41f));
            }
            if (seaStack) continue;
            Strip(rim[2][i], rim[2][next], rim[3][next], rim[3][i], Sand.Lerp(Pale, pigment * .53f));
            var shore = rim[3][i] with { Y = 0 };
            var normal = shore.Normalized() + Vector3.Up * .6f;
            Face(rim[3][i], rim[3][next], rim[4][i], RockFaces[(facet + 1) % 5], normal);
            Face(rim[3][next], rim[4][next], rim[4][i], RockFaces[facet % 5], normal);
            Face(new(0, Plateau, 0), rim[4][i], rim[4][next], Sand.Lerp(Pale, pigment * .32f), Vector3.Up);
        }

        if (seaStack) return;
        int strokes = radius > 5 ? 880 : 160;
        for (int i = 0; i < strokes; i++)
        {
            float angle = rng.Range(0, count);
            int step = (int)angle;
            var boundary = rim[4][step].Lerp(rim[4][(step + 1) % count], angle - step);
            var position = boundary * (MathF.Sqrt(rng.Unit()) * .88f);
            var pigment = rng.Unit() > .33f ? Pale : Ochre;
            Brush(art, position with { Y = Plateau + .005f }, ref rng, pigment,
                new Vector2(boundary.X, boundary.Z).Length());
        }
    }

    static void CoastRock(Sculptor art, Vector3 size, Color color, ref SeedRandom rng)
    {
        const int sides = 7;
        float turn = rng.Range(0, 2);
        var foot = new Vector3[sides];
        var shoulder = new Vector3[sides];
        var peak = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides + turn;
            var direction = new Vector3(Mathf.Cos(angle) * rng.Range(.75f, 1.05f), 0,
                Mathf.Sin(angle) * rng.Range(.81f, 1.09f)) * size * .52f;
            foot[i] = direction * .94f;
            shoulder[i] = direction + Vector3.Up * (size.Y * rng.Range(.24f, .53f));
            peak[i] = direction * rng.Range(.33f, .56f) + new Vector3(-size.X * .075f, size.Y * rng.Range(.64f, .96f), 0);
        }

        var dark = new Color("67546c").Lerp(color, .57f);
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            art.Quad(foot[i], shoulder[i], shoulder[next], foot[next], dark);
            art.Quad(shoulder[i], peak[i], peak[next], shoulder[next], color);
            var cap = Pale.Lerp(color, rng.Range(.34f, .67f));
            art.Triangle(peak[i], peak[next], new(-size.X * .06f, size.Y, 0),
                cap, cap, cap, Vector3.Up, Vector3.Up, Vector3.Up);
        }
    }

    static void Brush(Sculptor art, Vector3 at, ref SeedRandom rng, Color color, float reach)
    {
        float length = MathF.Min(.026f + rng.Unit() * .16f, reach * .085f);
        var end = at + new Vector3(length, 0, -length * .46f);
        var ridge = at.Lerp(end, .37f) + Vector3.Back * length * .14f;
        var edge = at.Lerp(end, .41f) + Vector3.Forward * length * .08f;
        art.Triangle(at, ridge, end, color, color, color, Vector3.Up, Vector3.Up, Vector3.Up);
        art.Triangle(at, end, edge, color, color, color, Vector3.Up, Vector3.Up, Vector3.Up);
    }
}
