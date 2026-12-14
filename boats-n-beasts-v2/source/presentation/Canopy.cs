using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static readonly Dictionary<(Tree? Kind, uint Variation), ArrayMesh> Plants = new();
    static void Plant(Sculptor art, Vector3 at, float scale, float radius, uint seed, Tree? tree, bool worldSpace)
    {
        var key = (Kind: tree, Variation: seed % 3);
        if (!Plants.TryGetValue(key, out var mesh))
        {
            var plant = new Sculptor(DefaultLandmarkSizes);
            if (tree is Tree kind) GrowTree(plant, kind, key.Variation);
            else GrowShrub(plant, key.Variation);
            Plants[key] = mesh = plant.Mesh();
        }
        var old = art.PlaceProp(at, radius, worldSpace);
        var basis = new Basis(Vector3.Up, (seed % 47) * .263f).Scaled(Vector3.One * scale);
        art.AddInstance(mesh, art.Transform * new Transform3D(basis, Vector3.Zero));
        art.EndProp(old);
    }

    enum Tree { Bay, Blossom, Cypress, Citrus }
    static readonly Color Bark = new("66404a"), Blossom = new("ff7791"), Fern = new("77c54e");

    static Color Leaves(Color pigment) => new(pigment, .56f);
    static void Crown(Sculptor art, Vector3 center, Vector3 scale, Color pigment, uint seed)
    {
        var rng = new SeedRandom(seed);
        Color under = Leaves(pigment.Lerp(new("243458"), .49f));
        Color mid = Leaves(pigment);
        Color top = Leaves(pigment.Lerp(pigment.R > .75f ? new("ffe0a7") : new("d4ed6c"), .43f));
        const int n = 9;
        Vector3 Point(int i, float r, float y)
        {
            float a = i * Mathf.Tau / n + seed % 7;
            r *= .94f + .12f * Mathf.Sin(i * Mathf.Tau * 4 / n + seed % 11);
            return center + scale * P(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }
        var bottom = center - Vector3.Up * scale.Y * .87f;
        var tip = center + Vector3.Up * scale.Y;
        for (int i = 0; i < n; ++i)
        {
            int j = (i + 1) % n;
            var a = Point(i,1,-.26f); var b = Point(j,1,-.26f);
            var c = Point(i,.85f,.43f); var d = Point(j,.85f,.43f);
            var e = Point(i,.46f,.82f); var f = Point(j,.46f,.82f);
            Vector3 N(Vector3 p) => ((p-center).Normalized() + Vector3.Up * .46f).Normalized();
            var tint = mid.Lerp(top,rng.Range(.02f,.35f));
            art.Face(bottom,a,b,under);
            art.Triangle(a,b,c,under,under,tint,N(a),N(b),N(c));
            art.Triangle(b,c,d,under,tint,tint,N(b),N(c),N(d));
            art.Triangle(c,d,e,tint,tint,top,N(c),N(d),N(e));
            art.Triangle(d,e,f,tint,top,top,N(d),N(e),N(f));
            art.Triangle(e,f,tip,top,top,top,N(e),N(f),Vector3.Up);
            var outcrop = c.Lerp(e,rng.Unit());
            var tuft = scale * P(.16f,.23f,-.07f);
            art.Face(outcrop - Vector3.Up * scale.Y * .18f, outcrop+tuft, outcrop+scale*P(-.18f,.18f,.14f), top);
        }
    }

    static void TreeAt(Sculptor art, Vector3 at, float height, uint seed, bool worldSpace = false, Tree? style = null)
    {
        var tree = style ?? (seed % 7) switch { 0 or 1 => Tree.Blossom, 2 => Tree.Citrus, 3 or 4 => Tree.Cypress, _ => Tree.Bay };
        Plant(art, at, height, height * (tree == Tree.Cypress ? .23f : .53f), seed, tree, worldSpace);
    }

    static void GrowTree(Sculptor art, Tree tree, uint seed)
    {
        var rng = new SeedRandom(seed);
        var bend = P(rng.Range(-.13f,.13f),0,rng.Range(-.10f,.10f));
        var knot = bend * .26f + Vector3.Up * .31f;
        var tip = bend + Vector3.Up * .78f;
        art.Tube(Vector3.Zero,knot,.07f,.047f,Bark,7);
        art.Tube(knot,tip,.048f,.026f,Bark,6);
        if (tree == Tree.Cypress)
        {
            for (int i=0;i<4;i++)
                Crown(art,tip*.42f + Vector3.Up*(.155f*i),P(.21f-.032f*i,.26f,.21f-.032f*i),
                    new Color("117268").Lerp(Fern,.18f*i),seed+(uint)i);
        }
        else
        {
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.4f;
                var p = P(Mathf.Cos(a) * .51f, .55f + .12f * (i%3), Mathf.Sin(a) * .48f);
                Color petal = new(tree == Tree.Blossom ? new Color("ffb6ad") : new Color("ffe67f"), .88f);
                art.Quad(p-P(.03f,0,0), p-P(0,0,.019f), p+P(.03f,0,0), p+P(0,0,.019f), petal, Vector3.Up);
            }
            var tint = tree switch { Tree.Blossom => Blossom, Tree.Citrus => new Color("ed9f29"), _ => new Color("25966b") };
            for (int i=0; i<6; i++)
            {
                float a=i*2.4f + seed%17;
                float y=.53f+i*.066f;
                var end = i==5 ? tip+Vector3.Up*.073f : tip*y + P(MathF.Sin(a)*.27f, .108f, MathF.Cos(a)*.27f);
                var joint = end*.64f + Vector3.Up*.055f;
                art.Tube(knot,joint,.03f,.024f,Bark,5);
                art.Tube(joint,end,.025f,.013f,Bark,5);
                var pigment = tint.Lerp(tree == Tree.Bay ? Fern : new Color("ffb868"),rng.Range(0,.47f));
                Crown(art,end,P(.255f,.196f,.228f),pigment,rng.Next());
                Crown(art,end+P(.13f,.05f,.112f),P(.134f,.108f,.125f),pigment,rng.Next());
            }
        }
    }

    static void Shrub(Sculptor art, Vector3 at, float size, uint seed)
    {
        Plant(art, at, size, size * 1.12f, seed, null, false);
    }

    static void GrowShrub(Sculptor art, uint seed)
    {
        var rng = new SeedRandom(seed);
        var tint = Leaf.Lerp(Fern, rng.Range(.05f,.92f));
        Crown(art,Vector3.Up*.47f, P(.84f,.65f,.78f),tint,seed);
        for(int i=0;i<5;i++)
            Frond(art,Vector3.Up*.24f, i*2.4f+seed%8,rng.Range(.71f,1.13f),.18f,rng.Range(.58f,1.31f),Leaves(tint.Lightened(.13f)));
        if (seed%3!=0)
        {
            var bloom = seed%2==0 ? new Color("ff5374") : new Color("ffbd35");
            for (int i=0;i<7;i++)
            {
                float angle = i*2.4f;
                var p = P(.58f*Mathf.Cos(angle),rng.Range(.8f,1.23f),.56f*Mathf.Sin(angle));
                art.Ellipsoid(p,Vector3.One*.19f,bloom,5,3);
                art.Ellipsoid(p+Vector3.Up*.123f,Vector3.One*.115f,Linen,4,3);
            }
        }
    }
}
