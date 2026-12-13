namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    readonly HashSet<Stop> lights = [];
    public int Lights => lights.Count;
    public bool Charter, Hired;
    public bool Chorus => island==2 && Lights==3;
    public bool HasLight(Stop stop) => lights.Contains(stop);
    public bool Present(Stop stop) => Exploring && stop switch
    {
        Stop.Cook or Stop.Rigger => true,
        Stop.Keeper => Secret==Secret.Relay,
        Stop.Tea => island==0,
        Stop.Post => island==0,
        Stop.Diver or Stop.Hunter => risky,
        Stop.Angler => !Fishing && !Caught,
        Stop.Cache => Secret==Secret.Chest && !Dug,
        _ => HasLight(stop) || Available(stop)
    };
    bool OnTrail(Stop stop) => stop switch
    {
        Stop.EastGate or Stop.Roof or Stop.Garden or Stop.WestGate => Secret==Secret.Relay,
        Stop.Shell or Stop.Conch or Stop.Pearl => island==2,
        _ => false
    };
    public void Kindle(Stop stop)
    {
        lights.Add(stop);
        events.Add(new(Lights==4 || Chorus ? "signal" : $"note{Lights}",Site(stop)));
    }
}

public sealed partial class Voyage
{
    public bool PipsBell { get; private set; }

    void Explore(Shore shore,Stop stop)
    {
        void Tell(string kind) => Events.Add(new(kind,shore.Position));
        switch (stop)
        {
            case Stop.Shell or Stop.Pearl or Stop.Conch when shore.Chorus:
                shore.TakeFlight();
                break;
            case Stop.Charter:
                shore.Charter = true;
                Tell("charter");
                break;
            case Stop.Diver or Stop.Hunter:
                if (!shore.Charter) Tell("articles");
                else
                {
                    shore.Hired = true;
                    Weapons[stop==Stop.Diver ? 2 : 1]++;
                    Tell(stop==Stop.Diver ? "diver" : "hunter");
                }
                break;
            default:
                shore.Kindle(stop);
                if (shore.Lights==4) SilverEarned += 3;
                Tell(stop switch
                {
                    Stop.Shell => "shell", Stop.Conch => "conch", Stop.Pearl => "pearl",
                    _ => shore.Lights==4 ? "festival" : "kindle"
                });
                break;
        }
    }
}
