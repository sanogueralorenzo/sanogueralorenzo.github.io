using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

partial class Shoal : Node3D
{
    static readonly Beast[] Kinds=Enum.GetValues<Beast>();
    readonly MultiMesh[] schools=new MultiMesh[Kinds.Length];
    readonly int[] visible=new int[Kinds.Length];

    public override void _Ready()
    {
        foreach(var kind in Kinds)
        {
            var art=new ActorGeometry();
            switch(kind)
            {
                case Beast.Hammerhead: Hammerhead(art);break;
                case Beast.Crown: Crown(art);break;
                case Beast.Tentacle: Tentacle(art);break;
                case Beast.Kraken: Kraken(art);break;
                case Beast.Shark: Shark(art);break;
                case Beast.Jelly: Jelly(art);break;
                case Beast.Phantom: Phantom(art);break;
                case Beast.Serpent: Serpent(art);break;
            }
            var mesh=schools[(int)kind]=new MultiMesh {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,Mesh=art.Mesh(DioramaSurface.Material),
                InstanceCount=kind is Beast.Kraken or Beast.Tentacle?1:Survival.Capacity,VisibleInstanceCount=0
            };
            var school=new MultiMeshInstance3D { Multimesh=mesh };
            AddChild(school);
            school.SetInstanceShaderParameter("subject",1f);
            if (kind is Beast.Shark or Beast.Hammerhead or Beast.Serpent)
                school.SetInstanceShaderParameter("swimmer",kind==Beast.Serpent ? 2f : 1f);
            if (kind is Beast.Kraken or Beast.Tentacle) school.SetInstanceShaderParameter("kraken",true);
        }
    }

    public void Advance(Survival? hunt)
    {
        Visible=hunt!=null;
        if (hunt==null) return;
        Array.Clear(visible);
        foreach(ref readonly var enemy in hunt.Pack)
        {
            int id=(int)enemy.Kind;
            if (enemy.Breaching)
            {
                float t=enemy.Age-Survival.BreachTime;
                float riseFromSea=Mathf.SmoothStep(-.28f,.08f,t)-Mathf.SmoothStep(Survival.StrikeDuration,Survival.DiveTime,t);
                float tilt=.16f*MathF.Sin(enemy.Phase)+.11f*MathF.Sin(5*t);
                var pose=Basis.FromEuler(new(-.16f,tilt,.05f*MathF.Sin(t*6)));
                schools[id].SetInstanceTransform(visible[id]++,new(pose,NativeStage3D.Point(enemy.At,3.9f*(riseFromSea-1))));
                continue;
            }
            float beat=enemy.Phase+enemy.Age*(enemy.Kind==Beast.Jelly?5:9);
            float bob=MathF.Sin(beat);
            float rise=Mathf.SmoothStep(0,.36f,enemy.Age);
            float scale=.1f+.9f*rise;
            float height=.026f+bob*.023f;
            var stretch=Vector3.One;
            if (enemy.Kind==Beast.Hammerhead)
                stretch.Z=1+.12f*MathF.Sin(beat*.5f);
            if (enemy.Kind is Beast.Jelly or Beast.Crown) stretch=new(1-.09f*bob,1+.18f*bob,1-.09f*bob);
            if (enemy.Winding) height-=.34f*(1-enemy.Age/Survival.WarningTime);
            var yaw=-MathF.Atan2(enemy.Heading.X,-enemy.Heading.Y);
            var basis=Basis.FromEuler(new(bob*.041f,yaw,MathF.Cos(beat)*.086f)).ScaledLocal(stretch*scale);
            schools[id].SetInstanceTransform(visible[id]++,new(basis,NativeStage3D.Point(enemy.At,height)));
        }
        for(int i=0;i<schools.Length;i++) schools[i].VisibleInstanceCount=visible[i];
    }

    static readonly Color Ink=new("261d46"),Ivory=new("ffebbd"),Coral=new("ff4851"),Gold=new("ffae47"),
        Eye=new("ffca5240"),Foam=new("baffff"),Violet=new("7244ad");

    static void Wash(ActorGeometry art,float size)
    {
        for(int s=-1;s<=1;s+=2)
        {
            art.Polygon([new(s*.08f*size,.04f,-.42f*size),new(s*.32f*size,.04f,-.06f*size),
                new(s*.48f*size,.04f,.64f*size),new(s*.26f*size,.04f,.04f*size)],Foam,Vector3.Up);
            art.Polygon([new(s*.38f*size,.04f,.1f*size),new(s*.51f*size,.04f,.46f*size),
                new(s*.59f*size,.04f,.82f*size)],Foam,Vector3.Up);
        }
    }

