using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    readonly List<(Rect2 Rect, Action Act, Action<int>? Adjust)> buttons = new();
    int pressed = -1;
    static readonly string[] Arms = ["Cannon", "Harpoon", "Mines", "Storm coil", "Undertow", "Arcane"];
    static readonly string[] ArmDetails = ["Ricochets between targets.", "Pulls up to two beasts into your wake.", "Sail to drop mines that drift toward beasts.", "Chains a spark through nearby foes.", "Draws beasts into a damaging current.", "Orbs turn to pursue moving targets."];
    static readonly int[] Price = [0, 3, 8, 6, 7, 4];
    static readonly string[] Charms = ["Mara’s compass", "Nell’s bell", "Gull feather"];
    static readonly string[] CharmDetails = ["Revive once with 35 health and 3 seconds of protection.", "Restore 15 extra health at the first two beacons.", "Raise base sailing speed by 17%."];
    int Fitting => focus < Arms.Length ? focus : log.Weapon;
    string ShipGear => run.Deckhand switch
    {
        Stop.Diver => run.Weapon==(int)WeaponKind.Mine ? "Minnow’s mines +1" : $"{Arms[run.Weapon]} + Minnow’s mines",
        Stop.Hunter => run.Weapon==(int)WeaponKind.Harpoon ? "Pike’s harpoon +1" : $"{Arms[run.Weapon]} + Pike’s harpoon",
        _ => Arms[run.Weapon]
    };

    void Choose(int index, int direction = 0)
    {
        if (index < 0 || index >= buttons.Count) return;
        if ((page != Page.Post || direction == 0) && screenAge < (page == Page.Gear ? .35f : .12f)) return;
        var selected = buttons[index];
        if (direction != 0 && selected.Adjust == null) return;
        focus = index;
        sound.Cue("click");
        if (direction != 0) selected.Adjust!(direction);
        else selected.Act();
    }
    void Row(string label, float x, float y, float width, Action act, string detail = "", Action<int>? adjust = null, float h = 54)
    {
        var rect = new Rect2(x-width/2, y-h/2, width,h);
        bool active = focus == buttons.Count;
        buttons.Add((rect,act,adjust));
        if (active)
        {
            Frame(rect.Grow(4),new(Ink,.84f),Brass,12);
            Frame(rect,pressed == focus ? new("d59551") : Brass,Paper,10);
            Jewel(new(rect.Position.X+20,y),5,Ink);
            Jewel(new(rect.End.X-20,y),5,Ink);
        }
        else Frame(rect,new(Ink,.91f),new(Mist,.38f),10);
        if (detail == "") Label(label,x,y,23,active ? Dark : Paper,bold,width-65);
        else
        {
            float left = width*.53f;
            Label(label,x-width*.21f,y,21,active ? Dark : Paper,bold,left-52);
            Label(detail,x+width*.25f,y,19,active ? Dark : SeaGlass,bold,width-left-42);
        }
    }
    void Adjust(string name, float y, string state, Action<int> apply)
    {
        void Change(int d) { apply(d); log.Save(); }
        Row(name,720,y,620,() => Change(1), "‹   "+state+"   ›", Change);
    }
    void Panel(string heading, string eyebrow, float width, float height, float x = 720)
    {
        if (page != Page.Gear) DrawRect(Canvas,new(Dark,.59f));
        var rect = new Rect2(x-width/2,450-height/2,width,height);
        Frame(rect,new(Dark,.97f),Brass,23);
        Frame(rect.Grow(-8),new(Ink,.68f),new(Brass,.32f),17);
        float top = rect.Position.Y;
        Label(eyebrow,x,top+45,17,SeaGlass,bold,width-80);
        Label(heading,x,top+95,39,Paper,title,width-88);
        Divider(x,top+139,width-150);
    }
    void DrawMenu()
    {
        buttons.Clear();
        if (page == Page.Reunion)
        {
            DrawRect(new(Canvas.Position, new(Canvas.Size.X,86+Position.Y)),Dark);
            DrawRect(new(-Position.X,814,Canvas.Size.X,86+Position.Y),Dark);
            if (ocean.Finale > 1.78f)
                Label(run.Beach!.Chorus ? "“You still play it too fast.”" : "“I knew you’d answer.”",720,855,29,Paper,title);
            return;
        }
        switch (page)
        {
            case Page.Harbor: Harbor(); break;
            case Page.Gear: Loadout(false); break;
            case Page.Keepsakes: Loadout(true); break;
            case Page.Journal: Journal(); break;
            case Page.Post: IslandPost(); break;
            case Page.Settings: Settings(); break;
            case Page.Help: Help(); break;
            case Page.Pause: AtAnchor(); break;
            case Page.Chart: IslandChart(run.Beach!); return;
            case Page.Quit:
                Panel(log.Unsaved ? "Quit without saving?" : "Progress saved", "L A N T E R N   H A R B O R",720,468);
                Label(log.Unsaved ? "Quitting now will lose your latest changes." : "Your captain’s log is up to date.",720,402,22,Paper,text,648);
                Label(log.Unsaved ? "We’ll keep trying while you wait." : AtHome || run.Ended ? "Ready to quit." : "You’ll start a new voyage next time.",720,443,20,SeaGlass,bold,648);
                Row("Back",720,510,460,Back);
                Row(log.Unsaved ? "Quit without saving" : "Quit",720,584,460,CloseGame);
                break;
            case Page.Leave:
                Panel("End this voyage?","L A N T E R N   H A R B O R",720,468);
                Label("Your next voyage starts at the first passage.",720,402,22,Paper,text,648);
                Label(log.Unsaved ? "Couldn’t save your latest progress." : "You keep silver, charts, letters and keepsakes.",720,443,20,log.Unsaved ? Danger : SeaGlass,bold,648);
                Row("Continue voyage",720,510,460,Resume);
                Row("End voyage",720,584,460,Home);
                break;
            case Page.Blessing: Blessings(); break;
            case Page.Result: Result(); break;
        }
        if (page == Page.Post && focus == 0)
            Label(Pad ? "Stick or D-pad ← →    Browse       A    Select       B    Back" : "← →    Browse       Enter    Select       Esc    Back",720,872,17,Paper,bold,680,true);
        else if (page != Page.Harbor) Label(Pad ? "D-pad    Move       A    Select" : page == Page.Blessing ? "← →    Choose       Enter    Accept" : "↑ ↓    Move       Enter    Select",720,872,17,Paper,bold,680,true);
    }
    string VoyageTime => $"{(int)run.CombatTime/60:00}:{(int)run.CombatTime%60:00}";

    void AtAnchor()
    {
        string location = run.Choosing ? "The Fork" : run.Beach == null ? $"Sailing to {Port}" : Port;
        Panel("At anchor",controllerLost && !Pad ? "Controller disconnected   ·   Reconnect or use the keyboard" : location,1030,690);
        string order = run.Beach switch
        {
            { Slide:CoinSlide.Missed } => "Coin slide   ·   Try again or move to leave",
            { PlayingSlide:true } slide =>
                $"Coin slide   ·   {(slide.InsideRing ? "In the ring" : "Outside the ring")}   ·   Stop on gold for 1 silver",
            { Searching:true, Secret:Secret.Relay } relay =>
                $"Lantern run   ·   {relay.Recovered}/3   ·   Next stop   {RelayTarget(relay)}   ·   {Mathf.CeilToInt(Shore.RelayTime-relay.SearchTime)}s",
            { Exploring:false } => $"{Goal()}   ·   {ClosedTrails}",
            _ => Goal()
        };
        Label(order,720,282,24,Paper,bold,870);
        DrawLine(new(678,338),new(678,724),new(Brass,.4f),1.5f);
        Label($"{Mathf.CeilToInt(run.Health)} HP   ·   {banked} silver earned",451,363,20,SeaGlass,bold,360);
        Bar(294,391,314,12,run.Health/Voyage.MaxHealth,SeaGlass);
        bool chart = run.Mode==VoyageMode.Ashore;
        Row("Resume",451,chart ? 449 : 470,342,Resume);
        if (chart) Row(Pad ? "Island chart   ·   View" : "Island chart   ·   M",451,514,342,() => Open(Page.Chart));
        Row("Controls",451,chart ? 579 : 542,342,() => Open(Page.Help));
        Row("Options",451,chart ? 644 : 614,342,() => Open(Page.Settings));
        Row("Return to harbor",451,chart ? 709 : 686,342,() => Open(Page.Leave));
        Label(newLetters==0 ? $"{log.Silver} silver in your purse" : $"{log.Silver} silver in purse   ·   New post",451,chart ? 763 : 750,19,Mist,text,370);

        Label($"T H I S   V O Y A G E   ·   {VoyageTime}",945,349,17,Brass,bold);
        float y = 388;
        bool island = false;
        void Entry(string value, bool local = false)
        {
            if (local && !island)
            {
                island = true;
                Label("O N   T H I S   I S L A N D",945,y+12,17,Brass,bold);
                y += 45;
            }
            Label(value,945,y,20,local ? SeaGlass : Paper,text,463);
            y += chart ? 25 : 29;
        }
        Entry(ShipGear);
        string protection = run.CompassGuard > 0 ? $"   ·   Protected {Mathf.CeilToInt(run.CompassGuard)}s" : run.Rescued ? "   ·   Used" : "";
        Entry(Charms[(int)run.Charm] + protection);
        if (run.Gift != Blessing.None) Entry($"{GiftName}   ·   {GiftHint}");
        if (run.Rations > 0) Entry($"Meals × {run.Rations}   ·   +{Voyage.MealHealing} HP at {Voyage.MealThreshold} or less");
        if (run.PipsSupper && (run.Stage==0 || run.Choosing || run.Lanterns.Count>0))
            Entry(run.Lanterns.Count>0 ? "Pip’s stew   ·   Bring in all three lanterns" : "Fig’s stew   ·   Pip’s bowl is aboard");
        if (run.Ambush)
            Entry(run.Cover>=1 ? "Pip covered   ·   Finish the fight" : $"Pip’s cover   ·   {(int)(run.Cover*100)}%   ·   Stay in the ring");
        if (run.BrineTow>0 && (run.Stage==0 || run.Beach==null))
            Entry(run.BrineTow==Voyage.TowDuration ? $"Brine   ·   Next boost starts a {Voyage.TowDuration}s tow" : $"Brine   ·   {Mathf.Max(.1f,run.BrineTow):0.0}s of free boost left");
        if (run.Trawl>0) Entry(run.TrawlFull ? $"Roe’s trawl   ·   {run.Trawl} silver caught" : $"Trawl   ·   +{run.Trawl} silver on first close kill at sea");
        if (run.Gull) Entry($"Pickle   ·   Pulse restores {Voyage.GullBoost} boost");
        if (run.PipsBell) Entry($"Pip’s bell   ·   Pulse every {run.PulseDelay}s");
        if (run.Rigging > 0) Entry($"Rigging +{run.Rigging}   ·   Faster sailing and reload");
        if (run.Tailwind || run.Veil) Entry((run.Tailwind,run.Veil) switch
        {
            (true,true) => "Oil + silk   ·   Longer boost and protection",
            (true,false) => "Wind oil   ·   Longer boosts",
            _ => "Silk veil   ·   Double boost protection"
        });
        if (run.GhostFlag) Entry("Ghost flag   ·   Pulse hits restore 4 HP");
        if (run.Beach is { } shore)
        {
            if (shore.GoldCorks && !shore.WonTrawl) Entry("Fit gold floats to Roe’s trawl",true);
            else if (shore.AskedRoe && !shore.WonTrawl) Entry("Free the trawl west of the fishing cove",true);
            if (shore.AskedLark && !shore.HasSilk) Entry("Find Lark’s silk under the red sails",true);
            if (shore.HasSilk && !shore.Sewn) Entry("Bring the silk down the ladder to Lark",true);
            if (shore.Available(Stop.Hoard)) Entry("Dig by the red flag past the tea house",true);
            if (shore.Delivering) Entry(shore.HasCatch ? "Take Pip’s letter and trout to Fig" : "Take Pip’s letter to Fig by the pier",true);
            else if (shore.AskedWren && !shore.Mail) Entry("Find Fig’s letter at the northwest shrine",true);
            if (shore.HasCatch && !shore.Delivering) Entry(shore.Secret==Secret.Relay ? "Cod for Dot   ·   Pier or lift market" : $"Bring the {Fish} to {Cook}",true);
            if (shore.Asked && !shore.Caught) Entry($"{Cook}   ·   Catch a {Fish} in the {Bank(Stop.Angler)} cove",true);
            if (shore.Dug && !shore.Rigged) Entry($"Brass block   ·   Rigger by the {Bank(Stop.Rigger)} bridge",true);
            if (shore.Charter && !shore.Hired) Entry("Ship’s articles   ·   Hire Minnow or Pike",true);
            if (shore.Rigged && !shore.Clear) Entry("Brass tackle   ·   +15% strike damage here",true);
            if (shore.Honey) Entry("Honey   ·   Faster dodge recovery",true);
            if (shore.Tea) Entry("Tea   ·   Longer counter window",true);
            if (shore.Sailcloth) Entry(shore.BeaconLit ? "Sailcloth   ·   Glide from beacon or loft" : "Sailcloth   ·   Light the beacon to glide",true);
            if (shore.Secret == Secret.Relay && shore.Lights > 0)
                Entry(shore.Clear ? shore.Lights switch
                {
                    3 => $"Last lantern   ·   {LastLantern(shore)}",
                    4 => "Festival   ·   3 silver earned",
                    _ => $"Lanterns   {shore.Lights}/4   ·   Light all for 3 silver"
                } : $"Lanterns {shore.Lights}/4   ·   Circles start {shore.SignalStart*100:0}% full",true);
            if (shore.Lantern && !shore.Released) Entry("Float Sal’s lantern at the overlook",true);
            if (shore.Secret == Secret.Chimes && shore.Lights is > 0 and < 3)
                Entry($"Mara’s song   ·   Find {MissingNotes(shore)}",true);
            if (shore.Guarded) Entry(shore.Clear ? "Sal’s crew   ·   On watch" : "Sal’s crew   ·   Blocks the next hit",true);
            else if (shore.Released) Entry(shore.WatchLeft>0 ?
                $"Sal’s crew   ·   Protected {Mathf.Max(.1f,shore.Invulnerable):0.0}s" : "Sal’s crew   ·   Blocked one hit",true);
            if (shore.Chorus) Entry(shore.Clear ? "Mara’s song   ·   Fly from any shell" : "Mara’s song   ·   Silences Vesper",true);
        }
        if (!island && y < 582)
        {
            CharmMark(run.Charm,new(945,622),45);
            Label(run.Rescued ? "The compass brought you back." : CharmDetails[(int)run.Charm],945,708,19,Mist,text,445);
        }
    }

    void Open(Page next, int index = 0)
    {
        history.Push((page,focus));
        ShowPage(next,index);
    }
    void Harbor()
    {
        DrawRect(new(Canvas.Position,new(480+Position.X,Canvas.Size.Y)),new(Dark,.92f));
        DrawPolygon([new(480,-Position.Y),new(832,-Position.Y),new(832,Canvas.End.Y),new(480,Canvas.End.Y)],
            [new(Dark,.92f),new(Dark,0),new(Dark,0),new(Dark,.92f)]);
        const float x = 345;
        Rose(new(x,90),39,.05f*Mathf.Sin(clock));
        Label("B O A T S   ’n’",x,166,49,Paper,title,530,true);
        Label("BEASTS",x,245,94,Paper,title,540,true);
        Divider(x,310,350);
        Label("T H E   L A S T   L I G H T",x,350,20,Brass,bold,480,true);
        if (log.Runs > 0 || log.Silver > 0 || log.Weapons != 1)
            Label($"{Arms[run.Weapon]}   ·   {Charms[(int)run.Charm]}   ·   {log.Silver} silver",x,386,18,SeaGlass,bold,410,true);
        Row(log.Wins > 0 ? "Retell the voyage" : log.Runs == 0 ? "Set sail" : "New voyage",x,444,390,Launch);
        int next = NextFitting();
        bool affordable = next >= 0 && log.Silver >= Price[next];
        bool offer = affordable && focus == buttons.Count;
        Row(affordable ? "Shipyard   ·   Refit available" : "Shipyard",x,515,390,() => Open(Page.Gear,affordable ? next : log.Weapon));
        bool keepsakes = focus == buttons.Count;
        bool unlocked = !lockedAtLaunch.Contains(log.Charm) && lockedAtLaunch.Any(log.Owns);
        Row(unlocked ? "Keepsakes   ·   New" : "Keepsakes",x,582,390,() => Open(Page.Keepsakes,(int)log.Charm));
        Row(Unread != 0 ? "Captain’s log   ·   New post" : log.Letters == 0 ? "Captain’s log" : $"Captain’s log   ·   {LetterCount} / {Postbag.Length} letters",x,649,390,() => Open(Page.Journal));
        Row("Options",x,716,390,() => Open(Page.Settings));
        Row("Quit",x,783,390,RequestQuit);
        Label("D E M O     /     O N E   V O Y A G E",x,856,15,Mist,bold,450,true);
        Frame(new(808,745,560,99),new(Dark,.85f),new(Brass,.58f),15);
        if (keepsakes)
        {
            int gift = (int)(unlocked ? lockedAtLaunch.First(log.Owns) : log.Charm);
            Label($"{Charms[gift]}   ·   {(unlocked ? "New" : "Equipped")}",1088,774,19,Brass,bold,520);
            Label(CharmDetails[gift],1088,811,21,Paper,title,520);
            return;
        }
        if (offer)
        {
            Label($"{Arms[next]}   ·   {Price[next]} silver",1088,774,19,Brass,bold,520);
            Label(ArmDetails[next],1088,811,21,Paper,title,520);
            return;
        }
        Label(log.Wins > 0 ? "M A R A    ·    Y O U R   S I S T E R" : "N E L L    ·    L I G H T K E E P E R",1088,774,15,Brass,bold);
        Label(Welcome(),1088,811,21,Paper,title,520);
    }
    string? ForkStory()
    {
        if ((log.Charts & 2)==0) return "Tell it again. Take me by Lantern Village.";
        if ((log.Charts & 4)==0) return log.Weapon==(int)WeaponKind.Mine ?
            "Red Wreck next? Minnow knows her mines." : "Ask Pike at Red Wreck about his harpoon.";
        if (!Received(2)) return Received(3) ? "Minnow lays mines. Find her at Red Wreck." : "Did you ever hire a hand at Red Wreck?";
        if (!Received(3)) return "Give Pike a berth. He brings a harpoon.";
        return null;
    }
    string Welcome()
    {
        if (log.Wins > 0)
        {
            if (IsNew(4)) return "I left you a letter. It’s tucked in your log.";
            if (ForkStory() is { } story) return story;
            if (!Received(4)) return "I left a song in the shells on Crown Reef.";
            if (!Received(0)) return "Did Fig get Pip’s letter from the shrine?";
            if (!Received(1)) return "What did Dot see when all four lamps lit?";
            if (!Received(5)) return "Is Pickle still up on Gull Rock?";
            if (!Received(6)) return "Did Lark get her silk back in Lantern Village?";
            if (!Received(7)) return "Who stood first watch for Sal on Crown Reef?";
            if (!log.PipHome) return "Did you take Pip’s bell and guard his boat?";
            return "Tell it again. I like the bit where I get home.";
        }
        if (log.Lit >= 2) return "Two lights! I can see the reef from here.";
        if (log.Lit == 1) return log.Charm == Keepsake.Bell ? "You two used to ring that bell for supper." :
            "Take my bell. She’ll know its voice.";
        return log.Runs > 0 ? "The tide brought you back. Where’s Mara?" :
            "Your sister’s bell rang last night. Out at sea.";
    }
    void Loadout(bool charm)
    {
        float x = charm ? 720 : 398;
        var names = charm ? Charms : Arms;
        int selected = charm ? (int)log.Charm : log.Weapon;
        Panel(charm ? "One keepsake" : "Shipyard", $"L A N T E R N   H A R B O R     /     {log.Silver} SILVER",charm ? 810 : 700,780,x);
        Label(charm ? "A gift to carry with you on land and at sea." : "Equip one fitting. Cleared passages earn silver.",x,242,21,Mist,text,628);
        for (int i = 0; i < names.Length; i++)
        {
            int pick = i;
            bool Owned() => charm ? log.Owns((Keepsake)pick) : log.Owns(pick);
            bool found = charm && lockedAtLaunch.Contains((Keepsake)i) && Owned();
            string detail = selected == i ? "Equipped" : found ? "New   ·   Equip" : Owned() ? "Equip" : charm ?
                i == 1 ? "Blossom beacon" : "Chart scrap" :
                log.Silver < Price[i] ? $"Locked   ·   {Price[i]} silver" : $"Buy   ·   {Price[i]} silver";
            Row(names[i],x,303+i*(charm ? 111 : 64),620,() =>
            {
                if (pick == (charm ? (int)log.Charm : log.Weapon)) return;
                if (!Owned())
                {
                    if (charm || log.Silver < Price[pick]) { sound.Cue("wave"); return; }
                    log.Silver -= Price[pick];
                    log.Weapons |= 1 << pick;
                    sound.Cue("treasure");
                }
                if (charm) log.Charm = (Keepsake)pick;
                else log.Weapon = pick;
                ocean.Voyage = run = NewRun();
                log.Save();
            },detail);
            if (charm)
            {
                CharmMark((Keepsake)i,new(366,303+i*111),26);
                Label(CharmDetails[i],720,353+i*111,19,Mist,text,690);
            }
        }
        if (charm)
        {
            var gift = focus < Charms.Length ? (Keepsake)focus : log.Charm;
            var (heading, line) = gift switch
            {
                Keepsake.Bell when !log.Owns(gift) => ("Blossom Key", "Ring the bell at the top of the island."),
                Keepsake.Feather when !log.Owns(gift) => ("Lantern Village or Red Wreck", "Collect the chart scrap after the second wave ashore."),
                Keepsake.Bell => ("Nell remembers", "“Two rings for supper. Three if the pie was burning.”"),
                Keepsake.Feather when Received(5) => ("Gull Rock", "Pickle keeps trying to steal it back."),
                Keepsake.Feather => ("In the fold of the chart", "Even pressed flat, it twitches in a fair wind."),
                _ => ("Inside the lid", "Two names. Yours is in Mara’s handwriting.")
            };
            Label(heading,720,645,19,Brass,bold,680);
            Label(line,720,689,24,Paper,log.Owns(gift) ? handwriting : text,688);
        }
        else
        {
            int preview = Fitting;
            string? crew = log.Runs==0 ? null : (WeaponKind)preview switch
            {
                WeaponKind.Harpoon => "Hire Pike at Red Wreck for a stronger pull.",
                WeaponKind.Mine => "Hire Minnow at Red Wreck for a wider blast.",
                _ => null
            };
            Frame(new(786,690,574,crew==null ? 130 : 167),new(Dark,.94f),Brass,16);
            if (crew!=null) Label(crew,1073,822,18,SeaGlass,bold,523);
            Label(Arms[preview],1073,732,31,Brass,title,520);
            Label(ArmDetails[preview],1073,779,21,Paper,text,523);
            Label(selected == preview ? "Equipped for your next voyage" : log.Owns(preview) ? "Select to equip" :
                log.Silver >= Price[preview] ? "Select to unlock and equip" : $"Find {Price[preview]-log.Silver} more silver to unlock",x,697,20,Brass,bold,612);
        }
        Row("Back to harbor",x,777,396,Back);
    }
    void Journal()
    {
        Panel("Captain’s log",$"{log.Runs} {(log.Runs==1 ? "VOYAGE" : "VOYAGES")}     /     {log.Wins} {(log.Wins==1 ? "VICTORY" : "VICTORIES")}     /     {log.Silver} SILVER",900,764);
        string[] headings = ["The call", "Blossom Key", "Lantern Village", "The Red Wreck", "The last light"];
        string[] entries = [
            "Three bells lead through the fog. Somewhere beyond them is Mara.",
            "“I tied my red scarf to the bell. You’ll know it’s mine.”",
            "“Vesper took my voice. I can still ring the bells.”",
            "“Vesper sang in your voice. I followed it onto the rocks.”",
            "Three notes from the fog. A fourth from home. I know that laugh."
        ];
        for (int i = 0; i < entries.Length; i++)
        {
            bool found = i == 0 || (i == 4 ? log.Wins > 0 : (log.Charts & 1 << (i-1)) != 0);
            Label(headings[i],720,242+i*78,23,found ? Brass : Mist,title);
            Label(found ? entries[i] : "Still hidden in the fog",720,273+i*78,20,found ? Paper : Mist,text,802);
        }
        Row(Unread != 0 ? $"Island post   ·   {UnreadCount} unread" : $"Island post   ·   {LetterCount} / {Postbag.Length}",720,636,428,OpenPost);
        Row("Controls",720,698,428,() => Open(Page.Help));
        Row("Back to harbor",720,760,428,Back);
    }
    void Settings()
    {
        Panel("Options","S O U N D    /    D I S P L A Y    /    P L A Y",790,788);
        string State(bool v) => v ? "On" : "Off";
        Adjust("Music",250,$"{log.Music * 10}%",d => log.Music = Math.Clamp(log.Music+d,0,10));
        Adjust("Sound effects",315,$"{log.Effects * 10}%",d => log.Effects = Math.Clamp(log.Effects+d,0,10));
        Adjust("Reduced motion",380,State(log.Still),_ => log.Still = !log.Still);
        Adjust("Larger text",445,State(log.Large),_ => log.Large = !log.Large);
        Adjust("Hold to strike ashore",510,State(log.Hold),_ => log.Hold = !log.Hold);
        Adjust("Half damage",575,State(log.Assist),_ => run.Assist = log.Assist = !log.Assist);
        Adjust("Fullscreen",640,State(GetWindow().Mode == Window.ModeEnum.Fullscreen),_ =>
        {
            log.Fullscreen = GetWindow().Mode != Window.ModeEnum.Fullscreen;
            GetWindow().Mode = log.Fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
        });
        Label(Pad ? "Stick or D-pad  ← →  to adjust" : "Use ← → or click to adjust",720,705,18,Mist);
        Row("Back",720,774,390,Back);
    }
    void Help()
    {
        Panel("At the helm","C O N T R O L S",854,760);
        string[] inputs = ["Move", "Boost at sea / dodge ashore", log.Hold ? "Tap for Pulse / hold to strike" : "Tap for Pulse / tap to strike", "Dock, interact or board", "Island chart ashore", "Pause"];
        string[] keys = ["WASD or arrows", "Space", "F", "E", "M", "Esc"];
        string[] pad = ["Left stick", "B", "X", "A", "View", "Start"];
        for (int i=0;i<inputs.Length;i++)
        {
            float y=246+i*47;
            Label(inputs[i],526,y,20,Paper,bold,365);
            Label(keys[i],865,y,20,SeaGlass,bold,180);
            Label(pad[i],1032,y,20,Brass,bold,148);
        }
        Divider(720,528,635);
        Label("Your ship fires automatically. With mines, keep moving to deploy them.",720,576,20,Paper,text,775);
        Label("The arrows double just before gold. Dodge, then strike to counter.",720,614,20,Paper,text,775);
        Label("At sea, tap Pulse to interrupt close attacks and clear incoming blasts.",720,652,20,Paper,text,775);
        Label("Click markers to steer, the pier to land or action panels to use them.",720,690,20,Paper,text,775);
        Row("Back",720,750,390,Back);
    }
    string Advice() => run.Beach == null ? run.LastHit switch
    {
        CueShape.Lane => "Boost sideways when you see that long narrow wake.",
        CueShape.Fan => "Slip behind the singer before the fan fills.",
        CueShape.Disc => "Boost clear of the circle before it bursts.",
        CueShape.Ring => "Boost beyond the outer edge before the rings break.",
        _ => "Save your Pulse for the falling stars. It scatters them."
    } : run.Beach.LastHit switch
    {
        CueShape.Disc or CueShape.Ring when run.Beach is { Crown:not null, Buried:false } => "Dodge toward Vesper on double arrows. Stay close.",
        CueShape.Lane => "Dodge sideways when the narrow lane lights up.",
        CueShape.Fan when run.Beach is { Crown:not null, Buried:false } => "Dodge away on double arrows. Vesper swings again.",
        CueShape.Fan => "Dodge on double arrows. Strike back while you can.",
        CueShape.Disc => "When the circle fills, dodge past its edge.",
        _ => "Dodge inward as the first ring breaks."
    };

    int NextFitting()
    {
        int next = -1;
        for (int i = 1; i < Price.Length; i++)
            if (!log.Owns(i) && (next < 0 || Price[i] < Price[next])) next = i;
        return next;
    }

    string ShipyardHint()
    {
        int next = NextFitting();
        if (next < 0) return "You own every fitting in the shipyard";
        int gap = Price[next] - log.Silver;
        string balance = log.Unsaved ? $"{log.Silver} silver in your purse" : $"{log.Silver} silver saved";
        return gap > 0 ? $"Shipyard   ·   {balance}   ·   {gap} more for {Arms[next]}"
            : $"Shipyard   ·   {balance}   ·   Fit {Arms[next]} for {Price[next]} silver";
    }

    void Result()
    {
        bool won = run.Mode == VoyageMode.Victory;
        Panel(won ? "A fourth note" : "The tide brings you home",won ? "T H E   L A S T   L I G H T" : "L A N T E R N   H A R B O R",868,640);
        Label(won && run.FirstHaul ? "Mara holds out her hand. “Still got my half?”" :
            won ? "You found Mara at the last light." :
            log.Wins > 0 ? "Mara traces your course on the table with a wet finger." :
            "Nell sets a warm cup beside you and unfolds your chart.",720,335,25,Paper,title,790);
        Label(won ? "Three notes from your bell. A fourth from hers." :
            $"“{Advice()}”",720,384,21,Mist,text,775);
        Divider(720,439,540);
        Label($"{run.Lit} / 3 lights      ·      {run.Kills} {(run.Kills==1 ? "voice" : "voices")} freed      ·      {banked} silver earned",720,497,24,Brass,bold,710);
        Label($"{VoyageTime} at sea and ashore",720,545,20,Mist);
        if (newKeepsakes.Length > 0)
            Label($"New in Keepsakes   ·   {newKeepsakes}",720,587,20,SeaGlass,bold,760);
        else if (!won && log.Wins==0 && log.Runs>1 && !log.Assist)
            Label("You can turn on Half damage in Options",720,582,19,SeaGlass,bold,760);
        else if (!won && run.Stage==0 && run.Beach is { Tea:false })
            Label("Practice dodging with Clover at Blossom’s tea house",720,582,19,SeaGlass,bold,760);
        float y = newKeepsakes.Length > 0 ? 651 : 636;
        Row("Return to harbor",720,y,458,Home);
        if (newLetters != 0)
        {
            string more = UnreadCount > 1 ? $"   ·   {UnreadCount} unread" : "";
            string note = letter == 0 && log.PipHome ? "Read Pip’s postscript" : $"Read {Postbag[letter].From}’s letter";
            Row($"{note}{more}",720,y+65,458,() => ReturnToHarbor(true));
        }
        else Label(won ? "Thank you for playing the demo" : ShipyardHint(),720,710,18,Paper,text,760);
    }
}
