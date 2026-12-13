using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    readonly List<(Rect2 Rect, Action Act, Action<int>? Adjust)> buttons = new();
    int pressed = -1;
    static readonly string[] Arms = ["Cannon", "Harpoon", "Mines", "Storm coil", "Undertow", "Arcane"];
    static readonly string[] ArmDetails = ["Ricochets between targets.", "Drags two beasts into the wake.", "Sail past a pursuer to leave a trap.", "Chains a spark through nearby foes.", "Surrounds the hull with a pulling tide.", "Orbs turn to pursue moving targets."];
    static readonly int[] Price = [0, 3, 8, 6, 7, 4];
    static readonly string[] Charms = ["Mara’s compass", "Nell’s bell", "Gull feather"];
    static readonly string[] CharmDetails = ["Survive one sinking or fall with 35 health.", "Restore 15 extra health at the first two beacons.", "Raise base sailing speed by 17%."];
    string ShipGear => run.Deckhand switch
    {
        Stop.Diver => run.Weapon==(int)WeaponKind.Mine ? "Minnow’s mines +1" : $"{Arms[run.Weapon]} + Minnow’s mines",
        Stop.Hunter => run.Weapon==(int)WeaponKind.Harpoon ? "Pike’s harpoon +1" : $"{Arms[run.Weapon]} + Pike’s harpoon",
        _ => Arms[run.Weapon]
    };

    void Choose(int index, int direction = 0)
    {
        if (index < 0 || index >= buttons.Count || screenAge < .12f) return;
        var selected = buttons[index];
        if (direction != 0 && selected.Adjust == null) return;
        focus = index;
        sound.Cue("click");
        if (selected.Adjust != null) selected.Adjust(direction == 0 ? 1 : direction);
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
        Row(name,720,y,620,() => {}, "‹   "+state+"   ›", d => { apply(d); log.Save(); });
    }
    void Panel(string heading, string eyebrow, float width, float height)
    {
        DrawRect(Canvas,new(Dark,.59f));
        var rect = new Rect2(720-width/2,450-height/2,width,height);
        Frame(rect,new(Dark,.97f),Brass,23);
        Frame(rect.Grow(-8),new(Ink,.68f),new(Brass,.32f),17);
        float top = rect.Position.Y;
        Label(eyebrow,720,top+45,17,SeaGlass,bold,width-80);
        Label(heading,720,top+95,39,Paper,title,width-88);
        Divider(720,top+139,width-150);
    }
    void DrawMenu()
    {
        buttons.Clear();
        if (page == Page.Result && run.Mode == VoyageMode.Victory && ocean.Finale < 4.8f)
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
            case Page.Pause:
                Panel("At anchor","T H E   L A S T   L I G H T",720,630);
                Label(Goal(),720,316,22,Paper,bold,640);
                Label(ShipGear,720,354,20,SeaGlass,bold,620);
                Label($"{Charms[(int)run.Charm]}   /   {(run.Gift == Blessing.None ? "No blessing" : run.Gift)}",720,389,20,Mist,text,620);
                Row("Resume",720,459,490,Resume);
                Row("Controls",720,531,490,() => Open(Page.Help));
                Row("Options",720,603,490,() => Open(Page.Settings));
                Row("Return to harbor",720,675,490,() => Open(Page.Leave));
                break;
            case Page.Leave:
                Panel("End this voyage?","L A N T E R N   H A R B O R",720,432);
                Label("Keep your silver and charts. The voyage starts over.",720,429,22,Paper,text,648);
                Row("Keep sailing",720,510,460,Resume);
                Row("End voyage",720,584,460,Home);
                break;
            case Page.Blessing: Blessings(); break;
            case Page.Result: Result(); break;
        }
        if (page != Page.Harbor) Label(Pad ? "D-pad    Move       A    Select" : page == Page.Blessing ? "← →    Choose       Enter    Accept" : "↑ ↓    Move       Enter    Select",720,872,17,Paper,bold,680,true);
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
        Row(log.Wins > 0 ? "Retell the voyage" : log.Runs == 0 ? "Set sail" : "New voyage",x,444,390,Launch);
        Row("Shipyard",x,515,390,() => Open(Page.Gear,log.Weapon));
        Row("Keepsakes",x,582,390,() => Open(Page.Keepsakes,(int)log.Charm));
        Row(log.Letters == 0 ? "Captain’s log" : $"Captain’s log   ·   {LetterCount} / 5 letters",x,649,390,() => Open(Page.Journal));
        Row("Options",x,716,390,() => Open(Page.Settings));
        Row("Quit",x,783,390,CloseGame);
        Label("D E M O     /     O N E   V O Y A G E",x,856,15,Mist,bold,450,true);
        Frame(new(808,745,560,99),new(Dark,.85f),new(Brass,.58f),15);
        Label(log.Wins > 0 ? "M A R A    ·    Y O U R   S I S T E R" : "N E L L    ·    L I G H T K E E P E R",1088,774,15,Brass,bold);
        Label(Welcome(),1088,811,21,Paper,title,520);
    }
    string Welcome()
    {
        if (log.Wins > 1 && (log.Charts & 6) == 6) return "Did you go by the wreck or the village this time?";
        if (log.Wins > 1) return "You tell it differently every time.";
        if (log.Wins > 0) return "Tell it again. I like the bit where I get home.";
        if (log.Lit >= 2) return "Two lights! I can see the reef from here.";
        if (log.Lit == 1) return "Take my bell. She’ll know its voice.";
        return log.Runs > 0 ? "The tide brought you back. Where’s Mara?" :
            "Your sister’s bell rang last night. Out at sea.";
    }
    void Loadout(bool charm)
    {
        var names = charm ? Charms : Arms;
        int selected = charm ? (int)log.Charm : log.Weapon;
        Panel(charm ? "One keepsake" : "Shipyard", $"L A N T E R N   H A R B O R     /     {log.Silver} SILVER",810,780);
        Label(charm ? "A gift to carry with you on land and at sea." : "Equip one fitting. Cleared passages earn silver.",720,242,21,Mist);
        for (int i = 0; i < names.Length; i++)
        {
            int pick = i;
            bool Owned() => charm ? log.Owns((Keepsake)pick) : log.Owns(pick);
            string detail = selected == i ? "Equipped" : Owned() ? "Equip" : charm ?
                i == 1 ? "Light a beacon" : "Second island chart" : $"{Price[i]} silver";
            Row(names[i],720,303+i*(charm ? 111 : 64),620,() =>
            {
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
            if (charm) Label(CharmDetails[i],720,353+i*111,19,Mist,text,690);
        }
        if (charm && !log.Owns(Keepsake.Feather))
            Label("Find the chart scrap at Lantern Village or Red Wreck.",720,691,20,Brass,text,690);
        if (!charm && focus < names.Length)
        {
            Label(ArmDetails[focus],720,690,21,Paper,text,690);
            if (!log.Owns(focus)) Label(log.Silver >= Price[focus] ? "Select to unlock and equip" : "Earn more silver at sea",720,722,17,Brass);
        }
        Row("Back to harbor",720,777,396,Back);
    }
    void Journal()
    {
        Panel("Captain’s log",$"{log.Runs} VOYAGES     /     {log.Wins} RETURNS     /     {log.Silver} SILVER",900,764);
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
        Row($"Island post   ·   {LetterCount} / 5",720,636,428,OpenPost);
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
        Adjust("Hold to strike",510,State(log.Hold),_ => log.Hold = !log.Hold);
        Adjust("Half damage",575,State(log.Assist),_ => run.Assist = log.Assist = !log.Assist);
        Adjust("Fullscreen",640,State(GetWindow().Mode == Window.ModeEnum.Fullscreen),_ =>
        {
            log.Fullscreen = GetWindow().Mode != Window.ModeEnum.Fullscreen;
            GetWindow().Mode = log.Fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
        });
        Label(Pad ? "Use the D-pad or A to adjust" : "Use ← → or click to adjust",720,705,18,Mist);
        Row("Back",720,774,390,Back);
    }
    void Help()
    {
        Panel("At the helm","C O N T R O L S",854,760);
        string[] inputs = ["Move", "Boost at sea / dodge ashore", "Ring pulse / strike", "Dock, ring bell or board", "Pause"];
        string[] keys = ["WASD or arrows", "Space", "F", "E", "Esc"];
        string[] pad = ["Left stick", "B", "X", "A", "Start"];
        for (int i=0;i<inputs.Length;i++)
        {
            float y=255+i*55;
            Label(inputs[i],526,y,20,Paper,bold,365);
            Label(keys[i],865,y,20,SeaGlass,bold,180);
            Label(pad[i],1032,y,20,Brass,bold,148);
        }
        Divider(720,528,635);
        Label("Your ship fires automatically. Pulse repels enemies and clears blasts.",720,576,20,Paper,text,775);
        Label("On land, dodge as the arrows close. Strike back to counter.",720,614,20,Paper,text,775);
        Label("Follow the lanterns. Silver, keepsakes and chart scraps survive defeat.",720,652,20,Paper,text,775);
        Row("Back",720,750,390,Back);
    }
    void Result()
    {
        bool won = run.Mode == VoyageMode.Victory;
        Panel(won ? "A fourth note" : "The tide brings you home",won ? "T H E   L A S T   L I G H T" : "L A N T E R N   H A R B O R",868,640);
        Label(won ? "You found Mara at the last light." :
            "Nell sets a warm cup by your hand. “I heard her too.”",720,335,25,Paper,title,790);
        Label(won ? "Three notes from your bell. A fourth from hers." :
            "The bells fall silent. Your discoveries stay with you.",720,384,21,Mist,text,775);
        Divider(720,439,540);
        Label($"{run.Lit} / 3 lights      ·      {run.Kills} voices freed      ·      {banked} silver",720,497,24,Brass,bold,710);
        Label($"{(int)run.CombatTime/60:00}:{(int)run.CombatTime%60:00} at sea and ashore",720,545,20,Mist);
        if (newKeepsakes.Length > 0)
            Label($"New in Keepsakes   ·   {newKeepsakes}",720,587,20,SeaGlass,bold,760);
        Row("Return to harbor",720,newKeepsakes.Length > 0 ? 651 : 636,458,Home);
        Label(LetterCount > lettersAtLaunch ? "New island post in your captain’s log" :
            won ? "Thank you for playing the demo" : "Visit the shipyard before your next voyage",720,710,18,Paper);
    }
}
