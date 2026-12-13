using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    string Fish => run.Stage switch { 0 => "cherry trout", 1 => run.Risky ? "ghost eel" : "lantern cod", _ => "moon ray" };
    string Bank(Stop stop) => run.Beach!.Site(stop).X<0 ? "west" : "east";
    string Dish(int stage) => stage switch { 0 => "Trout stew", 1 => run.Risky ? "Pepper eel" : "Cod chowder", _ => "Moon broth" };
    (string Name,string Cider) Inn => run.Stage switch
    {
        0 => ("The Blushing Gull","Cherry cider"),
        1 when run.Risky => ("The Leaky Spoon","Spiced cider"),
        1 => ("The Wick & Whale","Pear cider"),
        _ => ("The Quiet Bell","Moonflower cider")
    };
    string Cook => run.Stage switch { 0 => "Fig", 1 => run.Risky ? "Old Salt" : "Dot", _ => "Echo" };
    string CrewAction(Shore shore,string name,WeaponKind gear) => shore.Charter && !shore.Hired
        ? $"Hire {name}   ·   {Arms[(int)gear]}{(run.Weapon==(int)gear ? " +1" : "")}"
        : $"Talk to {name}";

    string PortAction(Shore shore) => shore.Nearby switch
    {
        Stop.Angler => "Cast a line",
        Stop.Cook when shore.Delivering && shore.HasCatch => "Deliver letter and trout",
        Stop.Cook => shore.Delivering ? "Give Fig the letter" : shore.Caught ? $"Deliver the {Fish}" : $"Talk to {Cook}",
        Stop.Inn when shore.OffersSlide => "Play coin slide   ·   Win 1 silver",
        Stop.Inn when shore.Drank => "Raise a toast",
        Stop.Inn => run.Health < Voyage.MaxHealth
            ? $"Drink cider   ·   +{Math.Min(Shore.CiderHealing,Voyage.MaxHealth-run.Health):0.#} HP" : shore.Rigged ? "Drink cider" : "Cider and a local tip",
        Stop.Cache => shore.Secret switch
        {
            Secret.Relay => "Start the lantern run", Secret.Chimes => "Play Mara’s bells",
            Secret.Salvage => "Free the lost cargo", _ => "Dig for treasure"
        },
        Stop.Rigger when shore.Dug && shore.Clear && run.Stage==2 => "Return the brass block",
        Stop.Rigger => shore.Dug ? "Fit the brass tackle" : "Talk to the rigger",
        Stop.Roe => shore.AskedRoe ? "Ask Roe about the trawl" : "Roe’s salvage job",
        Stop.WestRope or Stop.EastRope => shore.CutRope==Stop.None ? "Cut the mooring rope" : "Cut the trawl free",
        Stop.Corks => "Take the gold floats",
        Stop.Post => "Talk to Wren",
        Stop.Kite => "Fly to the cove",
        Stop.Letter => "Take the sealed letter",
        Stop.Market => shore.HasCatch ? "Sell the cod at Dot’s stall" : "Read Dot’s chalkboard",
        Stop.Bottle => "Uncork the bottle",
        Stop.Silk => "Salvage the smugglers’ silk",
        Stop.Weaver => shore.HasSilk ? "Have Lark sew a veil" : "Talk to Lark",
        Stop.Net => Received(5) ? "Cut Pickle free" : "Cut the gull free",
        Stop.Hoard => "Dig beneath the red flag",
        Stop.Honey => "Taste the wild honey",
        Stop.EastGate => "Light the east gate lantern",
        Stop.Roof => "Light the rooftop lantern",
        Stop.Garden => "Light the garden lantern",
        Stop.WestGate => "Light the west gate lantern",
        Stop.Diver => CrewAction(shore,"Minnow",WeaponKind.Mine),
        Stop.Hunter => CrewAction(shore,"Pike",WeaponKind.Harpoon),
        Stop.GhostFlag => "Fly the ghost flag",
        Stop.Charter => "Sign the ship’s articles",
        Stop.Shell or Stop.Conch or Stop.Pearl => shore.Chorus ? "Ride the song to the beacon trail" : "Listen to the shell",
        Stop.Tea => shore.Tea ? "Try Clover’s wager again" : "Tea and a friendly wager",
        Stop.Canvas => shore.BeaconLit ? "Glide to the pier" : "Take sailcloth to glide back",
        Stop.Runner => "Ride the cargo line",
        Stop.Keeper => shore.Lights>=2 ? "Collect Wick’s wind oil" : "Talk to Wick",
        Stop.Sal => "Talk to Sal",
        Stop.Vista when shore.Lantern && !shore.Released => "Float Sal’s lantern",
        Stop.Vista => "Look back at the ship",
        Stop.Lookout => shore.Surveying ? "Put away spyglass" : "Survey the island",
        _ => ""
    };

    static string? InnErrand(Shore shore) =>
        shore.RoundWaiting ? "Inn   ·   Rigger’s round" :
        shore.AskedRigger && !shore.Searching && !shore.Drank && !shore.Dug ? "Inn   ·   Local tip" : null;

    static bool CacheKnown(Shore shore) => !shore.Dug && (shore.Drank || shore.SearchTime>0);
    static string CacheName(Shore shore) => shore.Secret switch
    {
        Secret.Chest => "Red X", Secret.Relay => "Lantern run",
        Secret.Salvage => "Lost cargo", _ => "Bells"
    };

    string TackleClue(Shore shore)
    {
        string cove = Bank(Stop.Angler);
        return shore.Secret switch
        {
            Secret.Chest => $"Climb the ladder above the {cove} cove. Dig at the red X.",
            Secret.Relay => $"Race a lantern down from the pine above the {cove} cove.",
            Secret.Salvage => $"Cut the cargo loose by the pine above the {cove} cove.",
            _ => $"Play the bells by the pine above the {cove} cove."
        };
    }

    void PortEvent(GameEvent ev)
    {
        switch (ev.Kind)
        {
            case "roe": Say("Roe", "You want a cut of the salvage? Climb past the fishing cove. Free my trawl.",5); break;
            case "rope": Say("Roe’s trawl",run.Beach!.CutRope==Stop.EastRope ? "One rope left, on the west side." : "One rope left, on the east side."); break;
            case "corks": Say("Gold floats",run.Trawl>0 ? "Your trawl will bring up two silver each crossing." :
                "Double the haul! Fit these to the trawl across the high bridge.",5); break;
            case "trawl": Say("Roe", $"The trawl’s yours. Beat a beast up close for {run.Trawl} silver each crossing.",5); break;
            case "wick": Say("Wick","Light two roofs for me. I’ll put some wind in your sails.",5); break;
            case "loom": Say("Lark",Received(6) ? "The inspector’s back. Same hiding place, under the red sails." :
                "Customs came calling. I hid my silk up the ladder, under the red sails.",5); break;
            case "silk": Say("Smuggler’s tag","For Lark. Take the right bridge and climb down. Customs saw nothing.",5); break;
            case "veil": Say("Lark","Twice the shield time! Boost refills once the glow fades.",5); break;
            case "oil": Say("Wick","Rub this into the canvas. Your boost lasts a third longer.",5); break;
            case "kindle":
                Say("Dot",run.Beach! switch
                {
                    { Lights:3 } shore => $"One more! Light the {LastLantern(shore)} lantern for three silver.",
                    { Lights:2, Oiled:false } => "Two lit! Ask Wick for wind oil at the high market.",
                    { Clear:true } => "One more and Wick will fill your sails. Find him at the market.",
                    _ => "Each lantern you light shortens the wait in the summit circle."
                });
                break;
            case "festival": Say("Dot","The whole street is lit! Three silver for the lamplighter."); break;
            case "articles" when run.Beach!.Nearby==Stop.Diver:
                Say("Minnow","I lay mines. Pike lays blame. Sign the articles across the north bridge.",5);
                break;
            case "articles": Say("Pike","Need a harpoon? Sign across the west bridge. That wreck wasn’t mine.",5); break;
            case "ghostFlag": Say("Drowned crew","Fly our colours, Captain. Every Pulse that hits a foe mends 4 HP.",5); break;
            case "charter": Say("Ship’s articles","Choose Minnow by the water for mines or Pike up high for a harpoon.",5); break;
            case "minnowLine":
                Say("Minnow",run.Beach! switch
                {
                    { Crew:Stop.Hunter } => "Pike’s second ship is still tied up below. I check the knot on every dive.",
                    { UsedLine:true } => "Sling’s down at the pier. The ratlines still hold, Captain.",
                    { BeaconLit:true } => "I’ve rigged the sling! Ride down from the golden figurehead.",
                    _ => "I’ve rigged the cargo sling. Light the bell, then ride it down."
                },5);
                break;
            case "pikeLine":
                Say("Pike",run.Beach! switch
                {
                    { Crew:Stop.Diver } => "Watch your spoons. Minnow can hear the tide in one. I just hear soup.",
                    { UsedLine:true } => "You got the only sling. Meet you down the ratlines!",
                    { BeaconLit:true } => "See that golden figurehead? Your ride to the rigger starts there.",
                    _ => "I owe you a shortcut. Try the cargo line once the bell’s lit."
                },5);
                break;
            case "diver":
                Say("Minnow",run.Weapon==(int)WeaponKind.Mine ? "Mines already? Good. They’ll hear ours two coves over." :
                    "I’ll lay mines off the stern. Keep her moving, Captain.");
                break;
            case "hunter":
                Say("Pike",run.Weapon==(int)WeaponKind.Harpoon ? "That’s a fine harpoon. Wait till we pull together." :
                    "I’ll pull them close. Watch for my harpoon.");
                break;
            case "sal": Say("Sal",Received(7) ? "Three sugars in my tea. That’s my crew. Meet them up the west ladder." :
                "Lost my crew out there. Take this up the west ladder. Float it for them.",5); break;
            case "watch" when run.Beach is { Guarded:true } shore:
                Say("Sal",shore.Clear ? "First time in years I can turn in before dawn." :
                    "They’ve got first watch. They’ll take the first hit.",4);
                break;
            case "shell" or "conch" or "pearl":
                Say("Mara",run.Beach!.Lights switch
                {
                    1 => "I left three notes out here. You used to whistle them.",
                    2 => "When the lights went out, I followed your voice.",
                    _ => "There you are. Touch the shell again. I’ll lift you up."
                },5);
                break;
            case "post": Say("Wren",Received(0) ? "More post for Fig at the shrine. Pip’s getting good at writing." :
                "Pip left Fig a letter at the shrine. Both trails lead there.",5); break;
            case "letter": Say("Salt-stained letter","“Fig, leave the stove on. I made it past the choir.”  — Pip",5); break;
            case "tea": Say("Clover",run.Beach!.Honey ? "Honey in your tea! Beat the whistle. Dodge on double arrows!" :
                "Beat my kettle for one silver. Dodge on double arrows!",3); break;
            case "wager": Say("Clover","Ha! Keep the silver. In a fight, {strike} after that to counter.",5); break;
            case "whistle": Say("Clover","Kettle wins! Try again? The tea still gives you longer to counter.",4); break;
            case "leaveTea": Say("Clover","Take the tea, Captain. It gives you longer to counter.",3); break;
            case "canvas": Say("Sailmaker’s loft","Keep this sailcloth. Light the beacon, then glide from there to the pier.",5); break;
            case "bottle": Say("Mara’s map","“Past the tea house, before the loft.”",6,sketch:true); break;
            case "gull":
                Say("Nell",Received(5) ? $"She knew your bell before I did. Each Pulse brings back {Voyage.GullBoost} boost." :
                    $"Pickle! You found my lookout. She’ll bring back {Voyage.GullBoost} boost with each Pulse.",5);
                break;
            case "hoard": Say("Two silver","“Our first haul! Keep my half safe.”  — Mara",6); break;
            case "honey": Say("Wild honey","Light on your feet. Dodge recovers faster on Blossom."); break;
            case "delivered" when ev.Value>0:
                Say("Fig",Received(0) ? "He drew the stove again! Stew for two. Pip’s bell recharges Pulse in four seconds." :
                    "My boy’s alive! Save him a bowl. His bell recharges Pulse in four seconds.",5);
                break;
            case "delivered": Say("Fig",Received(0) ? "He drew the stove again! Take his bell. Four seconds to recharge." :
                "My boy’s alive! Take his old bell. Pulse recharges in four seconds.",5); break;
            case "runner" when run.Beach is { Dug:true, Rigged:false }:
                heldSteering = Steering();
                break;
            case "landed":
                if (run.Beach!.ToPort)
                    Say("Fig",run.Beach switch
                    {
                        { Delivering:true } => "Captain! Is that Pip’s seal? Over here by the striped stall!",
                        { HasCatch:true } => "Is that a cherry trout? Bring it here! My pot’s still hot.",
                        { Dug:true, Rigged:false } => "I know that brass block! The rigger’s across the east bridge.",
                        _ when run.BrineTow>0 => "Brine’s waiting by your ship. Pip used to race her out of the bay.",
                        _ => "A fine landing! Your ship’s just down the pier."
                    });
                else if (run.Beach.Delivering) Say("Wren","Fig’s at the striped stall, east of here.");
                break;
            case "search":
                if (run.Stage==2)
                {
                    heldSteering = Steering();
                    Say("Mara", "Hear the tap? Ring on the white diamond.");
                }
                else if (run.Risky) Say("Old Salt","Cut the three glowing knots. The cargo’s yours.");
                else Say("Dot","Take my light down the ladder to the inn. Quick!");
                break;
            case "missed" when run.Beach?.Secret==Secret.Relay:
                Say("Dot",run.Beach.Nearby==Stop.Cache ? "Light’s out! Take a fresh flame right here."
                    : "Light’s out! Try again at the pine above the east cove.",5);
                break;
            case "missed": Say("Lost trail","Return to the pine to try again."); break;
            case "offbeat": Say("Mara","Wait for gold. You’ve got time.",1.1f); break;
            case "market": Say("Dot’s chalkboard","Lantern cod wanted. Two silver and lunch. Deliver here or at the pier.",5); break;
            case "order":
                Say(Cook,run.Stage switch
                {
                    0 => "Pip likes his stew thick. Bring me a cherry trout from the west cove.",
                    1 when run.Risky => "Ghost eels in the west cove. Bring one here. I’ve got the pepper.",
                    1 => "Fish the east cove. I’ll take cod here or at my stall past the lift.",
                    _ => "Hear the singing in the east cove? Bring me a moon ray."
                },5);
                break;
            case "miss":
                Say("Fishing",run.Beach!.Bobber<1 ? "Too soon. Wait for the reel prompt." :
                    "It got away. Reel before the bar runs out.",3);
                break;
            case "catch" when run.Beach!.Secret==Secret.Relay: Say(Cook,"A lantern cod! Bring it to the pier or my stall above the lift.",5); break;
            case "catch": Say(Cook,$"A {Fish}! Bring it to my striped stall by the pier."); break;
            case "supper" when run.Stage==0:
                Say("Fig","Two bowls. One for you, one for Pip. His spoon should stand up in it.",5);
                break;
            case "supper":
                Say(Cook,run.Rations>0 ? $"{Dish(run.Stage)} packed. Restores {Voyage.MealHealing} HP at {Voyage.MealThreshold} or less." : run.Stage switch
                {
                    1 when run.Risky => "That pepper put the wind back in your sails!",
                    1 => "You got the crispy bits. Best part of the pot.",
                    _ => "Feel that warmth? Even the moon needs a little fire."
                });
                break;
            case "coin":
                Say(Inn.Name,run.Beach!.Secret switch
                {
                    Secret.Chest => "Pip usually wins that silver. Don’t tell him I taught you.",
                    Secret.Relay => "One silver! Dot’s been chasing that coin since last festival.",
                    Secret.Salvage => "Keep the silver. Pike’s still looking for his under the floorboards.",
                    _ => "One silver. Mara could do it just by ear."
                },4);
                break;
            case "toast":
                Say(Inn.Name,run.Stage switch
                {
                    0 => "To the captain! The rigger bought the round. The gulls took the cherries.",
                    1 when run.Risky => "To the captain! Spoons on the table. Last one buys the next keg.",
                    1 => "To the captain! Hold your glass up. See the lanterns in the bubbles?",
                    _ => "To the captain. Leave a glass on the sill for the missing."
                },5);
                break;
            case "drink":
                Say(Inn.Name,run.Beach! switch
                {
                    { Dug:true } => $"That’s the rigger’s stamp! Take the {Bank(Stop.Rigger)} bridge by the pier.",
                    var shore => TackleClue(shore)
                },5);
                break;
            case "buried" when run.Beach?.Secret==Secret.Relay:
                Say("Dot","Porch lit! Three silver and a brass block for the rigger.",5);
                break;
            case "buried": Say(run.Beach?.Secret switch { Secret.Salvage => "Lost cargo", Secret.Chimes => "Mara’s gift", _ => "Buried chest" },"Three silver and a brass block. Take it to the rigger."); break;
            case "rig":
                Say("Rigger",run.Beach!.Drank ? $"Try the spyglass uphill. It overlooks the {Bank(Stop.Angler)} cove." : "Lost my tackle. Ask at the inn, by the pier.");
                break;
            case "fitted":
                string benefit = (run.Stage,run.Beach!.Clear) switch
                {
                    (2,true) => "My old block! Thought I’d lost it to the tide.",
                    (2,false) => "Your strikes hit 15% harder on the reef.",
                    (_,true) => "Now you’ll sail and reload faster.",
                    _ => "Faster sails and reload. Strikes hit 15% harder here."
                };
                Say("Rigger",$"{benefit} Next round’s on me at the inn!",5);
                break;
        }
    }

    static string MissingNotes(Shore shore) =>
        (shore.HasLight(Stop.Shell),shore.HasLight(Stop.Conch),shore.HasLight(Stop.Pearl)) switch
        {
            (true,false,false) => "Conch and Pearl",
            (false,true,false) => "Shell and Pearl",
            (false,false,true) => "Shell and Conch",
            (false,true,true) => "Shell",
            (true,false,true) => "Conch",
            _ => "Pearl"
        };

    void SongTrail(Shore shore)
    {
        Frame(new(379,766,682,108),new(Dark,.91f),new(SeaGlass,.55f),13);
        Label($"Mara’s song   ·   {shore.Lights}/3",555,802,23,Paper,title,307);
        Label("Find "+MissingNotes(shore),555,837,18,SeaGlass,bold,307);
        Vector2 Chart(V2 point) => new(873+(point.X-3150)*.073f,820+(point.Y+620)*.029f);
        Vector2 At(int i) => Chart(shore.Map.Areas[i].Center);
        for (int i=6;i<=9;i++)
            DrawLine(At(i),At(i==9 ? 6 : i+1),new(Mist,.65f),3,true);
        void Peak(int i,Stop stop,string name,int side)
        {
            var p = At(i);
            bool lit = shore.HasLight(stop);
            var color = lit ? Brass : stop==Stop.Sal ? Mist : SeaGlass;
            DrawCircle(p,9,color);
            if (!lit) DrawCircle(p,6,Ink);
            Label(name,p.X+side*62,p.Y,17,color,bold,72);
        }
        Peak(6,Stop.Sal,"Sal",-1);
        Peak(7,Stop.Shell,"Shell",-1);
        Peak(8,Stop.Conch,"Conch",1);
        Peak(9,Stop.Pearl,"Pearl",1);
        var here = Chart(shore.Position).Clamp(new Vector2(801,784),new Vector2(948,856));
        DrawArc(here,14,0,Mathf.Tau,32,Dark,7,true);
        DrawArc(here,14,0,Mathf.Tau,32,Paper,3,true);
    }

    void DrawCoinSlide(Shore shore)
    {
        Frame(new(391,636,658,232),new(Dark,.95f),Brass,14);
        Label($"{Inn.Name}   ·   Coin slide   ·   Win 1 silver",720,668,21,Brass,bold,600);
        Frame(new(440,695,560,114),new("804226"),new("c88547"),10);
        for (int i=1;i<4;i++)
            DrawLine(new(441,695+28*i),new(999,695+28*i),new(Dark,.32f),3,true);
        for (int i=0;i<4;i++)
        {
            float y = 709+28*i;
            for (int x=455;x<=985;x+=530)
            {
                DrawCircle(new(x,y+1),5,Dark);
                DrawCircle(new(x,y),3,Brass);
            }
            for (int j=0;j<5;j++)
            {
                float x = 476+96*j+(17*i+23*j)%34;
                float grain = y+(11*j+5*i)%17-8;
                DrawLine(new(x,grain),new(x+31+7*j,grain-2),new(Brass,.18f),2,true);
            }
        }
        var ring = new Vector2(490+460*shore.Ring,752);
        var coin = new Vector2(490+460*shore.Coin,752);
        DrawCircle(ring,460*Shore.RingRadius,shore.InsideRing ? Brass : new(Paper,.22f));
        DrawArc(ring,460*Shore.RingRadius,0,Mathf.Tau,64,Paper,4,true);
        if (!log.Still && shore.Slide==CoinSlide.Rolling)
        {
            float sign = shore.CoinTime%2 < 1 ? 1 : -1;
            float trail = Math.Min(68,460*(sign>0 ? shore.Coin : 1-shore.Coin));
            for (int i=-1;i<=1;i++)
            {
                var start = coin+new Vector2(0,i*9);
                DrawLine(start,start-Vector2.Right*(sign*trail*(i==0 ? 1 : .7f)),new(Paper,.55f),3,true);
            }
        }
        DrawCircle(coin+Vector2.Down*4,23,new(Dark,.64f));
        DrawCircle(coin,21,Ink);
        DrawCircle(coin,18,Mist);
        DrawCircle(coin,14,Paper);
        Jewel(coin,8,Ink);
        string tap = Pad ? "[ A ]" : "[ E ] or click";
        bool early = (shore.CoinTime%2<1)==(shore.Coin<shore.Ring);
        string action = shore.Slide==CoinSlide.Missed ? $"{(early ? "Too soon!" : "Too late!")}   ·   {tap} to retry" :
            $"{tap}   {(shore.InsideRing ? "Stop now!" : "Stop on gold")}";
        string leave = Pad ? "[ B ] to leave" : "Space or right-click exits";
        Label($"{action}   ·   {leave}",720,838,20,shore.InsideRing ? Brass : Paper,bold,630);
    }

    static readonly Rect2 BerthPanel = new(365,759,710,118);
    bool ShowingBerth(Shore? beach) => messageLife<=0 && beach is
        { Nearby:Stop.Charter } or { Charter:true, Hired:false, Nearby:Stop.Diver or Stop.Hunter };
    static Rect2 HireButton(Stop crew) => new(crew==Stop.Diver ? 376 : 730,797,334,70);

    void Berth(Shore beach)
    {
        Frame(BerthPanel,new(Dark,.93f),new(Brass,.45f),13);
        Label("O N E   B E R T H",720,781,15,Brass,bold);
        DrawLine(new(720,803),new(720,858),new(Brass,.45f),1.5f);
        void Offer(Stop candidate,float x,string name,string benefit)
        {
            bool near = beach.Nearby==candidate;
            if (near)
            {
                var button = HireButton(candidate);
                bool hover = !Pad && button.HasPoint(GetLocalMousePosition());
                Frame(button,hover ? Ink : Dark,hover ? Paper : Brass,9);
                name = $"[ {Use} ]   Hire {name}";
            }
            Label(name,x,817,23,near ? Brass : Paper,title,300);
            Label(benefit,x,848,18,SeaGlass,bold,323);
        }
        Offer(Stop.Diver,543,"Minnow",run.Weapon==(int)WeaponKind.Mine ? "Wider, stronger mine blasts" : "Drop mines as you sail");
        Offer(Stop.Hunter,897,"Pike",run.Weapon==(int)WeaponKind.Harpoon ? "Harpoon hits and pulls harder" : "Harpoon pulls beasts closer");
    }

    static string LastLantern(Shore shore) =>
        !shore.HasLight(Stop.EastGate) ? "east gate" : !shore.HasLight(Stop.Roof) ? "rooftop" :
        !shore.HasLight(Stop.Garden) ? "garden" : "west gate";

    static string LanternErrand(Shore shore)
    {
        string next = shore switch
        {
            { Lights:3 } => $"Light the {LastLantern(shore)} for three silver",
            { Lights:<2 } => "Two for wind oil, all four for three silver",
            { Oiled:false } => "Collect wind oil from Wick at the market",
            { Lights:<4 } => "Light all four for three silver",
            _ => "Wind oil aboard. Climb to the beacon."
        };
        return $"Lanterns   {shore.Lights}/4   ·   {next}";
    }

    static string RelayTarget(Shore shore) => shore.Recovered switch { 0 => "Cove", 1 => "Port", _ => "Inn" };

    void TrailGuide(Shore shore)
    {
        if (shore.Flying || shore.Riding || shore.Climbing && !shore.Searching) return;
        if (shore.Surveying)
        {
            void Pin(V2 point,string name,int side,Color color,float rise=0,bool note=false)
            {
                var at = ocean.Screen(run.Island.Position+point,.38f+shore.Map.Height(point)*.01f);
                var elbow = at+new Vector2(side*42,rise);
                float width = bold.GetStringSize(name,fontSize:log.Large ? 21 : 18).X+34;
                var center = elbow+Vector2.Right*side*(12+width*.5f);
                DrawLine(at,elbow,Dark,5,true);
                DrawLine(at,elbow,color,2,true);
                if (note)
                {
                    var stem = at+new Vector2(5,-15);
                    var flag = stem+new Vector2(9,4);
                    DrawCircle(at,9,Dark);
                    DrawPolyline([at+Vector2.Right*5,stem,flag],Dark,9,true);
                    DrawCircle(at,6,color);
                    DrawPolyline([at+Vector2.Right*5,stem,flag],color,4,true);
                }
                else
                {
                    Jewel(at,8,Dark);
                    Jewel(at,5,color);
                }
                Frame(new(center.X-width*.5f,center.Y-18,width,36),new(Dark,.9f),new(color,.62f),9);
                Label(name,center.X,center.Y,18,color,bold,width-18);
            }
            int bank = shore.Site(Stop.Angler).X<0 ? -1 : 1;
            if (run.Stage==0)
            {
                if (shore.AskedWren && !shore.Mail) Pin(shore.Site(Stop.Letter),"Shrine",-1,Brass,-39);
                else if (!shore.Mail) Pin(shore.Site(Stop.Post),"Post",-1,SeaGlass,-39);
                Pin(shore.Site(Stop.Vista),"Overlook",1,SeaGlass,-12);
                Pin(shore.Site(Stop.Canvas),"Sailmaker’s loft",1,SeaGlass,-30);
                if (!shore.WonTrawl) Pin(shore.Map.Areas[17].Center,"Trawlworks",-1,shore.AskedRoe ? Brass : SeaGlass,-38);
                if (shore.Available(Stop.Net)) Pin(shore.Site(Stop.Net),"Gull Rock",-1,SeaGlass,-16);
                if (shore.Available(Stop.Bottle)) Pin(shore.Site(Stop.Bottle),"Falls",1,SeaGlass,-32);
                if (shore.Available(Stop.Hoard)) Pin(shore.Site(Stop.Hoard),"Red flag",1,Brass,-103);
                if (shore.Available(Stop.Tea)) Pin(shore.Site(Stop.Tea),"Tea house",-1,SeaGlass,-28);
            }
            if (shore.Secret==Secret.Salvage)
            {
                if (!shore.Charter) Pin(shore.Site(Stop.Charter),"Articles",-1,SeaGlass,-39);
                else if (!shore.Hired)
                {
                    Pin(shore.Site(Stop.Diver),"Minnow",-1,Brass,-39);
                    Pin(shore.Site(Stop.Hunter),"Pike",-1,Brass,-84);
                }
                else if (shore.AtGallery) Pin(shore.Site(shore.Crew),shore.Crew==Stop.Diver ? "Minnow" : "Pike",1,Brass,-8);
                if (!shore.SalvagedFlag) Pin(shore.Site(Stop.GhostFlag),"Ghost flag",-1,SeaGlass,-12);
                Pin(shore.Map.Areas[11].Center,"Ratlines",1,SeaGlass,8);
                if (!shore.UsedLine)
                    Pin(shore.Site(Stop.Runner),shore.Present(Stop.Runner) ? "Cargo line" : "Unrigged line",1,SeaGlass,-21);
                Pin(shore.Site(Stop.Vista),"Overlook",1,SeaGlass,33);
            }
            if (shore.Secret==Secret.Relay)
            {
                for (var stop=Stop.EastGate;stop<=Stop.WestGate;stop++)
                {
                    var roof = shore.Site(stop);
                    var at = ocean.Screen(run.Island.Position+roof,.8f+shore.Map.Height(roof)*.01f);
                    if (stop==Stop.Roof) at.Y += 25;
                    bool lit = shore.HasLight(stop);
                    var color = lit ? Brass : SeaGlass;
                    DrawLine(at+Vector2.Up*20,at+Vector2.Down*20,Dark,9);
                    DrawLine(at+Vector2.Up*17,at+Vector2.Down*17,color,4);
                    Frame(new(at.X-13,at.Y-15,26,30),color,Dark,8);
                    if (!lit) Frame(new(at.X-9,at.Y-11,18,22),Dark,color,6);
                    else Jewel(at,6,Dark);
                }
                if (!shore.Sewn) Pin(shore.Site(shore.HasSilk ? Stop.Weaver : Stop.Silk),shore.HasSilk ? "Lark" : "Silk",1,Brass,0);
                Pin(shore.Site(Stop.Vista),"Overlook",-1,SeaGlass,-22);
                if (shore.HasCatch) Pin(shore.Site(Stop.Market),"Dot’s stall",1,Brass,-25);
                if (shore.Lights>=2 && !shore.Oiled) Pin(shore.Site(Stop.Keeper),"Wick’s oil",-1,Brass,-33);
                else if (!shore.HasCatch) Pin(shore.Site(Stop.Keeper),"Market",1,SeaGlass,-25);
                if (shore.Map.Cable is { } cable) Pin(cable.Start,"Lift",1,SeaGlass,-25);
            }
            if (shore.Secret==Secret.Chimes)
            {
                if (!shore.Lantern) Pin(shore.Site(Stop.Sal),"Sal",1,SeaGlass,19);
                void SongPin(Stop stop,int side,float rise)
                {
                    bool heard = shore.HasLight(stop);
                    Pin(shore.Site(stop),stop.ToString(),side,heard ? Brass : SeaGlass,rise,heard);
                }
                SongPin(Stop.Shell,-1,-27);
                SongPin(Stop.Pearl,1,-17);
                SongPin(Stop.Conch,1,-20);
                Pin(shore.Site(Stop.Vista),"Overlook",-1,shore.Lantern && !shore.Released ? Brass : SeaGlass,16);
            }
            Pin(Headlands.Jetty,"Pier",-1,shore.BeaconLit ? Brass : SeaGlass,9);
            Pin(Shore.Beacon,"Beacon",1,shore.BeaconLit ? SeaGlass : Brass,run.Stage==0 ? 0 : -32);
            bool inn = InnErrand(shore)!=null;
            if (shore.Delivering || shore.HasCatch)
                Pin(shore.Site(Stop.Cook),Cook,shore.Caught && !inn ? bank : -bank,Brass,-42);
            if (!shore.Caught) Pin(shore.Site(Stop.Angler),"Fishing cove",bank,shore.Asked ? Brass : SeaGlass,-19);
            if (CacheKnown(shore))
                Pin(shore.Site(Stop.Cache),CacheName(shore),bank,Brass,shore.Secret==Secret.Relay ? 58 : 20);
            if (inn) Pin(shore.Site(Stop.Inn),"Inn",bank,Brass,-74);
            else if (!shore.Rigged) Pin(shore.Site(Stop.Rigger),"Rigger",-bank,shore.Dug ? Brass : SeaGlass,-31);
            return;
        }
        if (shore.Searching)
        {
            if (shore.Secret==Secret.Chimes)
            {
                Bar(537,118,366,14,0,Dark);
                DrawRect(new(537+366*Shore.BeatStart/Shore.Period,118,366*(Shore.BeatEnd-Shore.BeatStart)/Shore.Period,14),Brass);
                var beat = new Vector2(537+366*shore.Rhythm/Shore.Period,125);
                float size = shore.OnBeat ? 15 : 10;
                Jewel(beat,size+4,Dark);
                Jewel(beat,size,shore.OnBeat ? Paper : SeaGlass);
            }
            else if (shore.Secret==Secret.Relay)
            {
                float left = Shore.RelayTime-shore.SearchTime;
                Bar(537,118,366,14,left/Shore.RelayTime,left<=5 ? Brass : SeaGlass);
                Marker(run.Island.Position+shore.SearchPoint,RelayTarget(shore),SeaGlass);
            }
            return;
        }
        Vector2? arrow = null;
        if (run.LitHere && run.AtPier)
        {
            if (shore.Dug && !shore.Rigged) Sign(0,4,"Rigger");
            void PierSign(Stop stop,string name)
            {
                var site = shore.Site(stop);
                var at = ocean.Screen(run.Island.Position+site,1.76f);
                Plaque(new(at.X+MathF.Sign(site.X)*98,Mathf.Max(140,at.Y)),name);
            }
            if (InnErrand(shore)!=null) PierSign(Stop.Inn,"Inn");
            if (shore.Delivering || shore.HasCatch) PierSign(Stop.Cook,Cook);
            return;
        }
        if (shore.Kettle>0) return;
        var nearby = shore.Nearby;
        var candidate = shore.Candidate;
        bool atCrew = candidate!=Stop.None && V2.DistanceSquared(shore.Position,shore.Site(candidate))<280*280;
        if ((run.LitHere || nearby==Stop.None) && !shore.ChoosingCrew && !atCrew || nearby==Stop.Lookout ||
            nearby==Stop.Vista && (shore.Released || !shore.Lantern && shore.DeliveryStop!=Stop.Vista) ||
            nearby is Stop.Diver or Stop.Hunter && shore.Hired && nearby!=shore.Crew ||
            nearby==Stop.Weaver && shore.DeliveryStop==Stop.Silk ||
            nearby==Stop.Kite && shore.Delivering && shore.DeliveryStop!=Stop.Kite ||
            nearby==Stop.Cook && (shore.Delivering || shore.HasCatch) && shore.DeliveryStop!=Stop.Cook)
        {
            var goal = shore.Waypoint(run.LitHere);
            var captain = ocean.Screen(run.Island.Position+shore.Position,.5f+shore.Elevation*.01f);
            var target = ocean.Screen(run.Island.Position+goal,.5f+shore.Map.Height(goal)*.01f);
            var dir = captain.DirectionTo(target);
            float distance = Mathf.Clamp(captain.DistanceTo(target)-32,96,Mathf.Lerp(222,116,ocean.TrailView));
            if (dir.Y!=0) distance = Mathf.Min(distance,Mathf.Max(58,((dir.Y>0 ? 732 : 132)-captain.Y)/dir.Y));
            var at = captain + dir*distance;
            arrow = at;
            dir *= 1-.19f*ocean.TrailView;
            var side = dir.Orthogonal();
            DrawColoredPolygon([at+dir*24,at-dir*12+side*16,at-dir*5,at-dir*12-side*16],Dark);
            DrawColoredPolygon([at+dir*17,at-dir*7+side*11,at-dir,at-dir*7-side*11],Brass);
            DrawColoredPolygon([at+dir*17,at-dir*7+side*11,at-dir],Paper);
        }
        void Sign(int from,int to,string name,float offset=0)
        {
            var start = shore.Map.Areas[from];
            var direction = V2.Normalize(shore.Map.Areas[to].Center-start.Center);
            bool crew = from==8 && to is 7 or 9 && shore.ChoosingCrew;
            var point = start.Center+direction*(start.Radius+(crew ? 218 : -104));
            if (V2.DistanceSquared(shore.Position,start.Center)>start.Radius*start.Radius) return;
            if (V2.DistanceSquared(shore.Position,point)<150*150) return;
            var at = ocean.Screen(run.Island.Position+point,(from==0 ? .24f : 1.1f)+start.Height*.01f);
            if (crew || from==6 && shore.AskedWren) at = at.Clamp(new Vector2(136,130),new Vector2(1304,742));
            Plaque(at+Vector2.Right*offset,name);
        }
        void Plaque(Vector2 at,string name)
        {
            if (at.X<115 || at.X>1325 || at.Y<130 || at.Y>742) return;
            float width = bold.GetStringSize(name,fontSize:log.Large ? 22 : 19).X+30;
            var bounds = new Rect2(at.X-width*.5f,at.Y-18,width,36);
            if (arrow.HasValue && bounds.Grow(25).HasPoint(arrow.Value)) return;
            if (run.Stage==0 && bounds.Grow(29).HasPoint(ocean.Screen(run.Island.Position+shore.Position,.68f+shore.Elevation*.01f))) return;
            Frame(bounds,new(Dark,.87f),new(SeaGlass,.7f),8);
            Label(name,at.X,at.Y,19,SeaGlass,bold);
        }
        if (shore.Secret==Secret.Relay && (shore.Available(Stop.Garden) || shore.Available(Stop.WestGate)))
        {
            Sign(13,8,shore.HasLight(Stop.Garden) ? "West gate" : "Garden");
            Sign(4,9,shore.HasLight(Stop.WestGate) ? "Garden" : "West gate");
        }
        if (shore.Secret==Secret.Salvage)
        {
            Sign(14,8,!shore.Charter ? "Ship’s articles" : shore.Hired ? "Crew trail" : "Crew below");
            Sign(14,11,"Crow’s nest");
        }
        if (shore.Secret==Secret.Salvage && !shore.Hired)
        {
            const string minnow = "Minnow   ·   Mines", pike = "Pike   ·   Harpoon";
            Sign(6,7,minnow);
            Sign(6,9,pike,192);
            if (shore.Charter)
            {
                Sign(8,7,minnow);
                Sign(8,9,pike);
            }
            else
            {
                Sign(7,8,"Ship’s articles");
                Sign(9,8,"Ship’s articles");
            }
        }
        if (shore.Secret==Secret.Chimes)
        {
            Sign(14,15,shore.Lantern && !shore.Released ? "Sal’s lantern" : "Ship view");
            Sign(14,5,"Beacon");
            Sign(15,14,"Down to beacon");
        }
        if (shore.Secret==Secret.Chimes && !shore.Chorus)
        {
            bool shell = !shore.HasLight(Stop.Shell);
            bool conch = !shore.HasLight(Stop.Conch);
            bool pearl = !shore.HasLight(Stop.Pearl);
            if (shell || conch) Sign(6,7,shell ? "Shell trail" : "Conch via Shell",-138);
            if (pearl) Sign(6,9,"Pearl trail");
            if (conch || pearl) Sign(7,8,conch ? "Conch" : "Pearl via Conch");
            if (shell) Sign(8,7,"Shell",-116);
            if (pearl) Sign(8,9,"Pearl");
            if (conch) Sign(9,8,"Conch",-132);
            else if (shell) Sign(9,6,"Shell via Sal");
        }
        if (shore.Available(Stop.Post) && !shore.AskedWren) Sign(3,6,"Wren’s post");
        if (shore.AskedWren && !shore.Mail)
        {
            Sign(6,9,"Honey trail");
            Sign(6,7,"Kite trail");
            Sign(9,8,"Shrine");
            Sign(7,8,"Shrine");
        }
        if (shore.Sewn) Sign(15,10,"Lift market");
        if (shore.Available(Stop.Weaver))
        {
            Sign(10,15,shore.HasSilk ? "Lark via ladder" : "Smugglers’ silk");
            Sign(7,14,"Lark’s loom");
            if (shore.HasSilk) Sign(15,14,"Lark’s loom");
            else Sign(14,15,"Silk ladder");
        }
        if (InnErrand(shore)!=null) Sign(4,0,"Inn at the pier");
        bool clue = CacheKnown(shore);
        if (clue)
        {
            Sign(0,2,shore.Site(Stop.Angler).X<0 ? "West cove" : "East cove");
            Sign(2,3,CacheName(shore),132);
        }
        if (shore.Secret==Secret.Chest)
        {
            if (!shore.WonTrawl)
            {
                if (shore.AskedRoe && !clue) Sign(0,2,"Roe’s trawl");
                Sign(2,16,"Trawlworks");
                Sign(16,17,"Trawl ladder");
                Sign(6,17,"Trawlworks");
                Sign(20,17,"Trawl bridge");
            }
            if (!shore.GoldCorks)
            {
                Sign(16,18,"Gold floats   ·   Double haul",-153);
                Sign(17,20,"Gold floats",-60);
                Sign(18,19,"Gold floats");
                Sign(20,19,"Gold floats");
            }
            Sign(17,6,"Wren’s post");
            Sign(17,16,"Cove ladder");
            Sign(9,20,"High bridge");
            Sign(20,9,"Wild honey");
            Sign(8,15,"Gull Rock");
            Sign(12,15,"Gull Rock");
            Sign(15,8,"Shrine");
            Sign(15,12,"Sail loft");
        }
        if (shore.Available(Stop.Tea)) Sign(7,11,"Tea house");
        if (shore.Available(Stop.Kite)) Sign(11,7,shore.AskedWren && !shore.Mail ? "Shrine trail" : "Kite to cove");
        if (shore.Delivering) Sign(8,7,"Kite to cove");
        bool brass = shore.Dug && !shore.Rigged;
        if (brass)
        {
            Sign(3,1,"Rigger via spyglass");
            Sign(1,4,"Rigger");
            Sign(3,2,"Pier via ladder");
        }
        if (shore.Delivering || shore.HasCatch) Sign(2,0,$"{Cook}’s stall");
        else if (brass) Sign(2,0,"Pier");
        foreach (var (stop,name) in new[]{(Stop.EastGate,"East gate"),(Stop.Roof,"Rooftop"),(Stop.Garden,"Garden"),(Stop.WestGate,"West gate"),
            (Stop.Roe,"Roe"),(Stop.Corks,"Gold floats"),(Stop.WestRope,"Rope"),(Stop.EastRope,"Rope"),
            (Stop.Silk,"Silk"),(Stop.Weaver,"Lark"),(Stop.GhostFlag,"Ghost flag"),(Stop.Net,Received(5) ? "Pickle" : "Trapped gull"),(Stop.Bottle,"Bottle"),(Stop.Hoard,"Red flag"),(Stop.Market,"Dot’s stall"),(Stop.Diver,"Minnow"),(Stop.Hunter,"Pike"),(Stop.Charter,"Articles"),(Stop.Shell,"Shell"),(Stop.Conch,"Conch"),(Stop.Pearl,"Pearl"),
            (Stop.Sal,"Sal"),(Stop.Runner,"Cargo line"),(Stop.Keeper,"Wick"),(Stop.Tea,"Clover"),(Stop.Canvas,shore.BeaconLit ? "Glide to pier" : "Sailcloth"),(Stop.Vista,"Ship view"),(Stop.Post,"Wren"),(Stop.Letter,"Letter"),(Stop.Kite,"Kite"),(Stop.Honey,"Honey"),(Stop.Inn,"Inn"),(Stop.Cook,Cook),(Stop.Angler,"Fish"),(Stop.Rigger,"Rigger"),(Stop.Lookout,"Spyglass")})
        {
            if (!shore.Available(stop) || stop==nearby && stop is not (Stop.Cook or Stop.Rigger)) continue;
            var p = shore.Site(stop);
            float height = stop switch { Stop.Market => 2.74f, Stop.Diver or Stop.Hunter => 1.98f, Stop.Keeper or Stop.Inn or Stop.Cook => 1.65f, Stop.GhostFlag => 2.45f, Stop.Hoard => 1.88f, _ => 1.32f };
            var at = ocean.Screen(run.Island.Position+p,height+shore.Map.Height(p)*.01f);
            if (arrow is { } pointer)
            {
                float weight = (1-Mathf.SmoothStep(100,155,Mathf.Abs(at.X-pointer.X))) * (1-Mathf.SmoothStep(38,85,at.Y-pointer.Y));
                at.Y = Mathf.Lerp(at.Y,Mathf.Min(at.Y,pointer.Y-42),weight);
            }
            if (at.X < 100 || at.X>1340 || at.Y<122 || at.Y>747)
            {
                if (stop==Stop.GhostFlag)
                {
                    Sign(8,14,name);
                    Sign(11,14,name);
                }
                if (!clue && stop==Stop.Angler && (!shore.AskedRoe || shore.WonTrawl)) Sign(0,2,"Fishing cove");
                if (stop==Stop.Rigger) Sign(0,4,"Rigger");
                continue;
            }
            string? errand = stop switch
            {
                Stop.Vista when shore.Lantern && !shore.Released => "Overlook",
                Stop.Inn when InnErrand(shore)!=null => shore.RoundWaiting ? "Rigger’s round" : "Inn",
                _ => null
            };
            Label(errand ?? name,at.X,at.Y,18,errand!=null || stop==Stop.Runner ? Brass : SeaGlass,bold,158,true);
        }
    }
}

