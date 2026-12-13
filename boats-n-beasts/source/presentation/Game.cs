using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game : Node2D
{
    enum Page { Harbor, Gear, Keepsakes, Journal, Post, Settings, Help, Pause, Chart, Leave, Quit, Blessing, Reunion, Result, Play }
    readonly CaptainLog log = new();
    readonly VoyageAudio sound = new();
    readonly OceanView3D ocean = new();
    Voyage run = null!;
    Page page;
    readonly Stack<(Page Page,int Focus)> history = new();
    int banked, focus, device = -1;
    bool closing, backgrounded, paused, interact, attackArmed, attackTapped, boostArmed, stickHeld;
    V2? destination, dashInput;
    int imitationStep = 4;
    float imitationStart;
    float outOfRangeTime, clock, screenAge, messageLife, haulLife, healLife, rechargeLife, counterLife, freeze, stickDelay;
    string recovery = "", meal = "", message = "", firstLine = "", speaker = "";
    bool Pad => device >= 0;
    bool Playing => page == Page.Play;
    bool AtHome => ocean.Menu;
    bool Battle => run.Beach?.Enemies.Count > 0 || run.Enemies.Count > 0;
    bool Guardian => run.Boss || run.Stage == 2 && run.Beach is { Exploring: false };
    Rect2 Canvas => new(-Position,GetViewportRect().Size);
    void CenterHud()
    {
        Position = (GetViewportRect().Size-new Vector2(1440,900))*.5f;
        QueueRedraw();
    }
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
    bool homeReply, homePending;
    void Home() => ReturnToHarbor(false);
    void ReturnToHarbor(bool readLetter)
    {
        ocean.Menu = true;
        ocean.Voyage = run = NewRun();
        ocean.Reset();
        destination = null;
        diversion = null;
        outOfRangeTime = messageLife = haulLife = healLife = rechargeLife = counterLife = freeze = 0;
        history.Clear();
        paused = false;
        homePending = true;
        if (readLetter)
        {
            history.Push((Page.Harbor,3));
            ShowPage(Page.Journal);
            ShowLetter();
        }
        else ShowPage(Page.Harbor);
    }

    Keepsake[] lockedAtLaunch = [];
    string newKeepsakes = "";
    void Launch()
    {
        banked = 0;
        newLetters = 0;
        lockedAtLaunch = Enum.GetValues<Keepsake>().Where(k => !log.Owns(k)).ToArray();
        ocean.Menu = false;
        ShowPage(Page.Play);
        sound.Cue("signal");
        Say("Nell", log.Runs == 0 ? "Three notes. That’s Mara! Light the beacons to bring her home." :
            log.Wins > 0 ? "It started with three notes. They woke the whole harbor." :
            "I kept the lamp burning. Try the eastern channel.", 5);
        log.Runs++;
        log.Save();
    }

    void ShowPage(Page next, int index = 0)
    {
        page = next;
        homeReply = homePending && next == Page.Harbor && log.Wins > 0;
        if (homePending && next == Page.Harbor)
        {
            homePending = false;
            sound.Cue("return");
        }
        if (next == Page.Play) controllerLost = false;
        screenAge = 0;
        focus = index;
        buttons.Clear();
        pressed = -1;
        interact = attackTapped = attackArmed = mouseStrike = false;
        dashInput = null;
        mouseBoost = boostAhead = false;
        heldSteering = default;
        boostArmed = false;
        stickHeld = Stick.LengthSquared() > .23f;
        stickDelay = 0;
        QueueRedraw();
    }

    bool mapNote;
    void Say(string who, string line, float duration = 3.6f, bool sketch = false)
    {
        mapNote = sketch;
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
        const string watch = "Sal’s crew";
        if (run.Mode!=VoyageMode.Victory || ev.Kind!="bell")
            sound.Cue(ev.Kind switch
            {
                "clear" when run.Stage==2 => run.Beach==null ? "voices" : "homeward",
                "vista" when run.Stage==0 && run.BrineTow>0 => "brine",
                "wager" or "haul" => "coin",
                "trawl" => "hoard",
                "corks" => "silk",
                "boostStart" when run.Veil => "silkBoost",
                "boostStart" when run.Tailwind => "windBoost",
                "pulse" when run.PipsBell => "pipPulse",
                "lanternBurst" => "tide",
                "tidalWave" => run.Beach == null ? "aura" : "tide",
                "lightning" when run.Beach == null => "arc",
                "lantern" or "chime" or "carillon" => $"note{(int)ev.Value}",
                "slash" when ev.Value == 3 => "finish",
                "slash" when ev.Value == 2 => "backhand",
                _ => ev.Kind
            }, ev.Position.X - (run.Beach?.Position.X ?? run.Position.X));
        ocean.Effect(ev);
        PortEvent(ev);
        switch (ev.Kind)
        {
            case "dock" when run.Stage==0 && run.Mode==VoyageMode.Landing:
                sound.Cue("gulls");
                break;
            case "chime" when destination == ev.Position:
                destination = run.Dock;
                break;
            case "answer":
                Say("Nell","Mara heard you! Sail through her three gold notes for a wider Pulse.",5);
                break;
            case "wave" when run.Stage == 0 && run.Beach != null && log.Lit == 0:
                if (ev.Value == 2) Say("Nell", "Out of the circle before it bursts!", 3);
                if (ev.Value == 3) Say("Nell", "Dodge sideways across the narrow lanes.", 3);
                if (ev.Value == 5) Say("Nell", "Dodge toward the singer, inside the rings!", 3.5f);
                break;
            case "summit":
                if (run.Stage == 0) Say("Nell", "Double arrows? Dodge with {dash} and {strike} to counter!", 4);
                else if (run.Stage == 1) Say("Pip", run.Risky ? "Strike the gold lantern three times to blast the choir!" :
                    "Fill the circle to stun the choir. Dodge out and back!", 4);
                else
                {
                    imitationStart = ocean.Clock;
                    imitationStep = 0;
                    Say("Vesper","Listen. Every note in place.");
                }
                break;
            case "choice":
                Say("Pip",run.PipsBell ? "That’s my bell! Did Dad send you? Help me find my lanterns." : "Over here! The choir scattered my lanterns.");
                break;
            case "pip" when run.PipsSupper:
                Say("Pip",run.Risky ? "Dad’s stew! Two silver for the lanterns. I’m keeping the spoon." :
                    ev.Value > 0 ? "Dad’s stew! I patched your hull while it cooled." : "Dad’s stew! Look, the spoon stands straight up!");
                break;
            case "pip":
                Say("Pip", run.Risky ? "Two silver for your trouble. Don’t tell the guild." :
                    ev.Value > 0 ? "All three! I’ve patched your hull, Captain." : "All three! Wait till the village sees us lit up!");
                break;
            case "distress":
                Say("Pip", "Captain! I hear them under my boat.");
                break;
            case "ambush":
                Say("Pip",run.PipsSupper ? "Dad’s stew gave me a head start! Hold the ring for up to 25 HP!" :
                    "Hold the ring! I’ll patch up to 25 HP after the fight.");
                break;
            case "saved":
                Say("Pip",run.PipsBell ? "I’m going home. Bet Dad’s still got the stove on." : ev.Value > 0 ? "You saved my boat! One bell left, Captain." : "I can make it home from here.");
                break;
            case "boss":
                Say("Vesper", "I keep the voices of the lost. Do you want to hear hers?");
                break;
            case "silence":
                Say("Mara",ev.Value switch
                {
                    0 => "The shells! I can sing again.",
                    1 => "Hear us now, Vesper?",
                    _ => "Leave the fourth note to me."
                },2);
                break;
            case "burrow":
                if (run.Beach!.Chorus)
                    Say("Mara", ev.Value == 1 ? "Too perfect. You always rush the fourth." : "I can see your sail!");
                else if (ev.Value == 1) Say("Vesper   ·   in Mara’s voice","I’m home. Nell’s put the kettle on.");
                else Say("Vesper","Did I get her right?");
                break;
            case "squall":
                Say("Nell", "Look for a gap between the falling stars.");
                break;
            case "rescue":
                Say("Mara’s compass", "The needle spun. Your heart started again.");
                break;
            case "relic":
                log.Charts |= 1 << (run.Stage == 0 ? 0 : run.Risky ? 2 : 1);
                Say("Mara’s log", run.Stage == 0 ? "I tied my red scarf to the bell. You’ll know it’s mine." :
                    run.Risky ? "Vesper sang in your voice. I followed it onto the rocks." :
                    "Vesper took my voice. I can still ring the bells.", Shore.ReadingTime);
                break;
            case "bell":
                log.Lit = Math.Max(log.Lit, run.Lit);
                break;
            case "clear":
                if (run.Stage == 0 && destination is V2 note && StartingArea.Chimes.Contains(note)) destination = run.Dock;
                if (run.Beach == null) Say("Channel clear", run.Stage == 2 ? "Vesper fled ashore. Follow the stolen voices." :
                    run.CanDock ? "The bell is high above the pier. Follow the lamps." : "Bring the ship alongside the pier.");
                else if (run.Stage==2) Say("Mara", "Ring it. I’ll answer.");
                else Say("Shore clear", "Ring the bell beneath the lantern.");
                break;
            case "surge":
                Say("Nell", "Get close to the conductors, inside their song.");
                break;
            case "hurt":
                if (meal == watch) healLife = 0;
                freeze = .045f;
                if (log.Lit==0 && run.Stage==0 && run.Beach is { Wave:1 } shore && shore.DamageTaken==ev.Value)
                    Say("Nell","Listen for the chime. Tap {dash} as the arrows double!",4);
                break;
            case "kill" when run.Beach != null: freeze = .035f; break;
            case "interrupt": counterLife = .88f; break;
            case "counter": counterLife = .48f; break;
            case "riposte": freeze = .065f; break;
            case "watch" when run.Beach is { Guarded:false }:
                meal = watch;
                recovery = "Hit blocked";
                healLife = 1.8f;
                break;
            case "supper":
            case "delivered" when ev.Value>0:
                meal = "Meal packed";
                recovery = $"+{ev.Value:0} silver";
                healLife = 3;
                break;
            case "lanternBurst":
                if (speaker=="PIP") messageLife = 0;
                meal = "Lantern burst";
                recovery = ev.Value switch { 0 => "Ring clear", 1 => "1 foe hit", _ => $"{ev.Value} foes hit" };
                healLife = 1.45f;
                break;
            case "haul":
                haulLife = 2.2f;
                break;
            case "coin" or "wager":
                meal = ev.Kind=="coin" ? "Coin slide" : "Clover’s wager";
                recovery = "+1 silver";
                healLife = 1.8f;
                break;
            case "heal" or "treasure":
                meal = "";
                recovery = ev.Kind=="heal" ? $"+{ev.Value:0.#} HP" : $"+{ev.Value:0} silver";
                healLife = 1.8f;
                break;
            case "mend":
                float boost = run.Events.Find(e => e.Kind=="refill").Value;
                meal = boost >= .5f ? $"+{boost:0} boost" : "Ghost flag";
                break;
            case "refill" when healLife <= 0 && ev.Value >= .5f:
                meal = "Pickle";
                recovery = $"+{ev.Value:0} boost";
                healLife = 1.3f;
                break;
            case "recharged":
                rechargeLife = 1.8f;
                break;
            case "ration":
                meal = Dish((int)ev.Value);
                float payment = run.Events.Find(e => e.Kind is "delivered" or "supper").Value;
                if (payment > 0) recovery += $" · +{payment:0} silver";
                break;
        }
        CollectLetter(ev.Kind);
    }

    public override void _Process(double delta)
    {
        if (closing) return;
        float dt = (float)Math.Min(delta,.05);
        bool wasUnsaved = log.Unsaved;
        log.Retry(dt);
        if (backgrounded) return;
        clock += dt;
        if (homeReply && screenAge < 1.6f && screenAge+dt >= 1.6f) sound.Cue("homeBell");
        screenAge += dt;
        ocean.HomeBell = homeReply ? Mathf.SmoothStep(1.49f,1.6f,screenAge)*(1-Mathf.SmoothStep(1.6f,2.28f,screenAge)) : 0;
        stickDelay -= dt;
        if (!Playing) BrowseStick();
        if (page == Page.Post) ReadPost(dt);
        ocean.ReducedMotion = log.Still;
        ocean.PreviewFitting = page == Page.Gear ? Fitting : null;
        ocean.Rescued = log.Wins > 0;
        ocean.PickleHome = Received(5);
        if (Playing)
        {
            if (run.Beach is not { LookingBack:true, Guarded:true }) messageLife -= dt;
            haulLife -= dt;
            healLife -= dt;
            rechargeLife -= dt;
            counterLife -= dt;
            if (freeze > 0) freeze -= dt;
            else
            {
                Tick(dt);
                ocean.Advance(dt);
                if (imitationStep<4 && run.Beach?.Crown!=null && ocean.Clock-imitationStart>=imitationStep*VoyageAudio.ImitationBeat)
                    sound.Cue($"imitation{imitationStep++}");
                if (ocean.Footfall is { } cue) sound.Cue(cue);
            }
        }
        else if (AtHome || page == Page.Result || page == Page.Reunion)
        {
            ocean.Advance(dt);
            if (page == Page.Reunion && ocean.Finale >= 4.8f) ShowPage(Page.Result);
        }
        float speed = !Playing ? 0 : run.Beach is { } shore ? shore.Velocity.Length() / 235 : run.Velocity.Length() / run.Speed;
        sound.Mix(dt, speed, run.Beach, Playing && Battle, Playing && Guardian, paused, log.Music * .1f, log.Effects * .1f);
        if (page!=Page.Chart || wasUnsaved!=log.Unsaved) QueueRedraw();
    }

    void Tick(float dt)
    {
        var input = ReadSail();
        ocean.Destination = destination;
        var prior = run.Mode;
        var discoveries = (log.Charts, log.Letters, log.PipHome, log.Lit);
        run.Tick(dt, input);
        outOfRangeTime = run.Beach == null && Battle && run.Cooldowns[run.Weapon] == 0 ? outOfRangeTime + dt : 0;
        SeaWarning();
        foreach (var ev in run.Events) Dispatch(ev);
        run.Events.Clear();
        bool earned = run.SilverEarned > banked;
        if (earned)
        {
            log.Silver += run.SilverEarned - banked;
            banked = run.SilverEarned;
        }
        bool ended = prior != run.Mode && run.Ended;
        bool won = ended && run.Mode == VoyageMode.Victory;
        if (won) log.Wins++;
        if (earned || ended || discoveries != (log.Charts, log.Letters, log.PipHome, log.Lit)) log.Save();
        if (prior == run.Mode) return;
        destination = null;
        diversion = null;
        if (run.Mode == VoyageMode.Blessing) ShowPage(Page.Blessing);
        else if (ended)
        {
            newKeepsakes = string.Join("   ·   ", lockedAtLaunch.Where(log.Owns).Select(k => Charms[(int)k]));
            if (won) sound.Cue("victory");
            ShowPage(won ? Page.Reunion : Page.Result);
        }
        else if (run.Mode == VoyageMode.Sailing)
        {
            boostArmed = false;
            if (run.Deckhand == Stop.Diver) Say("Minnow","My spoon says the tide’s turning. Keep moving so I can lay mines.",5);
            else if (run.Deckhand == Stop.Hunter) Say("Pike","Lights in the storm, Captain. I’ll pull them in close.",5);
            else if (run.Choosing && log.Wins > 0)
                Say("Mara   ·   back home", ForkStory() ?? (!Received(1) ? "Did you light all four lamps in Lantern Village?" :
                    !Received(6) ? "Try Lantern Village. Lark hid her silk under the red sails." :
                    "Pick a course, Captain. I’ll put the kettle on."), 5);
            else Say("Nell", run.Choosing ? "The village has oil for longer boosts. The wreck has crew and faster reloads." : "Those lights in the storm are moving.");
        }
        else if (run.Mode == VoyageMode.Landing) messageLife = counterLife = 0;
        else if (run.Mode == VoyageMode.Ashore)
            Say("Nell", run.Stage switch
            {
                0 => "Golden lamps mark the climb. The other paths are yours.",
                1 when run.Risky => "Hiring a hand? Find Minnow or Pike uphill. They’ll show you where to sign.",
                1 => "Light two lanterns. Wick saves his wind oil for lamplighters.",
                _ => "Sal’s up the trail. Listen for Mara in the shells."
            }, 4);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) RequestQuit();
        if (what == NotificationApplicationFocusIn)
        {
            backgrounded = false;
            QueueRedraw();
            stickHeld = Stick.LengthSquared() > .23f;
        }
        if (what == NotificationApplicationFocusOut)
        {
            backgrounded = true;
            pressed = -1;
            if (Playing) Pause();
        }
    }
    void RequestQuit()
    {
        if (closing) return;
        if (log.Unsaved) log.Save();
        if (!log.Unsaved)
        {
            CloseGame();
            return;
        }
        if (page == Page.Quit) return;
        if (Playing) Pause();
        Open(Page.Quit);
    }
    async void CloseGame()
    {
        if (closing) return;
        closing = true;
        if (log.Unsaved) log.Save();
        SetProcessInput(false);
        await sound.StopAll();
        GetTree().Quit();
    }

    bool controllerLost;
    void ConnectionChanged(long id, bool on)
    {
        if (on)
        {
            controllerLost = false;
            if (page == Page.Chart) QueueRedraw();
            return;
        }
        if (id != device) return;
        device = -1;
        if (Playing) Pause(true);
        else if (paused)
        {
            controllerLost = true;
            if (page == Page.Chart)
            {
                if (history.Count == 0) history.Push((Page.Pause,0));
                QueueRedraw();
            }
        }
    }
    void Pause(bool disconnected = false)
    {
        controllerLost = disconnected;
        paused = true;
        ShowPage(Page.Pause);
    }
    void Resume()
    {
        run.Beach?.ReleaseStrike();
        history.Clear();
        paused = false;
        ShowPage(Page.Play);
        if (destination.HasValue || run.Beach is { Watching:true } or { Searching:true, Secret:Secret.Chimes }) heldSteering = Steering();
    }
}
