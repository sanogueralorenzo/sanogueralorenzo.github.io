using Godot;
using BoatsNBeasts.Core;

namespace BoatsNBeasts;

public static partial class EnvironmentArt3D
{
    static void OrchardPost(Sculptor art,int index,float top,ref SeedRandom rng)
    {
        Vector3 At(float x,float z) => P(x,top,z);
        void Pennant(Vector3 foot,float height,bool letter = false)
        {
            var tip = foot + Vector3.Up*height;
            art.Tube(foot,tip,.062f,.043f,Nightwood,7);
            art.Ellipsoid(tip,P(.081f,.093f,.081f),Brass);
            if (letter)
            {
                var seal = tip+P(0,-.48f,.18f);
                art.RoundedBox(seal-P(0,0,.11f),P(1.12f,.78f,.16f),.06f,Nightwood);
                art.RoundedBox(seal-P(0,0,.03f),P(1,.66f,.08f),.03f,Linen);
                foreach (int side in new[]{-1,1})
                    art.Tube(seal+P(.46f*side,.29f,.01f),seal-P(0,.06f,0),.027f,.031f,Wood,6);
                art.Ellipsoid(seal+P(0,-.06f,.04f),P(.12f,.12f,.06f),WineCloth);
                return;
            }
            art.Face(tip-P(0,.064f,0),tip-P(.92f,.17f,.09f),tip-P(0,.42f,0),Leaves(Coral));
            art.Face(tip-P(0,.43f,0),tip-P(.51f,.51f,.06f),tip-P(0,.59f,0),Leaves(Linen));
        }
        if (index==3) Pennant(At(-2.16f,-2.55f),1.96f,true);
        if (index==6)
        {
            var coop = At(2.22f,-1.89f);
            House(art,coop,1.05f,-.46f,true);
            Lanterns(art,coop+P(-.62f,1.49f,.52f),At(3.62f,.66f)+Vector3.Up*1.66f,9);
            Pennant(At(3.62f,.66f),1.76f);
            Pennant(At(-2.32f,1.13f),1.53f,true);
            SupplyCrate(art,At(-2.76f,.63f),.69f);
            for (int j=0;j<4;j++)
            {
                var letter=At(-2.76f,.63f)+P(.017f*j,.72f+.048f*j,0);
                art.RoundedBox(letter,P(.38f,.046f,.26f),.01f,Linen);
                art.Ellipsoid(letter+Vector3.Up*.024f,P(.053f,.025f,.05f),Coral);
            }
        }
        if (index==7)
        {
            for (int j=0;j<14;j++)
            {
                var p=At(1.65f,.34f+j*.225f);
                art.RoundedBox(p,P(2.29f,.05f,.216f),.013f,j%4==0 ? Linen : Plank);
            }
            Pennant(At(2.93f,.46f),2.14f);
            Pennant(At(.37f,.46f),2.14f);
            for (int j=0;j<3;j++)
                TreeAt(art,At(-1.33f+j*.76f,-2.87f-.16f*j),2.52f-.44f*j,rng.Next(),style:Tree.Cypress);
        }
        if (index==8)
        {
            var altar = At(0,-3.05f);
            for (int j=0;j<3;j++)
                art.RoundedBox(altar+Vector3.Up*(j*.13f),P(3.75f-j*.28f,.16f,1.96f-.21f*j),.055f,Stone);
            TreeAt(art,altar+Vector3.Up*.35f,3.83f,rng.Next(),style:Tree.Blossom);
            foreach (int side in new[]{-1,1})
            {
                var post=At(side*1.63f,-1.94f);
                art.Tube(post,post+Vector3.Up*1.58f,.109f,.081f,WineCloth);
                art.Ellipsoid(post+Vector3.Up*1.66f,P(.228f,.286f,.228f),Lamp);
                art.Tube(post+Vector3.Up*1.87f,post+Vector3.Up*2.13f,.37f,.067f,Jade,6);
                art.Lights.Add((post+Vector3.Up*1.67f,1.52f,false));
                Lanterns(art,post+Vector3.Up*1.52f,altar+Vector3.Up*1.68f,8);
                Pennant(At(side*2.84f,-1.56f),1.85f);
            }
        }
        if (index!=9) return;
        for (int j=0;j<3;j++)
        {
            var hive=At(-2.78f+j*.56f,-.69f-j*.76f);
            for(int i=0;i<6;i++)
            {
                float r=.36f-.008f*i*i;
                art.Ellipsoid(hive+Vector3.Up*(.09f+.127f*i),P(r,.16f,r),i%2==0 ? Ochre : Plank);
            }
            art.Ellipsoid(hive+P(0,.24f,.336f),P(.091f,.074f,.019f),Nightwood);
        }
        for(int j=0;j<98;j++)
        {
            var bed=Around(rng.Range(.49f,2.8f),rng.Range(1.82f,3.71f),top);
            var center=bed+Vector3.Up*rng.Range(.12f,.33f);
            art.Tube(bed,center,.018f,.011f,Jade,4);
            art.Ellipsoid(center,P(.096f,.052f,.096f),j%3==0 ? Linen : Blossom,5,3);
            art.Ellipsoid(center+Vector3.Up*.04f,P(.047f,.032f,.047f),Ochre,5,3);
        }
    }
}
