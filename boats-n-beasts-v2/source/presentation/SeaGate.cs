using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class SeaGate : Node3D
{
    readonly Node3D[] halves = new Node3D[2];
    int beat;
    public override void _Ready()
    {
        Visible=false;
        for(int i=0;i<2;i++)
        {
            int sign=i*2-1;
            var rock=new ActorGeometry();
            Color slate=new("394963"),stone=new("847989"),brass=new("e7ad4b"),shine=new("fff58e38");
            Vector3 P(float x,float y,float z=0)=>new(x*sign,y,z);
            rock.Sphere(P(1.53f,-.11f),new(.69f,.89f,.66f),slate,7,6);
            rock.Tube([P(1.49f,.21f),P(1.38f,1.35f),P(1.27f,2.1f)],[.49f,.32f,.27f],slate,7);
            foreach(float h in new[]{.45f,1.65f,2.02f})
                rock.Tube([P(1.47f-h*.09f,h),P(1.47f-h*.09f,h+.10f)],.49f-h*.064f,brass,8);
            for(int j=0;j<5;j++)
            {
                float a=j*.31f;
                var q=P(1.27f*MathF.Cos(a),2.12f+.94f*MathF.Sin(a));
                var r=P(1.27f*MathF.Cos(a+.31f),2.12f+.94f*MathF.Sin(a+.31f));
                rock.Tube([q,r],.29f,j%2==0?stone:slate,7);
                rock.Tube([q+Vector3.Back*.27f,r+Vector3.Back*.27f],.026f,shine,5);
            }
            rock.Crystal(P(.13f,3.03f,.28f),new(.16f,.42f,.14f),shine);
            rock.Crystal(P(1.33f,1.52f,.3f),new(.12f,.32f,.12f),shine);
            AddChild(halves[i]=new MeshInstance3D{Mesh=rock.Mesh(DioramaSurface.Material)});
        }
    }
    public void Advance(Regatta race)
    {
        if (race.Notes.Count>0)
        {
            var gate=race.Notes.FirstOrDefault(n=>n.Fork==1);
            if (gate.Beat>8 && (!Visible || beat!=gate.Beat))
            {
                var previous=race.Notes.FirstOrDefault(n=>n.Beat==gate.Beat-1);
                V2 dir=gate.At-(previous.Beat==0?race.Position:previous.At);
                Position=NativeStage3D.Point(gate.At);
                Rotation=new(0,-MathF.Atan2(dir.X,-dir.Y),0);
                beat=gate.Beat;
                Visible=true;
            }
        }
        float age=race.Time-beat*Regatta.Beat;
        if (age>1 || age< -6*Regatta.Beat) Visible=false;
        if (!Visible) return;
        float fall=Mathf.SmoothStep(.11f,.91f,age);
        float lift=Mathf.SmoothStep(-6*Regatta.Beat,-4*Regatta.Beat,age);
        for (int i=0;i<2;i++)
        {
            int sign=i*2-1;
            halves[i].Rotation=new(0,0,-sign*fall*.74f);
            halves[i].Position=new(sign*fall*.87f,-4*(1-lift+fall),0);
        }
    }
}
