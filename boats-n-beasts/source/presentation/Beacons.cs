using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Beacons : Node3D
{
    readonly Dictionary<Stop,Node3D> locals = new();
    readonly Dictionary<Secret,Node3D> secrets = new();
    readonly float[] lanternLaunch = new float[4];
    readonly ArrayMesh silk = SalvageArt.SkyLantern(false), flame = SalvageArt.SkyLantern(true);
    readonly Node3D[] lanterns = new Node3D[3];
    readonly MeshInstance3D[] festival = new MeshInstance3D[8];
    readonly MeshInstance3D trawl = SalvageArt.Trawl(false,false);
    float trawlDrop;
    float? festivalStart;
    float release, offered, toast;
    Vector3 handoff;
    float lastCarry;
    Vector3 carried;
    Vector3 lanternOrigin;
    Node3D watch = null!, relay = null!;
    Node3D car = null!, village = null!, wreck = null!, pip = null!, chart = null!, mara = null!;

    public override void _Ready()
    {
        for(var stop=Stop.Cook;stop<=Stop.Lookout;stop++)
            AddChild(locals[stop] = stop switch
            {
                Stop.EastGate or Stop.Roof or Stop.Garden or Stop.WestGate => new MeshInstance3D { Mesh = silk },
                Stop.Charter => SalvageArt.Chart(),
                _ => SalvageArt.Local(stop)
            });
        AddChild(secrets[Secret.Relay] = SalvageArt.Signal(true));
        AddChild(secrets[Secret.Salvage] = SalvageArt.Cargo());
        AddChild(secrets[Secret.Chimes] = SalvageArt.Chimes());
        for (int i=0;i<festival.Length;i++) AddChild(festival[i] = new MeshInstance3D { Mesh = flame, Visible = false });
        AddChild(trawl);
        AddChild(brine);
        AddChild(pickle);
        foreach (var gull in gulls) AddChild(gull);
        AddChild(relay = SalvageArt.Signal(true));
        Lantern.Mount(relay,new(0,.36f,.17f),1.42f,false,new Color("21ffc4"));
        AddChild(watch = SalvageArt.Signal(false));
        AddChild(car = SalvageArt.Gondola());
        AddChild(village = SalvageArt.Signal(true));
        AddChild(wreck = SalvageArt.Signal(false));
        AddChild(pip = SalvageArt.Skiff());
        AddChild(chart = SalvageArt.Chart());
        AddChild(mara = SalvageArt.Mara());
        for (int i = 0; i < lanterns.Length; i++) AddChild(lanterns[i] = SalvageArt.Signal(false));
    }

    void Festival(int i, Vector3 origin, float t, bool still)
    {
        for (int j=0;j<2;j++)
        {
            var lamp = festival[2*i+j];
            float age = t-.36f*j-.11f*i;
            float rise = still ? 1 : Mathf.SmoothStep(0,2.1f,age);
            float sway = still ? 0 : Mathf.Sin(t*1.75f+i+3*j);
            lamp.Visible = rise>0;
            if (rise<=0) continue;
            lamp.Scale = Vector3.One*((.61f+.13f*j)*(still ? 1 : Mathf.SmoothStep(0,.35f,age)));
            lamp.Position = origin + new Vector3((2*j-1)*(.38f+1.53f*rise)+.09f*sway,
                .3f+(4.6f-.72f*j)*rise+.12f*sway,.12f);
            lamp.Rotation = new(.06f*sway,i+j,.13f*sway);
        }
    }

    static void Float(Node3D root, V2 spot, float t, float heading = 0)
    {
        root.Scale = Vector3.One;
        root.Position = NativeStage3D.Point(spot, .028f * Mathf.Sin(t * 2.1f));
        root.Rotation = new(.06f * Mathf.Sin(t * 2.5f), heading, .097f * Mathf.Sin(t * 2));
    }

    static void PoseResident(Node3D actor, float time, float heading, float wave, float lift = 0, float point = 0)
    {
        actor.Rotation = new(.045f*Mathf.Sin(time*2)-.21f*lift,heading,0);
        actor.Scale = Vector3.One*1.24f;
        actor.GetChild<Node3D>(0).Rotation = new(-.76f*point,.85f*point,Mathf.Lerp(wave,.15f,point));
    }

    public void Sync(Voyage v, float t, float finale, bool still, float vistaAge, bool spyglass)
    {
        if (v.Beach is { Secret:Secret.Relay, Lights:4 }) festivalStart ??= t;
        else if (festivalStart.HasValue)
        {
            festivalStart = null;
            foreach (var lamp in festival) lamp.Visible = false;
        }
        trawl.Visible = v.Stage==0 && v.Beach!=null && (!v.Beach.WonTrawl || !still && t-trawlDrop<.91f);
        if (trawl.Visible)
        {
            var hill = v.Beach!.Map.Areas[17];
            if (!v.Beach.WonTrawl) trawlDrop = t;
            float drop = Mathf.SmoothStep(0,.91f,t-trawlDrop);
            var start = NativeStage3D.Point(v.Island.Position+hill.Center+new V2(-36,-171),2.88f+hill.Height*.01f);
            var end = NativeStage3D.Point(v.Island.Position+v.Beach.Position,.88f+v.Beach.Elevation*.01f);
            trawl.Position = start.Lerp(end,drop);
            trawl.Scale = Vector3.One*(1.52f-1.51f*drop);
            trawl.Rotation = new(0,0,still ? 0 : .058f*Mathf.Sin(t*2)+drop*.44f);
        }
        Whale(v,t,still);
        PierGulls(v,t,still);
        LookoutGull(v,t,still,vistaAge);
        car.Visible = v.Beach?.Map.Cable != null;
        if (v.Beach?.Map.Cable is { } cable)
        {
            float progress = v.Beach.CarPosition;
            var point = V2.Lerp(cable.Start,cable.End,progress);
            car.Position = NativeStage3D.Point(v.Island.Position+point,.205f+cable.Rise(progress)*.01f);
            var d = cable.End-cable.Start;
            car.Rotation = new(0,-Mathf.Atan2(d.X,-d.Y),0);
        }
        foreach (var (kind,prop) in secrets)
        {
            prop.Visible = v.Beach is { Exploring:true, Dug:false } hill && hill.Secret == kind;
            if (!prop.Visible) continue;
            var beach = v.Beach!;
            var site = beach.Site(Stop.Cache);
            prop.Position = NativeStage3D.Point(v.Island.Position+site,.22f+beach.Map.Height(site)*.01f);
        }
        relay.Visible = false;
        if (v.Beach is { Exploring:true, Secret:Secret.Relay } race)
        {
            relay.Visible = race.Searching || race.Dug;
            if (race.Dug)
            {
                var porch = NativeStage3D.Point(v.Island.Position+race.Site(Stop.Inn),.6f);
                float arrival = still ? 1 : Mathf.SmoothStep(0,.44f,t-lastCarry);
                float arc = 4*arrival*(1-arrival);
                relay.Position = carried.Lerp(porch,arrival)+Vector3.Up*(arc*.57f);
                relay.Scale = Vector3.One*(.62f+.38f*arrival+.27f*arc);
            }
            else if (race.Searching)
            {
                var origin = secrets[Secret.Relay].Position+Vector3.Up*.43f;
                var hand = NativeStage3D.Point(v.Island.Position+race.Position,.87f+race.Elevation*.01f)
                    + new Vector3(.46f,still ? 0 : .055f*Mathf.Sin(5*t),.12f);
                float progress = still ? 1 : Mathf.SmoothStep(0,.28f,race.SearchTime);
                lastCarry = t;
                relay.Position = carried = origin.Lerp(hand,progress);
                relay.Scale = Vector3.One*(.15f+progress*.47f);
            }
        }
        var map = Itinerary.Terrain[v.Island.Style];
        float distance = V2.Distance(v.Position,v.Dock);
        float welcome = v.SeaClear && !still ? Mathf.SmoothStep(240,420,distance)*(1-Mathf.SmoothStep(560,900,distance)) : 0;
        foreach (var (stop,actor) in locals)
        {
            if (v.Beach == null)
            {
                var siteAtSea = v.Mode==VoyageMode.Sailing && distance<1900 ? map.PortSite(stop) : null;
                actor.Visible = siteAtSea.HasValue;
                if (siteAtSea is not V2 port) continue;
                actor.Position = NativeStage3D.Point(v.Island.Position+port,.219f+map.Height(port)*.01f);
                if (SalvageArt.Resident(stop))
                {
                    float time = still ? 0 : t+(int)stop;
                    float wave = stop==Stop.Inn ? -.62f : -1.65f;
                    if (stop==Stop.Cook) wave = Mathf.Lerp(wave,-.31f+.39f*Mathf.Sin(time*9),welcome);
                    PoseResident(actor,time,Mathf.Pi,wave);
                }
                continue;
            }
            actor.Visible = v.Beach.Present(stop);
            if (stop==Stop.Kite && v.Beach is { Flying:true, Chorus:false, Sliding:false } flight)
            {
                actor.Visible = true;
                actor.Scale = Vector3.One;
                actor.Position = NativeStage3D.Point(v.Island.Position+flight.Position,.22f+flight.Elevation*.01f);
                actor.Rotation = SalvageArt.KiteRotation(flight.Heading,t,still);
                continue;
            }
            if (stop==Stop.Vista && v.Beach is { LookingBack:true }) actor.Visible = false;
            if (!actor.Visible) continue;
            var shore = v.Beach;
            if (stop==Stop.Runner)
            {
                var line = shore.Map.RunnerEnd-shore.Map.RunnerStart;
                actor.Position = NativeStage3D.Point(v.Island.Position+shore.Platform,.205f+shore.PlatformHeight*.01f);
                actor.Rotation = new(0,-Mathf.Atan2(line.X,-line.Y),shore.Sliding && !still ? .05f*Mathf.Sin(9*t) : 0);
                continue;
            }
            var site = shore.Site(stop);
            actor.Position = NativeStage3D.Point(v.Island.Position+site,.219f + shore.Map.Height(site)*.01f);
            if (stop==Stop.Kite)
            {
                actor.Rotation = new(.28f,0,still ? 0 : .05f*Mathf.Sin(t*2));
                actor.Scale = Vector3.One*Mathf.Lerp(.36f,1,Mathf.SmoothStep(96,222,V2.Distance(shore.Position,site)));
            }
            if (stop==Stop.Charter) actor.Position += Vector3.Up*(still ? .44f : .44f+.065f*Mathf.Sin(t*3));
            if (stop is >=Stop.EastGate and <=Stop.WestGate && actor is MeshInstance3D paper)
            {
                int i = stop-Stop.EastGate;
                bool lit = shore.HasLight(stop);
                var mesh = lit ? flame : silk;
                if (paper.Mesh!=mesh) paper.Mesh = mesh;
                if (!lit)
                {
                    lanternLaunch[i] = t;
                    actor.Rotation = Vector3.Zero;
                    continue;
                }
                if (festivalStart is float start) Festival(i,actor.Position,t-start,still);
                float lift = still ? 1 : Mathf.SmoothStep(0,.76f,t-lanternLaunch[i]);
                float sway = still ? 0 : Mathf.Sin(t*2+i);
                actor.Position += Vector3.Up*lift*(1.82f+.14f*sway);
                actor.Rotation = new(.07f*sway,1.4f*lift,.12f*sway);
                continue;
            }
            if (stop is Stop.Shell or Stop.Conch or Stop.Pearl)
                actor.Scale = Vector3.One*(shore.HasLight(stop) && !shore.Chorus ? .55f : 1);
            if (stop==Stop.Letter) actor.Position += Vector3.Up*(still ? .18f : .18f+.067f*Mathf.Sin(t*3));
            if (SalvageArt.Resident(stop))
            {
                var d = shore.Position-site;
                float near = 1-Mathf.SmoothStep(180,320,d.Length());
                float time = still ? 0 : t+(int)stop;
                float heading = Mathf.LerpAngle(Mathf.Pi,-Mathf.Atan2(d.X,-d.Y),near);
                float lift = 0, point = 0;
                if (stop==Stop.Inn && !shore.Drank) toast = t;
                if (stop==Stop.Inn && shore.Drank && !shore.Toasted && t-toast<4.8f)
                {
                    float age = t-toast;
                    if (!still) lift = Mathf.SmoothStep(0,.19f,age)*(1-Mathf.SmoothStep(.47f,.84f,age));
                    if (!shore.Rigged)
                    {
                        point = still ? 1 : Mathf.SmoothStep(.64f,1.06f,age)*(1-Mathf.SmoothStep(4.3f,4.8f,age));
                        var bridge = shore.Map.Areas[shore.Dug ? 4 : 2].Center-site;
                        heading = Mathf.LerpAngle(heading,-Mathf.Atan2(bridge.X,-bridge.Y),point);
                    }
                }
                if (stop==Stop.Tea && shore.Kettle>0 && !still) lift = Mathf.SmoothStep(0,.56f,Shore.KettleTime-shore.Kettle);
                float wave = stop==Stop.Sal && shore.Lantern ? .52f*near :
                    stop==Stop.Inn ? -.62f+near*((shore.Toasted ? 1.02f : .53f)+.11f*Mathf.Sin(time*4))+.75f*lift :
                    stop is Stop.Hunter or Stop.Tea ? .09f*Mathf.Sin(time*3)+.44f*lift :
                    Mathf.Lerp(-1.65f,-.31f+.39f*Mathf.Sin(time*9),near);
                PoseResident(actor,time,heading,wave,lift,point);
            }
        }
        bool carrying = v.Beach is { Lantern:true } bearer && (bearer.Guarded || bearer.Exploring && !bearer.Released);
        var sal = locals[Stop.Sal];
        bool offering = sal.Visible && v.Beach is { Lantern:false };
        watch.Visible = v.Mode==VoyageMode.Ashore && (offering || carrying || v.Beach is { WatchLeft:>0 });
        if (offering)
        {
            offered = t;
            handoff = sal.Transform*new Vector3(-.29f,.24f,-.13f);
            watch.Position = handoff;
            watch.Scale = Vector3.One*.51f;
        }
        else if (watch.Visible && carrying)
        {
            var captain = v.Beach!;
            var point = NativeStage3D.Point(v.Island.Position+captain.Position,.79f+captain.Elevation*.01f);
            var drift = NativeStage3D.Point(Itinerary.Pier-captain.Position).Normalized();
            float lift = still ? 0 : Mathf.Sin(t*2)*.072f;
            if (!captain.Released) release = t;
            float age = still ? .42f : Mathf.Min(1,(t-release)*.25f);
            if (captain.LookingBack)
            {
                watch.Visible = !spyglass;
                watch.Position = point + drift*(.58f+age*7) + Vector3.Up*(lift+age*1.61f)
                    - Vector3.Up.Cross(drift)*(1.04f+age*2.58f);
                watch.Scale = Vector3.One;
            }
            else
            {
                var hand = point + new Vector3(-.43f,lift+.22f,.15f);
                float pass = still ? 1 : Mathf.SmoothStep(0,.46f,t-offered);
                watch.Position = handoff.Lerp(hand,pass)+Vector3.Up*(1.4f*pass*(1-pass));
                watch.Scale = Vector3.One*.51f;
            }
            lanternOrigin = watch.Position;
        }
        else if (watch.Visible)
        {
            float age = 1-v.Beach!.WatchLeft;
            watch.Position = lanternOrigin + (still ? Vector3.Zero : new Vector3(-.9f,1.7f,0)*age);
            float size = still ? .51f : .51f+.22f*Mathf.Sin(age*Mathf.Pi);
            watch.Scale = Vector3.One*size*(1-Mathf.SmoothStep(.48f,1,age));
        }
        var signal = v.Beach?.Signal;
        wreck.Visible = v.Choosing || signal.HasValue && v.Risky;
        village.Visible = v.Choosing || signal.HasValue && !v.Risky;
        if (v.Choosing)
        {
            Float(village, Itinerary.Village, t);
            Float(wreck, Itinerary.Wreck, t + 1);
        }
        if (signal is { } atSignal)
        {
            var lantern = v.Risky ? wreck : village;
            lantern.Position = NativeStage3D.Point(v.Island.Position + atSignal, .23f+v.Beach!.Map.Peak*.01f);
            lantern.Rotation = Vector3.Zero;
            lantern.Scale = Vector3.One * Mathf.Lerp(.55f,1f,Mathf.SmoothStep(0,92,V2.Distance(v.Beach!.Position,atSignal)));
        }
        pip.Visible = v.Skiff.HasValue && v.Beach==null;
        if (v.Skiff is { } position)
        {
            SalvageArt.Row(pip,t,Mathf.Min(1,v.SkiffVelocity.Length()/180));
            var to = v.Refuge - position;
            Float(pip, position, t, -MathF.Atan2(to.X,-to.Y));
        }
        for (int i = 0; i < lanterns.Length; i++)
        {
            var light = lanterns[i];
            if (v.Beach is { LookingBack:true, Guarded:true } lookout)
            {
                float answer = still ? 1 : Mathf.SmoothStep(0,.55f,vistaAge-.52f-i*.32f);
                var side = Vector3.Up.Cross(NativeStage3D.Point(Itinerary.Pier-lookout.Position).Normalized());
                var point = NativeStage3D.Point(v.Position,1.42f+.53f*i);
                light.Visible = answer>0;
                light.Scale = Vector3.One*answer;
                light.Position = point + side*(i==1 ? -1.72f : 1.61f) + Vector3.Up*(answer-1);
                light.Rotation = Vector3.Zero;
            }
            else if (v.Beach is { WatchLeft:>0 } crew)
            {
                float age = 1-crew.WatchLeft;
                float swell = still ? 0 : Mathf.Sin(Mathf.Pi*Mathf.Clamp((age-.14f*i)*1.6f,0,1));
                float a = Mathf.Pi*.5f+(i-1)*1.66f;
                light.Visible = true;
                light.Scale = Vector3.One*(.73f+.16f*swell)*Mathf.SmoothStep(0,.23f,crew.WatchLeft);
                light.Rotation = new(.04f*swell,a,.14f*(i-1)*swell);
                light.Position = NativeStage3D.Point(v.Island.Position+crew.Position,crew.Elevation*.01f+.26f)
                    + new Vector3(Mathf.Cos(a)*1.18f,.27f*swell,Mathf.Sin(a)*1.18f);
            }
            else
            {
                light.Visible = i < v.Lanterns.Count;
                if (light.Visible) Float(light,v.Lanterns[i],t+i*.56f);
            }
        }
        chart.Visible = v.Beach is { Seeking: true };
        if (chart.Visible)
        {
            chart.Position = NativeStage3D.Point(v.Island.Position + v.Beach!.Relic, v.Beach!.Map.Peak*.01f+.60f + .085f * Mathf.Sin(t * 3));
            chart.Rotation = new(0, Mathf.Sin(t * 2) * .38f, 0);
        }
        mara.Visible = v.Mode == VoyageMode.Victory;
        if (mara.Visible)
        {
            var at = v.Island.Position + Shore.Beacon + new V2(86, 60);
            mara.Position = NativeStage3D.Point(at, v.Beach!.Map.Peak*.01f+.217f + .02f * Mathf.Sin(t * 4));
            mara.Rotation = new(0, 2.26f, .04f * Mathf.Cos(t * 4) + .19f*Mathf.Exp(-Mathf.Pow((finale-1.6f)*6,2)));
            mara.Scale = Vector3.One * Math.Max(.001f, Mathf.SmoothStep(.4f, 1.6f, finale));
        }
    }
}