    static void Shark(ActorGeometry art)
    {
        Wash(art,1);
        art.Sphere(new(0,.05f,-.11f),new(.265f,.172f,.46f),Ivory,8,5);
        art.Sphere(new(0,.117f,-.052f),new(.27f,.18f,.47f),Ink,8,5);
        art.Tube([new(0,.125f,.12f),new(0,.066f,.60f)],[.18f,.053f],Ink,6);
        art.Tube([new(0,.23f,-.11f),new(0,.51f,.142f)],[.134f,.012f],Coral,5);
        art.Tube([new(0,.10f,.49f),new(0,.34f,.74f)],[.087f,.009f],Coral,5);
        for(int s=-1;s<=1;s+=2)
        {
            art.Sphere(new(s*.171f,.188f,-.333f),new(.061f,.048f,.093f),Eye,5,3);
            art.Polygon([new(s*.16f,.143f,-.15f),new(s*.45f,.068f,.23f),new(s*.15f,.08f,.126f)],Violet,Vector3.Up);
            art.Polygon([new(s*.20f,.182f,-.09f),new(s*.247f,.15f,.025f),new(s*.16f,.253f,.087f)],Coral,Vector3.Up);
        }
    }

    static void Jelly(ActorGeometry art)
    {
        Color blush=new("ff8ca740"),pink=new("ff4289");
        for(int i=0;i<8;i++)
        {
            float angle=i*Mathf.Tau/8;
            var dir=new Vector3(MathF.Cos(angle),0,MathF.Sin(angle));
            art.Tube([dir*.195f+Vector3.Up*.18f,dir*.41f+Vector3.Up*.048f,dir*.50f+Vector3.Back*.15f],
                [.048f,.033f,.01f],i%2==0 ? pink : blush,4);
            art.Sphere(dir*.257f+Vector3.Up*.113f,new(.114f,.085f,.115f),Violet,6,4);
        }
        art.Sphere(new(0,.17f,0),new(.35f,.258f,.35f),pink,10,6);
        art.Sphere(new(0,.233f,0),new(.28f,.211f,.28f),blush,10,5);
        art.Crystal(new(0,.423f,0),new(.106f,.099f,.106f),Ivory);
        for(int s=-1;s<=1;s+=2)
            art.Sphere(new(s*.13f,.205f,-.315f),new(.039f,.069f,.033f),Ink,6,4);
    }

    static void Phantom(ActorGeometry art)
    {
        Color fire=new("72ffbb40"),cloth=new("47d598"),trim=new("327079");
        Wash(art,1.62f);
        art.Sphere(new(0,.17f,0),new(.443f,.272f,.85f),Ink,8,5);
        art.Sphere(new(0,.30f,0),new(.44f,.139f,.78f),trim,8,4);
        art.Tube([new(0,.30f,.06f),new(0,1.48f,.06f)],.046f,Ink,6);
        art.Tube([new(-.61f,1.26f,.06f),new(.61f,1.26f,.06f)],.038f,Ink,5);
        for(int s=-1;s<=1;s+=2)
        {
            art.Tube([new(s*.36f,.30f,.51f),new(s*.27f,.30f,-.56f)],.036f,fire,5);
            art.Crystal(new(s*.31f,.47f,.46f),new(.101f,.215f,.101f),fire);
            art.Polygon([new(0,1.13f,.04f),new(s*.09f,.49f,-.68f),new(s*.17f,.56f,-.26f)],cloth,new(s,0,0));
            for(int i=0;i<3;i++)
            {
                float x=s*i*.18f,y=s*(i+1)*.18f;
                art.Polygon([new(x,1.24f,.04f),new(y,1.24f,.04f),new(y,.85f,-.20f),new(x,.85f,-.20f)],i==2?fire:cloth,Vector3.Forward);
                art.Polygon([new(x,.85f,-.20f),new(y,.85f,-.20f),new(x,.46f+i*.052f,-.11f)],cloth,Vector3.Forward);
            }
        }
        art.Sphere(new(0,.945f,-.201f),new(.198f,.17f,.053f),Ink,8,5);
        for(int s=-1;s<=1;s+=2)
            art.Sphere(new(s*.08f,.936f,-.243f),new(.048f,.048f,.03f),fire,5,3);
        art.Polygon([new(0,1.48f,.06f),new(.41f,1.42f,.24f),new(0,1.28f,.06f)],fire,Vector3.Back);
    }

    static void Serpent(ActorGeometry art)
    {
        Wash(art,1.72f);
        art.Tube([new(0,.41f,0),new(0,.14f,.43f),new(0,.29f,.92f),new(0,.14f,1.42f),new(0,.18f,2.17f)],
            [.32f,.284f,.221f,.17f,.015f],Violet,9);
        art.Sphere(new(0,.43f,-.17f),new(.394f,.34f,.54f),Coral);
        art.Sphere(new(0,.31f,-.50f),new(.33f,.144f,.36f),Ivory);
        for(int i=0;i<6;i++)
            art.Crystal(new(0,.60f-.078f*i,.22f+i*.281f),new(.12f,.275f-i*.033f,.175f),i%2==0?Gold:Coral);
        for(int s=-1;s<=1;s+=2)
        {
            art.Tube([new(s*.25f,.61f,-.12f),new(s*.49f,.94f,.25f)],[.11f,.008f],Gold,6);
            art.Sphere(new(s*.255f,.54f,-.443f),new(.138f,.128f,.12f),Ink,7,4);
            art.Sphere(new(s*.277f,.59f,-.51f),new(.089f,.084f,.089f),Eye,6,4);
        }
    }
}
