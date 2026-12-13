using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    enum Page { Harbor, Gear, Keepsakes, Journal, Post, Settings, Help, Pause, Leave, Blessing, Reunion, Result, Play }
    readonly CaptainLog log = new();
    readonly VoyageAudio sound = new();
    readonly OceanView3D ocean = new();
    Voyage run = null!;
    Page page;
    readonly Stack<(Page Page,int Focus)> history = new();
    int banked, focus, device = -1;
    bool closing, backgrounded, paused, interact, confirmHeld, attackTapped, dashTapped, backHeld, stickHeld;
    V2? destination;
    float clock, screenAge, messageLife, healLife, rechargeLife, counterLife, freeze, stickDelay;
    string recovery = "", meal = "", message = "", firstLine = "", speaker = "";
    bool Pad => device >= 0;
    bool Playing => page == Page.Play;
    bool AtHome => ocean.Menu;
    bool Battle => run.Beach?.Enemies.Count > 0 || run.Enemies.Count > 0;
    bool Guardian => run.Boss || run.Stage == 2 && run.Beach is { Exploring: false };
    Rect2 Canvas => new(-Position,GetViewportRect().Size);
    void CenterHud() => Position = (GetViewportRect().Size-new Vector2(1440,900))*.5f;
    public override void _Ready()
    {
        GetWindow().Title = "Boats ’n’ Beasts   ·   The Last Light";
        GetTree().AutoAcceptQuit = false;
        if (log.Fullscreen) GetWindow().Mode = Window.ModeEnum.Fullscreen;
        GetViewport().SizeChanged += CenterHud;
        CenterHud();
        LoadType();
        ocean.Menu = true;
        ocean.Voyage = run = NewRun();
        AddChild(ocean);
        AddChild(sound);
        Input.JoyConnectionChanged += ConnectionChanged;
        ShowPage(Page.Harbor);
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= CenterHud;
        Input.JoyConnectionChanged -= ConnectionChanged;
    }
    Voyage NewRun() => new((uint)Random.Shared.NextInt64(1, 1L << 32), log.Weapon, log.Charm) { Assist = log.Assist };
    void Home()
    {
        ocean.Menu = true;
        ocean.Voyage = run = NewRun();
        ocean.Reset();
        destination = null;
        messageLife = healLife = rechargeLife = counterLife = freeze = 0;
        history.Clear();
        paused = false;
        ShowPage(Page.Harbor);
        sound.Cue("return");
    }

    Keepsake[] lockedAtLaunch = [];
    string newKeepsakes = "";
    void Launch()
    {
        banked = 0;
        lettersAtLaunch = LetterCount;
        lockedAtLaunch = Enum.GetValues<Keepsake>().Where(k => !log.Owns(k)).ToArray();
        ocean.Menu = false;
        ShowPage(Page.Play);
        sound.Cue("signal");
        Say("Nell", log.Runs == 0 ? "Three notes. That’s Mara! Light the beacons to bring her home." :
            log.Wins > 0 ? "It started with three notes. They woke the whole harbor." :
            "I kept the lamp burning. Try the eastern channel.", 5);
    }

    void ShowPage(Page next, int index = 0)
    {
        page = next;
        screenAge = 0;
        focus = index;
        buttons.Clear();
        pressed = -1;
        interact = attackTapped = dashTapped = false;
        heldSteering = default;
        backHeld = Button(JoyButton.B);
        stickHeld = Stick.LengthSquared() > .23f;
        stickDelay = 0;
        confirmHeld = Down(Key.F) || Input.IsMouseButtonPressed(MouseButton.Left) || Pad && Button(JoyButton.X);
        QueueRedraw();
    }

    void Say(string who, string line, float duration = 3.6f)
    {
        speaker = who.ToUpperInvariant();
        int split = -1;
        if (title.GetStringSize(line,fontSize:24).X > 664)
        {
            split = line.LastIndexOf(' ',line.Length/2);
            int after = line.IndexOf(' ',line.Length/2);
            if (after > 0 && after+split < line.Length) split = after;
        }
        firstLine = split > 0 ? line[..split] : "";
        message = line[(split+1)..];
        messageLife = duration;
    }

    void Dispatch(GameEvent ev)
    {
        if (run.Mode!=VoyageMode.Victory || ev.Kind!="bell")
            sound.Cue(ev.Kind == "lantern" ? $"note{(int)ev.Value}" : ev.Kind);
        ocean.Effect(ev);
        PortEvent(ev.Kind);
        CollectLetter(ev.Kind);
        switch (ev.Kind)
        {
            case "answer":
                Say("Nell", "Light all three beacons. Mara will know it’s you.", 4);
                break;
            case "summit":
                if (run.Stage == 0) Say("Nell", "When the arrows close, dodge. Then strike!", 4);
                else if (run.Stage == 1) Say("Pip", run.Risky ? "Strike the gold lantern three times to blast the choir!" :
                    "Stay in the lit circle. Its light will stun the choir.", 4);
                else Say("Vesper", "Give me the last note and you can go home.");
                break;
            case "choice":
                Say("Pip",run.PipsBell ? "That’s my bell! Did Dad send you? Help me find my lanterns." : "Over here! The choir scattered my lanterns.");
                break;
            case "pip":
                Say("Pip", run.Risky ? "Two silver, as promised. Don’t tell the guild." : "That’s all three. Let me patch your hull.");
                break;
            case "distress":
                Say("Pip", "Captain! I hear them under my boat.");
                break;
            case "ambush":
                Say("Pip", "Keep them off me! I’ll patch your hull.");
                break;
            case "saved":
                Say("Pip",run.PipsBell ? "I’m going home. Bet Dad’s still got the stove on." : ev.Value > 0 ? "Good as new. You’ve got one bell left." : "I can make it home from here.");
                break;
            case "boss":
                Say("Vesper", "I keep the voices of the lost. Do you want to hear hers?");
                break;
            case "burrow":
                Say("Mara", ev.Value == 1 ? "Don’t listen. That’s my voice, but it isn’t me." : "I can see your sail!");
                break;
            case "squall":
                Say("Nell", "Look for a gap between the falling stars.");
                break;
            case "rescue":
                Say("Mara’s compass", "The needle spun. Your heart started again.");
                break;
            case "relic":
                log.Charts |= 1 << (run.Stage == 0 ? 0 : run.Risky ? 2 : 1);
                log.Save();
                Say("Mara’s log", run.Stage == 0 ? "I tied my red scarf to the bell. You’ll know it’s mine." :
                    run.Risky ? "Vesper sang in your voice. I followed it onto the rocks." :
                    "Vesper took my voice. I can still ring the bells.", Shore.ReadingTime);
                break;
            case "bell":
                log.Lit = Math.Max(log.Lit, run.Lit);
                Say("Mara’s signal", run.Stage == 1 ? "Two lights burning. One more to bring me home." : "Meet me at the last light.");
                break;
            case "clear":
                if (run.Beach == null) Say("Channel clear", run.Stage == 2 ? "Vesper fled ashore. Follow the stolen voices." :
                    run.CanDock ? "The bell is high above the pier. Follow the lamps." : "Bring the ship alongside the pier.");
                else if (run.Stage==2) Say("Mara", "I’m here. Ring the last bell and I’ll answer.");
                else Say("Shore clear", "Ring the bell beneath the lantern.");
                break;
            case "surge":
                Say("Nell", "Get close to the conductors, inside their song.");
                break;
            case "hurt": freeze = .045f; break;
            case "kill" when run.Beach != null: freeze = .035f; break;
            case "interrupt": counterLife = .88f; break;
            case "counter": counterLife = .48f; break;
            case "riposte": freeze = .065f; break;
            case "heal" or "treasure":
                meal = "";
                recovery = ev.Kind=="heal" ? $"+{ev.Value:0.#} HP" : $"+{ev.Value:0} silver";
                healLife = 1.8f;
                break;
            case "recharged":
                rechargeLife = 1.8f;
                break;
            case "ration": meal = $"{CookAt((int)ev.Value)}’s soup"; break;
        }
    }

    public override void _Process(double delta)
    {
        if (closing) return;
        float dt = (float)Math.Min(delta,.05);
        clock += dt;
        screenAge += dt;
        stickDelay -= dt;
        if (!Playing && !backgrounded) BrowseStick();
        ocean.ReducedMotion = log.Still;
        ocean.PreviewFitting = page == Page.Gear ? Fitting : null;
        ocean.Rescued = log.Wins > 0;
        if (Playing)
        {
            messageLife -= dt;
            healLife -= dt;
            rechargeLife -= dt;
            counterLife -= dt;
            if (freeze > 0) freeze -= dt;
            else
            {
                Tick(dt);
                ocean.Advance(dt);
            }
        }
        else if (AtHome || page == Page.Result || page == Page.Reunion && !backgrounded)
        {
            ocean.Advance(dt);
            if (page == Page.Reunion && ocean.Finale >= 4.8f) ShowPage(Page.Result);
        }
        float speed = !Playing ? 0 : run.Beach is { } shore ? shore.Velocity.Length() / 235 : run.Velocity.Length() / run.Speed;
        sound.Mix(dt, speed, run.Beach, Playing && Battle, Playing && Guardian, paused, log.Music * .1f, log.Effects * .1f);
        QueueRedraw();
    }

    void Tick(float dt)
    {
        var input = ReadSail();
        ocean.Destination = destination;
        var prior = run.Mode;
        run.Tick(dt, input);
        foreach (var ev in run.Events) Dispatch(ev);
        run.Events.Clear();
        if (run.SilverEarned > banked)
        {
            log.Silver += run.SilverEarned - banked;
            banked = run.SilverEarned;
            log.Save();
        }
        if (prior == run.Mode) return;
        destination = null;
        if (run.Mode == VoyageMode.Blessing) ShowPage(Page.Blessing);
        else if (run.Ended)
        {
            bool won = run.Mode == VoyageMode.Victory;
            newKeepsakes = string.Join("   ·   ", lockedAtLaunch.Where(log.Owns).Select(k => Charms[(int)k]));
            log.Runs++;
            if (won) log.Wins++;
            log.Save();
            if (won) sound.Cue("victory");
            ShowPage(won ? Page.Reunion : Page.Result);
        }
        else if (run.Mode == VoyageMode.Sailing)
            Say("Nell", run.Choosing ? "Green for shelter. Gold for the wreck. You choose." : "Those lights in the storm are moving.");
        else if (run.Mode == VoyageMode.Landing) messageLife = 0;
        else if (run.Mode == VoyageMode.Ashore)
            Say("Nell", "Golden lamps mark the climb. The other paths are yours.", 4);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) CloseGame();
        if (what == NotificationApplicationFocusIn) backgrounded = false;
        if (what == NotificationApplicationFocusOut)
        {
            backgrounded = true;
            pressed = -1;
            if (Playing) Pause();
        }
    }
    async void CloseGame()
    {
        if (closing) return;
        closing = true;
        sound.StopAll();
        await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
        GetTree().Quit();
    }

    void ConnectionChanged(long id, bool on)
    {
        if (on || id != device) return;
        device = -1;
        if (Playing) Pause();
    }
    void Pause()
    {
        paused = true;
        ShowPage(Page.Pause);
    }
    void Resume()
    {
        history.Clear();
        paused = false;
        ShowPage(Page.Play);
        if (destination.HasValue || run.Beach is { Watching:true }) heldSteering = Steering();
    }
}
