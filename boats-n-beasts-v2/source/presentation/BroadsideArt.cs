using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Wake
{
    readonly List<(V2 At,float Time,float Phase)> sprayHits=new();

    void AbilityEffects(Sailing boat,Survival hunt)
    {
        if (hunt.Power==Ability.CursedWake) HauntedWater(hunt);
        if (hunt.Power==Ability.Stormcaller && hunt.SinceHit<.32f) Lightning(hunt.Bolts,hunt.SinceHit);
        var glow=hunt.Power switch
        {
            Ability.CursedWake=>new Color(.28f,1.7f,1.05f),
            Ability.Stormcaller=>new Color(1.1f,.69f,2),
            _=>new Color(2,1.35f,.45f)
        };
        for(int i=sprayHits.Count-1;i>=0;i--)
        {
            var hit=sprayHits[i];
            if (hunt.Time-hit.Time>.42f) sprayHits.RemoveAt(i);
            else if (boat.Shift!=default) sprayHits[i]=(hit.At-boat.Shift,hit.Time,hit.Phase);
        }
        foreach(var splash in hunt.Splashes)
            if (splash.Kind==Splash.Burst) sprayHits.Add((splash.At,hunt.Time,splash.At.X*.033f+splash.At.Y*.057f));
        if (hunt.FlareAge>=.28f && sprayHits.Count==0) return;
        bool drawing=sprayHits.Count>0 || hunt.FlareAge<.13f;
        if (drawing) water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
        if (hunt.FlareAge<.13f)
        {
            float t=hunt.FlareAge/.13f;
            var side=hunt.BroadsideDirection;
            var edge=new V2(-side.Y,side.X);
            var source=hunt.Flares[1].Start;
            for(int i=-3;i<=3;i++)
            {
                var origin=source+edge*(i*14);
                var tip=origin+(side+edge*(i*.18f))*((55+95*t)*(i%2==0?1:.64f));
                Stroke(tip,origin,edge*17,.38f+t*.53f,.34f,new(2,1.3f,.38f,1-t));
            }
        }
        for(int i=0;i<hunt.Flares.Length;i++)
        {
            ref readonly var flare=ref hunt.Flares[i];
            float distance=Survival.Travel(hunt.FlareAge,i);
            if (distance<=0 || distance>flare.Reach) continue;
            if (!drawing) water.SurfaceBegin(Mesh.PrimitiveType.Triangles,spray);
            drawing=true;
            var head=flare.Point(distance);
            float height=.28f+.56f*MathF.Sin(distance*.0033f);
            var normal=new V2(-flare.Direction.Y,flare.Direction.X);
            float length=Math.Min(distance,275);
            var tail=flare.Point(distance-length);
            float tailHeight=.28f+.56f*MathF.Sin((distance-length)*.0033f);
            Stroke(tail,head,normal*24,tailHeight,height,new(1,.31f,.05f,.48f));
            Stroke(tail,head,normal*12,tailHeight,height,new(1.7f,.79f,.17f,.95f));
            Stroke(V2.Lerp(tail,head,.35f),head,normal*6,Mathf.Lerp(tailHeight,height,.35f),height,new(2,1.9f,1.1f));
            Glint(head,flare.Direction,32,height,new(1.8f,.64f,.07f));
            Glint(head,normal,21,height+.03f,new(2,2,1.65f));
            for(int j=0;j<6;j++)
            {
                float t=j/6f;
                var spot=V2.Lerp(head,tail,t)+normal*(MathF.Sin(j*7+distance*.04f)*t*40);
                Drop(spot,flare.Direction,7,1-t,.06f+t*.3f);
            }
        }
        foreach(var hit in sprayHits) Shatter(hit.At,(hunt.Time-hit.Time)/.42f,hit.Phase,glow);
        if (drawing) water.SurfaceEnd();
    }

    void Stroke(V2 from,V2 to,V2 width,float low,float high,Color color)
    {
        water.SurfaceSetColor(new Color(color,0));
        water.SurfaceAddVertex(NativeStage3D.Point(from,low));
        water.SurfaceSetColor(color);
        water.SurfaceAddVertex(NativeStage3D.Point(to+width,high));
        water.SurfaceAddVertex(NativeStage3D.Point(to-width,high));
    }

    void Glint(V2 at,V2 axis,float size,float height,Color color)
    {
        var edge=new V2(-axis.Y,axis.X)*size*.64f;
        water.SurfaceSetColor(color);
        for(int sign=-1;sign<=1;sign+=2)
        {
            water.SurfaceAddVertex(NativeStage3D.Point(at+axis*(size*sign),height));
            water.SurfaceAddVertex(NativeStage3D.Point(at+edge,height));
            water.SurfaceAddVertex(NativeStage3D.Point(at-edge,height));
        }
    }

    void Shatter(V2 at,float t,float phase,Color glow)
    {
        float fade=1-t;
        for(int i=0;i<9;i++)
        {
            float a=phase+i*2.4f;
            var axis=new V2(MathF.Cos(a),MathF.Sin(a));
            var pos=at+axis*((85+i%5*25)*t);
            float height=.07f+t*fade*(2.2f+i%4*1.45f);
            if (i%3==0)
            {
                var tint=i%2==0 ? new Color(.19f,.14f,.26f) : glow.Darkened(.45f);
                Glint(pos,new(MathF.Cos(a+t*11),MathF.Sin(a+t*11)),16*fade,height,tint);
            }
            else Drop(pos,axis,11*fade,fade,height);
            if (t<.32f && i%2==0)
                Stroke(at,pos+axis*43,new V2(-axis.Y,axis.X)*9,.14f,height,new(glow,1-t/.32f));
            Drop(at+axis*(42+87*t),new(-axis.Y,axis.X),11*fade,fade,.06f);
        }
    }
}
