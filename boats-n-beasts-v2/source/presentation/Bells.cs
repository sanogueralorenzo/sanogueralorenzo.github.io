using BoatsNBeasts.Core;
using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    bool fromSea,learnedHere;
    int melody;
    bool SongKnown=>melody==3;
    readonly Rect2 passageButton=new(480,779,480,64);
    void Land(Isle entrance)
    {
        learnedHere=false;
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
            learnedHere=true;
            music.Celebrate();
            boat.LearnSong();
            sea.Home(chart.Notes,true,false);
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
        const float titleX=302;
        Text("Three Bells Cove",titleX,62,37,Cream,title,true);
        string phrase=cove.Phrase switch
        {
            1=>"The low bell waits for the highest voice",2=>"Two voices await the crown",
            3=>learnedHere?"Echo learned   ·   Dash again before it refills":"The three bells sing together",
            _=>cove.Last!=Isle.None?"The first bell bears a moon":"The bridges lead to three bells"
        };
        Text(phrase,titleX,114,21,Gold,body,true);
        if (learnedHere) Text("Mara has heard the song and returned to port",titleX,204,18,Mint,body,true);
        else if (cove.Last!=Isle.None && !chart.Answered(cove.Last))
            Text(Riddle(cove.Last),titleX,204,18,IsleLight.ColorOf(cove.Last),body,true);
        for(int i=0;i<3;i++)
        {
            var at=new Vector2(titleX-46+i*46,160);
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
