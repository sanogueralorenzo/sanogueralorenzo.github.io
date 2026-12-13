using Godot;

namespace BoatsNBeasts;

internal enum LandmarkKind { None, Prison, Watchtower, Tavern, SeaCave, AncientArch, Lighthouse, MarketStall, Windmill }

internal sealed class LandmarkSizes
{
    private static readonly Dictionary<LandmarkKind, (string Key, float Size)> Defaults = new()
    {
        [LandmarkKind.Tavern] = ("tavern", 1.25f),
        [LandmarkKind.SeaCave] = ("cave", 1.40f),
        [LandmarkKind.AncientArch] = ("arch", 1.25f),
        [LandmarkKind.Lighthouse] = ("lighthouse", .96f),
        [LandmarkKind.MarketStall] = ("market", 1.35f),
        [LandmarkKind.Windmill] = ("windmill", 1.25f)
    };

    private readonly Dictionary<LandmarkKind, float> sizes = new();

    public float ForKind(LandmarkKind kind)
    {
        float value = sizes.GetValueOrDefault(kind, Defaults.TryGetValue(kind, out var entry) ? entry.Size : 1);
        return float.IsFinite(value) ? Math.Clamp(value, .25f, 4f) : 1;
    }

    public void Adjust(LandmarkKind kind, float step)
    {
        if (Defaults.TryGetValue(kind, out var entry))
            sizes[kind] = Math.Clamp(sizes.GetValueOrDefault(kind, entry.Size) + step, .25f, 4f);
    }

    public void Load(ConfigFile settings)
    {
        foreach (var (kind, entry) in Defaults)
            sizes[kind] = (float)settings.GetValue("landmarks", entry.Key, entry.Size);
    }

    public void Save(ConfigFile settings)
    {
        foreach (var (kind, entry) in Defaults)
            settings.SetValue("landmarks", entry.Key, sizes.GetValueOrDefault(kind, entry.Size));
    }
}

public static partial class EnvironmentArt3D
{
    private static void LanternTavern(Sculptor art)
    {
        var frame = art.Transform;
        House(art, P(.24f, 0, -.16f), 1.09f, 0, false);
        art.RoundedBox(P(.24f,1.67f,-.14f),P(1.95f,.18f,1.31f),.04f,Nightwood);
        House(art, P(.24f, 1.72f, -.16f), .78f, 0, true);
        House(art, P(-.78f, 0, .27f), .67f, .46f, true);
        for(int i=-1; i<=1; i+=2)
        {
            var pole=P(.24f+i*.85f,0,.99f);
            art.Tube(pole,pole+Vector3.Up*1.41f,.042f,.034f,Coral);
            art.Ellipsoid(pole+Vector3.Up*1.44f,P(.09f,.12f,.09f),Lamp);
            Barrel(art,pole+P(-.12f,.02f,0),.24f);
        }
        Lanterns(art,P(-.61f,1.39f,1),P(1.09f,1.39f,1),10);
        for(int i=0; i<8; i++)
        {
            var p=P(-.65f+i*.25f,1.74f,.53f);
            art.Tube(p,p+Vector3.Up*.26f,.027f,.027f,Coral,6);
        }
        art.Tube(P(-.67f,2,.53f),P(1.12f,2,.53f),.037f,.037f,Brass,6);
        art.Lights.Add((frame*P(.3f,1.24f,1.15f),frame.Basis.X.Length()*.79f,false));
        TreeAt(art,P(1.13f,0,-.61f),1.84f,37,style:Tree.Blossom);
    }

