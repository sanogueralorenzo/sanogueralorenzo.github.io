using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void Cascade(Sculptor art, Func<float,float,Vector3> flow, float scale, ref SeedRandom rng)
    {
        Color Current(float x, float t) => new(.5f+.5f*x, t, .5f*scale, .78f);
        for (int i=-6;i<6;i++)
        for (int j=0;j<12;j++)
        {
            float x=i/6f, y=(i+1)/6f, t=j/12f, u=(j+1)/12f;
            var a=flow(x,t); var b=flow(y,t); var c=flow(y,u); var d=flow(x,u);
            var n=(d-a).Cross(b-a).Normalized();
            art.Triangle(a,d,c,Current(x,t),Current(x,u),Current(y,u),n,n,n);
            art.Triangle(a,c,b,Current(x,t),Current(y,u),Current(y,t),n,n,n);
        }
        for (int i=0;i<38;i++)
        {
            bool spray = i%2==0;
            var splash=flow(rng.Range(-1,1),1)+P(0,spray ? 0 : .065f,rng.Range(-.18f,.34f))*scale;
            var size=spray ? P(.037f,.055f,.037f) : P(.24f,.155f,.21f);
            art.Ellipsoid(splash,size*scale*rng.Range(.55f,1.28f),new(rng.Unit(),scale,spray ? 1f : .8f,.78f),6,4);
        }
    }
}
