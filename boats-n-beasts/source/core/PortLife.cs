using System.Numerics;
namespace BoatsNBeasts.Core;

public enum CoinSlide { Idle, Rolling, Missed, Won }

public enum Stop { None, Cook, Angler, Inn, Cache, Rigger, Post, Honey, Letter, Kite, EastGate, Roof, Garden, WestGate, Diver, Hunter, Charter, Shell, Conch, Pearl, Tea, Canvas, Vista, Keeper, Runner, Sal, Bottle, Hoard, Market, Net, Silk, Weaver, GhostFlag, Roe, WestRope, EastRope, Corks, Lookout }

public sealed partial class Shore
{
    public const int CiderHealing = 22;

    public Vector2 Site(Stop stop)
    {
        int side = island == 0 || risky ? 1 : -1;
        return stop switch
        {
            Stop.Cache => Map.Areas[3].Center + new Vector2(-side*155,40),
            Stop.Rigger when risky && Dug => Map.RunnerEnd + new Vector2(72,80),
            Stop.Roe => Headlands.Port + new Vector2(-120,142),
            Stop.WestRope => Map.Areas[17].Center + new Vector2(-169,21),
            Stop.EastRope => Map.Areas[17].Center + new Vector2(166,21),
            Stop.Corks => Map.Areas[19].Center + new Vector2(-50,-85),
            Stop.Post => Map.Areas[6].Center + new Vector2(-136,96),
            Stop.Market => new(465,-1415),
            Stop.Bottle => new(-574,950),
            Stop.Silk => Map.Areas[15].Center + new Vector2(-46,-69),
            Stop.Weaver => Map.Areas[14].Center + new Vector2(76,35),
            Stop.GhostFlag => Map.Areas[14].Center + new Vector2(-41,-88),
            Stop.Net => Map.Areas[15].Center + new Vector2(0,-65),
            Stop.Hoard => new(-380,-1635),
            Stop.Honey => Map.Areas[9].Center + new Vector2(-152,36),
            Stop.Letter => Map.Areas[8].Center + new Vector2(0,-166),
            Stop.Kite => Map.Areas[7].Center + new Vector2(165,108),
            Stop.EastGate => Map.Areas[6].Center + new Vector2(-183,-12),
            Stop.Roof => Map.Areas[7].Center + new Vector2(-21,-78),
            Stop.Garden => Map.Areas[8].Center + new Vector2(-19,55),
            Stop.WestGate => Map.Areas[9].Center + new Vector2(-8,35),
            Stop.Diver or Stop.Hunter when AtGallery && stop==Crew => Map.Areas[12].Center + new Vector2(125,70),
            Stop.Diver or Stop.Shell => Map.Areas[7].Center + new Vector2(-128,76),
            Stop.Charter or Stop.Conch => Map.Areas[8].Center + new Vector2(0,-122),
            Stop.Hunter or Stop.Pearl => Map.Areas[9].Center + new Vector2(108,99),
            Stop.Tea => Map.Areas[11].Center + new Vector2(-67,102),
            Stop.Canvas => Map.Areas[12].Center + new Vector2(-54,110),
            Stop.Sal => Map.Areas[6].Center + new Vector2(-58,46),
            Stop.Runner => Map.RunnerStart,
            Stop.Keeper => Map.Areas[11].Center + new Vector2(164,-130),
            Stop.Vista when island==2 => Map.Areas[15].Center + new Vector2(-65,198),
            Stop.Vista => Map.Areas[Map.Summit.From].Center + (risky ? new Vector2(-205,241) : new Vector2(-65,135)),
            Stop.Lookout => Map.Areas[1].Center + new Vector2(-side*153,177),
            _ => Map.PortSite(stop) ?? default
        };
    }
    public Stop Nearby
    {
        get
        {
            if (!Exploring || Searching || Riding || Flying || Climbing) return Stop.None;
            for (var stop=Stop.Cook;stop<=Stop.Lookout;stop++)
            {
                if (!Available(stop)) continue;
                bool offer = stop is Stop.Tea or Stop.Roe or Stop.Corks || AtGallery && stop==Crew || stop==Stop.Keeper && Lights>=2;
                float reach = stop==Stop.Vista && island==0 ? 238 : offer ? 180 : 114;
                if (Vector2.DistanceSquared(Position,Site(stop)) < reach*reach) return stop;
            }
            return Stop.None;
        }
    }
    public bool Available(Stop stop) => stop switch
    {
        Stop.Diver or Stop.Hunter => risky && (stop!=Crew || AtGallery),
        Stop.Charter => risky && !Charter,
        Stop.Tea => island==0 && !Clear && !WonWager && Kettle<=0,
        Stop.Canvas => island==0 && (!Sailcloth || BeaconLit && !Flying),
        Stop.Keeper => Secret==Secret.Relay && !Oiled,
        Stop.Sal => island==2 && !Lantern,
        Stop.Vista => true,
        Stop.Runner => CanSlide,
        Stop.Roe => island==0 && !WonTrawl,
        Stop.WestRope or Stop.EastRope => island==0 && !WonTrawl && CutRope!=stop,
        Stop.Corks => island==0 && !GoldCorks,
        Stop.Post => island==0 && !Mail,
        Stop.Market => Secret==Secret.Relay && !Fed,
        Stop.Bottle => island==0 && !FoundMap,
        Stop.Silk => Secret==Secret.Relay && !HasSilk,
        Stop.Weaver => Secret==Secret.Relay && !Sewn,
        Stop.GhostFlag => risky && !SalvagedFlag,
        Stop.Net => island==0 && !FreedGull,
        Stop.Hoard => FoundMap && !Unearthed,
        Stop.Honey => island==0 && !Honey,
        Stop.Letter => island==0 && !Mail,
        Stop.Kite => island==0 && !Flying,
        Stop.Cook => !Fed || Delivering, Stop.Angler => !Caught, Stop.Inn => !WonCoin || RoundWaiting,
        Stop.Cache => !Dug, Stop.Rigger => !Rigged, Stop.Lookout => true,
        _ => OnTrail(stop) && (!HasLight(stop) || Chorus)
    };
    public const float KettleTime = 2.8f;
    public bool WonWager { get; private set; }
    public float Kettle { get; private set; }

