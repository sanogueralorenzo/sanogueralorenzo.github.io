using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Ink=new("071d32"),Cream=new("fff1cd"),Gold=new("ffcf74"),Mint=new("7bf2d3"),Dim=new("accad2");
    readonly Font title=new SystemFont{FontNames=["Georgia","Palatino"],FontWeight=700};
    readonly Font body=new SystemFont{FontNames=["Avenir Next","Trebuchet MS"],FontWeight=650};
    readonly Font number=new SystemFont{FontNames=["Avenir Next","Arial"],FontWeight=900,FontItalic=true};
    static readonly string[] RigNames=["Swift  ·  Quick start","Kestrel  ·  Sharp turns","Tempest  ·  Top speed"];
    Rect2 Canvas=>new(-Position,GetViewportRect().Size);
    void Text(string value,float x,float y,int size,Color tint,Font? face=null,bool shade=false)
    {
        var font=face??body;
        var at=new Vector2(x-font.GetStringSize(value,fontSize:size).X*.5f,y+size*.34f).Round();
        if(shade) DrawStringOutline(font,at,value,HorizontalAlignment.Left,-1,size,6,new Color(Ink,.86f*tint.A));
        DrawString(font,at,value,HorizontalAlignment.Left,-1,size,tint);
    }
    void Plate(Rect2 r,Color fill,Color line)
    {
        float a=r.Position.X,b=r.Position.Y,x=r.End.X,y=r.End.Y,k=Math.Min(12,r.Size.Y*.2f);
        Vector2[] points=[new(a+k,b),new(x-k,b),new(x,b+k),new(x,y-k),new(x-k,y),new(a+k,y),new(a,y-k),new(a,b+k),new(a+k,b)];
        DrawColoredPolygon(points[..8],fill);
        DrawPolyline(points,line,1.5f,true);
    }
    void Diamond(Vector2 at,float size,Color c)
    {
        if(size<1) return;
        DrawColoredPolygon([at+Vector2.Up*size,at+Vector2.Right*size*.73f,at+Vector2.Down*size,at+Vector2.Left*size*.73f],c);
    }
    void Compass(float x,float y,float radius)
    {
        var center=new Vector2(x,y);
        DrawArc(center,radius*.73f,0,Mathf.Tau,64,Gold,1.6f,true);
        for(int i=0;i<8;i++)
        {
            var n=Vector2.FromAngle(i*Mathf.Pi/4);
            var p=n.Orthogonal()*radius*.124f;
            var tip=center+n*radius*(i%2==0?1:.63f);
            DrawColoredPolygon([center+p,tip,center],Cream);
            DrawColoredPolygon([center-p,tip,center],Gold);
        }
        DrawCircle(center,radius*.18f,Ink);
        DrawCircle(center,radius*.08f,Gold);
    }
    void Button(string label,float x,float y,Action action,float width=366,float height=60)
    {
        Rect2 rect=new(x-width*.5f,y-height*.5f,width,height);
        bool hot=selection==buttons.Count;
        buttons.Add((rect,action));
        Plate(rect,hot?Gold:new Color(Ink,.91f),hot?Cream:new Color(Dim,.53f));
        if(hot) foreach (int side in new[]{-1,1}) Diamond(new(x+side*(width*.5f-23),y),5,Ink);
        Text(label,x,y,22,hot?Ink:Cream);
    }
    void PortMenu()
    {
        var start=Canvas.Position;
        var end=Canvas.End;
        DrawPolygon([start,new(310,start.Y),new(310,end.Y),new(start.X,end.Y)],Enumerable.Repeat(new Color(Ink,.88f),4).ToArray());
        DrawPolygon([new(310,start.Y),new(867,start.Y),new(867,end.Y),new(310,end.Y)],
            [new(Ink,.88f),new(Ink,0),new(Ink,0),new(Ink,.88f)]);
        Compass(348,118,48);
        Text("B O A T S   ’ n ’   B E A S T S",348,207,22,Gold);
        Text("The Cursed Seas",348,285,69,Cream,title);
        Text("Free sailing",348,369,24,Mint);
        Button("Set sail",348,468,Start,408,72);
        Button("Three Bells Cove",348,552,Land,408);
        Button("Controls & sound",348,624,()=>Show(Page.Guide),408);
        Button("Quit",348,696,CloseGame,408);
        Text("S E L E C T   A   S A I L",1050,719,18,Gold,body,true);
        Button("‹",809,786,()=>ChangeRig(-1),56,58);
        Plate(new(846,757,408,58),new Color(Ink,.9f),new Color(Gold,.56f));
        Text(RigNames[rig],1050,786,23,Cream);
        Button("›",1291,786,()=>ChangeRig(1),56,58);
    }
    void Overlay()
    {
        DrawRect(Canvas,new Color(Ink,.67f));
        Plate(new(358,65,724,770),new Color(Ink,.95f),new Color(Gold,.5f));
        Compass(720,137,37);
        if (page==Page.Guide)
        {
            Text("At the helm",720,222,52,Cream,title);
            Text("Steer with WASD, arrows, left stick or a held click.",720,288,22,Mint);
            Text("Release to coast. Turn sharply to drift.",720,331,22,Cream);
            Text("Dash with Space, controller A or right click.",720,374,22,Cream);
            Text("Skim a whirlpool for a burst of speed.",720,417,22,Gold);
            Button($"Music   ·   {volume*100:0}%",720,505,()=>{
                volume=volume>=.99f?0:Math.Min(1,volume+.25f);
                Save();
            });
            Button($"Master sound   ·   {music.VolumeLinear*100:0}%",720,578,()=>{
                music.VolumeLinear=music.VolumeLinear>=.99f?0:Math.Min(1,music.VolumeLinear+.25f);
                Save();
            });
            Button(still?"Camera   ·   Steady":"Camera   ·   Dynamic",720,651,()=>{still=!still;Save();});
            Button("Return to port",720,724,Back);
        }
        else
        {
            Text("Hove to",720,267,58,Cream,title);
            Text("Release to coast. Turn sharply to drift.",720,358,23,Mint);
            Text("Steer   WASD      Dash   Space",720,410,21,Gold);
            Button("Resume",720,527,Back);
            Button("Restart at harbor",720,601,Start);
            Button("Return to port",720,675,Port);
        }
    }
    void SailingHud()
    {
        if (!still && boat.Boost>0)
        {
            var direction=NauticalPalette.G(boat.Forward);
            for(int i=0;i<46;i++)
            {
                var edge=Vector2.FromAngle(i*2.4f);
                var p=new Vector2(720,450)+edge*Canvas.Size*.52f-direction*((sea.Clock*1150+i*111)%250-125);
                DrawLine(p,p+direction*(boat.Boost*(42+i%7*15)),new Color(Cream,boat.Boost*.3f),1+i%2,true);
            }
        }
        Plate(new(36,759,203,107),new Color(Ink,.78f),new Color(Gold,.5f));
        Text($"{boat.Speed*.19438f:0}",91,794,38,Cream,number);
        Text("KNOTS",177,800,16,Dim);
        Text("DASH",80,840,15,boat.Charge>=1?Gold:Dim);
        DrawLine(new(116,840),new(213,840),Ink,7);
        DrawLine(new(116,840),new(116+97*boat.Charge,840),boat.Charge>=1?Gold:Mint,5);
        if (boat.Time<5)
            Text("WASD to steer    ·    Space to dash    ·    Esc to pause",720,820,22,new Color(Cream,Math.Min(1,5-boat.Time)),body,true);
    }
    public override void _Draw()
    {
        buttons.Clear();
        if (page==Page.Port) PortMenu();
        else if (page==Page.Cove)
        {
            for(int i=0;i<3;i++)
                if ((beach!.Found&1<<i)==0)
                {
                    var at=sea.Project(Cove.Shells[i],.44f);
                    DrawCircle(at,22,new Color(Ink,.82f));
                    Diamond(at,16,new Color("ffc1ff"));
                    Diamond(at,8,Cream);
                }
            Text("Three Bells Cove",720,65,41,Cream,title,true);
            int count=System.Numerics.BitOperations.PopCount((uint)beach!.Found);
            Text(count==3?"All three pearls found":$"Find the three pearls   ·   {count}/3",720,120,24,Gold,body,true);
            Text(beach.AtPier?"Walk north to explore    ·    E to sail home":"Esc to return to port",720,839,22,Cream,body,true);
        }
        else if(page==Page.Sail) SailingHud();
        else Overlay();
    }
}
