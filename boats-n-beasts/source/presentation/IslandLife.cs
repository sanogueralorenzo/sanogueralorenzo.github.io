using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    string Fish => run.Stage switch { 0 => "cherry trout", 1 => run.Risky ? "ghost eel" : "lantern cod", _ => "moon ray" };
    string Cook => run.Stage switch { 0 => "Fig", 1 => run.Risky ? "Old Salt" : "Dot", _ => "Echo" };
    string PortAction(Shore shore) => shore.Nearby switch
    {
        Stop.Angler => "Cast a line",
        Stop.Cook => shore.Caught ? $"Deliver the {Fish}" : $"Talk to {Cook}",
        Stop.Inn => "Drink spiced cider",
        Stop.Cache => "Dig for treasure",
        Stop.Rigger => shore.Dug ? "Fit the brass tackle" : "Talk to the rigger",
        Stop.Lookout => shore.Surveying ? "Put away spyglass" : "Survey the island",
        _ => ""
    };

    void PortEvent(string kind)
    {
        string bank = run.Stage==0 || run.Stage==1 && run.Risky ? "west" : "east";
        switch (kind)
        {
            case "order": Say(Cook,$"Bring me a {Fish} from the {bank} cove. I’ll pack lunch."); break;
            case "miss": Say("Fishing","It slipped the hook. Cast again.",2); break;
            case "catch": Say(Cook,$"A {Fish}! Bring it to my striped stall by the pier."); break;
            case "supper": Say(Cook,"Two silver and soup. Restores 26 HP at 45 or less."); break;
            case "drink": Say("Innkeeper",$"To your health! Dig by the lone pine above the {bank} cove."); break;
            case "buried": Say("Buried chest","Three silver and a brass block. Find the torn sail."); break;
            case "rig": Say("Rigger","Lost my tackle. Ask at the inn, by the pier."); break;
            case "fitted": Say("Rigger","Faster sails and reload. Sharper strikes on this island."); break;
            case "view": Say("Spyglass","The tall light calls. Move to lower the glass."); break;
            case "ration": Say("Provisions","Hot soup. Just in time.   +26 HP",2); break;
        }
    }

    void TrailGuide(Shore shore)
    {
        if (shore.Surveying)
        {
            Label("Pier",597,744,18,SeaGlass,bold,150,true);
            Marker(run.Island.Position+Shore.Beacon,"Beacon",Brass);
            Marker(run.Island.Position+shore.Site(Stop.Angler),"Fishing cove",SeaGlass);
            Marker(run.Island.Position+shore.Site(Stop.Rigger),"Rigger",SeaGlass);
            return;
        }
        if (shore.Nearby==Stop.None)
        {
            var goal = shore.Waypoint(run.LitHere);
            Marker(run.Island.Position+goal,"",Brass);
        }
        foreach (var (stop,name) in new[]{(Stop.Inn,"Inn"),(Stop.Cook,Cook),(Stop.Angler,"Fish"),(Stop.Rigger,"Rigger"),(Stop.Lookout,"Spyglass")})
        {
            if (!shore.Available(stop) || stop==shore.Nearby && stop is not (Stop.Cook or Stop.Rigger)) continue;
            var p = shore.Site(stop);
            var at = ocean.Screen(run.Island.Position+p,1.32f+shore.Map.Height(p)*.01f);
            if (at.X < 100 || at.X>1340 || at.Y<122 || at.Y>747) continue;
            Label(name,at.X,at.Y,18,SeaGlass,bold,158,true);
        }
    }
}

public static partial class SalvageArt
{
    public static Node3D Local(Stop stop)
    {
        var b = new ActorGeometry();
        if (stop is Stop.Cook or Stop.Rigger)
        {
            Traveler(b, Vector3.Zero, 1, false);
            if (stop==Stop.Cook)
            {
                for (int i=-1;i<=1;i++) b.Sphere(new(i*.105f,.731f,0),new(.119f,.12f,.137f),Ivory);
                b.RoundBox(new(0,.276f,-.139f),new(.218f,.199f,.023f),.01f,Ivory);
            }
            else b.Tube([new(-.184f,.258f,-.115f),new(-.257f,.544f,-.202f)],.037f,Oak,6);
        }
        else if (stop==Stop.Inn)
        {
            b.RoundBox(new(0,.36f,0),new(.36f,.48f,.12f),.025f,Timber);
            b.RoundBox(new(0,.383f,.084f),new(.201f,.234f,.054f),.014f,Gold);
            b.RoundBox(new(0,.502f,.091f),new(.233f,.052f,.067f),.012f,Ivory);
        }
        else if (stop==Stop.Lookout)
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
