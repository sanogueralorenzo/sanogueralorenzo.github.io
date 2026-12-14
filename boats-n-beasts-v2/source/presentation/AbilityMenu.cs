using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly (string Name,string Tip,string Best,Color Tint)[] Powers=[
        ("Broadside","Sail alongside a pack to fire flares","Best volley",new("ffcf74")),
        ("Cursed Wake","Turn at speed to trap pursuers in your wake","Best wake",new("7bf2d3")),
        ("Stormcaller","Face a tight pack to chain lightning","Best chain",new("cfbaff"))
    ];

    void PowerMenu()
    {
        Text("T H E   H U N T     ·     5:00",348,112,19,Gold);
        Text("Choose an ability",348,177,52,Cream,title);
        Text("Each ability triggers as you sail",348,238,21,Mint);
        for(int i=0;i<Powers.Length;i++)
        {
            var ability=(Ability)i;
            var (name,tip,_,tint)=Powers[i];
            int y=343+i*128;
            Rect2 r=new(58,y-55,580,110);
            bool hot=selection==buttons.Count;
            buttons.Add((r,()=>{choice=ability;Save();Start(true);}));
            Plate(r,hot?tint:new Color(Ink,.92f),hot?Cream:new Color(tint,.6f));
            DrawCircle(new(120,y),34,Ink,true,-1,true);
            DrawArc(new(120,y),32,0,Mathf.Tau,64,tint,1.6f,true);
            Emblem(ability,new(120,y),tint);
            Text(name,385,y-16,29,hot?Ink:tint,title);
            Text(tip,385,y+23,20,hot?Ink:Cream);
        }
        Button("Back to port",348,742,Back);
    }

    void Emblem(Ability ability,Vector2 at,Color tint)
    {
        if (ability==Ability.Stormcaller)
            DrawColoredPolygon([at+new Vector2(6,-24),at+new Vector2(-14,4),at+new Vector2(-2,4),
                at+new Vector2(-7,24),at+new Vector2(14,-5),at+new Vector2(2,-5)],tint);
        else for(int i=-1;i<=1;i++)
        {
            if (ability==Ability.Broadside)
            {
                var tip=at+new Vector2(i*16,Math.Abs(i)*7-16);
                DrawLine(at+new Vector2(i*5,17),tip,tint,3,true);
                Diamond(tip,6,tint);
            }
            else
            {
                var p=at+new Vector2(-18,i*10);
                for(int j=1;j<=24;j++)
                {
                    var q=at+new Vector2(j*1.5f-18,i*10+Mathf.Sin(j*Mathf.Tau/24)*4);
                    DrawLine(p,q,tint,3,true);
                    p=q;
                }
            }
        }
    }
}
