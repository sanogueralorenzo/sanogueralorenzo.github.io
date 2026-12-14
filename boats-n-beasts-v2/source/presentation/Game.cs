using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    enum Page { Port, Powers, Sail, Pause, Cove, Guide, Result }
    Page page;
    readonly Soundtrack music=new();
    Seascape sea=null!;
    readonly ConfigFile save=new();
    const string SavePath="user://settings.cfg";
    Sailing boat=null!;
    Cove? beach;
    float volume=.5f;
    bool still,closing,guideFromPause;
    float underWay;
    bool departed;
    uint chartSeed;
    float readyFlash;
    int rig,selection;
    Ability choice;
    readonly List<(Rect2 Bounds,Action Action)> buttons=new();
    public override void _Ready()
    {
        GetTree().AutoAcceptQuit=false;
        save.Load(SavePath);
        rig=Math.Clamp((int)save.GetValue("game","sail",0),0,2);
        choice=(Ability)Math.Clamp((int)save.GetValue("game","ability",0),0,Powers.Length-1);
        volume=(float)save.GetValue("game","music",.5f);
        music.VolumeLinear=(float)save.GetValue("game","master",.75f);
        still=(bool)save.GetValue("game","steady",false);
        AddChild(sea=new Seascape());
        AddChild(music);
        Port();
    }
    void Save()
    {
        save.SetValue("game","sail",rig);
        save.SetValue("game","ability",(int)choice);
        save.SetValue("game","music",volume);
        save.SetValue("game","master",music.VolumeLinear);
        save.SetValue("game","steady",still);
        if (save.Save(SavePath)!=Error.Ok) GD.PushWarning("Could not save settings.");
    }
    bool Paused=>page==Page.Pause || page==Page.Guide && guideFromPause;
    void Show(Page next)
    {
        page=next;
        selection=page==Page.Powers ? (int)choice : 0;
        buttons.Clear();
        dash=null;
        waitForRelease=Input.IsMouseButtonPressed(MouseButton.Left);
        music.Pause(Paused);
        QueueRedraw();
    }
    void Start(bool survival,bool retry=false)
    {
        bool atPort=page is Page.Port or Page.Powers;
        if (!atPort && !retry) chartSeed=GD.Randi();
        boat=new(rig,atPort ? boat.World : new Archipelago(chartSeed))
        {
            Hunt=survival ? new Survival(SeedRandom.Hash(chartSeed,0,0,0x5276),choice) : null
        };
        bursts.Clear();
        resultAge=protectedTip=repairFlash=chainFlash=0;
        chain=0;
        firstHit=true;
        introduced.Clear();
        encounterTip=null;
        departed=false;
        readyFlash=0;
        underWay=0;
        Show(Page.Sail);
        sea.Advance(0,boat,rig,true,null,still);
    }
    void Port()
    {
        beach=null;
        chartSeed=GD.Randi();
        boat=new(rig,new Archipelago(chartSeed));
        Show(Page.Port);
        sea.Advance(0,boat,rig,false,null,still);
    }
    void Land()
    {
        beach=new();
        Show(Page.Cove);
        sea.Advance(0,boat,rig,false,beach,still);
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
        if(page==Page.Pause) Show(Page.Sail);
        else if(page==Page.Sail) Show(Page.Pause);
        else if(page==Page.Guide) Show(guideFromPause?Page.Pause:Page.Port);
        else if(page==Page.Powers) Show(Page.Port);
        else if(page!=Page.Port) Port();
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
        boat.Advance(dt,new(Steer(),dash));
        dash=null;
        if ((boat.Events&(Maneuver.Ready|Maneuver.Breaker|Maneuver.Damage))!=0) readyFlash=1;
        readyFlash=Math.Max(0,readyFlash-dt*2.4f);
        if (boat.Speed>70) underWay+=dt;
        if (V2.DistanceSquared(boat.Position,boat.World.Berth)>220*220) departed=true;
        if (boat.Hunt!=null) UpdateHunt(dt,boat.Hunt);
        Feedback();
    }
    public override void _Process(double delta)
    {
        float dt=Math.Min(.05f,(float)delta);
        Position=(GetViewportRect().Size-new Vector2(1440,900))*.5f;
        if (page==Page.Result)
        {
            resultAge+=dt;
            music.Mix(null,volume);
        }
        else if(!Paused)
        {
            if(page==Page.Sail) Sail(dt);
            else if(page==Page.Cove) beach!.Move(Steer(),dt);
            music.Mix(page==Page.Sail?boat:null,volume);
            sea.Advance(dt,boat,rig,page==Page.Sail,beach,still,SteeringByMouse);
            if (boat.Hunt is { Over:true }) FinishHunt();
        }
        QueueRedraw();
    }
}
