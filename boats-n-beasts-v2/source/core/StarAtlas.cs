using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Star { None, Calf, Ray }

public sealed record Haven(Vector2 Center,Vector2 Mooring,Star Resident)
{
    public int Index {get;internal set;}
    public string Name
    {
        get
        {
            var rng=new SeedRandom(SeedRandom.Hash(751,(int)Center.X,(int)Center.Y));
            string[] first=["Amber","Frost","Fern","Wren","Jade","Pearl","Coral","Dawn","Misty","Rose","Indigo","Silver"];
            string[] last=["Haven","Rise","Rest","Cove","Reach","Key","Sound","Watch","Sands","Shoal","Bay","Isle"];
            return first[rng.Index(first.Length)]+" "+last[rng.Index(last.Length)];
        }
    }
}

public sealed class StarAtlas
{
    readonly List<Haven> homes=[];
    readonly Dictionary<Vector2,Haven> index=[];
    readonly HashSet<(int A,int B)> winds=[];
    public IEnumerable<(int A,int B)> Winds=>winds;
    public IReadOnlyList<Haven> Homes=>homes;
    public Star Carrying {get;private set;}
    public bool FairWind {get;private set;}
    public Haven? At(Vector2 center)=>index.GetValueOrDefault(center);

    public StarAtlas(Star carrying,float[] data,int[] links)
    {
        Carrying=carrying is Star.Calf or Star.Ray?carrying:Star.None;
        for (int i=0;i+4<data.Length;i+=5)
        {
            var star=(Star)data[i+4];
            if (star is Star.Calf or Star.Ray)
                Add(new(new(data[i],data[i+1]),new(data[i+2],data[i+3]),star));
        }
        for (int i=0;i+1<links.Length;i+=2)
        {
            int a=links[i],b=links[i+1];
            if (a>=0 && a<b && b<homes.Count) winds.Add((a,b));
        }
    }
    public bool Connect(Haven first,Haven next)
    {
        if (first.Resident==next.Resident) return false;
        return winds.Add((Math.Min(first.Index,next.Index),Math.Max(first.Index,next.Index)));
    }
    public bool InWind(Vector2 at)
    {
        foreach(var (a,b) in winds)
        {
            var offset=at-homes[a].Center;
            var span=homes[b].Center-homes[a].Center;
            float t=Math.Clamp(Vector2.Dot(offset,span)/span.LengthSquared(),0,1);
            if ((offset-span*t).LengthSquared()<460*460) return true;
        }
        return false;
    }
    public float[] Pack()
    {
        var data=new float[homes.Count*5];
        int i=0;
        foreach(var home in homes)
        {
            data[i++]=home.Center.X;
            data[i++]=home.Center.Y;
            data[i++]=home.Mooring.X;
            data[i++]=home.Mooring.Y;
            data[i++]=(float)home.Resident;
        }
        return data;
    }
    void Add(Haven home)
    {
        if (!index.TryAdd(home.Center,home)) return;
        FairWind|=homes.Count>0 && homes[0].Resident!=home.Resident;
        home.Index=homes.Count;
        homes.Add(home);
    }
    public bool Receive(Star star)
    {
        if (Carrying!=Star.None) return false;
        Carrying=star;
        return true;
    }
    public Place? Shore(Sailing boat)
    {
        if (Carrying==Star.None || boat.Speed>145 || boat.Impact>0 || boat.CarrierAge<8) return null;
        Place? closest=null;
        float range=245;
        foreach(var place in boat.World.Islands.Values)
        {
            if (place.Kind!=PlaceKind.Island || place.Isle!=Isle.None || place.Sings) continue;
            if (!place.Shape!.Overlap(boat.Position-place.Position,range,out _,out var depth)) continue;
            range-=depth;
            closest=place;
        }
        return closest;
    }
    public Haven? Settle(Sailing boat)
    {
        if (Shore(boat) is not {} shore) return null;
        var home=new Haven(shore.Position+boat.World.Origin,boat.Position-shore.Position,Carrying);
        Add(home);
        shore.Home=home;
        boat.Song.Tune(shore,boat.Position);
        Carrying=Star.None;
        return home;
    }
}