    internal void PourTea()
    {
        Tea = true;
        Kettle = KettleTime;
        events.Add(new("tea",Position));
    }

    internal void TeaWager(float dt)
    {
        if (Kettle<=0) return;
        if (counterWindow<Kettle && Vector2.Distance(Position,Map.Areas[11].Center)>Map.Areas[11].Radius)
        {
            Kettle = 0;
            events.Add(new("leaveTea",Position));
            return;
        }
        Kettle -= dt;
        if (Kettle>0) return;
        WonWager = counterWindow>Kettle;
        events.Add(new(WonWager ? "wager" : "whistle",Position));
    }

    public bool AskedRoe, GoldCorks;
    public bool WonTrawl { get; private set; }
    public Stop CutRope { get; private set; }
    internal void Cut(Stop rope)
    {
        Strike = .22f;
        Combo = 3;
        events.Add(new("slash",Position,3,Site(rope)));
        if (CutRope==Stop.None) CutRope = rope;
        else WonTrawl = true;
    }

    public bool AskedLark, HasSilk, Sewn;
    public bool SalvagedFlag, FreedGull, FoundMap, Unearthed, Mail, Honey, AskedWren, Tea, Sailcloth, LookingBack;
    public bool LetterReturned, Oiled, Released, Guarded;
    public bool Lantern { get; private set; }
    public bool HasCatch => Caught && !Fed;
    public bool Delivering => Mail && !LetterReturned;
    public bool Caught, Fed, Drank, Toasted, Dug, AskedRigger, Rigged, Fishing, Surveying, Surveyed, Asked;
    public float Bobber { get; private set; }
    public const float CastTime = .46f;
    public float CastAge => Bobber<1 ? Bobber*wait : wait+Bobber-1;
    const float BiteWindow = 1.14f;
    public Vector2 FloatPosition => Site(Stop.Angler)+new Vector2(18,242);
    public float BiteRemaining => (1+BiteWindow-Bobber)/BiteWindow;
    public bool Bite => Bobber >= 1 && BiteRemaining > 0;
    float wait;

