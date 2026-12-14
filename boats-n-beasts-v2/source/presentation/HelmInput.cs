using Godot;
using BoatsNBeasts.Core;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    V2? dash;
    readonly Rect2 pauseButton=new(1284,40,116,46);
    bool DashHeld=>Input.IsPhysicalKeyPressed(Key.Space) || Input.IsJoyButtonPressed(controller,JoyButton.A) ||
        Input.IsMouseButtonPressed(MouseButton.Right);
    Vector2 cursor;
    enum Device { Keys, Pad, Mouse }
    Device device;
    int controller;
    bool stickHeld,waitForRelease;
    string SteerTip=>device switch { Device.Pad=>"Left stick to steer", Device.Mouse=>"Hold left click to steer", _=>"WASD to steer" };
    string DashTip=>device switch { Device.Pad=>"A to dash", Device.Mouse=>"Right click to dash", _=>"Space to dash" };
    string DockTip=>device switch { Device.Pad=>"X to dock", Device.Mouse=>"Click the pier to dock", _=>"E to dock" };

    public override void _Input(InputEvent e)
    {
        Key key=e is InputEventKey {Pressed:true,Echo:false} k ? k.PhysicalKeycode:Key.None;
        JoyButton joy=e is InputEventJoypadButton {Pressed:true} pad ? pad.ButtonIndex:JoyButton.Invalid;
        if (key!=Key.None) device=Device.Keys;
        if (joy!=JoyButton.Invalid || e is InputEventJoypadMotion { Axis:JoyAxis.LeftX or JoyAxis.LeftY,AxisValue: >.22f or <-.22f })
        {
            controller=e.Device;
            device=Device.Pad;
        }
        if (e is InputEventMouse position) cursor=position.Position;
        if (e is InputEventMouseButton {Pressed:true} || e is InputEventMouseMotion && page==Page.Sail) device=Device.Mouse;
        if (e is InputEventMouseButton { Pressed:false,ButtonIndex:MouseButton.Left }) waitForRelease=false;
        if (e is InputEventMouse m && page!=Page.Sail)
        {
            var point=m.Position-Position;
            for(int i=0;i<buttons.Count;i++) if (buttons[i].Bounds.HasPoint(point))
            {
                selection=i;
                if(e is InputEventMouseButton { Pressed:true,ButtonIndex:MouseButton.Left }) { buttons[i].Action();return; }
                break;
            }
        }
        if (!playtest && (key==Key.J || joy==JoyButton.Y))
        {
            if (page==Page.Journal) Back();
            else if (page is Page.Sail or Page.Pause or Page.Port or Page.Cove) OpenJournal();
            return;
        }
        if(key==Key.Escape || joy is JoyButton.Start or JoyButton.B) { Back();return; }
        if(page==Page.Sail)
        {
            if (!playtest && e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} left &&
                pauseButton.HasPoint(left.Position-Position))
            {
                Show(Page.Pause);
                return;
            }
            if(key==Key.Space || joy==JoyButton.A) dash=Steer();
            if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Right} mouse) dash=Cursor(mouse.Position);
            var passage=Cove.Passage(boat);
            bool interact=key==Key.E || joy==JoyButton.X ||
                e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} tap && passageButton.HasPoint(tap.Position-Position);
            if (passage!=Isle.None && interact)
            {
                Land(passage);
                return;
            }
            if (stars && interact && Settle()) return;
            if (boat.AtPort && (key==Key.E || joy==JoyButton.X ||
                departed && e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click &&
                OnPier(click.Position))) Port();
            return;
        }
        bool accept=key is Key.Enter or Key.KpEnter or Key.Space || joy==JoyButton.A;
        if(page==Page.Cove)
        {
            if (beach!.AtPier && (accept || key==Key.E || joy==JoyButton.X)) LeaveCove();
            return;
        }
        if (e is InputEventJoypadMotion {Axis:JoyAxis.LeftX or JoyAxis.LeftY})
        {
            var stick=Stick();
            if (stick.Length()<.35f) stickHeld=false;
            if (stickHeld || stick.Length()<.66f) return;
            stickHeld=true;
            joy=Math.Abs(stick.X)>Math.Abs(stick.Y)
                ? (stick.X>0?JoyButton.DpadRight:JoyButton.DpadLeft)
                : (stick.Y>0?JoyButton.DpadDown:JoyButton.DpadUp);
        }
        if (page==Page.Atlas)
        {
            if (key is Key.Left or Key.A || joy==JoyButton.DpadLeft) Browse(-1);
            if (key is Key.Right or Key.D || joy==JoyButton.DpadRight) Browse(1);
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
    bool OnPier(Vector2 mouse)
    {
        var point=sea.Aim(mouse,boat.World.Port);
        return point.X is >84 and <233 && point.Y is >185 and <391;
    }
    V2 Stick()=>new(Input.GetJoyAxis(controller,JoyAxis.LeftX),Input.GetJoyAxis(controller,JoyAxis.LeftY));
    V2 Cursor(Vector2 mouse)
    {
        var offset=mouse-Position-sea.Project(boat.Position);
        var direction=OceanWorld.Unit(new(offset.X,offset.Y/NativeStage3D.Foreshortening));
        return direction*Math.Clamp((offset.Length()-18)/165,0,1);
    }
    bool SteeringByMouse=>!waitForRelease && Input.IsMouseButtonPressed(MouseButton.Left);
    V2 Steer()
    {
        if (SteeringByMouse)
        {
            if (beach==null) return Cursor(cursor);
            var to=sea.Aim(cursor,beach.At);
            return OceanWorld.Unit(to)*Math.Clamp((to.Length()-12)/96,0,1);
        }
        int Axis(Key first,Key second,JoyButton dpad)=>Input.IsPhysicalKeyPressed(first) ||
            Input.IsPhysicalKeyPressed(second) || Input.IsJoyButtonPressed(controller,dpad) ? 1:0;
        V2 keys=new(Axis(Key.D,Key.Right,JoyButton.DpadRight)-Axis(Key.A,Key.Left,JoyButton.DpadLeft),
            Axis(Key.S,Key.Down,JoyButton.DpadDown)-Axis(Key.W,Key.Up,JoyButton.DpadUp));
        if (keys!=default) return keys;
        var stick=Stick();
        return OceanWorld.Unit(stick)*Math.Clamp((stick.Length()-.2f)/.76f,0,1);
    }
    void Feedback()
    {
        if (device!=Device.Pad || still) return;
        if ((boat.Events&Maneuver.Awaken)!=0) Input.StartJoyVibration(controller,.21f,.15f,.28f);
        else if ((boat.Events&Maneuver.Impact)!=0) Input.StartJoyVibration(controller,.32f,.5f*boat.Impact,.12f);
        else if ((boat.Events&Maneuver.Dash)!=0) Input.StartJoyVibration(controller,.38f,.14f,.09f);
        else if ((boat.Events&(Maneuver.Breaker|Maneuver.Whirlpool))!=0) Input.StartJoyVibration(controller,.25f,.06f,.16f);
    }
}
