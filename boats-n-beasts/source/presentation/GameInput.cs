using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    readonly List<(Rect2 Bounds,Vector2 Arrow,V2 Target)> seaMarkers = new(2);
    static readonly Vector2 SpyglassCenter = new(720,426);
    static readonly Rect2 SpyglassPanel = new(726,831,249,44);
    static readonly Rect2 OrderPanel = new(513,25,414,60);
    static readonly Rect2 BoostPanel = new(27,793,318,80);
    static readonly Rect2 ActionPanel = new(1095,793,318,80);
    static readonly Rect2 ChordPanel = new(385,805,670,58);
    bool ShowChord => run.MarasPulse && Battle;
    bool ShowPulse => run.Beach == null && (counterLife > 0 || !run.SeaClear && !run.Choosing);

    (V2 Point,float Until)? diversion;
    bool mouseBoost, boostAhead;
    bool BoostHeld => Down(Key.Space) || Down(Key.Shift) || Button(JoyButton.B) || Input.IsMouseButtonPressed(MouseButton.Right);
    bool mouseStrike;
    Page clickPage;

    void ShowChart()
    {
        paused = true;
        ShowPage(Page.Chart);
    }

    void ToggleSpyglass()
    {
        ocean.Spyglass = !ocean.Spyglass;
        if (ocean.Spyglass) run.SpotBrine();
    }

    bool ClickedStop(Shore shore,Vector2 cursor)
    {
        var stop = shore.Nearby;
        if (stop==Stop.None && run.AtPier)
        {
            var jetty = ocean.Screen(run.Island.Position+Headlands.Jetty);
            var ship = ocean.Screen(run.Position,.7f);
            return cursor.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(cursor,jetty,ship))<=62*62;
        }
        var site = stop==Stop.None ? Shore.Beacon : shore.Site(stop);
        var point = run.Island.Position+site;
        if (stop==Stop.Hoard) point.X+=32;
        if (stop==Stop.GhostFlag) point.X+=98;
        float height = shore.Map.Height(site)*.01f;
        var (width,top) = stop switch
        {
            Stop.Market => (66,2.35f),
            Stop.GhostFlag => (110,2f),
            Stop.Kite => (60,1.15f),
            Stop.Bottle or Stop.Honey or Stop.Canvas => (32,1f),
            _ => (40,1.55f)
        };
        var corner = ocean.Screen(point-V2.UnitX*width,height+top);
        var foot = ocean.Screen(point+V2.UnitX*width,height);
        return new Rect2(corner,foot-corner).Grow(10).HasPoint(cursor);
    }

    bool OverGlass(Vector2 cursor)
    {
        if (SpyglassPanel.HasPoint(cursor)) return true;
        if (ocean.Spyglass) return cursor.DistanceSquaredTo(SpyglassCenter)<=403*403;
        float reach = Canvas.Size.Y/(run.Beach is { Guarded:true } ? 19 : 30);
        var hull = ocean.Screen(run.Position);
        var mast = ocean.Screen(run.Position,ActorArt3D.BoatHudHeight);
        if (cursor.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(cursor,hull,mast))<=reach*reach) return true;
        if (run.Stage!=0) return ocean.OverDrownedCrew(cursor+Position,reach*.65f);
        reach *= 1.4f;
        var whale = run.Position+Beacons.BrineAtPier;
        var body = ocean.Screen(whale,.15f);
        var jet = ocean.Screen(whale,1.3f);
        return cursor.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(cursor,body,jet))<=reach*reach;
    }

    void PlayClick(Vector2 screen)
    {
        var cursor = screen-Position;
        if (run.Beach is { } shore)
        {
            if (ShowingBerth(shore) && BerthPanel.HasPoint(cursor))
            {
                if (shore.Nearby!=Stop.Charter && HireButton(shore.Nearby).HasPoint(cursor)) interact = true;
                return;
            }
            if (shore.Kettle>0 && OrderPanel.HasPoint(cursor)) dashInput = Steering();
            else if (shore.Surveying && SpyglassPanel.HasPoint(cursor)) ShowChart();
            else if (shore.LookingBack && OverGlass(cursor)) ToggleSpyglass();
            else if (shore.Watching || shore is { Searching:true, Secret:Secret.Chimes } ||
                run.CanInteractAshore && (OrderPanel.HasPoint(cursor) || ActionPanel.HasPoint(cursor) || ClickedStop(shore,cursor))) interact = true;
            else if (BoostPanel.HasPoint(cursor)) dashInput = Steering();
            else mouseStrike = attackTapped = true;
            return;
        }
        if (OrderPanel.HasPoint(cursor))
        {
            if (run.CanAnswer || run.CanDock) interact = true;
            return;
        }
        if (BoostPanel.HasPoint(cursor))
        {
            mouseBoost = true;
            dashInput = Steering();
            return;
        }
        if (ShowPulse && ActionPanel.HasPoint(cursor) || ShowChord && ChordPanel.HasPoint(cursor))
        {
            attackTapped = true;
            return;
        }
        if (run.CanAnswer && ocean.OverNell(screen))
        {
            interact = true;
            return;
        }
        diversion = null;
        heldSteering = Steering();
        var point = ocean.NoteTarget(screen) ?? ocean.WorldPoint(screen);
        foreach (var marker in seaMarkers)
            if (marker.Bounds.HasPoint(cursor) || marker.Arrow.DistanceSquaredTo(cursor) <= 26*26)
                point = marker.Target;
        var pier = point-run.Island.Position-Headlands.Jetty;
        bool onPier = Math.Abs(pier.X) < 60 && pier.Y is >= -40 and <= 285;
        if (onPier && run.CanDock) interact = true;
        else destination = onPier || V2.Distance(point,run.Dock)<160 ? run.Dock : point;
    }

    static bool Down(Key key) => Input.IsPhysicalKeyPressed(key);
    bool Button(JoyButton key) => Pad && Input.IsJoyButtonPressed(device, key);
    const float MoveThresholdSquared = .055f;
    static V2 LeftStick(int id) => new(Input.GetJoyAxis(id, JoyAxis.LeftX), Input.GetJoyAxis(id, JoyAxis.LeftY));
    V2 Stick => Pad ? LeftStick(device) : default;
    V2 heldSteering;
    V2 PadMove()
    {
        if (!Pad) return default;
        var arrows = new V2((Button(JoyButton.DpadRight) ? 1 : 0) - (Button(JoyButton.DpadLeft) ? 1 : 0),
            (Button(JoyButton.DpadDown) ? 1 : 0) - (Button(JoyButton.DpadUp) ? 1 : 0));
        if (arrows != default) return arrows;
        var stick = Stick;
        return stick.LengthSquared() > MoveThresholdSquared ? stick : default;
    }
    V2 Steering()
    {
        var move = new V2((Down(Key.D) || Down(Key.Right) ? 1 : 0) - (Down(Key.A) || Down(Key.Left) ? 1 : 0),
            (Down(Key.S) || Down(Key.Down) ? 1 : 0) - (Down(Key.W) || Down(Key.Up) ? 1 : 0));
        return move == default ? PadMove() : move;
    }
    SailInput ReadSail()
    {
        var move = run.Beach != null && dashInput is V2 direction && direction != default ? direction : Steering();
        if (heldSteering != default)
        {
            if (move != default && V2.Dot(V2.Normalize(move),V2.Normalize(heldSteering)) > .9f) move = default;
            else heldSteering = default;
        }
        if (move != default || run.Beach != null) destination = null;
        else if (dashInput.HasValue)
        {
            var escape = run.DiveEscape(destination).GetValueOrDefault();
            if (escape != default)
            {
                var evade = run.Position + escape;
                if (destination is V2 goal && (goal == run.Dock || goal == run.SignalPoint || StartingArea.Chimes.Contains(goal) ||
                    run.World.Places.Any(p => p.Position == goal && p.Kind is PlaceKind.Barrel or PlaceKind.Treasure && !run.World.Depletion.ContainsKey(p.Id))))
                {
                    float delay = 0;
                    foreach (var cue in run.Warnings) delay = Math.Max(delay,cue.Remaining);
                    foreach (var shot in run.Shots)
                        if (shot.Hostile) delay = Math.Max(delay,shot.Life);
                    diversion = (evade,run.CombatTime + delay);
                }
                else
                {
                    diversion = null;
                    destination = evade;
                }
            }
        }
        if (run.CombatTime >= diversion?.Until || destination == null) diversion = null;
        if (dashInput.HasValue) boostAhead = !destination.HasValue;
        if (destination is V2 point)
        {
            bool dock = point == run.Dock;
            float reach = run.Ambush && point == run.Skiff ? Voyage.EscortRadius * .75f : 44;
            if (diversion is { } turn)
            {
                if (V2.Distance(turn.Point,run.Position) >= 44) move = turn.Point - run.Position;
                else diversion = (run.Position,turn.Until);
            }
            else if (dock && run.CanDock || V2.Distance(point,run.Position) < reach) destination = null;
            else move = run.CourseTurn(point) - run.Position;
        }
        bool fire = Down(Key.F) || Button(JoyButton.X) || mouseStrike && Input.IsMouseButtonPressed(MouseButton.Left);
        attackArmed = fire && (attackArmed || attackTapped);
        boostArmed = BoostHeld && (boostArmed || dashInput.HasValue && !mouseBoost);
        bool boost = dashInput.HasValue || run.Beach == null && (mouseBoost || boostArmed);
        if (run.Beach != null || !boost || move != default || destination.HasValue) boostAhead = false;
        if (boostAhead) move = dashInput is V2 tap && tap != default ? tap : new V2(MathF.Sin(run.Heading),-MathF.Cos(run.Heading));
        var input = new SailInput(move, boost, attackTapped || run.Beach!=null && attackArmed && log.Hold, interact, destination);
        interact = attackTapped = false;
        dashInput = null;
        return input;
    }
    void BrowseStick()
    {
        if (!Pad || stickDelay > 0) return;
        var stick = Stick;
        if (stickHeld && stick.LengthSquared() > .23f) return;
        stickHeld = false;
        if (Math.Abs(stick.X) > .72f && Math.Abs(stick.Y) < .45f && focus < buttons.Count && buttons[focus].Adjust != null)
        {
            Horizontal(Math.Sign(stick.X));
            stickHeld = true;
            return;
        }
        float axis = page == Page.Blessing ? stick.X : stick.Y;
        if (Math.Abs(axis) > .64f)
        {
            Step(Math.Sign(axis));
            stickDelay = .21f;
        }
    }
    void Step(int direction)
    {
        if (buttons.Count < 2) return;
        pressed = -1;
        focus = (focus + direction + buttons.Count) % buttons.Count;
        sound.Cue("click");
    }
    void Horizontal(int direction)
    {
        if (page == Page.Blessing) Step(direction);
        else Choose(focus,direction);
    }
    void Back()
    {
        if (history.TryPop(out var previous)) ShowPage(previous.Page,previous.Focus);
        else if (page==Page.Play) Pause();
        else if (page is Page.Pause or Page.Chart) Resume();
        else if (page==Page.Result && screenAge >= .12f) Home();
    }

    public override void _Input(InputEvent ev)
    {
        if (backgrounded) return;
        if (ev is InputEventJoypadMotion axis && axis.Axis is JoyAxis.LeftX or JoyAxis.LeftY)
        {
            if (Playing ? LeftStick(axis.Device).LengthSquared() > MoveThresholdSquared : Math.Abs(axis.AxisValue) > .48f)
                device = axis.Device;
            return;
        }
        if (ev is InputEventMouseMotion motion)
        {
            if (!Playing && page!=Page.Chart && motion.Relative.LengthSquared() > 1)
            {
                device = -1;
                int hover = buttons.FindIndex(b => b.Rect.HasPoint(motion.Position-Position));
                if (hover >= 0) focus = hover;
            }
            return;
        }
        if (ev is InputEventMouseButton mouse)
        {
            if (mouse.Pressed && mouse.ButtonIndex == MouseButton.Left)
            {
                if (mouse.DoubleClick && clickPage != page) return;
                clickPage = page;
            }
            if (mouse.Pressed && page!=Page.Chart && (!Playing || PadMove() == default))
                device = -1;
            if (Playing)
            {
                if (!mouse.Pressed)
                {
                    if (mouse.ButtonIndex == MouseButton.Left)
                    {
                        mouseBoost = false;
                        mouseStrike = false;
                    }
                    return;
                }
                if (mouse.ButtonIndex == MouseButton.Left) PlayClick(mouse.Position);
                if (mouse.ButtonIndex == MouseButton.Right) dashInput = Steering();
            }
            else if (mouse.ButtonIndex == MouseButton.Left)
            {
                if (page==Page.Chart) QueueRedraw();
                int hover = buttons.FindIndex(b => b.Rect.HasPoint(mouse.Position-Position));
                if (page==Page.Post && hover<0)
                    for (int i=0;i<Postbag.Length;i++)
                        if (PostTab(i).HasPoint(mouse.Position-Position)) hover = buttons.Count+i;
                if (mouse.Pressed) pressed = hover;
                else
                {
                    if (hover >= 0 && hover == pressed)
                    {
                        if (page==Page.Post && hover>=buttons.Count)
                        {
                            pressed = -1;
                            focus = 0;
                            sound.Cue("click");
                            SelectLetter(hover-buttons.Count);
                            return;
                        }
                        device = -1;
                        var row = buttons[hover];
                        float x = (mouse.Position.X-Position.X-row.Rect.Position.X)/row.Rect.Size.X;
                        bool action = row.Adjust == null || page == Page.Post && x <= .53f;
                        Choose(hover,action ? 0 : x < .75f ? -1 : 1);
                    }
                    pressed = -1;
                }
            }
            return;
        }
        if (!ev.IsPressed() || ev.IsEcho()) return;
        Key k = Key.None;
        JoyButton joy = JoyButton.Invalid;
        if (ev is InputEventKey key)
        {
            k = key.PhysicalKeycode;
            if (!Playing || k == Key.Escape || PadMove() == default) device = -1;
        }
        else if (ev is InputEventJoypadButton pad) { device = pad.Device; joy = pad.ButtonIndex; }
        else return;
        pressed = -1;
        if (page == Page.Reunion)
        {
            if (ocean.Finale >= (log.Wins==1 ? 2.6f : .35f) && (k is Key.Enter or Key.KpEnter or Key.Escape || joy is JoyButton.A or JoyButton.B or JoyButton.Start))
                ShowPage(Page.Result);
            return;
        }
        if ((k == Key.M || joy == JoyButton.Back) && run.Mode==VoyageMode.Ashore)
        {
            if (page==Page.Chart) Back();
            else if (page==Page.Pause) Open(Page.Chart);
            else if (Playing) ShowChart();
            return;
        }
        if (k == Key.Escape || joy == JoyButton.Start)
        {
            Back();
            return;
        }
        if (Playing)
        {
            if (k is Key.E or Key.Enter || joy == JoyButton.A) interact = true;
            if (k == Key.F || joy == JoyButton.X)
            {
                if (run.Beach is { LookingBack:true }) ToggleSpyglass();
                else attackTapped = true;
            }
            if (joy==JoyButton.B && run.Beach is { LookingBack:true })
            {
                if (ocean.Spyglass) ocean.Spyglass = false;
                else interact = true;
            }
            else if (k is Key.Space or Key.Shift || joy == JoyButton.B) dashInput = Steering();
            return;
        }
        if (joy == JoyButton.B) Back();
        else if (k is Key.Up or Key.W || joy == JoyButton.DpadUp) Step(-1);
        else if (k is Key.Down or Key.S || joy == JoyButton.DpadDown) Step(1);
        else if (k is Key.Left or Key.A || joy == JoyButton.DpadLeft) Horizontal(-1);
        else if (k is Key.Right or Key.D || joy == JoyButton.DpadRight) Horizontal(1);
        else if (k is Key.Enter or Key.KpEnter || joy == JoyButton.A) Choose(focus);
    }
}
