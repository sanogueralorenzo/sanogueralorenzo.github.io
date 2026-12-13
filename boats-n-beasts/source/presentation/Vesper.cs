using Godot;
using BoatsNBeasts.Core;
using static Godot.Mathf;

namespace BoatsNBeasts;

public static partial class ShoreChoir
{
    static readonly Color Vermilion = new("df353c"), Cinder = new("9b2139");

    static Action<Enemy, float> Vesper(Rig rig)
    {
        var body = rig.Part("Vesper", b =>
        {
            b.Sphere(Vector3.Zero, new(.552f, .688f, .477f), Ink);
            b.Sphere(new(0, -.089f, -.365f), new(.393f, .469f, .23f), Eclipse);
            for (int i = 0; i < 7; i++)
            {
                float x = (i - 3) * .105f;
                float h = .51f + .29f * Cos(4 * x);
                b.Tube([new(x, .09f, .152f), new(x, h, .15f)], .057f, Plum);
                b.Tube([new(x, h - .061f, .152f), new(x, h, .15f)], .066f, Gilt);
                b.Sphere(new(x, h, .15f), new(.043f, .014f, .043f), Eclipse);
            }
            foreach (int side in new[] { -1, 1 })
            {
                b.Tube([new(.052f * side, .112f, -.504f), new(.184f * side, .174f, -.475f), new(.428f * side, .269f, -.315f)],
                    [.038f, .101f, .009f], Coral);
                b.Crystal(new(.196f * side, .164f, -.568f), new(.023f, .072f, .024f), Honey);
                b.Tube([new(.333f * side, .076f, -.436f), new(.31f * side, -.182f, -.461f), new(.104f * side, -.491f, -.39f)],
                    [.032f, .016f, .002f], Vermilion);
            }
        });
        var voice = rig.Part("Voice", b =>
        {
            b.Crystal(Vector3.Zero, new(.109f, .245f, .058f), Coral);
            b.Crystal(new(0, .033f, -.035f), new(.053f, .136f, .035f), Honey);
            Arc(b, new(0, .03f, 0), .137f, Pi, 2 * Pi, .012f, Gilt);
        }, body);
        var halo = rig.Part("Aureole", Aureole, body);
        var eclipse = rig.Part("Red sun", b =>
        {
            Arc(b, Vector3.Zero, .887f, 0, Tau, .056f, Coral);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Tau / 12;
                b.Tube([new(.965f * Cos(a), .965f * Sin(a), 0), new(1.26f * Cos(a), 1.26f * Sin(a), 0)], [.056f, .001f], Vermilion);
            }
        }, body);
        var sea = new Color("38dacc38");
        var song = rig.Part("Mara’s song", b => Arc(b,Vector3.Zero,1.02f,0,Tau,.04f,sea));
        ((MeshInstance3D)song).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var notes = new Node3D[4];
        for (int i=0;i<notes.Length;i++)
        {
            float angle = (i+.5f)*Pi/notes.Length;
            notes[i] = rig.Part("Mara’s note", b =>
            {
                b.Sphere(Vector3.Zero,new(.115f,.087f,.065f),new("affff038"));
                b.Tube([new(.08f,0,0),new(.08f,.32f,0),new(.24f,.213f,0)], [.024f,.04f,.01f],sea);
            },song);
            ((MeshInstance3D)notes[i]).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            notes[i].Position = new Vector3(Cos(angle),Sin(angle),0)*1.31f;
        }
        var face = new Node3D[2];
        var drapes = new Node3D[5];
        var hands = new Node3D[6];
        for (int i = 0; i < face.Length; i++)
            face[i] = rig.Part("Half mask", HalfMask, body);
        for (int i = 0; i < drapes.Length; i++)
            drapes[i] = rig.Part("Shroud", Shroud, body);
        for (int i = 0; i < hands.Length; i++)
            hands[i] = rig.Part("Offering", b => Hand(b, true));
        return (e, t) =>
        {
            int phase = e.Health <= e.MaxHealth * Shore.LastVerse ? 2 : e.Health <= e.MaxHealth * Shore.SecondVerse ? 1 : 0;
            float call = SmoothStep(0, .82f, e.Windup);
            float release = Max(rig.Beat, e.Recovery * e.Recovery);
            float hush = rig.Hush;
            float drift = Sin(t * 2.3f);
            body.Position = new(0, 1.092f + .068f * drift + .207f * call - .264f * release - .23f*hush, .195f * call - .244f * release + .61f * Max(0,-e.Direction.Y));
            body.Rotation = new(.426f + .14f * call - .287f * release - .44f*hush, Pi - rig.Rotation.Y + .51f * e.Direction.X + .067f * Sin(t * 1.67f), .069f * Sin(t * 1.43f));
            halo.Position = new(0, .169f, .358f);
            halo.Rotation = new(.121f, 0, t * (.15f + .088f * phase) + .22f * call);
            song.Visible = hush > 0;
            if (song.Visible)
            {
                song.Position = body.Position + Vector3.Up*.52f;
                song.Rotation = new(-Asin(NativeStage3D.Foreshortening),-rig.Rotation.Y,0);
                song.Scale = Vector3.One*(.72f+.28f*hush);
                float left = notes.Length*e.AttackClock/Shore.SilenceDuration;
                for (int i=0;i<notes.Length;i++)
                {
                    var note = notes[notes.Length-1-i];
                    note.Visible = left>i;
                    if (note.Visible) note.Scale = Vector3.One*SmoothStep(0,.23f,left-i);
                }
            }
            eclipse.Visible = phase == 2 && hush < .5f;
            eclipse.Position = halo.Position - Vector3.Back * .084f;
            eclipse.Rotation = new(.12f, 0, -t * .38f);
            voice.Visible = hush < .5f;
            voice.Position = new(0, -.213f, -.6f);
            voice.Scale = new(1 + .82f * call, .61f + .94f * call + .23f * phase - .39f * release + .14f * Sin(5 * t), 1);
            for (int i = 0; i < face.Length; i++)
            {
                int side = 2 * i - 1;
                float split = .019f + .04f * call + (phase > i ? .138f + .035f * drift : 0);
                face[i].Position = new(side * split, -.29f * split, -.01f);
                face[i].Scale = new(side, 1, 1);
                face[i].Rotation = new(0, -side * split * .33f, -side * split * 1.27f);
            }
            for (int i = 0; i < drapes.Length; i++)
            {
                int side = i - 2;
                drapes[i].Position = new(side * .204f, -.365f, -.142f);
                drapes[i].Rotation = new(-.035f + .18f * Sin(t * 4 + i), .18f * side, .211f * side + .206f * Sin(3 * t + i));
                drapes[i].Scale = new(1, 1 - .071f * Abs(side), 1);
            }
            for (int i = 0; i < hands.Length; i++)
            {
                var hand = hands[i];
                hand.Visible = i < 2 + phase * 2;
                if (!hand.Visible) continue;
                int side = 2 * (i % 2) - 1;
                float angle = (i / 2 - 1) * .92f + .31f * Sin(t * 1.94f + i * .58f) + .36f * call;
                float orbit = 1.279f + .122f * Cos(t * 2.31f + i) + .274f * call - .459f * release;
                float reach = Max(.712f, Cos(angle));
                hand.Position = new(orbit * side * reach, 1.06f + Sin(angle) * .891f + .37f * call - .395f * release,
                    -.476f + .289f * Sin(t * 1.46f + i) - .715f * release);
                hand.Rotation = new(.36f + .163f * Sin(t * 3 + i) - 1.79f * release, side * .338f, side * (.26f + .61f * angle - .57f * call));
                if (hush > 0)
                {
                    var rest = i<2 ? new Vector3(.26f*side,.71f,-.74f) : new Vector3(side*(.93f+.32f*(i/2)),.27f+.21f*(i/2),-.54f+.42f*(i/2));
                    var turn = i<2 ? new Vector3(.1f,side*.32f,side*.66f) : new Vector3(-1.24f,side*.5f,side*.48f);
                    hand.Position = hand.Position.Lerp(rest,hush);
                    hand.Rotation = hand.Rotation.Lerp(turn,hush);
                }
                hand.Scale = new Vector3(side, 1, 1) * (i < 2 ? 1.85f : 1.45f);
            }
        };
    }

    static void Aureole(ActorGeometry b)
    {
        Arc(b, Vector3.Zero, .84f, 0, Tau, .033f, Bronze);
        Arc(b, Vector3.Zero, .961f, 0, Tau, .022f, Gilt);
        for (int i = 0; i < 24; i++)
        {
            float a = Tau * i / 24;
            Vector3 P(float r, float d = 0, float z = 0) => new(r * Cos(a + d), r * Sin(a + d), z);
            float length = i % 3 == 0 ? 1.335f : i % 2 == 0 ? 1.155f : 1.046f;
            b.Polygon([P(.817f), P(.943f, -.093f), P(length), P(.932f, 0, -.066f)], Gilt, Vector3.Forward);
            b.Polygon([P(.817f), P(.943f, .093f), P(length), P(.932f, 0, -.066f)], Bronze, Vector3.Forward);
            b.Sphere(P(.926f, 0, -.068f), Vector3.One * .03f, Honey, 6, 4);
            if (i % 3 == 0) b.Sphere(P(length), Vector3.One * .034f, Coral, 7, 5);
        }
    }

    static void HalfMask(ActorGeometry b)
    {
        Vector3 nose = new(.009f, .008f, -.682f), brow = new(.07f, .235f, -.593f);
        Vector3 temple = new(.51f, .331f, -.328f), crest = new(.096f, .625f, -.322f);
        Vector3 split = new(.234f, .456f, -.50f);
        Vector3 jaw = new(.168f, -.619f, -.364f), cheek = new(.419f, -.209f, -.424f);
        Vector3 edge = new(.53f, .114f, -.283f), chin = new(.111f, -.263f, -.622f);
        var n = new Vector3(.38f, .21f, -1);
        b.Polygon([nose, brow, new(.017f, .421f, -.499f)], Ivory, n);
        b.Polygon([brow, temple, split], Ivory, n);
        b.Polygon([brow, split, crest, new(.017f, .421f, -.499f)], Ash, n);
        b.Polygon([crest, split, temple, new(.335f, .772f, -.163f)], Ivory, n);
        b.Polygon([temple, edge, new(.594f, .607f, -.131f)], Gilt, n);
        b.Polygon([nose, new(.119f, .029f, -.63f), chin], Gilt, n);
        b.Polygon([new(.119f, .029f, -.63f), edge, cheek, chin], Ivory, n);
        b.Polygon([jaw, cheek, chin], Ash, n);
        b.Polygon([edge, cheek, new(.588f, -.157f, -.238f)], Gilt, n);
        b.Tube([brow, temple, new(.58f, .557f, -.14f)], [.033f, .045f, .003f], Gilt, 6);
        b.Tube([brow, split, crest], .013f, Gilt, 5);
        b.Tube([new(.157f, .038f, -.617f), new(.253f, -.13f, -.561f), new(.209f, -.176f, -.551f), jaw], .014f, Bronze, 5);
        b.Tube([nose, chin, jaw], [.014f, .024f, .008f], Gilt, 5);
        b.Tube([new(.413f, -.204f, -.416f), new(.413f, -.51f, -.416f)], .009f, Gilt, 5);
        b.Crystal(new(.413f, -.503f, -.416f), new(.046f, .118f, .049f), Coral);
        for (int i = 0; i < 3; i++)
        {
            var foot = new Vector3(.182f + .113f * i, .397f + .022f * i, -.558f + .08f * i);
            var arch = foot + new Vector3(.029f, .278f - .034f * i, .139f);
            b.Tube([foot, arch], [.053f, .003f], Gilt, 5);
            b.Tube([foot + Vector3.Forward * .04f, arch + Vector3.Forward * .01f], [.028f, .001f], Plum, 5);
        }
    }

    static void Shroud(ActorGeometry b)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 P(int j, float s) => new(.136f * s * (1 - j * .059f) + .046f * Sin(j * .971f),
                -j * .095f + .036f * s, .195f * j * .21f + .069f * Sin(j * .7f) + s * s * .081f);
            b.Polygon([P(i, -1), P(i, 0), P(i + 1, 0), P(i + 1, -1)], Cinder, Vector3.Forward);
            b.Polygon([P(i, 1), P(i, 0), P(i + 1, 0), P(i + 1, 1)], Plum, Vector3.Forward);
            b.Tube([P(i, -1), P(i + 1, -1)], .011f, Gilt, 5);
        }
        b.Crystal(new(.045f, -.772f, .301f), new(.036f, .105f, .023f), Gilt);
    }
}
