using System.Numerics;
namespace BoatsNBeasts.Core;

public enum Stop { None, Cook, Angler, Inn, Cache, Rigger, Post, Honey, Letter, Kite, Lookout }

public sealed partial class Shore
{
    public Vector2 Site(Stop stop)
    {
        int side = island == 0 || risky ? 1 : -1;
        return stop switch
        {
            Stop.Cook => Headlands.Port + new Vector2(side*183, -29),
            Stop.Inn => Headlands.Port + new Vector2(-side*176,-88),
            Stop.Angler => Map.Areas[2].Center + new Vector2(0,278),
            Stop.Cache => Map.Areas[3].Center + new Vector2(-side*155,40),
            Stop.Rigger => Map.Areas[4].Center + new Vector2(0,-42),
            Stop.Post => Map.Areas[6].Center + new Vector2(-136,96),
            Stop.Honey => Map.Areas[9].Center + new Vector2(-152,36),
            Stop.Letter => Map.Areas[8].Center + new Vector2(0,-166),
            Stop.Kite => Map.Areas[7].Center + new Vector2(165,108),
            Stop.Lookout => Map.Areas[1].Center + new Vector2(-side*153,177),
            _ => default
        };
    }
    public Stop Nearby
    {
        get
        {
            if (!Exploring || Searching || Flying) return Stop.None;
            for (var stop=Stop.Cook;stop<=Stop.Lookout;stop++)
                if (Available(stop) && Vector2.DistanceSquared(Position,Site(stop)) < 114*114) return stop;
            return Stop.None;
        }
    }
    public bool Available(Stop stop) => stop switch
    {
        Stop.Post => island==0 && !Mail,
        Stop.Honey => island==0 && !Honey,
        Stop.Letter => island==0 && !Mail,
        Stop.Kite => island==0 && !Flying,
        Stop.Cook => !Fed || Delivering, Stop.Angler => !Caught, Stop.Inn => !Drank,
        Stop.Cache => !Dug, Stop.Rigger => !Rigged, _ => true
    };
    public bool Mail, Honey, Delivered;
    public bool Delivering => Mail && !Delivered;
    public bool Caught, Fed, Drank, Dug, Rigged, Fishing, Surveying, Asked;
    public float Bobber { get; private set; }
    public bool Bite => Bobber >= 1 && Bobber < 2.14f;
    float wait;

    public void Cast()
    {
        Fishing = true;
        Velocity = default;
        Heading = MathF.PI;
        wait = random.Range(1.35f,3.35f);
        Bobber = 0;
        events.Add(new("cast",Position));
    }

    bool Watch(float dt,Vector2 move)
    {
        if (!Fishing && !Surveying) return false;
        if (move.LengthSquared() > .1f)
        {
            Fishing = Surveying = false;
            return false;
        }
        if (Fishing)
        {
            bool before = Bite;
            Bobber += dt/(Bobber<1 ? wait : 1);
            if (!before && Bite) events.Add(new("bite",Position));
            if (Bobber>=2.14f)
            {
                Fishing = false;
                events.Add(new("miss",Position));
            }
        }
        return true;
    }
}

public sealed partial class Voyage
{
    public int Rigging { get; private set; }
    public int Rations { get; private set; }

    void Treasure(Shore shore)
    {
        shore.Dug = true;
        SilverEarned += 3;
        Events.Add(new("buried",shore.Position));
    }

    void Visit(Shore shore,Stop stop)
    {
        var direction = shore.Site(stop)-shore.Position;
        if (direction.LengthSquared()>1) shore.Heading = MathF.Atan2(direction.X,-direction.Y);
        void Tell(string kind) => Events.Add(new(kind,shore.Position));
        switch (stop)
        {
            case Stop.Cook:
                if (shore.Delivering)
                {
                    shore.Delivered = true;
                    PulseDelay = 4;
                    Tell("delivered");
                    break;
                }
                if (!shore.Caught)
                {
                    shore.Asked = true;
                    Tell("order");
                    break;
                }
                shore.Fed = true;
                SilverEarned += 2;
                Rations++;
                Tell("supper");
                break;
            case Stop.Angler:
                if (!shore.Fishing) shore.Cast();
                else
                {
                    shore.Fishing = false;
                    shore.Caught = shore.Bite;
                    Tell(shore.Caught ? "catch" : "miss");
                }
                break;
            case Stop.Inn:
                shore.Drank = true;
                Heal(22);
                Tell("drink");
                break;
            case Stop.Cache:
                if (shore.Secret==Secret.Chest) Treasure(shore);
                else shore.BeginSearch();
                break;
            case Stop.Rigger:
                if (!shore.Dug) Tell("rig");
                else
                {
                    if (Stage<2) Rigging++;
                    shore.Rigged = true;
                    Tell("fitted");
                }
                break;
            case Stop.Post:
                Tell("post");
                break;
            case Stop.Letter:
                shore.Mail = true;
                Tell("letter");
                break;
            case Stop.Honey:
                shore.Honey = true;
                Tell("honey");
                break;
            case Stop.Kite:
                shore.LaunchKite();
                Tell("kite");
                break;
            case Stop.Lookout:
                shore.Surveying = !shore.Surveying;
                shore.Velocity = default;
                Tell(shore.Surveying ? "view" : "step");
                break;
        }
    }
}