public static partial class SalvageArt
{
    public static Vector3 KiteWing(int side) => new(1.42f*side,1.31f,.72f);
    public static Vector3 KiteRotation(float heading, float time, bool still) =>
        new(.04f, -heading, still ? 0 : .085f*Mathf.Sin(time*2.4f));

    public static Node3D Gondola()
    {
        var b = new ActorGeometry();
        for (int i=-4;i<=4;i++)
            b.RoundBox(new(0,-.065f,i*.158f),new(1.53f,.13f,.153f),.018f,i%2==0 ? Oak : Straw);
        foreach (int sign in new[]{-1,1})
        {
            float x = sign*.67f;
            b.RoundBox(new(x,.172f,0),new(.135f,.34f,1.5f),.026f,Red);
            b.RoundBox(new(x,.36f,0),new(.156f,.064f,1.53f),.013f,Gold);
            var axle = new Vector3(x,2.14f,0);
            b.Tube([new(x,.31f,-.61f),axle,new(x,.31f,.61f)],.038f,Timber);
            b.Tube([axle-Vector3.Right*.081f,axle+Vector3.Right*.081f],.153f,Brass,12);
            b.Sphere(new(x,.56f,0),new(.12f,.178f,.12f),Light);
        }
        return Model(b,"Gondola");
    }

