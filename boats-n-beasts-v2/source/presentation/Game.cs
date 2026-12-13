using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    enum Page { Port, Sail, Pause, Cove, Guide }
    Page page;
    readonly Soundtrack music=new();
    readonly Seascape sea=new();
    readonly ConfigFile save=new();
    const string SavePath="user://settings.cfg";
    Sailing boat=new(0);
    Cove? beach;
    float volume=.5f;
    bool still,dash,closing,waitForRelease;
    int rig,selection;
    readonly List<(Rect2 Bounds,Action Action)> buttons=new();
    public override void _Ready()
    {
        GetTree().AutoAcceptQuit=false;
        save.Load(SavePath);
        rig=Math.Clamp((int)save.GetValue("game","sail",0),0,2);
        volume=(float)save.GetValue("game","music",.5f);
        music.VolumeLinear=(float)save.GetValue("game","master",.75f);
        still=(bool)save.GetValue("game","steady",false);
        AddChild(sea);
        AddChild(music);
        sea.Advance(0,boat,rig,false,null,still);
    }
    void Save()
    {
        save.SetValue("game","sail",rig);
        save.SetValue("game","music",volume);
        save.SetValue("game","master",music.VolumeLinear);
        save.SetValue("game","steady",still);
        if (save.Save(SavePath)!=Error.Ok) GD.PushWarning("Could not save settings.");
    }
    void Show(Page next)
    {
        page=next;
        selection=0;
        buttons.Clear();
        dash=false;
        waitForRelease=Input.IsMouseButtonPressed(MouseButton.Left);
        music.StreamPaused=next==Page.Pause;
        QueueRedraw();
    }
    void Start()
    {
        boat=new(rig);
        Show(Page.Sail);
        sea.Advance(0,boat,rig,true,null,still);
    }
    void Port()
    {
        beach=null;
        boat=new(rig);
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
    void Back()
    {
        if(page==Page.Pause) Show(Page.Sail);
        else if(page==Page.Sail) Show(Page.Pause);
        else if(page==Page.Guide) Show(Page.Port);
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
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed:false,ButtonIndex:MouseButton.Left }) waitForRelease=false;
        if (e is InputEventMouse m && page!=Page.Sail)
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
        if(page==Page.Sail)
        {
            if(key==Key.Space || joy==JoyButton.A || e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Right}) dash=true;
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
        if(stick.LengthSquared()>.04f) return V2.Normalize(stick)*Math.Min(1,(stick.Length()-.2f)*1.25f);
        if (!waitForRelease && Input.IsMouseButtonPressed(MouseButton.Left))
        {
            var to=sea.Aim(GetViewport().GetMousePosition(),from);
            if (to.LengthSquared()>20*20) return V2.Normalize(to)*Math.Clamp((to.Length()-20)/200,0,1);
        }
        return new(Axis(Key.D,Key.Right)-Axis(Key.A,Key.Left),Axis(Key.S,Key.Down)-Axis(Key.W,Key.Up));
    }
    public override void _Process(double delta)
    {
        float dt=Math.Min(.05f,(float)delta);
        Position=(GetViewportRect().Size-new Vector2(1440,900))*.5f;
        if(page!=Page.Pause)
        {
            if(page==Page.Sail)
            {
                boat.Advance(dt,new(Steer(boat.Position),dash));
                dash=false;
            }
            else if(page==Page.Cove) beach!.Move(Steer(beach.At),dt);
            music.Mix(page==Page.Sail?boat:null,volume);
            sea.Advance(dt,boat,rig,page==Page.Sail,beach,still);
        }
        QueueRedraw();
    }
}
