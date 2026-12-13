using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void Rooftops(Sculptor art,int index,float top)
    {
        var left=P(-1.68f,top,-1.41f);
        var right=P(1.68f,top,-1.41f);
        if (index is 6 or 8) House(art,right,.87f,-.37f,true);
        if (index is 7 or 9) House(art,left,.85f,.39f,false);
        if (index==8) TreeAt(art,P(-2.11f,top,-1.51f),1.85f,391,style:Tree.Citrus);
        if (index==7)
        {
            for(int i=0;i<10;i++)
            {
                var p=P(0,top+.012f,-2.22f+i*.188f);
                art.RoundedBox(p,P(1.49f,.076f,.181f),.018f,i%3==0 ? WineCloth : Wood);
            }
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
            for(int i=-4;i<=4;i++)
            {
                float x=i*.7f;
                var foot=P(x,top-.13f,-3.18f+.083f*x*x);
                var joint=foot+P(x*.08f,.71f,-.47f);
                var crest=joint+P(x*.04f,rng.Range(.52f,1.53f),.21f);
                art.Tube(foot,joint,.135f,.106f,Nightwood,6);
                art.Tube(joint,crest,.11f,.078f,Wood,6);
                if(i<4)
                    for(int k=0;k<3;k++)
                    {
                        var a=joint+P(0,k*.218f,.014f*k);
                        art.RoundedBox(a+P(.36f,0,0),P(.76f,.19f,.16f),.018f,k==2 ? WineCloth : Plank);
                    }
            }
            var mast=P(.62f,top,-3.51f);
            var tip=mast+P(-1.56f,3.82f,0);
            art.Tube(mast,tip,.17f,.069f,Nightwood,8);
            art.Face(tip,tip+P(2.07f,-.16f,.42f),tip+P(.39f,-.96f,0),Leaves(WineCloth));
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
            var foot=center+(index==9 ? P(-offset.Z,0,offset.X) : offset);
            var peak=foot+Vector3.Up*h;
            art.Tube(foot,peak,.26f,.203f,Nightwood,7);
            art.Tube(peak-Vector3.Up*.32f,peak-Vector3.Up*.23f,.222f,.22f,Brass,7);
            art.Tube(peak,peak+Vector3.Up*.12f,.214f,.212f,Lamp,7);
            art.Tube(peak+Vector3.Up*.12f,peak+Vector3.Up*.147f,.174f,.17f,Nightwood,7);
        }
        art.Lights.Add((center+Vector3.Up*.62f,1.29f,false));
    }
}
