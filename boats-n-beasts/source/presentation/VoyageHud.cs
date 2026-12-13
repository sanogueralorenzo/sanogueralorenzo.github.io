using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    bool OutOfRange => outOfRangeTime >= 4;
    static string FigDelivery(Shore shore) => shore.HasCatch ? "Bring the letter and trout to Fig’s striped stall by the pier." :
        "Bring the letter to Fig’s striped stall by the pier.";
    const string CodDelivery = "Bring the cod to Dot at the pier or her stall above the lift.";

    public override void _Draw()
    {
        seaMarkers.Clear();
        if (Playing) DrawVoyage();
        if (!Playing) DrawMenu();
        if (log.Unsaved)
        {
            Frame(new(1100,21,320,84),Dark,Danger,12);
            Label("Progress not saved",1260,47,20,Danger,bold,300);
            Label("Retrying automatically",1260,78,17,Paper,bold,300);
        }
    }
    string Port => run.Stage switch { 0 => "Blossom Key", 1 => run.Risky ? "Red Wreck" : "Lantern Village", _ => "Crown Reef" };
    string Use => Pad ? "A" : "E";
    string Dash => Pad ? "B" : "Space";
    string Strike => Pad ? "X" : "F";
    string Steer(V2 direction) => direction==default ? Pad ? "Stick" : "WASD" :
        (int)MathF.Round(MathF.Atan2(direction.Y,direction.X)*4/MathF.PI) switch
        {
            -3 => Pad ? "Up-left" : "W+A",
            -2 => Pad ? "Up" : "W",
            -1 => Pad ? "Up-right" : "W+D",
            0 => Pad ? "Right" : "D",
            1 => Pad ? "Down-right" : "S+D",
            2 => Pad ? "Down" : "S",
            3 => Pad ? "Down-left" : "S+A",
            _ => Pad ? "Left" : "A"
        };
    void GlassControls(string left,string right)
    {
        Frame(new(465,831,249,44),new(Dark,.87f),new(Brass,.53f),11);
        Label(left,589,853,19,Paper,bold,231,true);
        bool hover = !Pad && run.Beach is { LookingBack:true } && OverGlass(GetLocalMousePosition());
        Frame(SpyglassPanel,hover ? Ink : new(Dark,.87f),hover ? Paper : new(Brass,.53f),11);
        Label(right,850,853,19,Paper,bold,231,true);
    }

    string Goal()
    {
        if (run.Choosing) return "Sail to a marker to choose";
        if (run.Mode == VoyageMode.Landing) return Port;
        if (run.Mode == VoyageMode.Returning) return "Casting off";
        if (run.Beach is { } shore)
        {
            if (shore.Fishing) return shore.Bite ? "Reel now!" : "Wait for a bite";
            if (shore.Kettle>0) return $"[ {Dash} ]   Dodge on double arrows";
            if (shore.LookingBack) return $"[ {Use} ]   Step away";
            if (shore.Sliding) return "Sliding to the rigger";
            if (shore.Flying) return shore.ToPort ? "Gliding to the pier" : shore.Chorus ? "Following Mara’s song" : "Gliding to the cove";
            if (shore.Riding) return "Riding the lantern lift";
            if (shore.Searching && shore.Secret==Secret.Relay)
            {
                string leg = shore.Climbing ? Pad ? "Stick down to descend" : "[ S ]   Descend" : $"Lantern run   ·   {shore.Recovered}/3";
                return $"{leg}   ·   {Mathf.CeilToInt(Shore.RelayTime-shore.SearchTime)}s";
            }
            if (shore.Ladder is { From:2, To:3 } && CacheKnown(shore))
                return Pad ? $"Up   {CacheName(shore)}   ·   Down   Cove" : $"[ W ]   {CacheName(shore)}   ·   [ S ]   Cove";
            if (shore.Ladder is { From:16 }) return Pad ? "Up-left   Trawl   ·   Down-right   Cove" : "W + A   Trawl   ·   S + D   Cove";
            if (shore.Climbing && shore.DeliveryStop==Stop.Silk) return Pad ? "Stick up to the red sails" : "[ W ]   Climb to the red sails";
            if (shore.Climbing && shore.DeliveryStop==Stop.Weaver) return Pad ? "Stick down to reach Lark" : "[ S ]   Descend to Lark";
            if (shore.Climbing && shore.GuideToFlag) return Pad ? "Up-right to the ghost flag" : "[ W + D ]   Climb to the ghost flag";
            if (shore.Climbing && shore.GuideToArticles)
            {
                string goal = shore.Charter ? "the crew" : "the articles";
                return Pad ? $"Down-left to {goal}" : $"[ A + S ]   Descend to {goal}";
            }
            if (shore.Secret==Secret.Chimes && shore.Ladder is { From:14 })
                return Pad ? "Up-left   Overlook   ·   Down-right   Beacon" : "W + A   Overlook   ·   S + D   Beacon";
            if (shore.Climbing) return Pad ? "Stick up or down to climb" : "W / S   ·   Climb or descend";
            if (shore.Searching)
            {
                string task = shore.Secret switch
                {
                    Secret.Salvage => $"[ {Strike} ]   Cut the knots",
                    _ => $"{(Pad ? "[ A ]" : "[ E ] or click")}   ·   {(shore.OnBeat ? "Ring now" : "Ring on gold")}"
                };
                return $"{task}   ·   {shore.Recovered}/3";
            }
            if (shore.DeliveryStop==Stop.Silk && shore.Nearby is Stop.None or Stop.Weaver) return "Find the silk under the red sails";
            if (shore.Nearby != Stop.None)
                return $"[ {Use} ]   {PortAction(shore)}";
            if (shore.DeliveryStop is Stop.WestRope or Stop.EastRope) return shore.CutRope==Stop.None ? "Free Roe’s trawl   ·   Optional" : "Cut the last rope";
            if (shore.GuideToFlag) return "Ghost flag   ·   Optional";
            if (shore.GuideToArticles) return shore.Charter ? "Return to the crew" : "Find the ship’s articles";
            if (shore.Candidate==Stop.Diver) return "Meet Minnow at the tide pools";
            if (shore.Candidate==Stop.Hunter) return "Meet Pike on the ridge";
            if (shore.ChoosingCrew) return "Choose a deckhand";
            if (shore.DeliveryStop==Stop.Vista) return shore.Lantern ? "Climb to Sal’s overlook" : "Ship view at the overlook";
            if (shore.Secret==Secret.Chimes && shore.Elevation>shore.Map.Peak)
                return "Descend to the beacon trail";
            if (shore.DeliveryStop==Stop.Weaver) return "Bring the silk to Lark";
            if (shore.DeliveryStop==Stop.Letter) return "Find Fig’s letter at the shrine";
            if (shore.DeliveryStop==Stop.Kite) return "Kite to the fishing cove";
            if (shore.DeliveryStop==Stop.Canvas) return "Sailcloth at the loft";
            if (shore.DeliveryStop==Stop.Market) return "Bring the cod to Dot’s stall";
            if (shore.DeliveryStop==Stop.Cook && shore.Delivering && shore.HasCatch) return "Bring Fig the letter and trout";
            if (shore.DeliveryStop==Stop.Cook) return shore.Delivering ? "Deliver Pip’s letter to Fig" : $"Bring the {Fish} to {Cook}";
            if (shore.GuideToLine) return "Return via the cargo line";
            if (run.LitHere && run.AtBell && shore.Sailcloth) return $"[ {Use} ]   Glide to the pier";
            if (shore.GuideToLoft && shore.Elevation>=shore.Map.Areas[12].Height)
                return "Glide from the sailmaker’s loft";
            if (run.LitHere) return run.AtPier ? $"[ {Use} ]   Board ship" : "Return to the pier";
            if (run.AtBell) return run.Stage==2 ? $"[ {Use} ]   Answer Mara" : $"[ {Use} ]   Light the beacon";
            return shore.Objective;
        }
        if (run.Lanterns.Count > 0) return $"Collect Pip’s lanterns   ·   {3-run.Lanterns.Count}/3";
        if (run.Ambush && run.Cover < 1) return "Sail around Pip inside the ring";
        if (run.Ambush) return run.Weapon == (int)WeaponKind.Mine ? "Pip covered   ·   Circle tight" : "Pip covered   ·   Clear the ambush";
        if (run.SignalPoint.HasValue) return "Answer Pip’s distress call";
        if (run.CanDock) return Pad ? "[ A ]   Go ashore" : "[ E ] or click the pier to land";
        if (run.SeaClear) return "Approach the pier";
        if (run.Boss) return "Drive Vesper ashore";
        if (run.Stage == 2 && run.Wave == run.Waves - 1 && !Battle) return "Find Vesper at the reef";
        if (run.CanAnswer) return (Pad ? "Left stick" : "WASD") + $" to sail   ·   [ {Use} ] Answer Nell";
        if (run.Wave == 0 && destination == run.Dock) return $"Sailing to {Port}";
        if (run.Wave == 0) return run.Stage == 0 ? (Pad ? "Left stick" : "WASD") + "   ·   Follow the gold" : "Cross the channel";
        if (!Battle) return $"Wave {run.Wave} of {run.Waves} cleared";
        return $"Clear the channel   ·   {run.Wave}/{run.Waves}";
    }

    void CharmMark(Keepsake charm, Vector2 p, float r)
    {
        Vector2 At(float x, float y) => p + new Vector2(x,y)*r;
        if (charm == Keepsake.Bell)
        {
            DrawCircle(At(0,-.68f),.22f*r,Brass);
            DrawCircle(At(0,-.68f),.1f*r,Dark);
            DrawCircle(At(0,.53f),.21f*r,Paper);
            DrawCircle(At(0,-.06f),.53f*r,Brass);
            DrawColoredPolygon([At(-.53f,-.1f),At(.53f,-.1f),At(.76f,.44f),At(-.76f,.44f)],Brass);
            DrawColoredPolygon([At(-.16f,-.48f),At(-.31f,.36f),At(-.51f,.36f),At(-.4f,-.17f)],Paper);
            DrawLine(At(-.72f,.34f),At(.72f,.34f),Ink,.11f*r);
            DrawLine(At(-.8f,.48f),At(.8f,.48f),Paper,.18f*r);
        }
        else if (charm == Keepsake.Feather)
        {
            DrawColoredPolygon([At(-.43f,.43f),At(-.52f,-.07f),At(-.18f,-.06f),At(-.39f,-.23f),At(.07f,-.66f),At(.72f,-.88f)],Paper);
            DrawColoredPolygon([At(-.43f,.43f),At(.72f,-.88f),At(.53f,-.2f),At(.23f,-.09f),At(.44f,-.04f),At(.14f,.26f)],SeaGlass);
            DrawLine(At(-.77f,.86f),At(.45f,-.58f),Brass,.11f*r,true);
        }
        else
        {
            Rose(p,r,0);
            if (run.CompassGuard > 0)
                DrawArc(p,r*1.13f,-Mathf.Pi/2,Mathf.Tau*run.CompassGuard/Voyage.RescueDuration-Mathf.Pi/2,64,SeaGlass,3,true);
            else if (run.Rescued)
            {
                DrawCircle(p,r,new(Dark,.58f));
                DrawLine(At(-.72f,.72f),At(.72f,-.72f),Dark,.34f*r,true);
                DrawLine(At(-.72f,.72f),At(.72f,-.72f),Paper,.11f*r,true);
            }
        }
    }

    void TreasureMap()
    {
        Color pen = new("61372d"), wax = new("aa2628"), parchment = new("f7d99f");
        Frame(new(379,764,682,115),Dark,Brass,15);
        Frame(new(384,769,672,105),parchment,new("aa7341"),12);
        Frame(new(390,775,660,93),Colors.Transparent,new("b77e4b"),9);
        void Line(params Vector2[] points) => DrawPolyline(points,pen,3,true);
        for (int i=0;i<32;i++)
        {
            float t = (i+.5f)/32;
            DrawCircle(new(533+374*t,805+20*Mathf.Sin(t*Mathf.Pi*2.5f-1.1f)),2.5f,pen);
        }
        Line(new(466,803),new(466,830),new(518,830),new(518,803));
        Line(new(457,809),new(492,786),new(527,809),new(457,809));
        Line(new(502,792),new(502,784),new(511,784),new(511,798));
        Line(new(487,829),new(487,816),new(498,816),new(498,829));
        Line(new(916,831),new(916,787),new(979,787),new(979,831));
        Line(new(946,789),new(945,823));
        for (int x=918;x<978;x+=30)
            Line(new(x+3,788),new(x,818),new(x+11,825),new(x+24,818),new(x+27,788));
        Line(new(706,833),new(706,797));
        DrawColoredPolygon([new(706,797),new(742,805),new(706,816)],wax);
        DrawLine(new(697,823),new(715,836),wax,5,true);
        DrawLine(new(698,836),new(715,823),wax,5,true);
        Label("Tea house",492,849,18,pen,bold,174);
        Label("Dig at the red flag",720,851,18,wax,bold,215);
        Label("Sailmaker’s loft",947,849,18,pen,bold,190);
    }

    void DrawDialogue()
    {
        if (mapNote)
        {
            Frame(new(379,690,682,95),new(Dark,.93f),Brass,15);
            Label(speaker,720,712,15,Brass,bold,636);
            Label(message,720,741,22,Paper,title,636);
            TreasureMap();
            return;
        }
        string WithControls(string line) => line.Replace("{dash}",Dash).Replace("{strike}",log.Hold ? $"hold {Strike}" : $"tap {Strike}");
        int lift = firstLine.Length > 0 ? 30 : 0;
        Frame(new(365,789-lift,710,88+lift),new(Dark,.93f),new(Brass,.45f),13);
        Label(speaker,720,812-lift,15,Brass,bold,636);
        Label(WithControls(firstLine),720,817,21,Paper,title,664);
        Label(WithControls(message),720,847,21,Paper,title,664);
    }

    V2? escape;
    bool pulseWindow;
    void SeaWarning()
    {
        V2? dodge = run.Mode == VoyageMode.Sailing ? run.DiveEscape(destination) : null;
        if (dodge == V2.Zero && destination.HasValue && run.Invulnerable > 0 &&
            run.Warnings is [{ Shape:CueShape.Lane } lane] && !lane.Contains(run.Position+run.Velocity*run.Invulnerable) &&
            !run.Shots.Any(s => s.Hostile)) dodge = null;
        bool pulse = run.Mode == VoyageMode.Sailing && !dodge.HasValue && run.CanInterrupt;
        if (dodge.HasValue && !escape.HasValue) sound.Cue("brace");
        if (pulse && !pulseWindow) sound.Cue("pulseReady");
        escape = dodge;
        pulseWindow = pulse;
    }

    void HelmSignal(Vector2 hull)
    {
        if (pulseWindow)
        {
            for (int side = 0; side < 2; side++)
                for (int r = 74; r <= 90; r += 16)
                {
                    float mid = side * Mathf.Pi;
                    DrawArc(hull,r,mid-.46f,mid+.46f,20,Dark,10,true);
                    DrawArc(hull,r,mid-.46f,mid+.46f,20,Brass,5,true);
                }
        }
        else if (escape is V2 move && move != default)
        {
            var dir = new Vector2(move.X,move.Y).Normalized();
            var wing = dir.Orthogonal()*17;
            for (int i = 0; i < 2; i++)
            {
                var tip = hull + dir*(91+i*17);
                var back = tip-dir*14;
                Vector2[] arrow = [back-wing,tip,back+wing];
                DrawPolyline(arrow,Dark,12,true);
                DrawPolyline(arrow,Brass,6,true);
            }
        }
    }

    GradientTexture2D? glassShade;
    void DrawSpyglass()
    {
        var center = SpyglassCenter;
        float rim = Canvas.Size.Length()*.25f;
        DrawArc(center,369+rim,0,Mathf.Tau,160,new(Dark,.94f),2*rim);
        glassShade ??= new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = Vector2.One*.5f, FillTo = new(1,.5f),
            Gradient = new Gradient
            {
                Offsets = [.72f,.9f,.985f,1],
                Colors = [new(Dark,0),new(Dark,.09f),new(Dark,.41f),new(Dark,0)]
            }
        };
        DrawTextureRect(glassShade,new(center-Vector2.One*373,Vector2.One*746),false);
        DrawArc(center,376,0,Mathf.Tau,160,Dark,23,true);
        DrawArc(center,376,0,Mathf.Tau,160,new("956034"),16,true);
        DrawArc(center,382,0,Mathf.Tau,160,Brass,4,true);
        DrawArc(center,370,0,Mathf.Tau,160,Brass,3,true);
        DrawArc(center,377,3.43f,5.71f,65,new(Paper,.65f),8,true);
        DrawArc(center,355,3.68f,4.26f,33,new(Paper,.41f),5,true);
        for (int i=0;i<72;i++)
        {
            var axis = Vector2.FromAngle(Mathf.Tau*i/72);
            DrawLine(center+axis*388,center+axis*(i%3==0 ? 403 : 394),new(Brass,.73f),i%3==0 ? 3 : 2,true);
            if (i%9!=0) continue;
            var p = center+axis*376;
            Jewel(p,12,Dark);
            Jewel(p,9,Brass);
            Jewel(p,5,i%18==0 ? SeaGlass : Ink);
        }
    }

    void DrawVoyage()
    {
        var beach = run.Beach;
        if (run.Mode is VoyageMode.Landing or VoyageMode.Returning)
        {
            if (run.Mode == VoyageMode.Landing)
            {
                Label(Port,720,114,45,Paper,title,690,true);
                Divider(720,164,408);
            }
            return;
        }
        if (beach is { LookingBack:true })
        {
            if (beach.Guarded && !ocean.Spyglass)
            {
                Frame(new(487,757,466,47),new(Dark,.87f),new(Brass,.53f),11);
                Label(beach.Clear ? "Sal’s crew will see you home" : "Sal’s crew takes the first hit for you",720,779,23,Paper,title,433);
            }
            if (ocean.Spyglass) DrawSpyglass();
            if (run.Stage==0 || run.Stage==1 && run.GhostFlag && !ocean.Spyglass)
            {
                Frame(new(419,757,602,47),new(Dark,.91f),new(Brass,.53f),11);
                string clue = run.Stage==1 ? "Who’s waving from the water by our ship?" :
                    run.BrineTow>0 ? "At sea, hold boost for Brine’s two-second tow" :
                    Pad ? "A spout by the ship! Take a look through the glass." : "A whale! Click her or the ship for a closer look.";
                Label(clue,720,779,22,Paper,title,580);
            }
            GlassControls(Goal(),$"[ {Strike} ]   {(ocean.Spyglass ? "Lower glass" : "Spyglass")}");
            return;
        }
        if (beach is { Surveying:true } || log.Still && beach is { Flying:true })
        {
            var captain = ocean.Screen(run.Island.Position+beach.Position,(beach.Flying ? .96f : .4f)+beach.Elevation*.01f);
            DrawArc(captain,23,0,Mathf.Tau,48,Dark,7,true);
            DrawArc(captain,23,0,Mathf.Tau,48,Brass,3,true);
        }
        if (beach is { Surveying:true })
        {
            TrailGuide(beach);
            Label(Port,720,51,33,Paper,title,580,true);
            Label(beach switch
            {
                { Delivering:true } => FigDelivery(beach),
                { HasCatch:true, Secret:Secret.Relay } => CodDelivery,
                { HasCatch:true } => $"Bring the {Fish} to {Cook} at the striped stall by the pier.",
                { BeaconLit:true } => "The beacon is lit. Return to your ship at the pier.",
                { Asked:true, Caught:false } => $"Cast a line in the fishing cove. {Cook} needs a {Fish}.",
                { Dug:true, Rigged:false } => $"Take the brass block to the rigger across the {Bank(Stop.Rigger)} bridge.",
                { FoundMap:true, Unearthed:false } => "Dig under Mara’s red flag between the tea house and the loft.",
                { Drank:true, Dug:false } => TackleClue(beach),
                { LetterReturned:true } => "Pip’s bell recharges Pulse faster. Climb to the beacon.",
                { AskedWren:true } => "Find Fig’s letter at the shrine on the far ridge.",
                { Secret:Secret.Chest } => "Turn west at the envelope sign to find Wren’s post.",
                { Secret:Secret.Relay } => LanternErrand(beach),
                { Hired:true } => $"{(beach.Crew==Stop.Diver ? "Minnow" : "Pike")} has signed on. Climb the ratlines to the beacon.",
                { Charter:true } => "Hire Minnow for mines or Pike for a harpoon.",
                { Secret:Secret.Salvage } => "Sign the articles. Hire one hand for the voyage.",
                { Lights:>0 and <3 } => $"Mara’s song   {beach.Lights}/3   ·   Still to find   {MissingNotes(beach)}",
                { Lantern:true, Released:false } => "Float Sal’s lantern at the overlook.",
                { Chorus:true } => "Touch any shell to ride Mara’s song to the beacon trail.",
                _ => "Mara’s song echoes from three peaks east of the pine."
            },720,795,19,Paper,bold,665,true);
            GlassControls($"[ {Use} ]   Lower glass",$"[ {(Pad ? "View" : "M")} ]   Chart");
            return;
        }
        if (beach is { PlayingSlide:true })
        {
            DrawCoinSlide(beach);
            return;
        }
        if (beach is { Fishing:true })
        {
            var pool = ocean.Screen(run.Island.Position+beach.FloatPosition,.08f);
            float x = Mathf.Min(pool.X+238,1230);
            float y = Mathf.Min(pool.Y,797);
            Frame(new(x-164,y-48,328,96),beach.Bite ? Brass : Dark,beach.Bite ? Dark : SeaGlass,16);
            Label(Goal(),x,y-18,24,beach.Bite ? Dark : Paper,bold,292);
            string button = Pad ? "A" : "E or click";
            Label(beach.Bite ? $"Press {button}" : $"Then press {button}",x,y+14,20,beach.Bite ? Dark : SeaGlass,bold,292);
            if (beach.Bite) DrawRect(new(x-142,y+33,284*beach.BiteRemaining,5),Dark);
            Label("Move to cancel",x,y+70,19,Paper,bold,320,true);
            return;
        }
        if (ocean.Impact > 0)
            DrawRect(Canvas,new(Danger,.18f*ocean.Impact),false,48);
        Frame(new(25,25,270,74),new(Dark,.88f),new(Brass,.80f),15);
        CharmMark(run.Charm,new(65,62),25);
        if (run.CompassGuard > 0)
        {
            Frame(new(26,106,268,42),Dark,SeaGlass,11);
            Label($"Protected   ·   {Mathf.CeilToInt(run.CompassGuard)}s",160,127,20,Paper,bold,236);
        }
        Bar(103,44,168,16,run.Health / Voyage.MaxHealth,run.Health < 30 ? Danger : new("e35a52"));
        if (run.Rations>0)
        {
            float mark = 105+164*Voyage.MealThreshold/Voyage.MaxHealth;
            DrawLine(new(mark,44),new(mark,60),Dark,5);
            DrawLine(new(mark,42),new(mark,60),SeaGlass,2);
            for (int i=0;i<run.Rations;i++)
            {
                float x = mark+i*26;
                DrawColoredPolygon([new(x-10,34),new(x+10,34),new(x+5,41),new(x-5,41)],SeaGlass);
                DrawLine(new(x-10,34),new(x+10,34),Paper,3);
                DrawLine(new(x+3,34),new(x+10,28),Brass,3,true);
            }
        }
        Label($"{Math.Ceiling(run.Health)} / 100",144,78,17,Paper,bold,84);
        string purse = log.Silver.ToString();
        float coin = 235 - Mathf.Min(69,bold.GetStringSize(purse,fontSize:log.Large ? 20 : 17).X)*.5f;
        DrawCircle(new(coin,78),8,Mist);
        DrawCircle(new(coin,78),6,Ink);
        Jewel(new(coin,78),3,Paper);
        Label(purse,250,78,17,Paper,bold,69);
        if (haulLife > 0)
        {
            float alpha = Mathf.Min(1,haulLife*4);
            int y = run.CompassGuard>0 ? 176 : 127;
            Frame(new(26,y-21,268,42),new(Dark,.88f*alpha),new(Brass,.8f*alpha),11);
            Label($"Roe’s trawl   ·   +{run.Trawl} silver",160,y,19,new(Brass,alpha),bold,248);
        }
        if (healLife > 0)
        {
            float alpha = Mathf.Min(1,healLife * 4);
            int extra = meal.Length==0 ? 0 : 15;
            Frame(new(305,40-extra,184,44+2*extra),new(Dark,.88f*alpha),new(SeaGlass,.72f*alpha),10);
            Label(meal,397,48,18,new(Paper,alpha),bold,166);
            Label(recovery,397,62+extra,21,new(SeaGlass,alpha),bold,166);
        }
        var boss = beach?.Crown ?? run.Enemies.Find(e => e.Kind == EnemyKind.Vesper);
        bool overNell = run.CanAnswer && !Pad && ocean.OverNell(GetViewport().GetMousePosition());
        bool activeOrder = run.CanAnswer || run.CanDock || run.CanInteractAshore || beach is { Kettle:>0 };
        bool hover = overNell || !Pad && activeOrder && OrderPanel.HasPoint(GetLocalMousePosition());
        Frame(OrderPanel,hover ? Ink : new(Dark,.86f),hover ? Paper : new(Brass,.65f),14);
        Label(overNell ? "Click to answer Nell" : Goal(),720,53,22,beach is { Silenced:true } ? SeaGlass : activeOrder ? Brass : Paper,bold,377);
        if (boss is { Health: > 0 })
        {
            bool hidden = beach != null && (beach.Buried || boss.Emerging);
            Bar(535,79,370,10,boss.Health/boss.MaxHealth,hidden ? new("788397") : Danger);
            if (beach!=null)
            {
                void Verse(float threshold)
                {
                    float x = 537+366*threshold;
                    DrawRect(new(x-2,79,4,10),Dark);
                    DrawRect(new(x-1,77,2,6),Brass);
                }
                Verse(Shore.SecondVerse);
                Verse(Shore.LastVerse);
                if (beach.Silenced)
                {
                    float left = boss.AttackClock / Shore.SilenceDuration;
                    Bar(564,20,312,10,left,SeaGlass);
                    Jewel(new(566+308*left,25),7,Paper);
                }
            }
        }
        else for (int i=0;i<3;i++)
        {
            float x = 692+i*28;
            Jewel(new(x,85),9,Dark);
            Jewel(new(x,85),6,i < run.Lit ? Brass : i == run.Stage ? SeaGlass : new("54777c"));
        }
        Label(run.Choosing ? "The Fork" : Port,1263,54,25,Paper,title,254,true);
        Label($"LIGHT   {run.Stage+1}   /   3",1263,84,15,Brass,bold,254,true);
        if (beach == null)
        {
            if (run.Ambush && run.Cover < 1) Bar(602,105,236,12,run.Cover,SeaGlass);
            if (run.Choosing)
            {
                Marker(Itinerary.Village,"Lantern Village   ·   Wind oil",SeaGlass,detail:"Fewer foes  ·  More healing");
                Marker(Itinerary.Wreck,"Red Wreck   ·   Hire crew",Brass,detail:"More foes  ·  Extra silver");
            }
            else if (run.PipTarget is { } next && (!run.Ambush || !run.BesidePip && run.Cover < 1))
                Marker(next,next!=run.SignalPoint ? "Channel" : run.Stage == 1 ? "Lantern" : "Pip",SeaGlass,run.SignalPoint);
            else if (run.Stage==0 && !run.SeaClear && !run.World.Depletion.ContainsKey(StartingArea.Salvage.Id) &&
                (run.InPort || V2.DistanceSquared(run.Position,StartingArea.Salvage.Position)<300*300))
                Marker(StartingArea.Salvage.Position,run.PulseCooldown>0 ? "+2 silver  ·  Recharge" : "+2 silver",SeaGlass);
            else if (Battle && !run.Ambush && !Guardian && !run.InPort) Marker(run.ChannelMarker,"",Brass,run.Dock);
            else if (!run.InPort && !Battle && !run.Ambush) Marker(run.ChannelMarker,run.ChannelMarker!=run.Dock ? "Channel" : run.SeaClear ? "Pier" : "Bell",Brass,run.Dock);
            if (run.Stage==0 && run.Notes==2 && !run.InPort)
                for (int i=0;i<StartingArea.Chimes.Length;i++)
                {
                    if (!run.ChimeActive(i)) continue;
                    var note = StartingArea.Chimes[i];
                    if (ocean.Screen(note,.35f).X<18) Marker(note,"Last note",SeaGlass);
                }
        }
        else if (run.Mode == VoyageMode.Ashore)
        {
            if (beach.Signal.HasValue) Bar(602,105,236,12,beach.SignalProgress,run.Risky ? Brass : SeaGlass);
            if (beach.Seeking) Marker(run.Island.Position+beach.Relic,"Chart scrap",Brass);
            else if (beach.Clear && !run.LitHere && beach.Position.Length() <= beach.Map.Areas[5].Radius)
            {
                if (!run.AtBell) Marker(run.Island.Position+Shore.Beacon,"Beacon",Brass);
            }
            else if (beach.Exploring) TrailGuide(beach);
            if (counterLife > 0) Label("PERFECT COUNTER",720,182,22,SeaGlass,bold,320,true);
        }
        var enemies = beach?.Enemies ?? run.Enemies;
        Span<Vector2> meters = stackalloc Vector2[enemies.Count];
        int used = 0;
        var hull = beach == null ? ocean.Screen(run.Position) : default;
        float mast = beach == null ? ocean.Screen(run.Position,ActorArt3D.BoatHudHeight).Y : 0;
        foreach(var e in enemies)
        {
            if (e.Emerging || e.Health >= e.MaxHealth || e.Kind == EnemyKind.Vesper) continue;
            var p = ocean.Screen(e.Position + (beach == null ? V2.Zero : run.Island.Position),(beach == null ? 1.01f : beach.Map.Peak*.01f+1.28f) + (e.Kind == EnemyKind.Cantor ? .34f : 0));
            if (beach == null)
            {
                float clearance = e.Kind switch { EnemyKind.Knell => 82, EnemyKind.Cantor => 61, _ => 52 };
                p.Y = Mathf.Min(p.Y,ocean.Screen(e.Position).Y-clearance);
                float near = Mathf.SmoothStep(112,62,Mathf.Abs(p.X-hull.X))*Mathf.SmoothStep(82,14,p.Y-hull.Y);
                p.Y = Mathf.Lerp(p.Y,Mathf.Min(p.Y,mast-17),near);
            }
            if (p.Y >= 775) continue;
            for (int i=0;i<used;i++)
                if (Mathf.Abs(meters[i].X-p.X)<46 && Mathf.Abs(meters[i].Y-p.Y)<12)
                {
                    p.Y = meters[i].Y-12;
                    i = -1;
                }
            if (p.Y <= 104) continue;
            meters[used++] = p;
            Bar(p.X-21,p.Y,42,7,e.Health/e.MaxHealth,Danger);
        }
        if (beach is { Flying:true } or { Climbing:true } or { Riding:true }) return;
        if (beach is { Searching:true, Secret:Secret.Chimes })
        {
            Label("Move away to cancel",720,177,19,Paper,bold,360,true);
            if (messageLife > 0) DrawDialogue();
            return;
        }
        if (beach == null) HelmSignal(hull);
        float wait = beach?.CounterIn ?? float.PositiveInfinity;
        bool clearing = beach==null && (run.IsBoosting || run.BoostExhausted) &&
            run.Warnings.Any(c => c.Owner.Kind==EnemyKind.Vesper && c.Shape==CueShape.Ring && c.Contains(run.Position));
        bool evade = clearing || escape.HasValue || wait<=Shore.BraceLead;
        string mobile = beach != null ? (evade ? "Dodge now" : "Dodge") : run.Tailwind ? "Wind boost" : "Boost";
        string movement = clearing ? "Keep steering out" : escape.HasValue && run.Warnings.Any(c => c.Owner.Kind == EnemyKind.Vesper && c.Shape == CueShape.Fan)
            ? $"Hold [ {Steer(escape.Value)} + {Dash} ]" : escape.HasValue ? $"[ {Steer(escape.Value)} + {Dash} ]   Dodge" :
            beach == null && (run.BoostExhausted || BoostHeld && !boostArmed && !mouseBoost) ? "Release to boost again" :
            beach == null && !run.CanBoost ? "Boost recharging" :
            beach == null && run.BrineTow==Voyage.TowDuration ? $"Hold [ {Dash} ]   Free boost" :
            beach == null && run.BrineTow>0 ? $"[ {Dash} ]   {Mathf.Max(.1f,run.BrineTow):0.0}s free" : $"[ {Dash} ]   {mobile}";
        bool overBoost = !Pad && BoostPanel.HasPoint(GetLocalMousePosition());
        Frame(BoostPanel,evade ? Brass : overBoost ? Ink : new(Dark,.87f),overBoost ? Paper : new(Brass,.5f),13);
        Label(movement,186,819,20,evade ? Dark : Paper,bold,282);
        Bar(54,844,264,10,beach == null ? run.Boost/100 : 1 - beach.DashCooldown/beach.DodgeDelay,beach == null && run.Tailwind ? Brass : SeaGlass);
        if (beach == null && run.BrineTow>0) Bar(54,831,264,9,run.BrineTow/Voyage.TowDuration,Brass);
        if (beach is { Kettle:>0 })
        {
            Frame(ActionPanel,new(Dark,.87f),new(Brass,.5f),13);
            Label("Clover’s tea",1254,819,20,Paper,bold,286);
            Label("More time to counter",1254,850,17,SeaGlass,bold,286);
        }
        else if (beach is { Riposte:>0, Enemies.Count:>0 })
        {
            bool ready = beach.CounterReady;
            Frame(ActionPanel,ready ? Brass : Dark,ready ? Paper : Brass,13);
            Label(ready ? $"[ {Strike} ]   Counter" : "Close in to counter",1254,819,20,ready ? Dark : Brass,bold,286);
            Bar(1122,844,264,10,beach.Riposte/Shore.RiposteDuration,Brass);
        }
        else if (beach != null && (beach.Exploring || beach.Enemies.Count > 0 || run.Risky && beach.Signal.HasValue)
            && !(beach.Searching && beach.Secret==Secret.Relay))
        {
            bool interact = beach.Exploring && !(beach.Searching && beach.Secret==Secret.Salvage);
            string action = interact ? $"[ {Use} ]   Interact" : log.Hold ? $"[ {Strike} ]   Hold to strike" : $"[ {Strike} ]   Strike";
            string hint = beach.Exploring ? (Pad ? "Left stick   ·   View for chart" : "WASD   ·   M for chart") :
                beach.Enemies.Count == 0 && run.Risky && beach.Signal.HasValue ? "Strike inside the ring" :
                run.Gift == Blessing.None ? "Dodge on double arrows" : GiftHint;
            bool overAction = !Pad && (!interact || run.CanInteractAshore) && ActionPanel.HasPoint(GetLocalMousePosition());
            Frame(ActionPanel,overAction ? Ink : new(Dark,.87f),overAction ? Paper : new(Brass,.5f),13);
            Label(action,1254,819,20,Paper,bold,286);
            Label(hint,1254,850,17,Brass,bold,286);
        }
        else if (ShowPulse)
        {
            bool restored = rechargeLife > 0 && run.PulseCooldown <= 0;
            bool ready = pulseWindow || ShowChord;
            float repair = run.PulseRepair;
            string action = run.MarasPulse ? "Mara’s Pulse" : pulseWindow ? "Pulse to interrupt" :
                run.Stage==0 && run.Answered && run.Notes<3 && !run.SeaClear ? $"Pulse   ·   Notes {run.Notes}/3" :
                run.Stage>0 && run.PulseCooldown>0 ? $"Pulse in {Mathf.CeilToInt(run.PulseCooldown)}s" :
                repair>0 ? $"Pulse   +{repair:0.#} HP" : restored ? "Pulse recharged" : "Pulse";
            bool refill = !ready && run.Gull && run.PulseCooldown <= 0 && run.Boost <= Voyage.GullBoost;
            if (refill)
            {
                action = repair>0 ? "Pulse" : $"Pulse +{Voyage.GullBoost} boost";
                ready = run.BoostExhausted;
            }
            bool overPulse = !Pad && ActionPanel.HasPoint(GetLocalMousePosition());
            Frame(ActionPanel,ready ? Brass : overPulse ? Ink : new(Dark,.87f),overPulse ? Paper : new(Brass,.5f),13);
            string prompt = run.MarasPulse && !Battle ? "Mara’s Pulse saved" :
                counterLife > 0 && !ready ? "Interrupted!" : $"[ {Strike} ]   {action}";
            Label(prompt,1254,819,20,ready ? Dark : counterLife > 0 || restored || repair>0 ? SeaGlass : Paper,bold,286);
            if (refill && repair>0)
                Label($"+{repair:0.#} HP   ·   +{Voyage.GullBoost} boost",1254,846,19,ready ? Dark : SeaGlass,bold,286);
            else Bar(1122,844,264,10,1-run.PulseCooldown/run.PulseDelay,ready ? Dark : restored ? SeaGlass : Brass);
        }
        if (ShowChord)
        {
            bool hoverChord = !Pad && ChordPanel.HasPoint(GetLocalMousePosition());
            Frame(ChordPanel,hoverChord ? Ink : new(Dark,.87f),hoverChord ? Paper : Brass,13);
            string cue = pulseWindow ? (attackArmed ? $"Tap [ {Strike} ] again to interrupt" : $"[ {Strike} ]   Interrupt now with Mara’s Pulse") :
                attackArmed ? $"Tap [ {Strike} ] again to send Mara’s Pulse" : $"[ {Strike} ]   Send Mara’s Pulse across the channel";
            Label(cue,720,834,21,pulseWindow ? Brass : Paper,bold,636);
        }
        else if (messageLife > 0) DrawDialogue();
        else if (beach is { Exploring:true, Secret:Secret.Chimes, Lights:>0 and <3 } song &&
            song.Position is { X:>1800, Y:>-2040 and <760 })
            SongTrail(song);
        else if (beach!=null && ShowingBerth(beach))
            Berth(beach);
        else if (beach is { Exploring:true, Searching:false } map && map.Available(Stop.Hoard) &&
            V2.Distance(map.Position,map.Site(Stop.Hoard))<980) TreasureMap();
        else if (beach is { Exploring:true, Searching:false } area)
        {
            string errand = area.Nearby==Stop.Roe ? "West past the fishing cove   ·   Earn silver at sea" :
                area.Nearby==Stop.Corks ? "Gold floats double your trawl’s catch" :
                area.Nearby==Stop.Tea ? "Clover’s tea   ·   More time to counter on Blossom" :
                area.Nearby==Stop.Inn && area.OffersSlide ? $"{Inn.Name}   ·   Stop the coin in the mug ring" :
                area.Nearby==Stop.Inn && area.Drank ? $"{Inn.Name}   ·   The rigger’s round" :
                area.Nearby==Stop.Inn ? $"{Inn.Name}   ·   {Inn.Cider}   ·   {(area.Rigged ? "Rigger’s treat" : "On the house")}" :
                area.Nearby==Stop.Angler ? $"{Cook} pays {Voyage.FishPrice} silver and a meal for a {Fish}" :
                area.HasCatch && area.Nearby is Stop.Cook or Stop.Market ?
                    $"{Voyage.FishPrice} silver   ·   {Dish(run.Stage)}   ·   +{Voyage.MealHealing} HP {(run.Health<=Voyage.MealThreshold ? "now" : $"at {Voyage.MealThreshold} or less")}" :
                run.LitHere && (area.Nearby==Stop.Canvas || run.AtBell && area.Sailcloth) ? "Glide to the pier or take the trail on foot" :
                area.Nearby==Stop.Runner ? "Ride to the rigger or take the trail on foot" :
                area.Secret==Secret.Salvage && !area.CanSlide && V2.Distance(area.Position,area.Map.RunnerStart)<130 ?
                    area.UsedLine ? "The sling is down by the rigger. Take the trail back." :
                    area.Present(Stop.Runner) ? "Light the beacon to ride the cargo line down" :
                    "Hire a hand or salvage the lost cargo to rig this line" :
                area.Nearby==Stop.Rigger && area.Dug ? (run.Stage,area.Clear) switch
                {
                    (2,true) => "The reef is safe   ·   Return the rigger’s lost block",
                    (2,false) => "+15% strike damage on Crown Reef",
                    (_,true) => "Sail and reload faster for the rest of the voyage",
                    _ => "Faster sailing and reload   ·   +15% strike damage here"
                } :
                area.HasSilk && !area.Sewn ? "Take the silk to Lark at the foot of the ladder" :
                area.Nearby is Stop.Silk or Stop.Weaver || area.DeliveryStop==Stop.Silk ? "Lark’s silk   ·   Double the shield time when you boost" :
                area.GuideToLine ? "Ride the cargo line from the golden figurehead to the rigger" :
                area.Dug && !area.Rigged && V2.Distance(area.Position,area.Site(Stop.Rigger)) < 420 ? "Take the brass block to the rigger under the torn sail" :
                area.Available(Stop.GhostFlag) && V2.Distance(area.Position,area.Map.Areas[11].Center)<560 ? "Ghost flag to the west   ·   Pulse hits restore 4 HP" :
                area.GuideToFlag || area.Available(Stop.GhostFlag) && V2.Distance(area.Position,area.Site(Stop.GhostFlag))<560 ? "Ghost flag   ·   Hit a foe with Pulse to restore 4 HP" :
                area.Recruiting ? "Hire Minnow at the tide pools or Pike on the ridge" :
                area.Lantern && !area.Released && V2.Distance(area.Position,area.Site(Stop.Vista))<530 ?
                    area.Clear ? "Float the lantern in memory of Sal’s crew" : "Float Sal’s lantern at the overlook to block one hit" :
                area.Lantern && !area.Released && area.Lights>0 ? $"Mara’s shells   {area.Lights}/3   ·   Float Sal’s lantern at the overlook" :
                area.Lights is >0 and <3 && area.Secret==Secret.Chimes ? $"Mara’s song   ·   {area.Lights}/3 shells on the eastern peaks" :
                area.Lantern && !area.Released ? "Float Sal’s lantern at the overlook above your ship" :
                area.Chorus && !area.Clear ? "Mara will silence Vesper at the start of each verse" :
                area.HasCatch && area.Secret==Secret.Relay && V2.Distance(area.Position,area.Site(Stop.Market))<640 ?
                    area.Lights>=2 && !area.Oiled ? "Cod for Dot’s stall   ·   Wind oil from Wick next door" : "Sell the cod for two silver and chowder" :
                area.Secret==Secret.Relay && area.Lights>0 && (!area.Oiled || area.Lights<4) ? LanternErrand(area) :
                area.Delivering && V2.Distance(area.Position,area.Site(Stop.Kite)) < 500 ? "Kite for Fig’s delivery   ·   Bridge to Clover’s tea house" :
                area.DeliveryStop==Stop.Kite ? "Ride the kite to the cove, then head east to Fig" :
                area.DeliveryStop==Stop.Canvas ? "Take sailcloth to fly Pip’s letter home" :
                area.Delivering && area.Sailcloth && !area.BeaconLit && area.DeliveryStop!=Stop.Cook ? "Light the beacon, then glide back to Fig" :
                area.Delivering ? FigDelivery(area) :
                area.DeliveryStop==Stop.Letter ? "Ride the kite back to the cove once you have the letter" :
                area.AskedWren && !area.Mail && area.Position.X < -1100 ? "Find Fig’s letter at the northwest shrine" :
                area.HasCatch && area.Secret==Secret.Relay ? CodDelivery :
                area.HasCatch ? $"Bring the {Fish} to {Cook} by the pier" :
                area.Asked && !area.Fed ? $"Catch a {Fish} in the {Bank(Stop.Angler)} cove" :
                area.Dug && !area.Rigged ? $"Find the rigger {Bank(Stop.Rigger)} of the spyglass and pier" : "";
            if (errand.Length>0)
            {
                Frame(new(379,810,682,49),new(Dark,.86f),new(SeaGlass,.46f),12);
                Label(errand,720,834,20,SeaGlass,bold,650);
            }
        }
        else if (beach == null && !run.SeaClear && !run.Choosing &&
            (run.Weapon == (int)WeaponKind.Mine && (run.Wave <= 1 || run.TooSlowForMines) ||
             run.Deckhand == Stop.Diver && Battle && run.TooSlowForMines))
        {
            bool stopped = Battle && run.TooSlowForMines;
            var color = stopped ? Brass : SeaGlass;
            string hint = "Keep moving to drop mines   ·   Draw beasts into your wake";
            if (stopped && run.Deckhand==Stop.Diver) hint = "Minnow   ·   Keep moving so I can drop mines!";
            else if (stopped) hint = Pad ? "Mines paused   ·   Circle with the left stick" :
                "Mines paused   ·   Click the sea or steer with WASD";
            Frame(new(379,810,682,49),new(Dark,.86f),new(color,.46f),12);
            Label(hint,720,834,20,color,bold,650);
        }
        else if (beach == null && Battle && (run.Stage == 0 && run.Wave != 2 || OutOfRange) &&
            (WeaponKind)run.Weapon is WeaponKind.Coil or WeaponKind.Undertow)
        {
            var color = OutOfRange ? Brass : SeaGlass;
            string hint = OutOfRange ? "Out of range   ·   Steer closer to the beasts" :
                run.Weapon == (int)WeaponKind.Coil ? "Circle close to chain lightning between beasts" :
                "Circle close to draw beasts into the tide";
            Frame(new(379,810,682,49),new(Dark,.86f),new(color,.46f),12);
            Label(hint,720,834,20,color,bold,650);
        }
        else if (beach == null && run.Stage == 0 && run.Wave < 2)
            Label((Pad || run.Wave > 0 ? "Keep moving" : destination.HasValue ? "Click the sea to steer" : "Click a marker to set course") +
                "   ·   Ship fires automatically",720,834,21,Paper,bold,680,true);
        else if (beach == null && run.Stage == 0 && run.Wave == 2 && Battle)
        {
            string dodge = run.CanBoost ? "Steer or boost to dodge" : "Steer clear of the red zone";
            string hint = pulseWindow ? $"Gold arcs   ·   Tap [ {Strike} ] to interrupt" :
                run.PulseCooldown > 0 ? $"Pulse in {Mathf.CeilToInt(run.PulseCooldown)}s   ·   {dodge}" :
                $"Pulse stops close attacks   ·   {dodge}";
            Frame(new(379,810,682,49),new(Dark,.86f),new(pulseWindow ? Brass : SeaGlass,.46f),12);
            Label(hint,720,834,20,pulseWindow ? Brass : Paper,bold,650);
        }
        else if (run.Gift != Blessing.None && beach == null)
            Label($"{ShipGear}   ·   {GiftName}",720,834,20,Brass,bold,580,true);
    }

    void Marker(V2 target, string name, Color color, V2? course = null, string detail = "")
    {
        bool melody = run.Stage==0 && run.Answered && !run.SeaClear && run.Notes<3 && course==run.Dock;
        if (melody && run.Wave==0) target = run.Dock;
        var p = ocean.Screen(target,run.Beach is { } shore ? .5f + shore.Map.Height(target-run.Island.Position)*.01f : .1f);
        Vector2 center = new(720,450);
        var delta = p-center;
        float ratio = Math.Max(1,Math.Max(Math.Abs(delta.X)/597,Math.Abs(delta.Y)/282));
        var pos = center + delta / ratio;
        var dir = ratio > 1 ? delta.Normalized() : Vector2.Down;
        float side = name.Length == 0 ? 0 : 1-Mathf.SmoothStep(205,338,pos.Y);
        float sign = target == Itinerary.Village ? -1 : 1;
        float edge = Mathf.SmoothStep(1130,1200,sign > 0 ? pos.X : 1440-pos.X);
        if (ratio == 1)
        {
            dir = target == StartingArea.Salvage.Position && p.Y < 655 && p.Y >= ocean.Screen(run.Position,.1f).Y-14 ? Vector2.Up : new Vector2(-side*sign,1-side).Normalized();
            pos -= dir*46;
        }
        if (melody)
        {
            foreach (var chime in StartingArea.Chimes)
            {
                var note = ocean.Screen(chime,.35f);
                float near = 1-Mathf.SmoothStep(130,260,Mathf.Abs(note.X-pos.X));
                near *= 1-Mathf.SmoothStep(88,175,Mathf.Abs(note.Y-pos.Y));
                float clear = Mathf.Min(pos.Y,Mathf.Max(190,note.Y-110));
                pos.Y = Mathf.Lerp(pos.Y,clear,near*Mathf.SmoothStep(0,.48f,run.ReplyAge));
            }
        }
        bool fork = detail.Length>0;
        float width = fork ? 264 : 202;
        float height = fork ? 68 : 38;
        float shift = sign*side*(ratio == 1 ? 132 : 178);
        var arrow = pos;
        float offset = Mathf.Lerp(dir.Y < -.5f ? 30 : -30,60*edge,Mathf.SmoothStep(.75f,1,side));
        if (fork)
        {
            offset = dir.Y < -.5f || pos.Y<210 ? 45 : -45;
            pos.X = Mathf.Clamp(pos.X,152,1288);
            if (seaMarkers.Count>0)
            {
                var other = seaMarkers[0].Bounds.GetCenter();
                if (Math.Abs(pos.X-other.X)<274 && Math.Abs(pos.Y+offset-other.Y)<150)
                {
                    float x = other.X + (pos.X<other.X ? -274 : 274);
                    if (x is >=152 and <=1288) pos.X = x;
                    else pos.Y = other.Y + (other.Y<450 ? 150 : -150) - offset;
                    arrow = pos;
                }
            }
        }
        else pos.X = Mathf.Clamp(pos.X + shift,120,1320);
        if (!fork && run.Beach==null && course.HasValue && target!=course.Value)
        {
            var ship = ocean.Screen(run.Position,.52f);
            if (Math.Abs(pos.X-ship.X)<178 && Math.Abs(pos.Y+offset-ship.Y)<100)
            {
                float away = pos.X<ship.X ? -1 : 1;
                pos.X = ship.X+away*185;
                offset = 0;
            }
        }
        bool following = run.Stage==1 && Battle && ratio==1 && target==run.SignalPoint && destination==target;
        if (following) name = "";
        var tip = arrow + dir * (7 + Mathf.Sin(clock * 3)*3);
        DrawColoredPolygon([tip+dir*22,tip-dir*7+dir.Orthogonal()*14,tip-dir*7-dir.Orthogonal()*14],following ? Paper : Dark);
        DrawColoredPolygon([tip+dir*17,tip-dir*4+dir.Orthogonal()*10,tip-dir*4-dir.Orthogonal()*10],color);
        pos.Y += offset;
        var bounds = name.Length == 0 ? default : new Rect2(pos.X-width*.5f,pos.Y-height*.5f,width,height);
        var goal = course ?? target;
        if (run.Beach == null) seaMarkers.Add((bounds,tip,goal));
        if (name.Length == 0) return;
        bool sailing = destination == goal;
        Frame(bounds,sailing ? color : new(Dark,.86f),sailing ? Paper : new(color,.66f),9);
        Label(name,pos.X,pos.Y-(fork ? 13 : 0),18,sailing ? Dark : color,bold,width-12);
        if (fork) Label(detail,pos.X,pos.Y+14,17,sailing ? Dark : Paper,bold,width-18);
    }
}
