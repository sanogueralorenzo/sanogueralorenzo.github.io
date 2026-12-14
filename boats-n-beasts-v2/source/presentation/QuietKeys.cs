using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    internal static Node3D QuietKeys()
    {
        var art=new Sculptor(new LandmarkSizes());
        var rng=new SeedRandom(731);
        void Key(V2 center,float radius,int index)
        {
            art.Transform=new Transform3D(Basis.Identity,NativeStage3D.Point(center));
            Headland(art,radius,rng.Next(),null);
            for(int i=0;i<23;i++)
            {
                float a=i*Mathf.Tau/23;
                if (Mathf.Abs(Mathf.Cos(a))<.32f || Mathf.Abs(Mathf.Sin(a))<.29f) continue;
                var foot=P(Mathf.Cos(a)*radius*.76f,.169f,Mathf.Sin(a)*radius*.76f);
                if (index>=0 && foot.DistanceTo(NativeStage3D.Point(Cove.Shells[index]-center))<.76f) continue;
                if (i%3==0 && foot.Z<0)
                    TreeAt(art,foot,rng.Range(.98f,1.86f),rng.Next(),style:index switch {0=>Tree.Blossom,1=>Tree.Cypress,_=>Tree.Citrus});
                else Shrub(art,foot,rng.Range(.18f,.42f),rng.Next());
            }
            if (index<0)
            {
                House(art,P(-1.71f,.19f,-1.49f),.96f,.3f,true);
                House(art,P(1.63f,.19f,-1.52f),.82f,-.41f,false);
                Lanterns(art,P(-1.51f,1.52f,-.91f),P(1.6f,1.48f,-.91f),12);
                Barrel(art,P(1.63f,.2f,-.54f),.44f);
            }
            else
            {
                TreeAt(art,P(index==1 ? -.71f:.71f,.19f,-.81f),2.1f,rng.Next(),style:index==0?Tree.Blossom:Tree.Bay);
                Rock(art,P(-.71f,.05f,.86f),P(.54f,.52f,.57f),rng.Next(),true);
            }
        }
        Key(default,3.83f,-1);
        for(int i=0;i<Cove.Keys.Length;i++) Key(Cove.Keys[i],2.29f,i);
        art.Transform=Transform3D.Identity;
        var wood=new ActorGeometry();
        foreach(var end in Cove.Keys.Append(Cove.Pier+new V2(0,51)))
        {
            var axis=NativeStage3D.Point(end).Normalized();
            var side=Vector3.Up.Cross(axis);
            for(float d=2.34f;d<end.Length()*.01f-(end.Y>400 ? 0:1.29f);d+=.2f)
            {
                var a=axis*d+Vector3.Up*.214f;
                var w=side*rng.Range(.59f,.64f);
                wood.Polygon([a-w,a+w,a+w+axis*.194f,a-w+axis*.194f],rng.Index(2)==0 ? Plank:Wood,Vector3.Up);
                if ((int)(d*5)%5!=1) continue;
                foreach(int sign in new[]{-1,1})
                {
                    var post=a+w*sign;
                    wood.Tube([post-Vector3.Up*.42f,post+Vector3.Up*.36f],.065f,Nightwood,7);
                    wood.Sphere(post+Vector3.Up*.4f,Vector3.One*.092f,Lamp,7,5);
                }
            }
        }
        art.Append(wood.Mesh(DioramaSurface.Material),Transform3D.Identity);
        var cove=art.Finish("Three Bells");
        for(int i=0;i<Cove.Bells.Length;i++)
        {
            var crest=IsleLight.Build(Cove.Bells[i]);
            crest.Position=NativeStage3D.Point(Cove.Shells[i],1.06f);
            crest.Scale=Vector3.One*.61f;
            cove.AddChild(crest);
        }
        return cove;
    }
}
