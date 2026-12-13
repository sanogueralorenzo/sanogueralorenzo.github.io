using System.Numerics;

namespace BoatsNBeasts.Core;

public sealed partial class Shore
{
    int lastBell = -1;
    void RingSpan(Crossing span)
    {
        if (Vector2.DistanceSquared(Position,span.Nearest(Position))>span.Width*span.Width) return;
        float t = span.Progress(Position);
        if (lastBell>=0)
        {
            if (Math.Abs(t-Headlands.BellProgress(lastBell))*span.Length<100) return;
            lastBell = -1;
        }
        for (int i=0;i<3;i++)
        {
            float key = Headlands.BellProgress(i);
            if (Math.Abs(t-key)*span.Length>29) continue;
            lastBell = i;
            events.Add(new("carillon",Vector2.Lerp(span.Start,span.End,key),i+1));
            return;
        }
    }

    readonly HashSet<Stop> lights = [];
    public int Lights => lights.Count;
    public bool Charter, LateCharter, BeaconLit, UsedLine;
    public Stop Crew;
    public bool AtGallery { get; private set; }
    public bool Hired => Crew!=Stop.None;
    bool Recruiting => Charter && !Hired && Exploring && (!BeaconLit || LateCharter);
    public bool ChoosingCrew => Recruiting && !GuideToFlag && Map.UphillArea(Position)==8 && Candidate==Stop.None;
    public Stop Candidate => Recruiting ? Map.CrewTrail(Position) : Stop.None;
    Stop flagTrail;
    public bool GuideToFlag => flagTrail==Stop.GhostFlag && !SalvagedFlag;
    public bool GuideToArticles => flagTrail==Stop.Charter && !ChoosingCrew;
    internal Stop LocalGoal => GuideToFlag ? Stop.GhostFlag : GuideToArticles ? Stop.Charter : Candidate;

    void FollowFlagTrail()
    {
        var deck = Map.Areas[14];
        if (Vector2.Distance(Position,deck.Center)<deck.Radius-80)
        {
            flagTrail = Stop.GhostFlag;
            return;
        }
        foreach (var path in Map.Trails)
        {
            if (path.From!=14 && path.To!=14) continue;
            if (Vector2.Distance(Position,path.Nearest(Position))>path.Width) continue;
            if (path.Progress(Position) is 0 or 1) break;
            float speed = Vector2.Dot(Velocity,Vector2.Normalize(deck.Center-Position));
            if (MathF.Abs(speed)>15)
                flagTrail = speed>0 ? Stop.GhostFlag :
                    path.Ladder && (!Charter || Recruiting) ? Stop.Charter : Stop.None;
            return;
        }
        if (flagTrail==Stop.Charter && !Charter)
        {
            var articles = Site(Stop.Charter)-Position;
            if (articles.Length()<350 && Vector2.Dot(Velocity,Unit(articles,default))>=-15) return;
        }
        flagTrail = Stop.None;
    }

    public bool CanSlide => risky && BeaconLit && !UsedLine && (Hired || Dug) && !Flying && Elevation >= Map.Areas[Map.Summit.From].Height;
    public bool Chorus => island==2 && Lights==3;
    public bool HasLight(Stop stop) => lights.Contains(stop);
    public bool Present(Stop stop) => Exploring && stop switch
    {
        Stop.Cook or Stop.Inn or Stop.Rigger => true,
        Stop.Sal => island==2,
        Stop.Weaver or Stop.Keeper or Stop.Market => Secret==Secret.Relay,
        Stop.Tea => island==0,
        Stop.Post => island==0,
        Stop.Diver or Stop.Hunter => risky,
        Stop.Runner => risky && (Hired || Dug),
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
        events.Add(new(Chorus ? "chorus" : Lights==4 ? "signal" : $"note{Lights}",Site(stop)));
    }
}

public sealed partial class Voyage
{
    public Stop Deckhand { get; private set; }
    public bool GhostFlag { get; private set; }
    public bool PipsBell { get; private set; }

    void Explore(Shore shore,Stop stop)
    {
        void Tell(string kind) => Events.Add(new(kind,shore.Position));
        switch (stop)
        {
            case Stop.Shell or Stop.Pearl or Stop.Conch when shore.Chorus:
                shore.TakeFlight();
                break;
            case Stop.GhostFlag:
                GhostFlag = shore.SalvagedFlag = true;
                Tell("ghostFlag");
                break;
            case Stop.Charter:
                shore.Charter = true;
                shore.LateCharter = shore.BeaconLit;
                Tell("charter");
                break;
            case Stop.Diver or Stop.Hunter:
                if (shore.Hired) Tell(stop==Stop.Diver ? "minnowLine" : "pikeLine");
                else if (!shore.Charter) Tell("articles");
                else
                {
                    Deckhand = shore.Crew = stop;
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
