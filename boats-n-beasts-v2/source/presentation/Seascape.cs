using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Seascape : Node3D
{
    readonly NativeStage3D stage=new();
    readonly Wake wake=new();
    readonly SkyRay ray=new();
    readonly StarCarrier carrier=new();
    readonly Node3D islands=new();
    HarborLife harbor=null!;
    readonly Dictionary<string,(Node3D Art,SeaBirds? Flock)> coast=new();
    Dictionary<string,Place> chart=new();
    readonly Queue<Place> incoming=new();
    readonly List<Whirlpool3D> pools=new();
    readonly Node3D[] vessels=new Node3D[3];
    readonly MeshInstance3D[] sails=new MeshInstance3D[3];
    Node3D cove=null!,hero=null!;
    Vector2 camera,lead,launch,framing;
    float size=9,night=.68f;
    bool isSailing;
    bool maraHome;
    float arrived=-10;
    public void Resonate(Isle isle,Sailing boat)=>wake.Resonate(isle,boat);
    public void Home(Isle notes,bool bells,bool returning)
    {
        harbor.Light(notes);
        maraHome=bells;
        if (returning) arrived=Clock;
    }
    public float Clock {get;private set;}
    public Vector2 Project(V2 p,float height=0)=>stage.Screen(p,height)-(GetViewport().GetVisibleRect().Size-new Vector2(1440,900))*.5f;
    public V2 Aim(Vector2 p,V2 from)=>stage.WorldPoint(p)-from;
    public override void _Ready()
    {
        AddChild(stage);
        AddChild(islands);
        islands.AddChild(harbor=(HarborLife)EnvironmentArt3D.Build(Archipelago.Harbor));
        AddChild(wake);
        AddChild(ray);
        AddChild(carrier);
        for(int i=0;i<3;i++)
        {
            AddChild(vessels[i]=ActorArt3D.Boat(3,1,i,false,i==1));
            sails[i]=vessels[i].GetNode<MeshInstance3D>("Sculpture/MainSail");
        }
        AddChild(cove=EnvironmentArt3D.QuietKeys());
        AddChild(hero=CaptainArt.Build());
        camera=new(-391,-382);
    }
    public void Advance(float dt,Sailing run,int rig,bool sailing,Cove? beach,bool still,bool mouse=false)
    {
        Clock+=dt;
        if (dt==0)
        {
            framing=lead=default;
            wake.Reset();
            launch=sailing && !still && !isSailing && !cove.Visible ? camera-NauticalPalette.G(run.Position) : default;
        }
        isSailing=sailing;
        carrier.Advance(run,dt,sailing,still || mouse);
        ray.Advance(run,Clock,dt,sailing,beach==null);
        if (sailing) wake.Advance(run,ray.At);
        hero.Visible=cove.Visible=beach!=null;
        islands.Visible=beach==null;
        for(int i=0;i<vessels.Length;i++) vessels[i].Visible=i==rig;
        var boat=vessels[rig];
        Vector2 focus;
        float zoom;
        V2 at;
        var facing=V2.UnitX;
        float power=0;
        if (beach!=null)
        {
            hero.Position=NativeStage3D.Point(beach.At,.222f);
            hero.Rotation=new(0,-MathF.Atan2(beach.Facing.X,-beach.Facing.Y),0);
            CaptainArt.Walk(hero,Clock,beach.Steps,beach.Speed);
            at=new(168,394);
            focus=NauticalPalette.G(beach.At)*.82f;
            zoom=7.85f;
        }
        else if(sailing)
        {
            power=run.Power;
            at=run.Position;
            facing=run.Heading;
            var course=V2.Lerp(run.Forward,facing,.38f);
            var ahead=mouse ? Vector2.Zero : NauticalPalette.G(course)*Math.Min(230,run.Speed*.33f);
            lead=lead.Lerp(ahead,1-MathF.Exp(-dt*8));
            focus=NauticalPalette.G(at);
            if (!still) focus+=lead+launch*(1-Mathf.SmoothStep(0,.46f,run.Time));
            zoom=still ? 12.8f : 10.75f+power*2.9f+run.Boost*1.35f;
            if (!still)
            {
                float crossing=Mathf.SmoothStep(0,1.4f,run.CarrierAge)*(1-Mathf.SmoothStep(9,12,run.CarrierAge));
                zoom+=run.Song.Focus*3.4f+crossing*6;
                var target=mouse?Vector2.Zero:(new Vector2(-120,-246)-lead*.72f)*crossing;
                framing=framing.Lerp(target,1-MathF.Exp(-dt*9));
                focus+=framing;
            }
        }
        else
        {
            at=Archipelago.Spawn;
            focus=new Vector2(-391,-382);
            zoom=9.62f;
        }
        if (dt==0 && launch==default) { camera=focus;size=zoom; }
        camera=sailing ? focus : camera.Lerp(focus,1-MathF.Exp(-dt*6));
        size=Mathf.Lerp(size,zoom,1-MathF.Exp(-dt*4));
        night=Mathf.MoveToward(night,sailing ? .04f : .68f,dt*.34f);
        var shake=still || !sailing ? default:Vector2.FromAngle(Clock*74)*(run.Impact*5);
        stage.Follow(camera+shake,size*GetViewport().GetVisibleRect().Size.Y/900);
        UpdateCoast(run,sailing,beach==null);
        stage.Advance(Clock,night);
        boat.Position=NativeStage3D.Point(at);
        DioramaSurface.Material.SetShaderParameter("vessel",new Vector3(boat.Position.X,boat.Position.Z,sailing?1:0));
        boat.Rotation=new(sailing ? run.Boost*.21f+power*.083f-run.Impact*.1f:0,-MathF.Atan2(facing.X,-facing.Y),sailing ? -run.Bank*.34f : 0);
        sails[rig].SetInstanceShaderParameter("canvas_wind",new Vector2(power,sailing ? Math.Min(1,run.Boost+run.Surf*.74f+run.Wind*.7f) : 0));
        ActorArt3D.AnimateBoat(boat,Clock,sailing ? run.Speed*.01f:0,0);
    }

    void UpdateCoast(Sailing run,bool sailing,bool onSea)
    {
        var nearby=run.World.Islands;
        if (nearby!=chart)
        {
            foreach (var id in chart.Keys)
                if (!nearby.ContainsKey(id) && coast.Remove(id,out var old))
                    old.Art.QueueFree();
            chart=nearby;
            incoming.Clear();
            foreach (var place in nearby.Values.OrderBy(p=>V2.Distance(p.Position,run.Position)-p.Radius))
            {
                if (place.Kind==PlaceKind.Harbor) continue;
                if (coast.TryGetValue(place.Id,out var entry)) entry.Art.Position=NativeStage3D.Point(place.Position);
                else incoming.Enqueue(place);
            }
            harbor.Visible=nearby.ContainsKey(Archipelago.Harbor.Id);
            if (harbor.Visible) harbor.Position=NativeStage3D.Point(run.World.Port);
            DioramaSurface.SetOrigin(NauticalPalette.G(run.World.Origin)*NativeStage3D.Unit);
        }
        while (incoming.TryDequeue(out var p))
        {
            var art=EnvironmentArt3D.Build(p);
            SeaBirds? flock=null;
            if (p.Flock is uint seed) art.AddChild(flock=new SeaBirds(p,seed));
            art.Position=NativeStage3D.Point(p.Position);
            islands.AddChild(art);
            coast.Add(p.Id,(art,flock));
            if (V2.Distance(p.Position,run.Position)-p.Radius>2200) break;
        }
        pools.Clear();
        float halfWidth=size*GetViewport().GetVisibleRect().Size.X/18;
        float halfDepth=size*GetViewport().GetVisibleRect().Size.Y/(18*NativeStage3D.Foreshortening);
        foreach (var (id,(art,flock)) in coast)
        {
            var place=nearby[id];
            var reach=NauticalPalette.G(place.Position)-camera;
            art.Visible=Math.Abs(reach.X)<halfWidth+place.Radius+330 && Math.Abs(reach.Y)<halfDepth+place.Radius+680;
            if (!art.Visible || !onSea) continue;
            flock?.Advance(Clock);
            if (art is Whirlpool3D pool) pools.Add(pool);
        }
        if (onSea && harbor.Visible)
        {
            bool near=sailing && V2.DistanceSquared(run.Position,run.World.Berth)<410*410;
            float welcome=Math.Max(0,1-(Clock-arrived)*.5f);
            harbor.Animate(Clock,maraHome?1:0,1,near || welcome>0?1:null,welcome);
        }
        stage.SetWhirlpools(pools);
    }
}
