using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake : MeshInstance3D
{
    const float Spacing=12, Lifetime=1.35f;
    readonly record struct Sample(V2 At,V2 Course,float Time,float Force)
    {
        public Sample To(Sample b,float t)=>new(V2.Lerp(At,b.At,t),V2.Lerp(Course,b.Course,t),
            Mathf.Lerp(Time,b.Time,t),Mathf.Lerp(Force,b.Force,t));
    }
    readonly List<Sample> trail=new(160);
    readonly ImmediateMesh water=new();
    readonly ShaderMaterial foam=new(){Shader=GD.Load<Shader>("res://source/presentation/wake.gdshader")};
    readonly StandardMaterial3D spray=new() {
        ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode=BaseMaterial3D.CullModeEnum.Disabled,
        VertexColorUseAsAlbedo=true
    };
    V2 splash;
    float struck=-1;

    public override void _Ready()
    {
        Mesh=water;
        CastShadow=ShadowCastingSetting.Off;
    }

    public void Reset()
    {
        trail.Clear();
        struck=-1;
        water.ClearSurfaces();
    }
    public void Advance(Sailing boat)
    {
        water.ClearSurfaces();
        if (boat.Shift!=default)
        {
            splash-=boat.Shift;
            for(int i=0;i<trail.Count;i++) trail[i]=trail[i] with {At=trail[i].At-boat.Shift};
        }
        while (trail.Count>0 && boat.Time-trail[0].Time>Lifetime) trail.RemoveAt(0);
        if ((boat.Events&Maneuver.Impact)!=0)
        {
            splash=boat.Position+boat.Heading*58;
            struck=boat.Time;
        }
        float force=boat.Power+.45f*boat.Boost+.2f*boat.Surf;
        var tip=new Sample(boat.Position,boat.Forward,boat.Time,force);
        bool moving=boat.Speed>30;
        if (moving)
        {
            if (trail.Count==0 || Split(trail[^1],tip)) trail.Add(tip);
            while (V2.Distance(trail[^1].At,tip.At)>Spacing)
            {
                var last=trail[^1];
                trail.Add(last.To(tip,Spacing/V2.Distance(last.At,tip.At)));
            }
            trail.Add(tip);
        }
        foam.SetShaderParameter("clock",boat.Time);
        int first=0;
        for(int i=1;i<=trail.Count;i++)
        {
            if (i<trail.Count && !Split(trail[i-1],trail[i])) continue;
            if (i-first>1) Sweep(first,i-1,boat,moving && i==trail.Count);
            first=i;
        }
        if (moving) trail.RemoveAt(trail.Count-1);
        if (boat.Hunt is {Passage:true,Over:false} hunt) Passage(boat.Position,hunt);
        if (!moving && boat.Time-struck>.45f) return;
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
        if (moving) Bow(boat);
        float t=(boat.Time-struck)/.45f;
        if (t<1)
            for(int i=0;i<32;i++)
            {
                var axis=new V2(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f));
                var offset=axis*((24+i*3)*t);
                Drop(splash+offset,axis,7-t*5,1-t*t,t*(1-t)*(1.6f+i%7*.32f)+.03f);
            }
        water.SurfaceEnd();
    }

    static bool Split(Sample a,Sample b)=>b.Time-a.Time>.19f || V2.Dot(a.Course,b.Course)<.35f;

    void Sweep(int first,int last,Sailing boat,bool live)
    {
        water.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip,foam);
        var head=trail[last];
        if (live)
        {
            var side=new V2(-boat.Heading.Y,boat.Heading.X);
            for (int i=8;i>0;i--)
            {
                float u=i/8f;
                var center=head.At+boat.Heading*(u*76);
                Section(center,side*(46-44*u*u),-u*.76f,0,head.Force);
            }
        }
        float length=0;
        for (int i=last;i>=first;i--)
        {
            var p=trail[i];
            float age=boat.Time-p.Time;
            V2 center=default,course=default;
            float force=0,weight=0;
            for (int j=-12;j<=12;j++)
            {
                var sample=trail[Math.Clamp(i+j,first,last)];
                float w=1-j*j/169f;
                w*=w;
                center+=sample.At*w;
                course+=sample.Course*w;
                force+=sample.Force*w;
                weight+=w;
            }
            center/=weight;
            course/=weight;
            force/=weight;
            float blend=live ? Mathf.SmoothStep(0,127,length) : 1;
            center=V2.Lerp(p.At,center,blend);
            course=V2.Lerp(boat.Heading,course,blend);
            float spread=46+(75+force*17)*age/(1+.88f*age);
            var offset=new V2(-course.Y,course.X)*spread;
            if (!live) force*=Mathf.SmoothStep(0,60,length);
            if (i-first<4) force*=Mathf.SmoothStep(0,4,i-first);
            Section(center,offset,length*.01f,age/Lifetime,force);
            if (i>first) length+=V2.Distance(trail[i-1].At,p.At);
        }
        water.SurfaceEnd();
    }
    void Section(V2 center,V2 offset,float distance,float age,float force)
    {
        for(int sign=-1;sign<=1;sign+=2)
        {
            water.SurfaceSetUV(new(sign*1.32f,distance));
            water.SurfaceSetUV2(new(age,force));
            water.SurfaceAddVertex(NativeStage3D.Point(center+offset*(sign*1.32f),.031f));
        }
    }
    void Drop(V2 at,V2 axis,float size,float alpha,float height)
    {
        var tip=axis*size*1.85f;
        var edge=new V2(-axis.Y,axis.X)*size*.53f;
        water.SurfaceSetColor(new Color(.84f,1,1,alpha));
        water.SurfaceAddVertex(NativeStage3D.Point(at+tip,height));
        water.SurfaceAddVertex(NativeStage3D.Point(at-tip*.4f+edge,height));
        water.SurfaceAddVertex(NativeStage3D.Point(at-tip*.4f-edge,height));
    }
    void Passage(V2 position,Survival hunt)
    {
        var forward=hunt.Course;
        var side=new V2(-forward.Y,forward.X);
        float along=V2.Dot(position-hunt.Opening,forward);
        if (along< -180 || hunt.Rear-along<180) return;
        float fade=Mathf.SmoothStep(0,.12f,hunt.SinceStart);
        for(int i=0;i<4;i++)
        {
            float distance=175+(i+hunt.SinceStart*2%1)*235;
            float alpha=fade*Mathf.SmoothStep(175,350,distance)*Mathf.SmoothStep(0,190,Math.Min(1110,hunt.Rear-along)-distance);
            if (alpha<=0) continue;
            var tip=hunt.Opening+forward*(along+distance);
            for(int layer=0;layer<2;layer++)
            {
                water.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip,spray);
                for(int sign=-1;sign<=1;sign++)
                {
                    var point=tip+side*(sign*85)-forward*(Math.Abs(sign)*64);
                    float width=sign==0?34:10;
                    var rim=new Color(.02f,.14f,.23f,alpha);
                    water.SurfaceSetColor(layer==0?rim:new Color(.08f,1,.77f,alpha));
                    water.SurfaceAddVertex(NativeStage3D.Point(point-forward*(width+(layer==0?13:0)),.05f));
                    water.SurfaceSetColor(layer==0?rim:new Color(.85f,1,1,alpha));
                    water.SurfaceAddVertex(NativeStage3D.Point(point-forward*(layer==0?width:0),.05f));
                }
                water.SurfaceEnd();
            }
        }
    }

    void Bow(Sailing boat)
    {
        var front=boat.Heading;
        var across=new V2(-front.Y,front.X);
        for (int sign=-1;sign<=1;sign+=2)
        {
            float drive=Math.Max(0,-sign*boat.Bank)+boat.Boost+.38f*boat.Surf;
            var side=across*sign;
            for(int i=0;i<19;i++)
            {
                float t=(boat.Time*(2.6f+i%5*.16f)+i*.618f+sign*.27f+1)%1;
                float h=t*(1-t)*(.51f+drive*1.08f)*boat.Power;
                float width=27+t*(38+drive*42+i%8*3);
                var pos=boat.Position+front*(63-t*(123+i%6*15))+side*width;
                Drop(pos,front-side*.39f,(4+i%5+drive*3)*boat.Power,(1-t*t)*boat.Power,h+.04f);
            }
        }
    }
}
