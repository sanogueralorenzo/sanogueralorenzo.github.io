using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class Archipelago
{
    const float Spacing = 1600;
    const int Across = 5;
    const float Period = Across * Spacing;
    public const float BaseWhirlpoolRadius = 172;
    public static readonly Vector2 Home = new(-120,-490), Spawn = new(195,-195);
    public readonly Place[] Islands;
    readonly Vector2[] origins;
    readonly int harbor;
    public Vector2 Port=>Islands[harbor].Position;
    public Vector2 Berth=>Port+(Spawn-Home);
    public Archipelago(uint currentSeed)
    {
        var map = new List<Place>();
        var currents = new List<Place>();
        uint[] styles = [590, 282, 14, 197, 95, 514, 32, 921, 748, 34, 4, 17, 71];
        var rng = new SeedRandom(24016);
        for (int y=-2;y<=2;y++)
        for (int x=-2;x<=2;x++)
        {
            var at = new Vector2(Spacing*x+rng.Range(-240,240),Spacing*y+rng.Range(-300,300));
            var kind = rng.Index(8) switch { 0=>PlaceKind.Whirlpool, 1=>PlaceKind.Rock, _=>PlaceKind.Island };
            float radius = kind switch { PlaceKind.Whirlpool=>0, PlaceKind.Rock=>72, _=>IslandRadius(rng.Unit()) };
            uint style = styles[(map.Count+currents.Count)%styles.Length];
            if (x==0 && y==0) { kind=PlaceKind.Harbor; at=Home; radius=280; style=147; }
            if (x==1 && y==0) { kind=PlaceKind.Island; at=new(1450,-555); radius=275; style=282; }
            if (x==1 && y==1) { kind=PlaceKind.Island; at=new(990,470); radius=240; style=921; }
            if (x==2 && y==0) { kind=PlaceKind.Island; at=new(3150,370); radius=420; style=590; }
            if (x==-1 && y==0) { kind=PlaceKind.Whirlpool; at=new(-1320,-30); radius=0; }
            var place=new Place($"{x}:{y}",kind,at,radius,style);
            if (kind==PlaceKind.Whirlpool) currents.Add(place);
            else map.Add(place);
        }
        var tide=new SeedRandom(currentSeed);
        var small=currents[tide.Index(currents.Count)];
        var distant=currents.Where(p=>Vector2.DistanceSquared(small.Position,NearestCopy(p.Position,small.Position))>=2400*2400).ToArray();
        map.Add(small with {Radius=BaseWhirlpoolRadius*tide.Range(1,2)});
        if (distant.Length>0)
            map.Add(distant[tide.Index(distant.Length)] with {Radius=BaseWhirlpoolRadius*tide.Range(2,3)});
        Islands = map.ToArray();
        harbor=map.FindIndex(p=>p.Kind==PlaceKind.Harbor);
        origins = Islands.Select(p=>p.Position).ToArray();
    }
    static float IslandRadius(float roll) => roll switch
    {
        < .25f => float.Lerp(240,280,roll/.25f),
        < .80f => float.Lerp(280,350,(roll-.25f)/.55f),
        _ => float.Lerp(350,420,(roll-.80f)/.20f)
    };
    public static Vector2 NearestCopy(Vector2 origin,Vector2 at)
    {
        Vector2 n=(at-origin)/Period;
        return origin+new Vector2(MathF.Round(n.X),MathF.Round(n.Y))*Period;
    }
    public void Center(Vector2 at)
    {
        for (int i=0;i<Islands.Length;i++)
        {
            Vector2 position=NearestCopy(origins[i],at);
            if (Islands[i].Position!=position) Islands[i]=Islands[i] with {Position=position};
        }
    }
}
