using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Secret { Chest, Relay, Salvage, Chimes }

public sealed partial class Shore
{
    public Secret Secret => island switch { 0 => Secret.Chest, 2 => Secret.Chimes, _ => risky ? Secret.Salvage : Secret.Relay };
    public bool Searching { get; private set; }
    public int Recovered { get; private set; }
    public float SearchTime { get; private set; }
    public const float RelayTime = 19;
    public const float Period = 1.4f, BeatStart = .66f, BeatEnd = 1.29f;
    public float Rhythm => SearchTime % Period;
    public bool OnBeat => Rhythm is >= BeatStart and <= BeatEnd;
    public Vector2 SearchPoint => Secret switch
    {
        Secret.Relay => Recovered switch { 0 => Map.Areas[2].Center, 1 => Headlands.Port + new Vector2(-38,137), _ => Site(Stop.Inn) },
        Secret.Salvage => Map.Areas[3].Center + (Recovered switch { 0 => new Vector2(165,-91), 1 => new Vector2(-82,197), _ => new Vector2(-137,-122) }),
        _ => Site(Stop.Cache)
    };

    public void BeginSearch()
    {
        Searching = true;
        Recovered = 0;
        SearchTime = 0;
        events.Add(new("search",Position));
    }

    public bool Search(float dt, SailInput input)
    {
        if (Secret!=Secret.Chimes || !input.Interact) SearchTime += dt;
        float gap = Vector2.Distance(Position,SearchPoint);
        if (!Exploring || Secret==Secret.Relay && SearchTime>RelayTime ||
            Secret==Secret.Chimes && gap>123 || Secret==Secret.Salvage && Vector2.Distance(Position,Map.Areas[3].Center)>430)
        {
            Searching = false;
            events.Add(new("missed",Position));
            return false;
        }
        switch (Secret)
        {
            case Secret.Relay:
                if (gap>104) return false;
                break;
            case Secret.Salvage:
                if (gap>Reach || !input.Attack || Strike>0 || DashTime>0) return false;
                Heading = Angle(Unit(SearchPoint-Position,Forward));
                Combo = 3;
                Strike = .22f;
                events.Add(new("slash",Position,Combo,SearchPoint));
                break;
            case Secret.Chimes:
                if (!input.Interact) return false;
                if (!OnBeat)
                {
                    SearchTime = 0;
                    events.Add(new("offbeat",Position));
                    return false;
                }
                SearchTime = 0;
                break;
        }
        events.Add(new($"note{Recovered+1}",SearchPoint));
        Recovered++;
        if (Recovered<3) return false;
        Searching = false;
        return true;
    }
}
