using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    enum Isle { Orchard, Village, Wreck, Crown }

    public static Node3D Landing(Place landing, uint seed)
    {
        var place = (Isle)landing.Style;
        int island = place switch { Isle.Orchard => 0, Isle.Crown => 2, _ => 1 };
        var coast = landing.Shape!;
        var art = new Sculptor(DefaultLandmarkSizes);
        var rng = new SeedRandom(seed ^ ((uint)place + 1) * 72937);
        LandingFloor(art, place, coast, ref rng);
        IslandGarden(art, place, coast, ref rng);
        switch (place)
        {
            case Isle.Orchard: BlossomHill(art); break;
            case Isle.Village: FishingVillage(art); break;
            case Isle.Wreck: LostGalleon(art); break;
            case Isle.Crown: CrownGate(art); break;
        }
        foreach (var (position, radius) in Shore.Obstacles(island))
            Outcrop(art, place, NativeStage3D.Point(position, Plateau), radius * .01f, ref rng);
        float depth = Itinerary.Terrain[landing.Style].Peak * .01f;
        art.Transform = new Transform3D(Basis.Identity,Vector3.Down*depth);
        for (int i=0;i<coast.Shore.Length;i++)
        {
            var u = NativeStage3D.Point(coast.Shore[i]);
            var v = NativeStage3D.Point(coast.Shore[(i+1)%coast.Shore.Length]);
            Bluff(art,u,v,depth+.027f,Stone,i/4);
        }
        art.Transform = Transform3D.Identity;
        SummitCliffs(art, place, coast, depth, ref rng);
        return BellStand(art, place);
    }

    static Vector3 Around(float angle, float radius, float height = Plateau) =>
        P(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);

    static void LandingFloor(Sculptor art, Isle place, IslandShape coast, ref SeedRandom rng)
    {
        Color turf = place switch
        {
            Isle.Orchard => new("94b849"), Isle.Village => new("63b091"),
            Isle.Wreck => new("b0826c"), _ => new("526577")
        };
        Color track = place switch
        {
            Isle.Wreck => new("dfb57d"), Isle.Crown => new("99848b"), _ => new("e3b87c")
        };
        Color stone = place == Isle.Crown ? new("918782") : new("edd39e");
        Color moss = place switch
        {
            Isle.Orchard or Isle.Village => new("226557"), Isle.Wreck => new("684453"), _ => new("2d3449")
        };
        float phase = rng.Range(0, Mathf.Tau);
        var entry = Itinerary.Terrain[(int)place].Summit.End;
        float Path(float z) => place switch
        {
            Isle.Crown => 0,
            Isle.Orchard when z>0 => z*entry.X/entry.Y*Mathf.SmoothStep(0,2.6f,z),
            _ => .44f * Mathf.Sin(z*1.36f) + .18f * Mathf.Sin(z*2.48f)
        };
        Color Grass(Vector3 p)
        {
            float d = Mathf.Abs(p.X - Path(p.Z));
            float grain = .39f * Mathf.Sin(p.X * 3.5f + p.Z * 4.3f) + .27f * Mathf.Cos(p.X * 7 + p.Z + phase) + .34f * Mathf.Sin(p.Z * 2.1f - p.X * 2.5f);
            float open = 1-Mathf.SmoothStep(3.03f, 5.68f, p.Length() + .61f * grain);
            float road = (1 - Mathf.SmoothStep(.31f, 1.32f, d + grain * .43f)) * Mathf.SmoothStep(-4.8f,-3.3f,p.Z);
            float light = .47f+.21f*Mathf.Sin(4.3f*p.X+2.7f*p.Z+phase)+.28f*Mathf.Cos(1.3f*p.X-2.7f*p.Z+grain);
            return moss.Lerp(turf, .23f+.65f*open).Lerp(track, road*.79f).Lightened(.21f*light + .103f*grain);
        }
        void Band(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            art.Triangle(a,b,c,ca,cb,cc,Vector3.Up,Vector3.Up,Vector3.Up);
            art.Triangle(a,c,d,ca,cc,cd,Vector3.Up,Vector3.Up,Vector3.Up);
        }
        using var reef = new SurfaceTool();
        reef.Begin(Mesh.PrimitiveType.Triangles);
        reef.SetMaterial(DioramaSurface.Water);
        void Water(Vector3 point, float angle, float distance)
        {
            float reach = distance * (1.71f + .54f * Mathf.Sin(3 * angle + phase) + .42f * Mathf.Cos(5 * angle) + .19f * Mathf.Sin(11 * angle));
            reef.SetUV(new(distance, reach));
            reef.SetNormal(Vector3.Up);
            point += Around(angle, reach, 0);
            reef.AddVertex(point with { Y = .013f - .011f * distance - Itinerary.Terrain[(int)place].Peak*.01f });
        }
        const int sides = IslandShape.Sides, steps = 18;
        Vector3 Rim(float a) => NativeStage3D.Point(coast.Point(a), .019f);
        float Turf(float a) => 5.36f + .58f * (Rim(a).Length() - 5.53f);
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.Tau / sides, b = (i + 1) * Mathf.Tau / sides;
            float turfA = Turf(a), turfB = Turf(b);
            var p = Around(a, 0); var q = p;
            var first = Grass(p); var second = first;
            for (int j = 1; j <= steps; j++)
            {
                var r = Around(a, j * turfA / steps);
                var s = Around(b, j * turfB / steps);
                var left = Grass(r); var right = Grass(s);
                Band(p,q,s,r,first,second,right,left);
                p = r; q = s; first = left; second = right;
            }
            var u = Rim(a); var v = Rim(b);
            var inner = p.Lerp(u,.4f) with { Y = .165f };
            var outer = q.Lerp(v,.4f) with { Y = .165f };
            Band(p,q,outer,inner,first,second,track,track);
            Band(inner,outer,v,u,track,track,Sand,Sand);
            Water(u,a,0); Water(v,b,0); Water(v,b,1);
            Water(u,a,0); Water(v,b,1); Water(u,a,1);
        }
        art.Reef = reef.Commit();
        for (int i = 0; i < 720; ++i)
        {
            var p = Around(rng.Range(0,Mathf.Tau), 5.39f * Mathf.Sqrt(rng.Unit()), Plateau+.002f);
            var blade = Around(rng.Range(-.4f,.4f),rng.Range(.028f,.136f),0);
            var pigment = Grass(p).Lerp(i%3 == 0 ? Nightwood : Linen, rng.Range(.04f,.25f));
            var across = blade.Cross(Vector3.Up);
            art.Face(p-blade,p+blade,p+across*.4f,pigment);
            art.Face(p+across*.61f,p+blade+across*.62f,p+across*.83f,pigment);
            if (p.Length() < 3.49f || i%2 == 0 || Mathf.Abs(p.X) < .89f || place == Isle.Crown) continue;
            for (int j = -1; j <= 1; ++j)
            {
                var basePoint = p + Vector3.Right * j * .045f;
                var tip = basePoint + P(.04f*j, rng.Range(.048f,.155f),-.021f);
                art.Face(basePoint-Vector3.Right*.019f,basePoint+Vector3.Right*.019f,tip,Leaves(pigment.Lightened(.13f)));
            }
        }
        if (place == Isle.Wreck)
        {
            Flotsam(art,ref rng);
            return;
        }
        if (place == Isle.Crown) Mosaic(art, ref rng);
        for (int i = 0; i < 23; ++i)
        {
            float z = 4.67f - .344f*i;
            if (Mathf.Abs(z) < (place == Isle.Crown ? 3.6f : 1.43f)) continue;
            float x = Path(z);
            if (place==Isle.Orchard && z>entry.Y*.01f) continue;
            for (int j = -1; j <= 1; j++)
            {
                if (j != 0 && rng.Unit()<.41f) continue;
                var p = P(x+j*.364f+rng.Range(-.07f,.07f),Plateau-.013f,z+rng.Range(-.066f,.066f));
                art.Boulder(p,P(rng.Range(.28f,.47f),.069f,rng.Range(.18f,.40f)),stone.Darkened(rng.Range(0,.21f)),rng.Next());
            }
        }
        CompassInlay(art, place, stone);
    }

    static void Flotsam(Sculptor art, ref SeedRandom rng)
    {
        for (int i = 0; i < 41; ++i)
        {
            float z = 4.7f - i * .208f;
            float x = Mathf.Sin(z*1.36f)*.44f + rng.Range(-.23f,.23f);
            float reach = rng.Range(.43f,1.11f);
            var a = P(x,.204f+i%3*.004f,z);
            var d = Around(rng.Range(-.101f,.101f),reach,0);
            var side = d.Cross(Vector3.Up).Normalized()*.09f;
            if (i%5 != 1)
            {
                var planks = Plank.Lerp(Nightwood,rng.Range(.03f,.34f)).Lerp(Sand,.16f);
                art.Quad(a-d-side,a-d+side,a+d+side,a+d-side,planks,Vector3.Up);
                a.Y += .002f;
                art.Face(a-d+side,a-d+rng.Range(.16f,.73f)*d,a+d+side,planks.Darkened(.18f));
                art.Face(a-d-side,a+d-side,a+d-side*.66f,planks.Lightened(.24f));
            }
            var timber = Around(rng.Range(0,Mathf.Tau),rng.Range(3.1f,5.01f),Plateau);
            var end = Around(rng.Range(-.38f,.41f),rng.Range(.12f,.46f),0);
            art.Tube(timber-end,timber+end,.064f,.022f,Plank,4);
        }
    }

    static void Mosaic(Sculptor art, ref SeedRandom rng)
    {
        for (int ring = 0; ring < 6; ++ring)
        {
            int sides = 28 + 6*ring;
            for (int i = 0; i < sides; ++i)
            {
                float a = (i+ring*.41f)*Mathf.Tau/sides;
                float b = a + .945f*Mathf.Tau/sides;
                float r = 2.425f + .49f * ring;
                if (rng.Unit()<.075f) continue;
                var rock = Stone.Lerp(new("9d8b91"),rng.Range(.02f,.39f));
                Vector3 Tile(float angle, float radius, float y = .204f) => Around(angle,radius,y);
                art.Quad(Tile(a,r),Tile(b,r),Tile(b,r+.466f),Tile(a,r+.466f),rock,Vector3.Up);
                if (ring is 0 or 5)
                    art.Quad(Tile(a,r+.369f,.206f),Tile(b,r+.369f,.206f),Tile(b,r+.401f,.206f),Tile(a,r+.401f,.206f),Brass,Vector3.Up);
            }
        }
    }

    static void CompassInlay(Sculptor art, Isle place, Color stone)
    {
        bool crown = place == Isle.Crown;
        float size = crown ? 2.25f : .93f;
        Vector3 At(float angle, float r) => Around(angle, r*size, Plateau+.005f);
        Color shell = crown ? new("dfae68") : stone;
        Color edge = crown ? new("423d57") : new("bc995f");
        for (int i = 0; i < 64; i++)
        {
            float a = i * Mathf.Tau / 64, b = a + Mathf.Tau / 64;
            if (!crown && i%8 != 0 && i%13 is 2 or 3 or 7) continue;
            art.Quad(At(a,.16f),At(b,.16f),At(b,.974f),At(a,.974f),stone.Darkened(.23f+i%5*.013f),Vector3.Up);
            art.Quad(At(a,.974f),At(b,.974f),At(b,.991f),At(a,.991f),edge,Vector3.Up);
            if (i%8 != 0)
            {
                if (!crown && i%5 < 2) continue;
                art.Quad(At(a,1),At(b,1),At(b,1.06f),At(a,1.06f),shell,Vector3.Up);
                continue;
            }
            float length = i%16 == 0 ? .94f : .61f;
            var tip = At(a,length)+Vector3.Up*.003f;
            var heart = At(a,.15f)+Vector3.Up*.003f;
            art.Face(heart,tip,At(a+.38f,.29f)+Vector3.Up*.003f,shell);
            art.Face(heart,At(a-.38f,.29f)+Vector3.Up*.003f,tip,edge);
        }
        art.Tube(P(0,Plateau,0),P(0,Plateau+.014f,0),size*.17f,size*.17f,edge,16);
        art.Tube(P(0,Plateau,0),P(0,Plateau+.019f,0),size*.117f,size*.117f,shell,12);
    }
}