    public static Node3D Cargo()
    {
        var b = new ActorGeometry();
        b.RoundBox(new(0,.21f,0),new(.69f,.38f,.49f),.04f,Timber);
        b.RoundBox(new(0,.391f,0),new(.72f,.13f,.52f),.035f,Oak);
        foreach (int side in new[]{-1,1})
            b.RoundBox(new(side*.235f,.247f,0),new(.067f,.47f,.55f),.026f,Brass);
        b.RoundBox(new(0,.31f,.27f),new(.123f,.18f,.067f),.02f,Gold);
        return Model(b,"Cargo");
    }

    public static Node3D Chimes()
    {
        var b = new ActorGeometry();
        foreach (int side in new[]{-1,1})
            b.Tube([new(side*.415f,0,0),new(side*.415f,.82f,0)],.048f,Timber);
        b.Tube([new(-.51f,.8f,0),new(.51f,.8f,0)],.053f,Red);
        for (int i=-1;i<=1;i++)
        {
            float x=i*.26f, y=.31f+i*.075f;
            b.Tube([new(x,.8f,0),new(x,y+.19f,0)],.016f,Ivory);
            b.Tube([new(x,y,0),new(x,y+.075f,0),new(x,y+.215f,0)],[.124f,.085f,.055f],Gold);
            b.Sphere(new(x,y-.025f,0),new(.042f,.049f,.042f),Jade);
        }
        return Model(b,"Chimes");
    }

