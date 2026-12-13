using Godot;
using BoatsNBeasts.Core;
using static System.MathF;

namespace BoatsNBeasts;

public partial class SeaChoir
{
    void Sing(Enemy e, float t, float charge, float release)
    {
        float fury = e.Health < .33f * e.MaxHealth ? 1 : e.Health < .67f * e.MaxHealth ? .5f : 0;
        float swell = charge + .57f * release;
        body.Rotation = new(0,0,.038f * Sin(t * 1.7f));
        var face = parts[3];
        face.Position = new(0, 1.11f + .063f * Sin(t * 2) + .18f * charge - .08f * release, 0);
        face.Rotation = new(.7f - .17f * charge + .08f * release, PI - Rotation.Y + .42f * Sin(Rotation.Y),
            .09f * Sin(t * 1.4f));
        var halo = parts[4];
        halo.Rotation = new(0, 0, t * .17f + .65f * swell);
        halo.Scale = Vector3.One * (.88f + fury * .08f + .22f * charge);
        for (int i = 0; i < 2; i++)
        {
            float s = i * 2 - 1;
            var pipes = parts[1 + i];
            pipes.Position = new(s * (.15f + .09f * charge), -.23f + .06f * Cos(t * 1.6f + s) + .32f * swell,0);
            pipes.Rotation = new(.13f + .09f * Sin(t + s),0,-s * (.12f + .22f * release));
            var cheek = parts[5 + i];
            cheek.Position = new(s * (.022f + .036f * fury + .12f * charge), .028f * Sin(t * 2 + i * PI),0);
            cheek.Rotation = new(0, s * -.31f * charge, s * (.08f * fury + .13f * swell));
        }
    }

    static void Vesper(ActorGeometry b, int _)
    {
        b.Loft([Rim(-.23f,.57f), Rim(.079f,.86f), Rim(.146f,.745f), Rim(.31f,.684f),
            Rim(.52f,.443f), Rim(.62f,.34f), Rim(.73f,.178f)],
            [Ink, Gilt, Silk, Ink, Wine, Gilt]);
        for (int i = 0; i < 12; i++)
        {
            float a = i * Tau / 12;
            Vector3 P(float x, float y, float z) => new(x * Cos(a) + z * Sin(a), y, z * Cos(a) - x * Sin(a));
            var peak = P(0,.614f,.502f);
            var left = P(-.161f,.027f,.716f);
            var right = P(.161f,.027f,.716f);
            var crest = P(0,.213f,.79f);
            b.Polygon([left,peak,crest], i % 3 == 0 ? Wine : Silk, P(0,1,1));
            b.Polygon([crest,peak,right], Ink, P(0,1,1));
            b.Tube([left,peak,right],[.029f,.02f,.029f], Gilt, 5);
            b.Crystal(P(0,.268f,.763f),new(.048f,.154f,.048f),Coral);
            if (i % 3 != 0) Pipe(b, P(0,-.13f,.72f),P(0,.19f,.932f),.094f,Ink);
        }
    }

    static void Organ(ActorGeometry b, int s)
    {
        Vector3 P(float x, float y, float z) => new(x * s,y,z);
        for (int i = -2; i <= 2; i++)
        {
            float h = 1.44f - .18f * Abs(i) - (i < 0 ? .116f : 0);
            float x = .914f - i * i * .048f;
            var foot = P(.436f,.023f,i * .192f);
            var shoulder = P(x * .83f,.523f,i * .241f);
            var tip = P(x,h,i * .276f);
            b.Tube([foot,shoulder], [.134f,.102f], Ink, 8);
            Pipe(b, shoulder,tip,.147f, i % 2 == 0 ? Ivory : Wine);
            b.Tube([shoulder,shoulder.Lerp(tip,.1f)], .135f,Gilt,8);
            if (i % 2 == 0) continue;
            b.Tube([shoulder, P(1.03f,.67f,.269f * i),P(1.24f,.378f,.396f * i),P(1.49f,.265f,.596f * i)],
                [.066f,.123f,.08f,.004f],Wine,5);
        }
    }

    static void Lens(ActorGeometry b, int _)
    {
        b.Sphere(new(0,0,0),new(.536f,.612f,.27f),Ink);
        b.Sphere(new(0,0,-.22f),new(.303f,.344f,.129f),Coral);
        b.Crystal(new(0,0,-.35f),new(.119f,.318f,.038f), Honey);
        b.Crystal(new(0,0,-.375f),new(.045f,.183f,.032f), Ink);
    }

    static void Halo(ActorGeometry b, int _)
    {
        for (int i = 0; i < 24; i++)
        {
            float a = i * Tau / 24;
            Vector3 P(float r, float offset) => new(r * Sin(a + offset), r * Cos(a + offset), .089f);
            if (i % 6 != 2)
                b.Tube([P(.729f,-.14f),P(.729f,.14f)],.028f,Honey,6);
            b.Tube([P(.814f,-.135f),P(.814f,.135f)],.017f,Gilt,5);
            float ray = i % 6 == 0 ? 1.21f : i % 2 == 0 ? 1.051f : .96f;
            b.Polygon([P(.783f,0),P(.888f,-.079f),P(ray,0),P(.888f,.079f)],
                i % 2 == 0 ? Gilt : Coral,Vector3.Forward);
            if (i % 6 == 0) b.Tube([P(.79f,0),P(ray,0)],[.026f,.002f], Honey,5);
        }
    }

    static void Mask(ActorGeometry b, int s)
    {
        Vector3 P(float x, float y, float z) => new(s*x,y,-z);
        var crown = P(.071f,.656f,.181f);
        var temple = P(.471f,.408f,.114f);
        var cheek = P(.494f,-.132f,.151f);
        var tip = P(.073f,-.674f,.263f);
        var brow = P(.125f,.174f,.341f);
        var fold = P(.34f,.061f,.275f);
        var lower = P(.173f,-.164f,.321f);
        var split = P(.066f,-.313f,.315f);
        b.Polygon([brow,crown,temple,fold],Ivory,Vector3.Forward);
        b.Polygon([temple,fold,cheek],Shade,Vector3.Forward);
        b.Polygon([cheek,fold,lower],Ivory,Vector3.Forward);
        b.Polygon([lower,split,tip,cheek],Ivory,Vector3.Forward);
        b.Tube([crown,brow,fold],[.018f,.03f,.01f],Gilt,6);
        b.Tube([fold,lower,split,tip],[.015f,.028f,.016f,.006f],Gilt,6);
        b.Tube([temple,cheek,tip],[.022f,.024f,.011f],Gilt,6);
        b.Tube([P(.179f,.462f,.201f),P(.287f,.596f,.142f),P(.401f,.778f,.072f)],
            [.076f,.113f,.001f],Ivory,5);
        b.Polygon([P(.154f,.271f,.33f),P(.294f,.36f,.24f),P(.273f,.508f,.197f)],
            Gilt,Vector3.Forward);
        b.Crystal(P(.451f,-.347f,.193f),new(.075f,.167f,.059f),Shade);
        b.Crystal(P(.365f,-.521f,.185f),new(.033f,.096f,.041f),Gilt);
    }
}
