using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class StarCarrier : Node3D
{
    readonly MeshInstance3D mother=new(),calf=new();
    public Mesh CalfMesh=>calf.Mesh;
    readonly MeshInstance3D[] sparks=new MeshInstance3D[18];
    float yaw;
    V2 at;
    public override void _Ready()
    {
        var art=new ActorGeometry();
        Color sea=new("30488e"),belly=new("9de2e5"),indigo=new("262545"),reef=new("36aab9");
        Color ice=new(.45f,.94f,1,.24f),sun=new(1,.69f,.23f,.22f);
        float[] z=[-3.75f,-3.58f,-3.15f,-2.4f,-1.5f,-.6f,.4f,1.3f,2.25f,3.1f,3.65f,4.06f];
        float[] width=[.02f,.64f,1.04f,1.24f,1.3f,1.21f,.98f,.72f,.44f,.26f,.19f,.08f];
        Vector3 Skin(int i,float angle,float lift=0)
        {
            float r=width[i]+lift;
            return new(MathF.Sin(angle)*r,.82f*MathF.Cos(angle)*r-.055f*z[i],z[i]);
        }
        for(int i=0;i<z.Length-1;i++)
        for(int j=0;j<20;j++)
        {
            float u=j*Mathf.Tau/20,v=(j+1)*Mathf.Tau/20;
            var tint=j is >=6 and <=13?belly:j is 5 or 14?reef:sea;
            var n=new Vector3(MathF.Sin((u+v)/2),0,MathF.Cos((u+v)/2));
            art.Polygon([Skin(i,u),Skin(i+1,u),Skin(i+1,v),Skin(i,v)],tint,new(n.X,n.Z,0));
        }
        for(int side=-1;side<=1;side+=2)
        {
            Vector3 P(float x,float y,float d)=>new(side*x,y,d);
            var eye=Skin(3,side*1.24f,.01f);
            art.Sphere(eye,new(.145f,.146f,.196f),indigo);
            art.Sphere(eye+P(.09f,.04f,-.05f),new(.091f,.084f,.098f),sun);
            art.Tube([Skin(0,0),Skin(1,side*1.66f,.022f),Skin(2,side*1.72f,.022f),Skin(3,side*1.85f,.022f)],.036f,indigo);
            art.Polygon([P(.88f,.07f,-1.32f),P(1.47f,.06f,-.91f),P(2.25f,-.04f,-.2f),
                P(2.91f,-.42f,1.04f),P(2.12f,-.38f,.82f),P(.8f,-.15f,.18f)],reef,Vector3.Up);
            art.Tube([P(1.1f,.1f,-1.23f),P(1.48f,.07f,-.93f),P(2.25f,-.03f,-.21f),
                P(2.91f,-.41f,1.04f)],[.074f,.069f,.06f,.014f],ice);
            art.Polygon([P(.04f,-.15f,3.33f),P(.81f,-.14f,3.64f),P(1.65f,.05f,4.27f),
                P(1.94f,.2f,4.95f),P(1.04f,.02f,4.54f),P(.02f,-.21f,4.03f)],sea,Vector3.Up);
            art.Tube([P(.12f,-.16f,3.38f),P(.81f,-.14f,3.64f),P(1.65f,.05f,4.27f),
                P(1.94f,.2f,4.95f)],[.1f,.114f,.065f,.012f],ice);
            for(int i=2;i<10;i++)
            {
                var mark=Skin(i,side*(.69f+.25f*MathF.Sin(i*1.84f)),.01f);
                art.Sphere(mark,new(.075f,.078f,.114f),ice,8,5);
                if (i%2==0) art.Crystal(Skin(i,side*.28f,.055f),new(.11f,.13f,.18f),sun);
            }
        }
        for(int i=3;i<=7;i++)
            art.Crystal(Skin(i,0),new(.16f,.24f+.62f*(1-Math.Abs(i-5)/3f),.28f),sun);
        var mesh=art.Mesh(DioramaSurface.Material);
        foreach(var whale in new[]{mother,calf})
        {
            AddChild(whale);
            whale.Mesh=mesh;
            whale.SetInstanceShaderParameter("carrier",true);
            whale.ExtraCullMargin=2;
        }
        calf.Scale=Vector3.One*.46f;
        var crystal=new ActorGeometry();
        crystal.Crystal(Vector3.Zero,new(.053f,.16f,.052f),sun);
        var gleam=crystal.Mesh(DioramaSurface.Material);
        for(int i=0;i<sparks.Length;i++)
            AddChild(sparks[i]=new MeshInstance3D {Mesh=gleam,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        Visible=false;
    }

    public void Advance(Sailing boat,float dt,bool sailing,bool centered)
    {
        float age=boat.CarrierAge;
        bool reset=!Visible;
        Visible=sailing && age<12;
        if (!Visible) return;
        float heading=-MathF.Atan2(boat.Forward.X,-boat.Forward.Y);
        yaw=reset?heading:Mathf.LerpAngle(yaw,heading,1-MathF.Exp(-dt*2.1f));
        var course=new V2(-MathF.Sin(yaw),-MathF.Cos(yaw));
        float lift=Mathf.SmoothStep(0,1.65f,age);
        float depart=Mathf.SmoothStep(8,12,age);
        var offset=centered?new V2(-454,198):new V2(-365,-155);
        var target=offset+course*(age*48-165);
        at=reset?target:V2.Lerp(at,target,1-MathF.Exp(-dt*4));
        float height=-1.6f+lift*5.9f+.36f*MathF.Sin(age*2)+depart*17;
        Position=NativeStage3D.Point(boat.Position+at,height);
        Rotation=new(.36f*(1-lift)+.08f*MathF.Cos(age*2)+depart*.7f,yaw,.15f*MathF.Sin(age));
        calf.Position=new(3.56f+.24f*MathF.Sin(age),.22f*MathF.Sin(age*2.3f)-.16f,3.28f);
        for(int i=0;i<sparks.Length;i++)
        {
            float t=(i*.618f+age*.47f)%1;
            sparks[i].Position=new Vector3(MathF.Sin(i*4.6f+t)*(.22f+t),.83f+t*t*2.6f,-2+i%5+3*t);
            sparks[i].Scale=Vector3.One*Math.Max(.01f,MathF.Sin(t*Mathf.Pi)*lift);
        }
    }
}
