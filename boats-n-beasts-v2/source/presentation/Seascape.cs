using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Seascape : Node3D
{
    readonly NativeStage3D stage=new();
    readonly Wake wake=new();
    readonly Node3D islands=new();
    readonly List<Node3D> coast=new();
    readonly List<Whirlpool3D> pools=new();
    readonly List<SeaBirds> flocks=new();
    readonly Node3D[] vessels=new Node3D[3];
    readonly MeshInstance3D[] sails=new MeshInstance3D[3];
    Node3D cove=null!,hero=null!;
    HarborLife harbor=null!;
    Vector2 camera,lead,launch;
    float size=9,night=.68f;
    bool isSailing;
    public float Clock {get;private set;}
    public Vector2 Project(V2 p,float height=0)=>stage.Screen(p,height)-(GetViewport().GetVisibleRect().Size-new Vector2(1440,900))*.5f;
    public V2 Aim(Vector2 p,V2 from)=>stage.WorldPoint(p)-from;
    public override void _Ready()
    {
        AddChild(stage);
        AddChild(islands);
        AddChild(wake);
        var map=new Archipelago();
        var flights=SeaBirds.Layout(map.Islands,GD.Randi());
        foreach(var p in map.Islands)
        {
            var art=EnvironmentArt3D.Build(p);
            if(art is HarborLife port) harbor=port;
            if(art is Whirlpool3D pool) pools.Add(pool);
            if (flights.TryGetValue(p.Id,out uint seed))
            {
                var flock=new SeaBirds(p,seed);
                art.AddChild(flock);
                flocks.Add(flock);
            }
            islands.AddChild(art);
            coast.Add(art);
        }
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
            lead=default;
            wake.Reset();
            launch=sailing && !still && !isSailing ? camera-NauticalPalette.G(run.Position) : default;
        }
        isSailing=sailing;
        if (sailing) wake.Advance(run);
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
        var shake=still || !sailing ? default:Vector2.FromAngle(Clock*74)*run.Impact*5;
        stage.Follow(camera+shake,size*GetViewport().GetVisibleRect().Size.Y/900);
        stage.Advance(Clock,night);
        float halfWidth=size*GetViewport().GetVisibleRect().Size.X/18;
        float halfDepth=size*GetViewport().GetVisibleRect().Size.Y/(18*NativeStage3D.Foreshortening);
        for(int i=0;i<coast.Count;i++)
        {
            var p=run.World.Islands[i];
            var reach=NauticalPalette.G(p.Position)-camera;
            coast[i].Visible=Math.Abs(reach.X)<halfWidth+p.Radius+330 && Math.Abs(reach.Y)<halfDepth+p.Radius+680;
            coast[i].Position=NativeStage3D.Point(p.Position);
        }
        foreach(var flock in flocks)
            if (flock.IsVisibleInTree()) flock.Advance(Clock);
        stage.SetWhirlpools(beach==null ? pools : Array.Empty<Whirlpool3D>());
        bool near=sailing && V2.DistanceSquared(run.Position,run.World.Berth)<410*410;
        harbor.Animate(Clock,0,1,near ? 1:null);
        boat.Position=NativeStage3D.Point(at);
        DioramaSurface.Material.SetShaderParameter("vessel",new Vector3(boat.Position.X,boat.Position.Z,sailing?1:0));
        boat.Rotation=new(sailing ? run.Boost*.21f+power*.083f-run.Impact*.1f:0,-MathF.Atan2(facing.X,-facing.Y),sailing ? -run.Bank*.34f : 0);
        sails[rig].SetInstanceShaderParameter("canvas_wind",new Vector2(power,sailing ? Math.Min(1,run.Boost+run.Surf*.74f) : 0));
        ActorArt3D.AnimateBoat(boat,Clock,sailing ? run.Speed*.01f:0,0);
    }
}
