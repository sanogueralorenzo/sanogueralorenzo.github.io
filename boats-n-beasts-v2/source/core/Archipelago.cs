using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class Archipelago
{
    const float Spacing = 1600;
    public const float BaseWhirlpoolRadius = 172;
    public static readonly Place Harbor = new("home",PlaceKind.Harbor,new(-120,-490),280,147);
    public static readonly Vector2 Spawn = new(195,-195);
    readonly uint seed;
    readonly bool landmarks;
    readonly StarAtlas? atlas;
    int column,row;
    public bool FairWind=>atlas?.FairWind==true;
    public Star Carrying=>atlas?.Carrying??Star.None;
    public bool CanCall=>Carrying==Star.None;
    public bool InWind(Vector2 position)=>atlas?.InWind(position+Origin)==true;
    public Vector2 Origin => new(column*Spacing,row*Spacing);
    public Vector2 Port => Harbor.Position-Origin;
    public Vector2 Berth => Spawn-Origin;
    public Dictionary<string,Place> Islands { get; private set; } = new();

    public Archipelago(uint seed,bool landmarks=false,StarAtlas? atlas=null)
    {
        this.atlas=atlas;
        this.seed=seed;
        this.landmarks=landmarks;
        Populate(Vector2.Zero);
    }

    public Vector2 Center(Vector2 at)
    {
        if (Math.Abs(at.X)<1000 && Math.Abs(at.Y)<1000) return default;
        int dx=(int)MathF.Round(at.X/Spacing), dy=(int)MathF.Round(at.Y/Spacing);
        column+=dx;
        row+=dy;
        var shift=new Vector2(dx*Spacing,dy*Spacing);
        Populate(shift);
        return shift;
    }

    void Populate(Vector2 shift)
    {
        var nearby=new Dictionary<string,Place>(25);
        for (int y=row-2;y<=row+2;y++)
        for (int x=column-2;x<=column+2;x++)
        {
            string id=x==0 && y==0 ? Harbor.Id : $"{seed}:{x}:{y}";
            if (Islands.TryGetValue(id,out var previous))
                nearby.Add(id,previous with {Position=previous.Position-shift});
            else if (Generate(id,x,y) is { } place)
                nearby.Add(id,place);
        }
        Islands=nearby;
    }

    readonly record struct Site(PlaceKind Kind,Vector2 Offset,float Radius,uint Style,float Priority,uint? Flock)
    {
        public float Reach => Radius*(Kind==PlaceKind.Whirlpool ? 1.125f : 1.04f);
    }

    Site Candidate(int x,int y)
    {
        if (x==0 && y==0) return new(Harbor.Kind,Harbor.Position,Harbor.Radius,Harbor.Style,0,null);
        var rng=new SeedRandom(SeedRandom.Hash(SeedRandom.Hash(seed,x,0),0,y));
        uint style=rng.Next();
        if (x==1 && y==0) return new(PlaceKind.Island,new(-150,-675),rng.Range(330,390),style,0,null);
        var isle=SeaChart.Site(x,y);
        if (isle==Isle.Moonwell || landmarks && isle!=Isle.None)
        {
            var offsetFromCell=SeaChart.Location(isle)-new Vector2(x,y)*Spacing;
            return new(PlaceKind.Island,offsetFromCell,rng.Range(450,555),style,0,null);
        }
        var offset=new Vector2(rng.Index(1041)-520,rng.Index(1041)-520);
        var kind=rng.Unit() switch { <.12f=>PlaceKind.Whirlpool, <.16f=>PlaceKind.Rock, _=>PlaceKind.Island };
        var (radius,priorityScale)=kind switch
        {
            PlaceKind.Whirlpool=>(BaseWhirlpoolRadius*rng.Range(1,3),1f),
            PlaceKind.Rock=>(72f,1f),
            _=>IslandSize(rng.Unit())
        };
        uint? flock=kind==PlaceKind.Island && rng.Unit()<.24f ? rng.Next() : null;
        if (radius>=900) offset*=.5f;
        return new(kind,offset,radius,style,rng.Next()*priorityScale,flock);
    }

    Place? Generate(string id,int x,int y)
    {
        var site=Candidate(x,y);
        uint? flock=site.Flock;
        for (int dy=-2;dy<=2;dy++)
        for (int dx=-2;dx<=2;dx++)
        {
            if (dx==0 && dy==0) continue;
            var other=Candidate(x+dx,y+dy);
            float distance=(new Vector2(dx,dy)*Spacing+other.Offset-site.Offset).LengthSquared();
            float gap=site.Kind==PlaceKind.Whirlpool && other.Kind==PlaceKind.Whirlpool
                ? 2400 : site.Reach+other.Reach+320;
            bool earlier=dy<0 || dy==0 && dx<0;
            if (distance<gap*gap && (other.Priority<site.Priority || earlier && other.Priority==site.Priority)) return null;
            if (distance<2600*2600 && (other.Flock<flock || earlier && other.Flock==flock)) flock=null;
        }
        var at=new Vector2(x-column,y-row)*Spacing+site.Offset;
        return new(id,site.Kind,at,site.Radius,site.Style) {
            Flock=flock,
            Isle=landmarks?SeaChart.Site(x,y):Isle.None,
            Home=atlas?.At(at+Origin),
            NaturalSong=site.Kind==PlaceKind.Island && (x==1 && y==0 ||
                site.Radius is >=300 and <650 && (x!=1 || y!=1) && site.Style%9==0 && (!landmarks || SeaChart.Site(x,y)==Isle.None))
        };
    }

    static (float Radius,float PriorityScale) IslandSize(float roll) => roll switch
    {
        < .08f => (float.Lerp(240,300,roll/.08f),16f),
        < .52f => (float.Lerp(300,420,(roll-.08f)/.44f),1f),
        < .84f => (float.Lerp(420,600,(roll-.52f)/.32f),.375f),
        < .98f => (float.Lerp(600,900,(roll-.84f)/.14f),.20f),
        _ => (float.Lerp(900,OceanWorld.MaxIslandRadius,(roll-.98f)/.02f),.11f)
    };
}
