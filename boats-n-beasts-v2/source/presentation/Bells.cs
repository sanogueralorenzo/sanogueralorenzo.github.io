using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    bool fromSea;
    int melody;
    bool SongKnown=>melody==3;
    readonly Rect2 passageButton=new(480,779,480,64);
    void Land(Isle entrance)
    {
        fromSea=page==Page.Sail;
        beach=new(entrance,melody);
        Show(Page.Cove);
        sea.Advance(0,boat,rig,false,beach,still);
    }
    void LeaveCove()
    {
        if (!fromSea) { Port();return; }
        beach=null;
        Show(Page.Sail);
        sea.Advance(0,boat,rig,true,null,still);
    }
    void Walk(float dt)
    {
        var bell=beach!.Move(Steer(),dt);
        if (bell==Isle.None) return;
        music.Charted(bell);
        if (beach.Phrase==melody) return;
        melody=beach.Phrase;
        if (SongKnown)
        {
            music.Celebrate();
            boat.LearnSong();
            sea.Home(chart.Seen,true,false);
        }
        Save();
    }
    void PassageHint()
    {
        string key=device switch {Device.Pad=>"X",Device.Mouse=>"Click",_=>"E"};
        Plate(passageButton,new Color(Ink,.92f),Mint);
        Text($"{key}   ·   Cross to Three Bells Cove",720,811,22,Cream);
    }
    void DrawCove()
    {
        var cove=beach!;
        for(int i=0;i<Cove.Bells.Length;i++)
        {
            var isle=Cove.Bells[i];
            var tint=IsleLight.ColorOf(isle);
            var p=sea.Project(Cove.Shells[i],.4f);
            DrawCircle(p,17,Ink);
            Diamond(p,13,tint);
            if (cove.Last==isle && cove.Ring>0)
                DrawArc(p,18+92*(1-cove.Ring),0,Mathf.Tau,52,new Color(tint,cove.Ring),4,true);
        }
        Text("Three Bells Cove",720,62,37,Cream,title,true);
        string phrase=cove.Phrase switch
        {
            1=>"A low note lingers",2=>"Two voices in harmony",3=>"Echo learned   ·   Dash again before it refills",
            _=>cove.Last!=Isle.None?"The notes drift apart":"The bridges lead to three bells"
        };
        Text(phrase,720,114,22,Gold,body,true);
        for(int i=0;i<3;i++)
        {
            var at=new Vector2(674+i*46,160);
            DrawCircle(at,15,new Color(Ink,.92f));
            Diamond(at,11,i<cove.Phrase?IsleLight.ColorOf(SeaChart.Isles[i]):Dim.Darkened(.53f));
        }
        string leave=fromSea?"Back to ship":"Back to port";
        if (device==Device.Mouse)
        {
            Button(leave,1224,826,LeaveCove,268,52);
            Button("Journal",192,826,OpenJournal,240,52);
        }
        else
        {
            Text((device==Device.Pad?"B":"Esc")+"   ·   "+leave,1224,826,22,Cream,body,true);
            Text((device==Device.Pad?"Y":"J")+"   ·   Journal",192,826,22,Cream,body,true);
        }
        if (cove.AtPier) Text("Walk north to explore",720,827,21,Cream,body,true);
    }
}
