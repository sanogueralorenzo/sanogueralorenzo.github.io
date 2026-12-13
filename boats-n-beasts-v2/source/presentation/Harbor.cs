using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Ink=new("071d32"),Cream=new("fff1cd"),Gold=new("ffcf74"),Mint=new("7bf2d3"),Dim=new("accad2"),Red=new("ff795d");
    readonly Font title=new SystemFont{FontNames=["Georgia","Palatino"],FontWeight=700};
    readonly Font body=new SystemFont{FontNames=["Avenir Next","Trebuchet MS"],FontWeight=650};
    readonly Font number=new SystemFont{FontNames=["Avenir Next","Arial"],FontWeight=900,FontItalic=true};
    static readonly string[] RigNames=["Swift  ·  Wide pickup","Kestrel  ·  Sharp turns","Tempest  ·  Top speed"];
    Rect2 Canvas=>new(-Position,GetViewportRect().Size);
    void Text(string value,float x,float y,int size,Color tint,Font? face=null,bool shade=false)
    {
        var font=face??body;
        var at=new Vector2(x-font.GetStringSize(value,fontSize:size).X*.5f,y+size*.34f).Round();
        if(shade) DrawStringOutline(font,at,value,HorizontalAlignment.Left,-1,size,6,new Color(Ink,.86f));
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
        Text("Tidebreak",348,285,103,Cream,title);
        Text("Follow the notes. Outrun the tide.",348,369,24,Mint);
        Button("Race   ·   90 seconds",348,468,Start,408,72);
        Button("Three Bells Cove",348,552,Land,408);
        Button("Controls & sound",348,624,()=>Show(Page.Guide),408);
        Button("Quit",348,696,CloseGame,408);
        Text(best>0?$"BEST    {best:N0}":"S E L E C T   A   S A I L",1050,719,18,Gold,body,true);
        Button("‹",809,786,()=>ChangeRig(-1),56,58);
        Plate(new(846,757,408,58),new Color(Ink,.9f),new Color(Gold,.56f));
        Text(RigNames[rig],1050,786,23,Cream);
        Button("›",1291,786,()=>ChangeRig(1),56,58);
        if(bonus) Text("Cove horns unlocked",348,802,20,Mint);
    }
    void Overlay()
    {
        DrawRect(Canvas,new Color(Ink,.67f));
        Plate(new(358,65,724,770),new Color(Ink,.95f),new Color(Gold,.5f));
        Compass(720,137,37);
        if (page==Page.Guide)
        {
            Text("At the helm",720,222,52,Cream,title);
            Text("Aim with WASD, arrows, left stick or hold a click.",720,293,23,Mint);
            Text("Hold Space, X or right mouse to drift. Release to surge.",720,337,21,Cream);
            Text("Jump over lightning with F, Shift, A or middle click.",720,376,21,Cream);
            Text("Stay on the beat. Follow a ribbon through three notes.",720,433,21,Cream);
            Text("Gold plays melody. Blue finds pearls. Red adds speed.",720,470,21,Gold);
            Text("Race the ghost sail and escape the sea serpent.",720,508,21,Cream);
            Button($"Sound   ·   {volume*100:0}%",720,592,()=>{
                volume=volume>=.99f?0:Math.Min(1,volume+.25f);
                music.VolumeLinear=volume;Save();
            });
            Button(still?"Camera   ·   Steady":"Camera   ·   Dynamic",720,664,()=>{still=!still;Save();});
            Button("Return to port",720,736,Back);
        }
        else if(page==Page.Pause)
        {
            Text("Hove to",720,267,58,Cream,title);
            Text("Follow the notes. Jump the lightning. Drift to surge.",720,358,23,Mint);
            Text("Move   WASD      Drift   Space      Jump   F",720,410,21,Gold);
            Button("Resume",720,527,Back);
            Button("Restart race",720,601,Start);
            Button("Return to port",720,675,Port);
        }
        else
        {
            Text(record?"P E R S O N A L   B E S T":"F I N I S H",720,216,24,Gold);
            Text($"{race.Score:N0}",720,307,86,Cream,number);
            Text($"{race.Collected} notes    ·    {race.Perfect} perfect    ·    {race.BestChain} best chain",720,389,24,Mint);
            string ribbons=race.Ribbons==1 ? "1 ribbon" : $"{race.Ribbons} ribbons";
            string pearls=race.Pearls==1 ? "1 pearl" : $"{race.Pearls} pearls";
            Text($"{ribbons}    ·    {pearls}    ·    {race.Distance/10:N0} m",720,438,21,Cream);
            Text($"{Math.Abs(race.Lead)/10:N0} m {(race.Lead>=0?"ahead of":"behind")} the ghost sail",720,486,22,Gold);
            Button("Race again",720,585,Start);
            Button("Explore the cove",720,660,Land);
            Button("Return to port",720,735,Port);
        }
    }
    public override void _Draw()
    {
        buttons.Clear();
        if (page==Page.Port) PortMenu();
        else if (page==Page.Cove)
        {
            for(int i=0;i<3;i++)
                if ((beach!.Found&1<<i)==0) Glyph(sea.Project(Cove.Shells[i],.44f),Voice.Pearl,1.15f,1);
            Text("Three Bells Cove",720,65,41,Cream,title,true);
            int count=System.Numerics.BitOperations.PopCount((uint)beach!.Found);
            Text(count==3?"Horn harmony unlocked":$"Find the three pearls   ·   {count}/3",720,120,24,Gold,body,true);
            Text(beach.AtPier?"Walk north to explore    ·    E to sail home":"Esc to return to port",720,839,22,Cream,body,true);
        }
        else if(page==Page.Race) RaceHud();
        else Overlay();
    }
}