    public static bool Resident(Stop stop) => stop is Stop.Cook or Stop.Inn or Stop.Rigger or Stop.Post or Stop.Weaver
        or Stop.Sal or Stop.Keeper or Stop.Tea or Stop.Roe or Stop.Diver or Stop.Hunter;

    public static Node3D Local(Stop stop)
    {
        var b = new ActorGeometry();
        if (stop is Stop.Shell or Stop.Conch or Stop.Pearl)
        {
            for (int i=-5;i<=5;i++)
            {
                float a=i*.24f;
                var tip = new Vector3(.38f*Mathf.Sin(a),.13f+.31f*Mathf.Cos(a),-.21f*Mathf.Cos(a));
                b.Tube([new(0,.07f,.14f),tip],[.021f,.057f],i%2==0 ? Ivory : Straw,7);
            }
            b.Sphere(new(0,.189f,.025f),Vector3.One*.096f,Ivory);
        }
        else if (stop==Stop.Silk)
        {
            b.RoundBox(new(0,.18f,0),new(.73f,.36f,.49f),.045f,Timber);
            for (int i=-1;i<=1;i++)
            {
                float y = i==0 ? .61f : .45f;
                b.Tube([new(-.33f,y,i*.133f),new(.33f,y,i*.133f)],.119f,i==0 ? Ivory : Jade,10);
                foreach (float x in new[]{-.23f,.19f})
                    b.Tube([new(x,y,i*.133f),new(x+.043f,y,i*.133f)],.123f,Gold,10);
            }
        }
        else if (Resident(stop))
        {
            var (coat,hair) = stop switch
            {
                Stop.Roe => (new Color("117c92"),Ivory),
                Stop.Cook => (Red,Timber),
                Stop.Inn => (new Color("823049"),Straw),
                Stop.Sal => (Ink,Ivory),
                Stop.Weaver => (new Color("78375c"),Ink),
                Stop.Tea => (new Color("738534"),Straw),
                Stop.Keeper => (Jade,Ink),
                Stop.Post => (new Color("305899"),Brass),
                Stop.Diver => (Jade,Timber),
                Stop.Hunter => (new Color("673451"),Ivory),
                _ => (Gold,Timber)
            };
            Traveler(b,Vector3.Zero,1,TravelerKind.Local,coat,hair);
            var sleeve = new ActorGeometry();
            Vector3 elbow = new(.138f,.016f,-.035f), hand = new(.19f,.209f,-.122f);
            sleeve.Tube([Vector3.Zero,elbow,hand],[.074f,.059f,.046f],coat);
            sleeve.Tube([elbow.Lerp(hand,.64f),elbow.Lerp(hand,.89f)],.062f,Ivory);
            sleeve.Sphere(hand,Vector3.One*.061f,Skin);
            if (stop==Stop.Roe)
            {
                b.Sphere(new(0,.71f,0),new(.29f,.057f,.26f),Gold);
                b.Sphere(new(0,.78f,0),new(.193f,.111f,.174f),Gold);
                b.Sphere(new(0,.731f,0),new(.197f,.049f,.178f),Red);
                sleeve.Tube([hand,hand+Vector3.Down*.41f],.018f,Timber);
                for (int i=0;i<3;i++)
                    sleeve.Sphere(hand+Vector3.Down*(.087f+.126f*i),Vector3.One*.071f,i==1 ? Ivory : Red);
            }
            else if (stop==Stop.Weaver)
            {
                b.Sphere(new(0,.69f,0),new(.229f,.127f,.218f),Jade);
                b.Sphere(new(.14f,.79f,.109f),Vector3.One*.128f,Jade);
                b.Tube([new(-.21f,.26f,-.16f),new(-.31f,.67f,-.12f)],.078f,Ivory);
                b.Tube([new(-.25f,.42f,-.144f),new(-.27f,.5f,-.136f)],.083f,Gold);
            }
            else if (stop==Stop.Cook)
            {
                for (int i=-1;i<=1;i++) b.Sphere(new(i*.105f,.731f,0),new(.119f,.12f,.137f),Ivory);
                b.RoundBox(new(0,.276f,-.139f),new(.218f,.199f,.023f),.01f,Ivory);
            }
            else if (stop==Stop.Inn)
            {
                b.Sphere(new(0,.68f,.02f),new(.226f,.11f,.214f),Jade);
                b.Sphere(new(-.155f,.722f,-.11f),new(.076f,.073f,.061f),Gold);
                b.RoundBox(new(0,.281f,-.14f),new(.246f,.21f,.035f),.012f,Straw);
                var mug = hand+new Vector3(.075f,0,-.035f);
                sleeve.Tube([mug-Vector3.Up*.091f,mug+Vector3.Up*.098f],.102f,Oak,10);
                foreach (float h in new[]{-.078f,.059f})
                    sleeve.Tube([mug+Vector3.Up*h,mug+Vector3.Up*(h+.024f)],.108f,Gold,10);
                sleeve.Sphere(mug+Vector3.Up*.109f,new(.109f,.053f,.109f),Ivory);
            }
            else if (stop==Stop.Sal)
            {
                b.Sphere(new(0,.68f,0),new(.29f,.048f,.24f),Ink);
                b.Sphere(new(0,.748f,0),new(.184f,.104f,.16f),Ink);
                b.Sphere(new(0,.719f,-.158f),new(.064f,.066f,.031f),Gold);
                b.Sphere(new(0,.44f,-.131f),new(.17f,.144f,.109f),Ivory);
            }
            else if (stop==Stop.Keeper)
            {
                b.Sphere(new(0,.675f,0),new(.22f,.144f,.213f),Red);
                b.Tube([new(-.225f,.311f,0),new(-.225f,.55f,0)],[.083f,.054f],Brass,8);
                b.Sphere(new(-.225f,.534f,0),new(.071f,.117f,.071f),Light);
            }
            else if (stop==Stop.Tea)
            {
                b.Sphere(new(0,.71f,0),new(.265f,.061f,.241f),Jade);
                b.Sphere(new(0,.76f,0),new(.165f,.086f,.155f),Straw);
                sleeve.Tube([hand,hand+Vector3.Up*.106f],[.063f,.079f],Ivory,8);
            }
            else if (stop==Stop.Diver)
            {
                b.Sphere(new(0,.574f,0),Vector3.One*.226f,Brass);
                b.Sphere(new(0,.574f,-.16f),new(.172f,.155f,.085f),Jade);
                for (int i=-1;i<=1;i++) b.Tube([new(i*.073f,.46f,-.235f),new(i*.073f,.69f,-.235f)],.014f,Gold);
            }
            else if (stop==Stop.Hunter)
            {
                sleeve.Tube([hand-Vector3.Up*.56f,hand+Vector3.Up*.36f],.026f,Timber);
                sleeve.Crystal(hand+Vector3.Up*.4f,new(.086f,.17f,.082f),Ivory);
                b.Sphere(new(0,.655f,0),new(.18f,.096f,.18f),Red);
            }
            else if (stop==Stop.Post)
            {
                b.Sphere(new(0,.627f,0),new(.28f,.06f,.25f),Gold);
                b.Sphere(new(0,.682f,0),new(.171f,.11f,.16f),Straw);
                b.RoundBox(new(.153f,.234f,0),new(.135f,.2f,.23f),.02f,Red);
            }
            else
            {
                b.Sphere(new(0,.657f,0),new(.204f,.116f,.2f),Red);
                b.Sphere(new(-.19f,.63f,.092f),new(.091f,.058f,.072f),Red);
                b.Tube([new(-.184f,.258f,-.115f),new(-.257f,.544f,-.202f)],.037f,Oak,6);
                b.RoundBox(new(-.257f,.544f,-.202f),new(.24f,.125f,.134f),.025f,Timber);
            }
            var local = Model(b,stop.ToString());
            var arm = Model(sleeve,"Sleeve");
            arm.Position = new(.106f,.382f,0);
            local.AddChild(arm);
            return local;
        }
        else if (stop==Stop.Runner)
        {
            b.RoundBox(new(0,.006f,0),new(.83f,.095f,.68f),.042f,Oak);
            b.Tube([new(-.13f,1.37f,0),new(.13f,1.37f,0)],.114f,Brass,10);
            foreach (int side in new[]{-1,1})
            {
                b.Tube([new(.38f*side,0,.24f),new(.104f*side,1.33f,0),new(.38f*side,0,-.24f)],.026f,Straw);
                b.RoundBox(new(0,.103f,side*.279f),new(.81f,.13f,.073f),.025f,Red);
            }
        }
        else if (stop==Stop.Letter)
        {
            b.RoundBox(new(0,.36f,0),new(.52f,.31f,.08f),.024f,Ivory);
            b.Tube([new(-.25f,.498f,.044f),new(0,.33f,.044f),new(.25f,.498f,.044f)],.012f,Straw);
            b.Sphere(new(0,.34f,.062f),new(.064f,.064f,.024f),Red);
        }
        else if (stop==Stop.Market)
        {
            foreach(int sign in new[]{-1,1})
                b.Tube([new(sign*.49f,-.32f,0),new(sign*.49f,1.28f,0)],.046f,Timber);
            b.RoundBox(new(0,.35f,0),new(1.16f,.15f,.56f),.035f,Oak);
            b.RoundBox(new(0,1.74f,-.17f),new(1.02f,.76f,.11f),.036f,Brass);
            b.RoundBox(new(0,1.74f,-.11f),new(.93f,.66f,.04f),.019f,Ink);
            b.Sphere(new(.07f,1.74f,-.07f),new(.267f,.162f,.028f),Ivory);
            b.Sphere(new(.207f,1.79f,-.04f),new(.038f,.04f,.014f),Ink);
            b.Tube([new(-.35f,1.9f,-.07f),new(-.17f,1.74f,-.07f),new(-.35f,1.58f,-.07f)],.046f,Ivory);
            foreach(int side in new[]{-1,1})
            {
                b.Sphere(new(.28f*side,.47f,.12f),new(.164f,.106f,.14f),Ivory);
                b.Sphere(new(.28f*side,.54f,.12f),new(.14f,.066f,.12f),Gold);
            }
            for(int i=-3;i<=3;i++)
            {
                var c=i%2==0 ? Ivory : Red;
                b.RoundBox(new(i*.18f,1.32f,0),new(.184f,.11f,.78f),.025f,c);
                b.Sphere(new(i*.18f,1.27f,.37f),new(.093f,.12f,.045f),c);
            }
        }
        else if (stop==Stop.Bottle)
        {
            b.Tube([new(0,0,0),new(0,.39f,0),new(0,.52f,0),new(0,.68f,0)],[.16f,.18f,.074f,.074f],Jade,10);
            b.Tube([new(0,.64f,0),new(0,.71f,0)],.097f,Gold);
            b.Tube([new(0,.7f,0),new(0,.79f,0)],.066f,Oak);
            b.Tube([new(0,.14f,0),new(0,.33f,0)],.184f,Ivory,10);
            b.Sphere(new(0,.23f,.18f),new(.08f,.08f,.034f),Red);
            b.Tube([new(-.09f,.37f,.15f),new(-.06f,.47f,.101f)],.018f,Light);
        }
        else if (stop==Stop.GhostFlag)
        {
            GhostFlag(b,new(0,1.41f,0),false);
            b.Tube([Vector3.Zero,new(0,1.85f,0)],.038f,Timber);
            b.Sphere(new(0,1.85f,0),Vector3.One*.084f,Gold);
        }
        else if (stop is Stop.WestRope or Stop.EastRope)
        {
            float x = stop==Stop.WestRope ? 1.33f : -2.02f;
            var knot = new Vector3(0,.61f,0);
            b.Tube([Vector3.Zero,knot+Vector3.Up*.216f],.134f,Timber);
            b.Tube([knot,knot+new Vector3(x*.52f,.55f,-1.26f),new(x,2.62f,-2.08f)],.041f,Ivory);
            for (int i=0;i<4;i++)
                b.Tube([knot-Vector3.Up*i*.089f,knot-Vector3.Up*(i*.089f+.081f)],.191f,i==1 ? Ivory : Red);
            b.Sphere(knot+Vector3.Up*.22f,Vector3.One*.157f,Gold);
        }
        else if (stop==Stop.Corks)
        {
            b.RoundBox(new(0,.166f,0),new(.86f,.33f,.53f),.047f,Jade);
            for (int i=-1;i<=1;i++)
                b.Sphere(new(i*.257f,.394f+.071f*Mathf.Cos(i*2),0),new(.144f,.221f,.144f),new("ffc43f65"));
            b.Sphere(new(0,.746f,0),Vector3.One*.084f,Light);
        }
        else if (stop==Stop.Net)
        {
            for (int i=-2;i<=2;i++)
            {
                float x=i*.19f;
                float h=.56f-.04f*i*i;
                b.Tube([new(x,0,.42f),new(x,h,.24f),new(x,h,-.24f),new(x,0,-.42f)],.016f,Oak);
                b.Tube([new(.47f,0,x),new(.24f,h,x),new(-.24f,h,x),new(-.47f,0,x)],.016f,Oak);
                b.Sphere(new(x,.053f,.42f),Vector3.One*.064f,i%2==0 ? Red : Ivory);
            }
        }
        else if (stop==Stop.Hoard)
        {
            b.Tube([new(0,-.19f,0),new(0,1.18f,0)],.034f,Timber);
            b.Sphere(new(0,1.18f,0),Vector3.One*.066f,Gold);
            for(int i=0;i<8;i++)
            {
                float x = .04f+i*.08f;
                float y = .88f+.055f*Mathf.Sin(i*.84f);
                b.RoundBox(new(x,y,.04f*Mathf.Sin(i)),new(.092f,.38f-i*.038f,.06f),.018f,Red);
            }
            for(int i=-1;i<=1;i+=2)
                b.Tube([new(.115f,.85f+i*.08f,.09f),new(.275f,.85f-i*.08f,.09f)],.023f,Ivory);
        }
        else if (stop==Stop.Honey)
        {
            b.Sphere(new(0,.192f,0),new(.205f,.221f,.205f),Oak);
            b.Sphere(new(0,.351f,0),new(.184f,.086f,.184f),Gold);
            b.Tube([new(.044f,.38f,0),new(.218f,.67f,0)],.027f,Timber);
            b.Sphere(new(.208f,.622f,0),new(.078f,.093f,.078f),Gold);
        }
        else if (stop==Stop.Canvas)
        {
            for (int i=0;i<3;i++)
            {
                var p = new Vector3(0,i*.104f+.105f,0);
                b.RoundBox(p,new(.59f,.121f,.39f),.034f,i==1 ? Red : Ivory);
                foreach (int sign in new[]{-1,1})
                    b.RoundBox(p+Vector3.Right*sign*.163f,new(.053f,.13f,.406f),.012f,Oak);
            }
        }
        else if (stop==Stop.Kite)
        {
            var nose = new Vector3(0,1.61f,-.54f);
            var tail = new Vector3(0,1.38f,.74f);
            var grip = new Vector3(.168f,.455f,-.15f);
            b.Tube([grip,new(-grip.X,grip.Y,grip.Z)],.014f,Gold);
            foreach (int side in new[]{-1,1})
            {
                var wing = KiteWing(side);
                var seam = nose.Lerp(wing,.69f)+Vector3.Up*.09f;
                b.Polygon([nose,seam,tail],side==1 ? Red : Jade,Vector3.Up);
                b.Polygon([tail,seam,wing],Ivory,Vector3.Up);
                b.Tube([wing,nose,tail],.024f,Oak);
                b.Tube([wing,new(grip.X*side,grip.Y,grip.Z),nose],.011f,Timber);
                b.Tube([wing,wing+new Vector3(0,-.18f,.42f),wing+new Vector3(.18f*side,-.12f,.9f)],.034f,Red);
            }
        }
        else if (stop is Stop.Lookout or Stop.Vista)
        {
            for (int i=-1;i<=1;i++) b.Tube([new(i*.24f,0,i==0?.22f:-.13f),new(0,.61f,0)],.034f,Timber);
            b.Tube([new(0,.524f,-.24f),new(0,.68f,.33f)],[.056f,.135f],Brass);
            b.Tube([new(0,.68f,.33f),new(0,.69f,.361f)],.14f,Gold);
            b.Sphere(new(0,.70f,.37f),new(.109f,.109f,.048f),Jade);
        }
        else if (stop==Stop.Angler)
        {
            b.Tube([new(0,0,0),new(.07f,1.15f,.34f)],.027f,Timber);
            b.Tube([new(.07f,1.15f,.34f),new(.07f,.47f,.34f)],.007f,Ivory);
            b.Sphere(new(.07f,.47f,.34f),new(.061f,.095f,.061f),Red);
        }
        else foreach (int i in new[]{-1,1})
            b.Tube([new(.22f*i,.027f,-.22f),new(-.22f*i,.027f,.22f)],.039f,Red,5);
        return Model(b,stop.ToString());
    }
}
