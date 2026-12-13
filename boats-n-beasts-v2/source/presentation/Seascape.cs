using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

partial class Seascape : Node3D
{
    readonly NativeStage3D stage=new();
    readonly SeaGate gate=new();
    readonly Leviathan beast=new(){Visible=false};
    readonly Node3D islands=new();
    readonly List<Node3D> coast=new();
    readonly List<Whirlpool3D> pools=new();
    readonly Node3D[] vessels=new Node3D[3];
    readonly MeshInstance3D[] sails=new MeshInstance3D[3];
    Node3D rival=null!,cove=null!,hero=null!;
    HarborLife harbor=null!;
    Vector2 camera,lead;
    float size=9,night=.68f;
    public float Clock {get;private set;}
    public Vector2 Project(V2 p,float height=0)=>stage.Screen(p,height)-(GetViewport().GetVisibleRect().Size-new Vector2(1440,900))*.5f;
    public V2 Aim(Vector2 p,V2 from)=>stage.WorldPoint(p)-from;
    public override void _Ready()
    {
        AddChild(stage);
        AddChild(islands);
        AddChild(beast);
        AddChild(gate);
        foreach(var p in new Archipelago().Islands)
        {
            var art=EnvironmentArt3D.Build(p);
            if(art is HarborLife port) harbor=port;
            if(art is Whirlpool3D pool) pools.Add(pool);
            islands.AddChild(art);
            coast.Add(art);
        }
        for(int i=0;i<3;i++)
        {
            AddChild(vessels[i]=ActorArt3D.Boat(3,1,i,false,i==1));
            sails[i]=vessels[i].GetNode<MeshInstance3D>("Sculpture/MainSail");
        }
        AddChild(rival=ActorArt3D.Boat(5,1,1,true));
        AddChild(cove=EnvironmentArt3D.QuietKeys());
        AddChild(hero=CaptainArt.Build());
        camera=new(-391,-382);
    }
    public void Advance(float dt,Regatta race,int rig,bool sailing,Cove? beach,bool still)
    {
        Clock+=dt;
        hero.Visible=cove.Visible=beach!=null;
        islands.Visible=beach==null;
        for(int i=0;i<vessels.Length;i++) vessels[i].Visible=i==rig;
        var boat=vessels[rig];
        Vector2 focus;
        float zoom;
        V2 at;
        var facing=V2.UnitX;
        float power=0;
        if (!sailing || !race.Chase) beast.Visible=false;
        if (!sailing) gate.Visible=false;
        else gate.Advance(race);
        rival.Visible=false;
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
            power=race.Power;
            at=race.Position;
            facing=race.Heading;
            lead=lead.Lerp(NauticalPalette.G(race.Forward)*(still?140:race.Speed*.43f),1-MathF.Exp(-dt*6));
            focus=NauticalPalette.G(at)+lead;
            zoom=still ? 15.8f : 10.65f+power*6.42f+race.Surge*.88f+race.Flight*.84f;
            if (race.Chase) { beast.Follow(race); zoom+=2; focus-=lead*.48f; }
            if (race.Time is >14 and <62 && Math.Abs(race.Lead)<1250)
            {
                var other=at-race.Forward*race.Lead+new V2(-race.Forward.Y,race.Forward.X)*237;
                rival.Visible=race.World.Clear(other,other);
                rival.Position=NativeStage3D.Point(other);
                rival.Rotation=new(0,-MathF.Atan2(facing.X,-facing.Y),0);
                ActorArt3D.AnimateBoat(rival,Clock,6,0);
            }
        }
        else
        {
            at=Archipelago.Spawn;
            focus=new Vector2(-391,-382);
            zoom=9.62f;
            lead=default;
        }
        if (dt==0 || !sailing && (focus-camera).Length()>900) { camera=focus;size=zoom; }
        camera=camera.Lerp(focus,1-MathF.Exp(-dt*(sailing?10:6)));
        size=Mathf.Lerp(size,zoom,1-MathF.Exp(-dt*4));
        night=Mathf.MoveToward(night,sailing ? .04f+race.Storm*.85f+(race.Chase?.33f:0) : .68f,dt*.34f);
        var shake=still || !sailing ? default:Vector2.FromAngle(Clock*121)*race.Shake*9;
        stage.Follow(camera+shake,size*GetViewport().GetVisibleRect().Size.Y/900,sailing ? power*.19f:0);
        stage.Advance(Clock,night,sailing ? race.Storm:0);
        for(int i=0;i<coast.Count;i++)
        {
            var p=race.World.Islands[i];
            var reach=NauticalPalette.G(p.Position)-camera;
            coast[i].Visible=Math.Abs(reach.X)<size*108+p.Radius+150 && Math.Abs(reach.Y)<size*88+p.Radius+387;
            coast[i].Position=NativeStage3D.Point(p.Position);
        }
        stage.SetWhirlpools(beach==null ? pools : Array.Empty<Whirlpool3D>());
        harbor.Animate(Clock,0);
        boat.Position=NativeStage3D.Point(at,sailing?race.Flight*1.47f:0);
        boat.Rotation=new(sailing ? race.Flight*.16f:0,-MathF.Atan2(facing.X,-facing.Y),sailing ? -race.Bank*.32f : 0);
        sails[rig].SetInstanceShaderParameter("canvas_wind",new Vector2(power,power*.6f));
        ActorArt3D.AnimateBoat(boat,Clock,sailing ? race.Speed*.01f:0,0);
    }
}