    public CoinSlide Slide;
    public bool PlayingSlide => Slide is CoinSlide.Rolling or CoinSlide.Missed;
    public bool WonCoin => Slide == CoinSlide.Won;
    public bool RoundWaiting => Rigged && !Toasted;
    public bool OffersSlide => Drank && !RoundWaiting && !WonCoin;
    public float CoinTime;
    public float Coin => 1-MathF.Abs(CoinTime%2-1);
    public float Ring => Secret switch { Secret.Chest => .5f, Secret.Relay => .68f, Secret.Salvage => .39f, _ => .57f };
    public const float RingRadius = .11f;
    public bool InsideRing => MathF.Abs(Coin-Ring)<=RingRadius;
    public bool Watching => Fishing || Surveying || LookingBack || PlayingSlide;
    Vector2 heldDirection;

    public void StandStill(Vector2 move)
    {
        heldDirection = move.LengthSquared() > .1f ? Vector2.Normalize(move) : default;
        Velocity = default;
        DashTime = dashBuffer = 0;
    }

    public void TakeLantern()
    {
        Lantern = true;
        visitedOverlook = false;
    }

    public void Cast()
    {
        Fishing = true;
        Heading = MathF.PI;
        wait = random.Range(1.35f,3.35f);
        Bobber = 0;
        events.Add(new("cast",Position));
    }

