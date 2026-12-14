using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake
{
    void HauntedWater(Survival hunt)
    {
        if (hunt.Wake.Count<2) return;
        for(int side=-1;side<=1;side++)
        {
            water.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip,spray);
            for(int i=-1;i<=hunt.Wake.Count;i++)
            {
                if (i<0 || i==hunt.Wake.Count)
                {
                    var tip=i<0?hunt.Wake[0]:hunt.Wake[^1];
                    var along=new V2(tip.Across.Y,-tip.Across.X);
                    var point=tip.At+along*(i<0?-1.6f:1)+tip.Across*side*.5f;
                    water.SurfaceSetColor(Colors.Transparent);
                    water.SurfaceAddVertex(NativeStage3D.Point(point,.12f));
                    water.SurfaceAddVertex(NativeStage3D.Point(point,.12f));
                    continue;
                }
                var eddy=hunt.Wake[i];
                float age=hunt.Time-eddy.Time;
                float alpha=Math.Clamp(Math.Min(age*7,(Survival.WakeLife-age)*6),0,1);
                float crest=MathF.Sin(eddy.Time*28+age*9);
                var across=eddy.Across*(.62f+.38f*alpha+.08f*crest);
                var edge=eddy.At+across*side;
                water.SurfaceSetColor(side==0?new(.01f,.64f,.32f,alpha*.8f):new(.35f,1.9f,1.18f,alpha));
                water.SurfaceAddVertex(NativeStage3D.Point(edge-across*(side==0?1:.13f),.105f));
                water.SurfaceAddVertex(NativeStage3D.Point(edge+across*(side==0?1:.13f),.105f));
            }
            water.SurfaceEnd();
        }
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
        foreach(var eddy in hunt.Wake)
        {
            float t=(hunt.Time-eddy.Time)/Survival.WakeLife;
            var at=eddy.At+eddy.Across*(MathF.Sin(eddy.Time*65)*(1+t*.4f));
            float size=21*MathF.Sin(t*Mathf.Pi);
            Stroke(at,at,V2.UnitX*size,.22f+t*1.7f,.13f+t*.51f,new(.05f,1,.67f,1-t));
            Glint(at,V2.UnitY,size,.15f+t*.51f,new(1,2,1.5f,1-t));
        }
        water.SurfaceEnd();
    }

    void Lightning(ReadOnlySpan<V2> chain,float age)
    {
        float fade=Math.Min(1,(.32f-age)*5);
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
        for(int i=0;i<chain.Length;i++)
        {
            var end=chain[i];
            var start=i==0?end+new V2(135,-180):chain[i-1];
            var axis=i==0?V2.UnitX:V2.Normalize(new V2(start.Y-end.Y,end.X-start.X));
            int steps=i==0?8:4;
            var prev=start;
            float h=i==0?9:.38f;
            for(int j=1;j<=steps;j++)
            {
                float t=j/(float)steps;
                float kink=j==steps?0:(j%2==0?-1:1)*(14+9*MathF.Sin(j*5+i*17));
                var next=V2.Lerp(start,end,t)+axis*kink*(i==0?2:1);
                float height=.38f+(i==0?8.62f*(1-t):MathF.Sin(Mathf.Pi*t)*.32f);
                float power=fade*(i==0?1:.74f);
                if (i==0 && j is 3 or 6)
                    Stroke(next+new V2(j==3?-165:145,0),next,axis*6,height-1.55f,height,new(1.1f,.8f,2,fade));
                float taper=i==0?Math.Min(1,(j-1)*.36f):1;
                Bolt(prev,next,h,height,axis*28*power,taper,new(.35f,.12f,1.5f,.25f*power));
                Bolt(prev,next,h,height,axis*14*power,taper,new(.62f,.32f,1.85f,.78f*power));
                Bolt(prev,next,h,height,axis*5*power,taper,new(1.65f,1.6f,2,fade));
                prev=next;
                h=height;
            }
            Glint(end,V2.UnitY,35*fade,.42f,new(1.3f,1.2f,2,fade));
        }
        water.SurfaceEnd();
    }

    void Bolt(V2 a,V2 b,float low,float high,V2 width,float taper,Color color)
    {
        var p=NativeStage3D.Point(a-width*taper,low);
        var q=NativeStage3D.Point(b+width,high);
        water.SurfaceSetColor(color);
        water.SurfaceAddVertex(p);
        water.SurfaceAddVertex(q);
        water.SurfaceAddVertex(NativeStage3D.Point(a+width*taper,low));
        water.SurfaceAddVertex(p);
        water.SurfaceAddVertex(q);
        water.SurfaceAddVertex(NativeStage3D.Point(b-width,high));
    }
}
