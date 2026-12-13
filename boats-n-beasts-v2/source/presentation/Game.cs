using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    enum Page { Port, Race, Pause, Result, Cove, Guide }
    Page page;
    readonly Soundtrack music=new();
    readonly Seascape sea=new();
    readonly ConfigFile save=new();
    const string SavePath="user://tidebreak.cfg";
    Regatta race=new(0,0);
    Cove? beach;
    float countdown,volume=.75f;
    bool still,bonus,record,jump,closing;
    int best,rig,lap,selection;
    readonly List<(Rect2 Bounds,Action Action)> buttons=new();
    public override void _Ready()
    {
        GetTree().AutoAcceptQuit=false;
        save.Load(SavePath);
        best=(int)save.GetValue("game","best",0);
        rig=Math.Clamp((int)save.GetValue("game","sail",0),0,2);
        bonus=(bool)save.GetValue("game","pearls",false);
        volume=(float)save.GetValue("game","volume",.75f);
        still=(bool)save.GetValue("game","steady",false);
        AddChild(sea);
        AddChild(music);
        music.VolumeLinear=volume;
        sea.Advance(0,race,rig,false,null,still);
        GetWindow().Title="Boats ’n’ Beasts   ·   Tidebreak";
    }
    void Save()
    {
        save.SetValue("game","best",best);
        save.SetValue("game","sail",rig);
        save.SetValue("game","pearls",bonus);
        save.SetValue("game","volume",volume);
        save.SetValue("game","steady",still);
        if (save.Save(SavePath)!=Error.Ok) GD.PushWarning("Tidebreak could not save this voyage.");
    }
    void Show(Page next)
    {
        page=next;
        selection=0;
        buttons.Clear();
        jump=false;
        music.StreamPaused=next==Page.Pause;
        QueueRedraw();
    }
    void Start()
    {
        race=new((uint)(++lap*13),rig);
        beach=null;
        countdown=4*Regatta.Beat;
        ResetSpray();
        Show(Page.Race);
        sea.Advance(0,race,rig,true,null,still);
        music.Start(true,bonus?2:rig);
        Save();
    }
    void Port()
    {
        beach=null;
        race=new(0,rig);
        Show(Page.Port);
        sea.Advance(0,race,rig,false,null,still);
        music.Start(false,0);
        Save();
    }
    void Land()
    {
        beach=new();
        Show(Page.Cove);
        sea.Advance(0,race,rig,false,beach,still);
    }
    void Finish()
    {
        record=race.Score>best;
        best=Math.Max(best,race.Score);
        Save();
        Show(Page.Result);
        music.Start(false,0);
        music.Reward(28);
    }
    void ChangeRig(int move)
    {
        rig=(rig+move+3)%3;
        music.Reward(rig*2);
    }
    void Back()
    {
        if(page==Page.Pause) Show(Page.Race);
        else if(page==Page.Race) Show(Page.Pause);
        else if(page==Page.Guide) Show(Page.Port);
        else if(page!=Page.Port) Port();
    }
    async void CloseGame()
    {
        if (closing) return;
        closing=true;
        SetProcessInput(false);
        SetProcess(false);
        await music.Drain();
        GetTree().Quit();
    }
    public override void _Notification(int what)
    {
        if (what==NotificationWMCloseRequest) CloseGame();
        if (closing) return;
        if (what==NotificationApplicationFocusOut && page==Page.Race) Show(Page.Pause);
    }
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouse m && page!=Page.Race)
        {
            var point=m.Position-Position;
            for(int i=0;i<buttons.Count;i++) if (buttons[i].Bounds.HasPoint(point))
            {
                selection=i;
                if(e is InputEventMouseButton { Pressed:true,ButtonIndex:MouseButton.Left }) buttons[i].Action();
                break;
            }
        }
        Key key=e is InputEventKey {Pressed:true,Echo:false} k ? k.PhysicalKeycode:Key.None;
        JoyButton joy=e is InputEventJoypadButton {Pressed:true} pad ? pad.ButtonIndex:JoyButton.Invalid;
        if(key==Key.Escape || joy is JoyButton.Start or JoyButton.B) { Back();return; }
        if(page==Page.Race)
        {
            if(key is Key.F or Key.Shift || joy==JoyButton.A || e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Middle}) jump=true;
            return;
        }
        bool accept=key is Key.Enter or Key.KpEnter or Key.Space || joy==JoyButton.A;
        if(page==Page.Cove)
        {
            if (beach!.AtPier && (accept || key==Key.E)) Port();
            return;
        }
        if(page==Page.Port)
        {
            if (key is Key.Left or Key.A || joy==JoyButton.DpadLeft) ChangeRig(-1);
            if (key is Key.Right or Key.D || joy==JoyButton.DpadRight) ChangeRig(1);
        }
        int direction=key is Key.Up or Key.W || joy==JoyButton.DpadUp ? -1 : key is Key.Down or Key.S || joy==JoyButton.DpadDown ? 1 : 0;
        if(buttons.Count>0)
        {
            selection=(selection+direction+buttons.Count)%buttons.Count;
            if(accept) buttons[selection].Action();
        }
    }
    V2 Steer(V2 from)
    {
        int Axis(Key first,Key second)=>Input.IsPhysicalKeyPressed(first)||Input.IsPhysicalKeyPressed(second) ? 1:0;
        V2 stick=new(Input.GetJoyAxis(0,JoyAxis.LeftX),Input.GetJoyAxis(0,JoyAxis.LeftY));
        if(stick.LengthSquared()>.045f) return stick;
        if (Input.IsMouseButtonPressed(MouseButton.Left))
        {
            var to=sea.Aim(GetViewport().GetMousePosition(),from);
            if (to.LengthSquared()>24*24) return V2.Normalize(to);
        }
        return new(Axis(Key.D,Key.Right)-Axis(Key.A,Key.Left),Axis(Key.S,Key.Down)-Axis(Key.W,Key.Up));
    }
    public override void _Process(double delta)
    {
        float dt=Math.Min(.05f,(float)delta);
        Position=(GetViewportRect().Size-new Vector2(1440,900))*.5f;
        if(page!=Page.Pause)
        {
            if(page==Page.Race)
            {
                float songTime=music.PositionSeconds;
                countdown=Math.Max(0,-songTime);
                bool drift=Input.IsPhysicalKeyPressed(Key.Space)||Input.IsJoyButtonPressed(0,JoyButton.X)||Input.IsMouseButtonPressed(MouseButton.Right);
                var helm=new Helm(Steer(race.Position),drift,jump);
                race.Advance(Math.Clamp(songTime-race.Time,0,.09f),helm);
                jump=false;
                Spray(dt);
                if(race.Finished) Finish();
            }
            else if(page==Page.Cove)
            {
                int found=beach!.Move(Steer(beach.At),dt);
                if(found>=0)
                {
                    music.Reward(4+found*2);
                    if (beach.Found==7) { bonus=true; Save(); }
                }
            }
            music.Mix(page==Page.Race?race:null);
            sea.Advance(dt,race,rig,page is Page.Race or Page.Result,beach,still);
        }
        QueueRedraw();
    }
}