    bool Watch(float dt,Vector2 move)
    {
        if (!Watching) return false;
        if (move.LengthSquared() <= .1f) heldDirection = default;
        else if (Vector2.Dot(heldDirection,Vector2.Normalize(move)) < .5f)
        {
            Fishing = Surveying = LookingBack = false;
            if (PlayingSlide) Slide = CoinSlide.Idle;
            return false;
        }
        if (Slide == CoinSlide.Rolling)
        {
            bool inside = InsideRing;
            CoinTime += dt*.6f;
            if (!inside && InsideRing) events.Add(new("tap",Position));
        }
        if (Fishing)
        {
            bool casting = CastAge < CastTime;
            bool before = Bite;
            Bobber += dt/(Bobber<1 ? wait : 1);
            if (casting && CastAge >= CastTime) events.Add(new("bob",FloatPosition));
            if (!before && Bite) events.Add(new("bite",Position));
            if (BiteRemaining<=0)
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
    public int Trawl { get; private set; }
    public bool TrawlFull => haulStage==Stage && Trawl>0;
    int haulStage = -1;
    public bool Veil { get; private set; }
    public bool Gull { get; private set; }
    public bool FirstHaul { get; private set; }
    public int Rigging { get; private set; }
    public const int FishPrice = 2;
    readonly Queue<int> rations = new(3);
    public int Rations => rations.Count;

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
            case Stop.Market:
            case Stop.Cook:
                int payment = shore.HasCatch ? FishPrice : 0;
                if (payment>0)
                {
                    shore.Fed = true;
                    SilverEarned += payment;
                    rations.Enqueue(Stage);
                    if (Stage==0) PipsSupper = true;
                }
                if (shore.Delivering)
                {
                    shore.LetterReturned = true;
                    PipsBell = true;
                    Events.Add(new("delivered",shore.Position,payment));
                }
                else if (payment>0) Events.Add(new("supper",shore.Position,payment));
                else
                {
                    shore.Asked = true;
                    Tell(stop==Stop.Market ? "market" : "order");
                }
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
            case Stop.Inn when shore.Slide == CoinSlide.Rolling:
                shore.Slide = shore.InsideRing ? CoinSlide.Won : CoinSlide.Missed;
                if (shore.WonCoin) SilverEarned++;
                Tell(shore.WonCoin ? "coin" : "rim");
                break;
            case Stop.Inn when shore.OffersSlide:
                shore.Slide = CoinSlide.Rolling;
                shore.CoinTime = 0;
                Tell("slide");
                break;
            case Stop.Inn:
                if (!shore.Drank) Heal(Shore.CiderHealing);
                shore.Drank = true;
                shore.Toasted = shore.Rigged;
                Tell(shore.Toasted ? "toast" : "drink");
                break;
            case Stop.Cache:
                if (shore.Secret==Secret.Chest) Treasure(shore);
                else shore.BeginSearch();
                break;
            case Stop.Rigger:
                if (!shore.Dug)
                {
                    shore.AskedRigger = true;
                    Tell("rig");
                }
                else
                {
                    if (Stage<2) Rigging++;
                    shore.Rigged = true;
                    Tell("fitted");
                }
                break;
            case Stop.Roe:
                shore.AskedRoe = true;
                Tell("roe");
                break;
            case Stop.Corks:
                shore.GoldCorks = true;
                if (shore.WonTrawl) Trawl = 2;
                Tell("corks");
                break;
            case Stop.WestRope or Stop.EastRope:
                shore.Cut(stop);
                if (shore.WonTrawl) Trawl = shore.GoldCorks ? 2 : 1;
                Tell(shore.WonTrawl ? "trawl" : "rope");
                break;
            case Stop.Post:
                shore.AskedWren = true;
                Tell("post");
                break;
            case Stop.Letter:
                shore.Mail = true;
                Tell("letter");
                break;
            case Stop.Bottle:
                shore.FoundMap = true;
                Tell("bottle");
                break;
            case Stop.Silk:
                shore.HasSilk = true;
                Tell("silk");
                break;
            case Stop.Weaver:
                if (!shore.HasSilk)
                {
                    shore.AskedLark = true;
                    Tell("loom");
                }
                else
                {
                    Veil = shore.Sewn = true;
                    Tell("veil");
                }
                break;
            case Stop.Net:
                Gull = shore.FreedGull = true;
                Tell("gull");
                break;
            case Stop.Hoard:
                FirstHaul = shore.Unearthed = true;
                SilverEarned += 2;
                Tell("hoard");
                break;
            case Stop.Honey:
                shore.Honey = true;
                Tell("honey");
                break;
            case Stop.Kite:
                shore.TakeFlight();
                break;
            case Stop.Tea:
                shore.PourTea();
                break;
            case Stop.Canvas:
                shore.Sailcloth = true;
                if (shore.BeaconLit) shore.TakeFlight(true);
                else Tell("canvas");
                break;
            case Stop.Runner:
                shore.UsedLine = true;
                shore.TakeFlight();
                break;
            case Stop.Keeper:
                if (shore.Lights<2) Tell("wick");
                else
                {
                    shore.Oiled = Tailwind = true;
                    Tell("oil");
                }
                break;
            case Stop.Sal:
                shore.TakeLantern();
                Tell("sal");
                break;
            case Stop.Vista:
                if (shore.Lantern && !shore.Released)
                {
                    shore.Released = shore.Guarded = true;
                    Tell("watch");
                }
                shore.LookingBack = !shore.LookingBack;
                shore.Heading = MathF.Atan2(Itinerary.Pier.X-shore.Position.X,shore.Position.Y-Itinerary.Pier.Y);
                if (shore.LookingBack) Tell("vista");
                break;
            case Stop.Lookout:
                shore.Surveyed = true;
                shore.Surveying = !shore.Surveying;
                break;
            default:
                Explore(shore,stop);
                break;
        }
    }
}
