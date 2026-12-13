using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void LiftCable(Sculptor art,Crossing line,System.Numerics.Vector2 origin)
    {
        var start = NativeStage3D.Point(line.Start-origin,Plateau+line.Bottom*.01f);
        var landing = NativeStage3D.Point(line.End-origin,Plateau+line.Top*.01f);
        var end = NativeStage3D.Point(line.Start-origin,landing.Y).Lerp(landing,line.UpperStation);
        var across = (end-start).Cross(Vector3.Up).Normalized();
        for (int i=0;i<9;i++)
        {
            var board = end.Lerp(landing,i/9f);
            art.Tube(board-across*.91f,board+across*.91f,.105f,.105f,i%3==0 ? WineCloth : Plank,8);
        }
        foreach (var stop in new[]{start,end})
        {
            var beam = stop+Vector3.Up*2.27f;
            art.Tube(beam-across*1.29f,beam+across*1.29f,.099f,.099f,WineCloth,8);
            foreach (int side in new[]{-1,1})
            {
                var foot = stop+across*side*.93f;
                art.Tube(foot,foot+Vector3.Up*2.55f,.11f,.083f,Nightwood,8);
                art.Tube(foot+Vector3.Up*2.53f,foot+Vector3.Up*2.79f,.168f,.01f,Brass,8);
                art.Ellipsoid(foot+Vector3.Up*1.86f+across*side*.23f,P(.15f,.29f,.15f),Lamp);
                var offset = Vector3.Up*2.17f+across*side*.67f;
                if (stop==start) art.Tube(start+offset,end+offset,.033f,.033f,Nightwood,6);
            }
            art.Lights.Add((beam-Vector3.Up*.67f,1.91f,false));
        }
    }

    static void DryingSilk(Sculptor art,Vector3 a,Vector3 b)
    {
        Vector3 Line(float t) => a.Lerp(b,t)-Vector3.Up*(t*(1-t));
        for (int i=0;i<9;i++)
        {
            var start = Line(i/9f);
            var end = Line((i+1)/9f);
            art.Tube(start,end,.019f,.019f,Nightwood,4);
            if (i%3==0) continue;
            var drop = P(.12f,-.53f-.18f*(i/3%2),.19f);
            var hem = drop+P(.05f,-.085f,.04f);
            art.Quad(start,end,end+drop,start+drop,i<3 ? Coral : i<6 ? Linen : Jade);
            art.Quad(start+drop,end+drop,end+hem,start+hem,Brass);
        }
    }

    static void Rooftops(Sculptor art,int index,float top)
    {
        var left=P(-1.68f,top,-1.41f);
        var right=P(1.68f,top,-1.41f);
        if (index==14)
        {
            House(art,P(1.93f,top,-1.43f),1.28f,.37f,false);
            var beam=P(-.49f,top+1.68f,-1.06f);
            art.Tube(beam,beam-Vector3.Up*1.68f,.064f,.076f,Wood);
            art.Tube(beam,beam+Vector3.Right*2.4f,.059f,.059f,Wood);
            art.Tube(beam+Vector3.Right*2.32f,beam+P(2.32f,-1.68f,0),.064f,.076f,Wood);
            for (int i=0;i<6;i++)
            {
                var p=beam+Vector3.Right*(.37f*i);
                for (int j=0;j<8;j++)
                {
                    Vector3 Hem(int row) => p+P(0,-.154f*row,.14f*Mathf.Sin(row*.72f+i*.35f));
                    var edge=Vector3.Right*.35f;
                    art.Quad(Hem(j),Hem(j)+edge,Hem(j+1)+edge,Hem(j+1),j==6 ? Brass : i%2==0 ? Jade : Linen);
                }
            }
            return;
        }
        if (index==15)
        {
            var foot=P(-1.32f,top,-2.03f);
            Barrel(art,foot+P(-.67f,0,.27f),.65f);
            SupplyCrate(art,foot+P(.73f,0,.14f),.78f);
            art.Tube(foot,foot+Vector3.Up*4.23f,.153f,.078f,Nightwood);
            for (int i=0;i<2;i++)
            {
                float r=1.92f-i*.6f;
                var yard=foot+Vector3.Up*(2.35f+1.48f*i);
                art.Tube(yard-Vector3.Right*r,yard+Vector3.Right*r,.067f,.067f,Wood);
                Vector3 Sail(float x,int j) => yard+P(x*(r-j*.038f),-j*.15f,.075f+.32f*Mathf.Sin(j*.37f)*(1-x*x));
                for (int k=-8;k<8;k++)
                for (int j=0;j<8;j++)
                {
                    float x=k/8f;
                    art.Quad(Sail(x,j),Sail(x+.125f,j),Sail(x+.125f,j+1),Sail(x,j+1),j==6 ? Ochre : WineCloth);
                }
            }
            Lanterns(art,foot+P(-1.8f,1.25f,.21f),foot+P(1.8f,1.25f,.21f),9);
            foreach (int side in new[]{-1,1})
            {
                var tack=foot+P(side*1.6f,1.19f,.18f);
                art.Tube(tack,foot+P(side*2.55f,0,.87f),.026f,.026f,Linen,6);
                art.Tube(tack,foot+P(side*1.87f,2.35f,0),.018f,.018f,Linen,6);
            }
            return;
        }
        if (index==10)
        {
            House(art,P(-.8f,top,-2.2f),1.32f,-.36f,true);
            House(art,P(-.8f,top+1.58f,-2.44f),.86f,-.36f,false);
            Barrel(art,P(-1.85f,top,-1.52f),.62f);
            SupplyCrate(art,P(-2.25f,top,-.94f),.77f);
            return;
        }
        if (index==11)
        {
            art.Transform = new Transform3D(Basis.Identity,P(0,top,-2));
            MarketStall(art);
            art.Transform = Transform3D.Identity;
            for (int i=-5;i<=5;i++)
                art.RoundedBox(P(i*.35f,top+.021f,-.36f),P(.342f,.061f,2.42f),.013f,i%4==0 ? WineCloth : Plank);
            for (int i=-1;i<=1;i++)
            {
                var basePoint=P(-.82f+i*.22f,top,-1.22f);
                art.Tube(basePoint,basePoint+Vector3.Up*.32f,.087f,.11f,Jade,8);
                art.Tube(basePoint+Vector3.Up*.32f,basePoint+Vector3.Up*.41f,.055f,.045f,Brass,6);
            }
            art.Lights.Add((P(0,top+1.14f,-1.45f),1.62f,false));
            return;
        }
        if (index==12)
        {
            House(art,P(-1.65f,top,-1.24f),1.13f,.49f,false);
            var pole=P(.87f,top,-2);
            art.Tube(pole,pole+Vector3.Up*2.83f,.082f,.056f,Nightwood);
            for (int i=0;i<4;i++)
            {
                var at=pole+Vector3.Up*(1.24f+i*.44f);
                art.Ellipsoid(at,P(.21f,.23f,.21f),i%2==0 ? Lamp : WineCloth,9,6);
            }
            art.Lights.Add((pole+Vector3.Up*1.82f,1.3f,false));
            return;
        }
        if (index is 6 or 8) House(art,right,.87f,-.37f,true);
        if (index==7) House(art,P(-1.93f,top,.86f),.87f,.48f,true);
        if (index==9) House(art,left,.85f,.39f,false);
        if (index==8) TreeAt(art,P(-2.11f,top,-1.51f),1.85f,391,style:Tree.Citrus);
        if (index==7)
        {
            for(int i=0;i<10;i++)
            {
                var p=P(0,top+.012f,-2.22f+i*.188f);
                art.RoundedBox(p,P(1.49f,.076f,.181f),.018f,i%3==0 ? WineCloth : Wood);
            }
            return;
        }
        foreach(var end in new[]{left,right})
        {
            var tip = end+Vector3.Up*1.78f;
            art.Tube(end,tip,.074f,.057f,WineCloth,7);
            art.Tube(tip,tip+Vector3.Up*.21f,.18f,.019f,Jade,6);
        }
        Lanterns(art,left+Vector3.Up*1.74f,right+Vector3.Up*1.74f,13);
        for(int j=-2;j<=2;j++)
        {
            var p=P(j*.58f,top+1.33f+.041f*j*j,-1.41f);
            art.Tube(p,p-Vector3.Up*.29f,.027f,.03f,Nightwood,6);
            art.Ellipsoid(p-Vector3.Up*.25f,P(.134f,.187f,.134f),j%2==0 ? Lamp : new("ff504331"),8,5);
        }
        art.Lights.Add((P(0,top+1.08f,-1.41f),1.5f,false));
    }

    static void PikesSkiff(Sculptor art)
    {
        using var water = new SurfaceTool();
        water.Begin(Mesh.PrimitiveType.Triangles);
        water.SetMaterial(DioramaSurface.Water);
        Vector3 Hull(float x,float z,float h) => P(-7.14f+.72f*x+.26f*z,h,-1.48f-.26f*x+.72f*z);
        void Strip(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float depth)
        {
            water.SetNormal(Vector3.Up);
            water.SetUV(new(depth,1));
            water.AddVertex(a); water.AddVertex(b); water.AddVertex(c);
            water.AddVertex(a); water.AddVertex(c); water.AddVertex(d);
        }
        float[] ribs = [0,.41f,.68f,.84f,.93f,.96f,.94f,.86f,.77f,.66f];
        for (int i=1;i<ribs.Length;i++)
        {
            float a=-2.16f+(i-1)*.48f,b=a+.48f;
            float l=ribs[i-1],r=ribs[i];
            Strip(Hull(-l,a,.022f),Hull(l,a,.022f),Hull(r,b,.022f),Hull(-r,b,.022f),.64f);
            Strip(Hull(-r,b-.07f,.03f),Hull(r,b-.07f,.03f),Hull(r,b,.03f),Hull(-r,b,.03f),.43f);
            for (int side=-1;side<=1;side+=2)
            {
                if (side<0 && i==6) continue;
                Strip(Hull(side*l,a,.04f),Hull(side*r,b,.04f),Hull(side*(r+.085f),b,.04f),Hull(side*(l+.085f),a,.04f),.24f+.022f*i);
            }
        }
        Strip(Hull(-.05f,-2.57f,.05f),Hull(.05f,-2.57f,.05f),Hull(.05f,2.16f,.05f),Hull(-.05f,2.16f,.05f),.41f);
        Strip(Hull(-1.67f,-.86f,.06f),Hull(-1.72f,-.71f,.06f),Hull(.32f,.48f,.06f),Hull(.4f,.31f,.06f),.34f);
        art.Reef=water.Commit();
        var knot=Hull(-.13f,2.07f,-.04f);
        var tie=P(-4.87f,1.76f,1.44f);
        art.Tube(tie-Vector3.Up*1.81f,tie+Vector3.Up*.15f,.098f,.079f,Nightwood,7);
        art.Tube(tie-Vector3.Up*.07f,tie+Vector3.Up*.04f,.108f,.106f,Linen,7);
        art.Tube(knot,knot+Vector3.Up*.51f,.084f,.071f,Nightwood,7);
        var sag=knot.Lerp(tie,.42f)+Vector3.Up*.04f;
        art.Tube(knot+Vector3.Up*.44f,sag,.029f,.029f,Linen,6);
        art.Tube(sag,tie,.029f,.029f,Linen,6);
    }

    static void Breakers(Sculptor art,int index,float top,ref SeedRandom rng)
    {
        if (index==6)
        {
            SalvageCamp(art,P(2.06f,top,-1.45f));
            Barrel(art,P(-1.8f,top,1.26f),.61f);
            SupplyCrate(art,P(-2.18f,top,.68f),.77f);
        }
        if (index==7)
        {
            PikesSkiff(art);
            for(int j=0;j<9;j++)
            {
                var p=Around(2.81f+j*.245f,3.36f,top);
                DriftCoral(art,p,ref rng);
                if(j%2==0) Rock(art,p,P(.91f,.45f,.84f),rng.Next());
            }
            for(int j=0;j<11;j++)
                art.RoundedBox(P(-1.25f,top,.63f+j*.34f),P(1.58f,.061f,.32f),.024f,Plank);
        }
        if (index==8)
        {
            for(int i=-4;i<=2;i++)
            {
                float x=i*.7f;
                var foot=P(x,top-.13f,-3.18f+.083f*x*x);
                var joint=foot+P(x*.08f,.71f,-.47f);
                var crest=joint+P(x*.04f,rng.Range(.52f,1.53f),.21f);
                art.Tube(foot,joint,.135f,.106f,Nightwood,6);
                art.Tube(joint,crest,.11f,.078f,Wood,6);
                if(i<2)
                    for(int k=0;k<3;k++)
                    {
                        var a=joint+P(0,k*.218f,.014f*k);
                        art.RoundedBox(a+P(.36f,0,0),P(.76f,.19f,.16f),.018f,k==2 ? WineCloth : Plank);
                    }
            }
            var mast=P(.62f,top,-3.51f);
            var tip=mast+P(-1.94f,3.04f,0);
            art.Tube(mast,tip,.17f,.069f,Nightwood,8);
            art.Tube(tip-Vector3.Up*.14f,tip+Vector3.Up*.11f,.097f,.088f,Brass,8);
            Vector3 Flag(float u,float v) => tip+P(2.76f*u+.77f*v*(1-.66f*u),
                -.26f*u-v*(1.21f-.8f*u)+.12f*Mathf.Sin(6*u),.48f*u+.26f*Mathf.Sin(8*u));
            for (int i=0;i<16;i++)
            {
                float a=i/16f,b=(i+1)/16f;
                var cloth = i==1 ? Brass : new Color("ff2d3d").Lerp(WineCloth,.17f+.15f*Mathf.Cos(8*a));
                art.Quad(Flag(a,0),Flag(b,0),Flag(b,1),Flag(a,1),Leaves(cloth),Vector3.Back);
                art.Tube(Flag(a,1),Flag(b,1),.019f,.019f,Leaves(Brass),5);
            }
            var point = Flag(.38f,.51f)+Vector3.Back*.096f;
            var span = Vector3.Right*.22f;
            art.Face(point-span,point+span,point+Vector3.Up*.36f,Lamp);
            art.Face(point-span,point+span,point-Vector3.Up*.36f,Leaves(Brass));
            SupplyCrate(art,P(0,top,-1.96f),.71f);
            Barrel(art,P(-.79f,top,-2.17f),.51f);
        }
        if (index==9)
        {
            SalvageCamp(art,P(1.64f,top,-2.18f));
            for (int i=0;i<5;i++)
            {
                var p=P(-1.76f+.28f*i,top,-2.18f);
                art.Tube(p,p+P(.26f,1.67f,.18f),.045f,.024f,Wood,6);
                art.Tube(p+P(.26f,1.67f,.18f),p+P(.31f,1.98f,.21f),.109f,0,Pale,4);
            }
        }
    }

    static void ChoirCliffs(Sculptor art,int index,float top)
    {
        if (index>=10)
        {
            CrownHeights(art,index,top);
            return;
        }
        if(index==6)
        {
            foreach(int sign in new[]{-1,1})
            {
                var p=P(sign*.96f,top,1.94f);
                TideCrystal(art,p,2.22f);
                art.Lights.Add((p+Vector3.Up,1.28f,false));
            }
            return;
        }
        var center = index switch { 7 => P(-1.28f,top,.76f),8 => P(0,top,-1.22f),_ => P(1.08f,top,.99f) };
        for(int i=0;i<3;i++)
        {
            float r=1.02f-i*.18f;
            var p=center+Vector3.Up*(.034f*i);
            art.Tube(p,p+Vector3.Up*.034f,r,r,Jade,12);
            art.Tube(p+Vector3.Up*.035f,p+Vector3.Up*.038f,r*.94f,r*.94f,Stone,12);
        }
        for(int i=-3;i<=3;i++)
        {
            float h=.92f+(3-Math.Abs(i))*(index==8 ? .7f : .36f);
            var offset=P(i*.46f,0,-1.83f+.061f*i*i);
            var foot=index switch
            {
                7 => P(1.12f,top,.63f)+offset.Rotated(Vector3.Up,-2.34f),
                8 => center+offset.Rotated(Vector3.Up,-.56f),
                _ => center+P(-offset.Z,0,offset.X)
            };
            var peak=foot+Vector3.Up*h;
            art.Tube(foot,peak,.26f,.203f,Nightwood,7);
            art.Tube(peak-Vector3.Up*.32f,peak-Vector3.Up*.23f,.222f,.22f,Brass,7);
            art.Tube(peak,peak+Vector3.Up*.12f,.214f,.212f,Lamp,7);
            art.Tube(peak+Vector3.Up*.12f,peak+Vector3.Up*.147f,.174f,.17f,Nightwood,7);
        }
        art.Lights.Add((center+Vector3.Up*.62f,1.29f,false));
    }
}
