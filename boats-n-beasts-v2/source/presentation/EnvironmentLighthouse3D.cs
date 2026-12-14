using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    private const float LighthouseFootprint = .86f;
    private static ArrayMesh? lighthouseMesh;

    private readonly record struct LighthouseSite(Vector2 Center, Vector2 Seaward, float Scale, bool Cove);

    private static IslandScenery? PlaceLighthouse(Sculptor art, float radius, uint seed)
    {
        var rng = new SeedRandom(seed ^ 0x6841u);
        if (FindLighthouseSite(art, radius, ref rng) is not { } site) return null;

        var facing = new Basis(Vector3.Up, Mathf.Clamp(Mathf.Atan2(site.Seaward.X, site.Seaward.Y), -.65f, .65f));
        var placement = new Transform3D(facing.Scaled(Vector3.One * site.Scale), P(site.Center.X, .205f, site.Center.Y));
        art.Append(lighthouseMesh ??= BuildLighthouse(), placement);
        art.Lights.Add((placement * P(0,2.72f,0),site.Scale*1.32f,true));
        art.Landmarks.Add((site.Center, LighthouseFootprint * site.Scale));
        LighthouseGrounds(art, site, radius, ref rng);
        CoastalSites(art, radius, seed, LandmarkKind.Lighthouse);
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
            TreeAt(art, P(at.X, .19f, at.Y), radius * rng.Range(.48f, .71f), rng.Next(), worldSpace: true);
        }

        var rock = grove + inland * spacing * .70f;
        Rock(art, P(rock.X, .19f, rock.Y), new Vector3(.36f, .18f, .29f) * radius, rng.Next(), worldSpace: true);
        for (int i=0;i<12;i++)
        {
            float a = i*2.4f;
            var q = Vector2.FromAngle(a) * radius * (.52f + .12f*Mathf.Sin(i));
            if (LandmarkRoom(art,q)<.22f || q.DistanceTo(tower)<baseRadius+.32f) continue;
            var point=P(q.X,.15f,q.Y);
            if (q.Y<.22f)
            {
                Rock(art,point,P(.84f,.79f,.84f),rng.Next(),true,true);
                TreeAt(art,point+Vector3.Up*.35f,rng.Range(1.45f,2.36f),rng.Next(),true, i%3==0?Tree.Blossom:Tree.Cypress);
            }
            else TreeAt(art,point,1.12f,rng.Next(),true,Tree.Bay);
        }
        var saved = art.BeginWorldProp();
        var trail = -tower.Normalized();
        Vector3 last=default;
        for(int i=0;i<18;i++)
        {
            var step=tower+trail*(baseRadius+.12f+.22f*i)+trail.Orthogonal()*.26f*MathF.Sin(i*.43f);
            float room = LandmarkRoom(art,step);
            if(room < .22f) break;
            var p=P(step.X,.20f,step.Y);
            art.Boulder(p,P(.39f,.05f,.30f),Pale,rng.Next());
            if(room > .65f && i > 10) last=p;
        }
        if(last!=default)
        {
            House(art,last,.46f,.4f,true);
            art.Landmarks.Add((new(last.X,last.Z),.60f));
            art.Lights.Add((last+P(.12f,.57f,.46f),.67f,false));
        }
        art.EndProp(saved);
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
        b.Loft([Rim(.86f,0),Rim(.79f,.31f),Rim(.63f,.37f),Rim(.55f,1.57f),Rim(.51f,2.17f)],
            [Stone,Brass,Linen,Linen]);
        for(int i=0;i<8;i++)
        {
            var dir=P(Mathf.Sin(i*Mathf.Pi/4),0,Mathf.Cos(i*Mathf.Pi/4));
            b.Tube([dir*.65f+Vector3.Up*.25f,dir*.52f+Vector3.Up*2.2f],.069f,Jade,6);
            if (i is 1 or 7)
            {
                b.Sphere(dir*.58f+Vector3.Up*1.33f,P(.14f,.23f,.14f),Nightwood);
                b.Sphere(dir*.65f+Vector3.Up*1.33f,P(.099f,.185f,.099f),Lamp);
            }
            b.Tube([dir*.54f+Vector3.Up*2.29f,dir*.54f+Vector3.Up*3.13f],.04f,Nightwood,6);
        }
        b.ClosedTube(Rim(.66f,.5f),.055f,Coral,6);
        b.Loft([Rim(.56f,1.83f),Rim(.92f,2.01f),Rim(.92f,2.10f),Rim(.58f,2.28f),Rim(.61f,2.38f)],
            [Nightwood,Brass,Jade,Nightwood]);
        b.Polygon(Rim(.61f,2.38f),Brass,Vector3.Up);
        b.Sphere(P(0,2.72f,0),P(.43f,.45f,.43f),Lamp);
        b.ClosedTube(Rim(.54f,2.69f),.026f,Brass,5);
        b.Loft([Rim(.60f,3.03f),Rim(.86f,3.12f),Rim(.85f,3.21f),Rim(.57f,3.32f),Rim(.35f,3.47f),Rim(.15f,3.73f)],
            [Nightwood,Brass,Jade,new Color("218c91"),Jade]);
        b.Tube([P(0,3.66f,0),P(0,4.03f,0)],.082f,Brass,6);
        b.Sphere(P(0,3.82f,0),P(.156f,.17f,.156f),Brass);
        b.Polygon([P(0,4.02f,0),P(.39f,4.11f,.08f),P(.88f,3.99f,.035f),P(.58f,3.92f,.055f),P(.72f,3.8f,.02f),P(0,3.74f,0)],Coral,Vector3.Back);
        Box(b,P(0,.58f,.663f),.32f,.56f,.075f,Nightwood);
        b.Sphere(P(0,.86f,.62f),P(.165f,.16f,.08f),Nightwood);
        return b.Mesh(DioramaSurface.Material);
    }
}
