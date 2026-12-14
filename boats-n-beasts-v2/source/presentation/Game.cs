using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    enum Page { Port, Sail, Pause, Cove, Guide, Journal, Talk, Atlas }
    Page page;
    readonly Soundtrack music=new();
    Seascape sea=null!;
    readonly ConfigFile save=new();
    const string SavePath="user://settings.cfg";
    bool playtest;
    Sailing boat=null!;
    Cove? beach;
    float volume=.5f;
    bool still,closing,guideFromPause;
    float underWay;
    float? heardAt;
    bool departed;
    bool rayHome,stars;
    float readyFlash,callTime;
    float? echoUsed;
    int rig,selection;
    readonly List<(Rect2 Bounds,Action Action)> buttons=new();
    public override void _Ready()
    {
        GetTree().AutoAcceptQuit=false;
        playtest=OS.GetCmdlineUserArgs().Contains("--playtest");
        if (!playtest) save.Load(SavePath);
        chart=new((uint)(long)save.GetValue("chart","seed",GD.Randi()),
            (Isle)(int)save.GetValue("chart","seen",0),(Isle)(int)save.GetValue("chart","notes",0));
        stars=(bool)save.GetValue("chart","stars",false);
        atlas=new((Star)(int)save.GetValue("chart","carrying",0),
            save.GetValue("chart","homes",Array.Empty<float>()).AsFloat32Array(),
            save.GetValue("chart","winds",Array.Empty<int>()).AsInt32Array());
        heard=(int)save.GetValue("chart","heard",0);
        melody=Math.Clamp((int)save.GetValue("chart","bells",0),0,3);
        rig=Math.Clamp((int)save.GetValue("game","sail",0),0,2);
        rayHome=(bool)save.GetValue("game","ray_home",false);
        volume=(float)save.GetValue("game","music",.5f);
        music.VolumeLinear=(float)save.GetValue("game","master",.75f);
        still=(bool)save.GetValue("game","steady",false);
        AddChild(sea=new Seascape());
        AddChild(music);
        Port();
    }
    void Save()
    {
        if (playtest) return;
        save.SetValue("chart","stars",stars);
        save.SetValue("chart","carrying",(int)atlas.Carrying);
        save.SetValue("chart","homes",atlas.Pack());
        save.SetValue("chart","winds",atlas.Winds.SelectMany(w=>new[]{w.A,w.B}).ToArray());
        save.SetValue("chart","heard",heard);
        save.SetValue("chart","bells",melody);
        save.SetValue("chart","seed",(long)chart.Seed);
        save.SetValue("chart","notes",(int)chart.Notes);
        save.SetValue("chart","seen",(int)chart.Seen);
        save.SetValue("game","sail",rig);
        save.SetValue("game","ray_home",rayHome);
        save.SetValue("game","music",volume);
        save.SetValue("game","master",music.VolumeLinear);
        save.SetValue("game","steady",still);
        if (save.Save(SavePath)!=Error.Ok) GD.PushWarning("Could not save settings.");
    }
    bool Paused=>page is Page.Pause or Page.Journal or Page.Atlas || page==Page.Guide && guideFromPause;
    void Show(Page next)
    {
        page=next;
        selection=next==Page.Port && stories.Count>0?1:0;
        buttons.Clear();
        dash=null;
        waitForRelease=Input.IsMouseButtonPressed(MouseButton.Left);
        music.Pause(Paused);
        QueueRedraw();
    }
    Archipelago Ocean()=>new(playtest?1470344u:chart.Seed,!playtest,playtest?null:atlas);
    void Start(bool together=false,Haven? haven=null)
    {
        boat=new(rig,page==Page.Port ? boat.World : Ocean()) { WindSail=chart.WindSail, Solo=!playtest && rayHome && !together };
        if (haven!=null) boat.Depart(haven);
        lastHome=null;
        carrierSeen=false;
        starNotice="";
        if (haven!=null) Notice(haven.Name,haven.Resident==Star.Calf?"The star calf welcomes you back":"The young sky ray welcomes you back");
        if (SongKnown) boat.LearnSong();
        if (together) boat.Song.Join();
        chart.Depart();
        sight=Isle.None;
        echoUsed=null;
        departed=false;
        readyFlash=0;
        underWay=0;
        heardAt=null;
        Show(Page.Sail);
        sea.Advance(0,boat,rig,true,null,still);
    }
    void Port()
    {
        bool returned=boat!=null && departed && page is Page.Sail or Page.Pause;
        beach=null;
        if (boat!=null && boat.Song.Awake && !rayHome)
        {
            rayHome=true;
            Save();
        }
        boat=new(rig,Ocean());
        if (rayHome) boat.Song.Join();
        Welcome(returned);
        Show(Page.Port);
        sea.Advance(0,boat,rig,false,null,still);
    }
    void ChangeRig(int move)
    {
        rig=(rig+move+3)%3;
        Save();
    }
    void Guide()
    {
        guideFromPause=page==Page.Pause;
        Show(Page.Guide);
    }
    void Back()
    {
        if(page==Page.Atlas) Show(beforeAtlas);
        else if(page==Page.Talk) EndTalk();
        else if(page==Page.Journal) Show(beforeJournal);
        else if(page==Page.Pause) Show(Page.Sail);
        else if(page==Page.Sail) Show(Page.Pause);
        else if(page==Page.Guide) Show(guideFromPause?Page.Pause:Page.Port);
        else if(page==Page.Cove) LeaveCove();
    }
    async void CloseGame()
    {
        if (closing) return;
        closing=true;
        Save();
        SetProcessInput(false);
        SetProcess(false);
        await music.Drain();
        GetTree().Quit();
    }
    public override void _Notification(int what)
    {
        if (what==NotificationWMCloseRequest) CloseGame();
        if (closing) return;
        if (what==NotificationApplicationFocusOut && page==Page.Sail) Show(Page.Pause);
    }
    void Sail(float dt)
    {
        bool hadEcho=boat.Echo;
        boat.Advance(dt,new(Steer(),dash,DashHeld));
        if ((boat.Events&Maneuver.Call)!=0) callTime=boat.Time;
        if (hadEcho && !boat.Echo) echoUsed=boat.Time;
        dash=null;
        if ((boat.Events&(Maneuver.Ready|Maneuver.Breaker))!=0) readyFlash=1;
        readyFlash=Math.Max(0,readyFlash-dt*2.4f);
        if (playtest)
        {
            if (boat.Song.Span>.32f) heardAt??=boat.Time;
        }
        else if (boat.Song.Island==null) heardAt=null;
        else if (!SightVisible && !boat.Solo && !boat.Song.Awake && boat.Song.Span>.6f) heardAt??=boat.Time;
        if (boat.Speed>70) underWay+=dt;
        if (V2.DistanceSquared(boat.Position,boat.World.Berth)>220*220) departed=true;
        RecordSight();
        DiscoverStars();
        Feedback();
    }
    public override void _Process(double delta)
    {
        float dt=Math.Min(.05f,(float)delta);
        Position=(GetViewportRect().Size-new Vector2(1440,900))*.5f;
        if(!Paused)
        {
            if(page==Page.Sail) Sail(dt);
            else if(page==Page.Cove) Walk(dt);
            music.Mix(page==Page.Sail?boat:null,volume);
            sea.Advance(dt,boat,rig,page==Page.Sail,beach,still,SteeringByMouse);
        }
        QueueRedraw();
    }
}