    private static void SeaCave(Sculptor art, uint seed)
    {
        // An actual recessed shell: the mouth is empty, with side walls, ceiling,
        // a shaded floor and a rear wall well behind the facade.
        Vector2[] outer = [new(-1.08f,.02f),new(-1.10f,.65f),new(-.82f,1.25f),new(-.43f,1.62f),new(.22f,1.55f),new(.72f,1.24f),new(1.04f,.72f),new(1.08f,.02f)];
        Vector2[] inner = [new(-.48f,.02f),new(-.51f,.46f),new(-.34f,.90f),new(-.12f,1.04f),new(.25f,1.00f),new(.46f,.76f),new(.51f,.39f),new(.49f,.02f)];
        Color rock = new("77868a"), recess = new("354d52");
        Vector3 Front(Vector2 p) => new(p.X, p.Y, .38f);
        Vector3 Back(Vector2 p) => new(p.X * .82f, p.Y * .84f, -.82f);
        // A raised, offset middle contour breaks up the roof into boulder-like shoulders.
        var shoulder = outer.Select((p, i) => new Vector3(p.X * .94f + .06f * Mathf.Sin(i * 1.7f),
            p.Y * (1.09f + .045f * Mathf.Sin(i * 2)), -.16f + .08f * Mathf.Cos(i * 1.2f))).ToArray();
        for (int i = 0; i < outer.Length - 1; i++)
        {
            var middle = (Front(outer[i]) + Front(outer[i + 1]) + Front(inner[i]) + Front(inner[i + 1])) * .25f;
            middle.Z += .055f + i % 2 * .055f;
            art.Face(Front(outer[i]), middle, Front(outer[i + 1]), rock.Lightened(i % 3 * .025f));
            art.Face(Front(outer[i + 1]), middle, Front(inner[i + 1]), rock.Darkened(.04f));
            art.Face(Front(inner[i + 1]), middle, Front(inner[i]), rock.Darkened(.10f));
            art.Face(Front(inner[i]), middle, Front(outer[i]), rock);
            art.Quad(shoulder[i + 1], shoulder[i], Front(outer[i]), Front(outer[i + 1]), rock.Lightened(i % 3 * .035f));
            art.Quad(Back(outer[i + 1]), Back(outer[i]), shoulder[i], shoulder[i + 1], rock.Darkened(i % 2 * .045f));
            art.Quad(Back(inner[i]), Back(inner[i + 1]), Front(inner[i + 1]), Front(inner[i]), recess.Lightened(i % 3 * .02f));
            art.Face(new(0, .34f, -.83f), Back(inner[i + 1]), Back(inner[i]), recess.Darkened(.27f));
            art.Quad(Back(outer[i + 1]), Back(inner[i + 1]), Back(inner[i]), Back(outer[i]), rock.Darkened(.12f));
        }
        art.Face(new(0, .34f, -.83f), Back(inner[0]), Back(inner[^1]), recess.Darkened(.27f));
        // Sand at the mouth fades into the recess instead of reading as a flat dark door.
        for (int i = 0; i < 4; i++)
        {
            float a = i / 4f, b = (i + 1) / 4f;
            Vector3 Floor(float side, float t) => new(side * Mathf.Lerp(.49f, .40f, t), .026f, Mathf.Lerp(.46f, -.83f, t));
            Color Tone(float t) => new Color("c2ae7d").Lerp(new Color("304749"), Mathf.SmoothStep(0, .85f, t));
            art.Triangle(Floor(-1, a), Floor(1, a), Floor(1, b), Tone(a), Tone(a), Tone(b), Vector3.Up, Vector3.Up, Vector3.Up);
            art.Triangle(Floor(-1, a), Floor(1, b), Floor(-1, b), Tone(a), Tone(b), Tone(b), Vector3.Up, Vector3.Up, Vector3.Up);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            art.Boulder(new(side * .93f, .20f, .30f), new(.50f, .48f, .54f), rock, seed + (uint)(side + 3));
            HangingMoss(art, new(side * .65f, 1.27f, .43f), .57f, seed + (uint)(side + 8));
        }
        art.Boulder(new(-.72f, .92f, -.40f), new(.69f, .95f, .85f), rock, seed + 15);
        art.Boulder(new(.72f, .72f, -.40f), new(.70f, .92f, .83f), rock, seed + 17);
        art.Boulder(new(-.12f, 1.73f, -.13f), new(.51f, .12f, .37f), Leaf, seed + 19);
        for (int i = 0; i < 4; i++)
            Frond(art, new(-.12f, 1.79f, -.02f), i * 1.7f, .40f, .13f, .10f, Leaf.Lightened(i % 2 * .12f));
        HangingMoss(art, new(-.21f, 1.66f, .42f), .56f, seed + 22);
        art.Boulder(new(-.96f, .57f, -.08f), new(.48f, .91f, .55f), rock.Darkened(.05f), seed + 25);
        art.Boulder(new(.79f, 1.12f, -.18f), new(.50f, .79f, .55f), rock.Lightened(.025f), seed + 26);
        Shrub(art, new(-1.0f, .04f, .53f), .18f, seed + 24);
    }

    private static void AncientArch(Sculptor art, uint seed)
    {
        Color stone = new("788781"), pale = new("d0c6a6");
        var arch = art.Transform;
        for (int side = -1; side <= 1; side += 2)
        {
            art.RoundedBox(new(side * .58f, .07f, 0), new(.52f, .14f, .55f), .04f, stone.Darkened(.13f));
            for (int block = 0; block < 3; block++)
            {
                art.Transform = arch * new Transform3D(Basis.FromEuler(new(0, side * (block - 1) * .018f, side * .008f)), new(side * .58f, .31f + block * .365f, 0));
                art.RoundedBox(Vector3.Zero, new(.43f + block % 2 * .025f, .352f, .46f), .035f, stone.Lightened(block % 2 * .035f));
            }
            art.Transform = arch;
            Glyph(new(side * .58f, .35f, .239f), .11f);
            Glyph(new(side * .58f, .85f, .239f), .11f);
            CrownStone([new(side * .79f, 1.20f), new(side * .62f, 1.56f), new(side * .28f, 1.71f),
                new(side * .22f, 1.35f), new(side * .39f, 1.22f)]);
            HangingMoss(art, new(side * .64f, 1.40f, .22f), side < 0 ? .46f : .29f, seed + (uint)(side + 9));
            art.Boulder(new(side * .88f, .11f, .22f), new(.32f, .28f, .33f), stone, seed + (uint)(side + 2));
        }
        // A broad keystone and angled shoulders match the reference's heavy, flat-topped ruin.
        art.RoundedBox(new(0, 1.52f, 0), new(.64f, .36f, .50f), .04f, stone.Lightened(.055f));
        Glyph(new(0, 1.51f, .258f), .095f);
        art.Quad(new(-.30f, 1.705f, -.15f), new(-.28f, 1.705f, .18f), new(-.05f, 1.705f, .13f), new(.03f, 1.705f, -.10f), Leaf.Lightened(.12f));
        HangingMoss(art, new(-.16f, 1.70f, .255f), .20f, seed + 21);
        Shrub(art, new(-.87f, .02f, .43f), .15f, seed + 23);
        void CrownStone(Vector2[] outline)
        {
            float area = 0;
            for (int i = 0; i < outline.Length; i++) area += outline[i].Cross(outline[(i + 1) % outline.Length]);
            if (area < 0) Array.Reverse(outline);
            var center = outline.Aggregate(Vector2.Zero, (sum, p) => sum + p) / outline.Length;
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
                art.Face(new(center.X, center.Y, .246f), new(a.X, a.Y, .24f), new(b.X, b.Y, .24f), stone.Lightened(i % 2 * .025f));
                art.Face(new(center.X, center.Y, -.24f), new(b.X, b.Y, -.24f), new(a.X, a.Y, -.24f), stone);
                art.Quad(new(a.X, a.Y, .24f), new(a.X, a.Y, -.24f), new(b.X, b.Y, -.24f), new(b.X, b.Y, .24f), stone.Lightened(.035f));
            }
        }
        void Glyph(Vector3 center, float radius)
        {
            Vector2[] spiral = [new(-.8f,-1),new(.85f,-1),new(1,-.7f),new(1,.75f),new(.7f,1),new(-.8f,1),new(-1,.7f),new(-1,-.5f),new(.35f,-.5f),new(.48f,-.3f),new(.48f,.35f),new(-.25f,.35f)];
            for (int i = 0; i < spiral.Length - 1; i++)
            {
                var a = center + new Vector3(spiral[i].X, spiral[i].Y, 0) * radius;
                var b = center + new Vector3(spiral[i + 1].X, spiral[i + 1].Y, 0) * radius;
                art.Tube(a + new Vector3(.004f, -.004f, -.002f), b + new Vector3(.004f, -.004f, -.002f), .016f, .016f, stone.Darkened(.20f), 4);
                art.Tube(a, b, .012f, .012f, pale, 4);
            }
        }
    }

    private static void HangingMoss(Sculptor art, Vector3 at, float length, uint seed)
    {
        // Flattened ivy leaves sit against the stone instead of hanging like beads on a rope.
        for (int strand = 0; strand < 3; strand++) for (int i = 0; i < 5; i++)
        {
            float t = i / 5f, reach = length * (1 - strand * .18f);
            var p = at + new Vector3((strand - 1) * .065f + Mathf.Sin(i * 1.7f + strand) * .025f, -reach * t, .02f + strand * .008f);
            var next = p + new Vector3(.018f * Mathf.Cos(i), -reach / 5, .004f);
            Color leaf = Leaf.Lightened(((seed + strand + i) % 3) * .07f);
            art.Quad(p + new Vector3(-.012f, 0, 0), next + new Vector3(-.008f, 0, 0), next + new Vector3(.008f, 0, 0), p + new Vector3(.012f, 0, 0), leaf.Darkened(.12f));
            for (int side = -1; side <= 1; side += 2)
            {
                var outer = p + new Vector3(side * .065f * (1 - t * .40f), -.035f, .022f);
                var tip = p + new Vector3(side * .026f, -.12f * (1 - t * .35f), .018f);
                art.Triangle(p, outer, tip, leaf, leaf.Lightened(.05f), leaf.Darkened(.05f), Vector3.Back, Vector3.Back, Vector3.Back);
            }
        }
    }
}
