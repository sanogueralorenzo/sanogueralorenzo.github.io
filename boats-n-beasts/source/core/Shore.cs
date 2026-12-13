using System.Numerics;
namespace BoatsNBeasts.Core;

[Flags]
public enum Blessing { None = 0, Storm = 1, Tide = 2, Ember = 4 }

public sealed partial class Shore
{
    public const float Reach = 115, DashDelay = .85f;
    const float Lunge = 18;
    const float DashDuration = .18f, DashRange = 156;
    public static readonly Vector2 Beacon = new(0, -340);
    static readonly (Vector2 Position, float Radius)[][] Rocks =
    [
        [(new(-232, 80), 52), (new(215, -112), 48)],
        [(new(-254, -155), 48), (new(230, -80), 55), (new(-80, 172), 50)],
        [(new(-295, 130), 45), (new(295, 130), 45)]
    ];
    public static IReadOnlyList<(Vector2 Position, float Radius)> Obstacles(int island) => Rocks[island];

    public Vector2 Position = Headlands.Jetty, Velocity;
    public float Heading, Invulnerable, DashCooldown, DashTime, Strike, Hurt, Riposte;
    public float DamageTaken { get; private set; }
    public int Kills { get; private set; }
    public bool Clear { get; private set; }
    public readonly List<Enemy> Enemies = new();
    public readonly List<AttackCue> Warnings = new();
    public Headlands Map { get; }
    public float CounterWindow => Tea ? .35f : .25f;
    public float DodgeDelay => Honey ? .58f : DashDelay;
    public Crossing? Ladder => !Flying && Exploring ? Map.LadderAt(Position) : null;
    public bool Climbing => Ladder.HasValue;
    public bool Exploring => Wave == 0 || Clear;
    public Stop DeliveryStop
    {
        get
        {
            if (!Exploring) return Stop.None;
            if (Secret==Secret.Relay && HasCatch && !passedMarket && Vector2.DistanceSquared(Position,Site(Stop.Market))<520*520)
                return Stop.Market;
            if (island==2 && !Released && !visitedOverlook &&
                (Lantern ? Map.UphillArea(Position) is 13 or 14 or 15 : Map.OnOverlookTrail(Position))) return Stop.Vista;
            if (island==0 && !WonTrawl && !Flying)
            {
                int area = Map.UphillArea(Position);
                if (area>=16 || AskedRoe && area is 0 or 2 && !BeaconLit && !HasCatch && !Delivering)
                    return CutRope==Stop.EastRope || CutRope==Stop.None && Position.X<Map.Areas[17].Center.X ? Stop.WestRope : Stop.EastRope;
            }
            bool shrine = AskedWren && !Mail && !Flying;
            bool cook = (Delivering || HasCatch) && !passedCook;
            bool loom = (AskedLark || HasSilk) && !Sewn;
            if (!shrine && !cook && !loom) return Stop.None;
            var point = Flying ? Destination : Position;
            return (loom && HasSilk ? Map.LoomArea(point) : Map.UphillArea(point)) switch
            {
                14 or 15 when loom => HasSilk ? Stop.Weaver : Stop.Silk,
                6 or 7 or 8 or 9 when shrine => Stop.Letter,
                7 or 8 when Delivering && !visitedKite => Stop.Kite,
                15 or 12 when Delivering && !BeaconLit && !Sailcloth && !passedCloth => Stop.Canvas,
                0 or 2 when cook => Stop.Cook,
                _ => Stop.None
            };
        }
    }

    public Vector2 Waypoint(bool back)
    {
        var offset = Position-Beacon;
        if (back && offset.Y<0 && MathF.Abs(offset.X)<75 && offset.LengthSquared()<150*150)
            return Beacon + new Vector2(MathF.CopySign(120,offset.X),0);
        if (FlagExit is { } exit) return exit;
        var stop = LocalGoal;
        if (stop!=Stop.None) return Site(stop);
        var delivery = DeliveryStop;
        if ((back && GuideToLoft || delivery==Stop.Canvas) && Vector2.Distance(Position,Map.Areas[12].Center)<Map.Areas[12].Radius)
            return Site(Stop.Canvas);
        if (GuideToOverlook(back))
        {
            var overlook = Map.Areas[Map.Summit.From];
            if (Vector2.Distance(Position,overlook.Center)<overlook.Radius) return Map.Guide(Position,Site(Stop.Vista));
        }
        if (delivery==Stop.Market) return Site(delivery);
        if (delivery is Stop.WestRope or Stop.EastRope && Vector2.Distance(Position,Map.Areas[17].Center)<Map.Areas[17].Radius)
            return Site(delivery);
        if (delivery is Stop.Silk or Stop.Vista && Vector2.Distance(Position,Map.Areas[15].Center)<Map.Areas[15].Radius)
            return Site(delivery);
        if (delivery==Stop.Weaver && Vector2.Distance(Position,Map.Areas[14].Center)<Map.Areas[14].Radius)
            return Site(Stop.Weaver);
        if (delivery==Stop.Letter && Vector2.Distance(Position,Map.Areas[8].Center)<Map.Areas[8].Radius)
            return Site(Stop.Letter);
        if (delivery==Stop.Kite && Vector2.Distance(Position,Map.Areas[7].Center)<Map.Areas[7].Radius)
            return Site(Stop.Kite);
        if (delivery==Stop.Cook && Vector2.Distance(Position,Headlands.Port)<Map.Areas[0].Radius)
        {
            var inn = Site(Stop.Inn);
            return (Position.X-inn.X)*inn.X>0 ? new Vector2(inn.X*.65f,inn.Y+188) : Site(Stop.Cook);
        }
        return Map.Guide(Position,back,GuideToLine,delivery);
    }
    public float Elevation => Flying ? FlightHeight : Exploring ? Map.Height(Position,CarPosition) : Map.Peak;
    readonly int island;
    readonly bool risky;
    readonly Blessing gift;
    readonly List<GameEvent> events;
    SeedRandom random;
    float recovery, comboTime, dashBuffer, strikeBuffer, freeSwing, burnTick, counterWindow;
    Vector2 dashVector, dashStart;
    bool dashHeld, strikeHeld;
    public int Combo { get; private set; }

    public Shore(int island, bool risky, Blessing gift, uint seed, List<GameEvent> events)
    {
        this.island = island;
        this.risky = risky && island == 1;
        this.gift = gift;
        this.events = events;
        random = new(seed ^ (uint)(2307 + island));
        Map = Itinerary.Terrain[Itinerary.Destination(island,risky).Style];
    }

    public void ReleaseStrike()
    {
        strikeHeld = false;
        if (freeSwing<=0 && counterWindow<=0 && Riposte<=0) strikeBuffer = 0;
    }

    public void Tick(float dt, Vector2 move, bool dash, bool attack, bool interacting)
    {
        dt = Math.Clamp(dt, 0, .05f);
        if (dt == 0) return;
        Invulnerable = Math.Max(0, Invulnerable) - dt;
        guardTime = Math.Max(0,guardTime-dt);
        Hurt = Math.Max(0, Hurt - dt);
        bool pending = (attack || strikeBuffer > 0) && Riposte <= 0 && counterWindow > 0 &&
            Warnings.Any(hit => hit.Remaining <= counterWindow && hit.Contains(dashStart));
        counterWindow -= dt;
        Strike = Math.Max(0, Strike - dt);
        if (DashCooldown <= 0 || dashBuffer < DashCooldown) dashBuffer -= dt;
        DashCooldown = Math.Max(0, DashCooldown - dt);
        recovery -= dt;
        comboTime -= dt;
        if (dash && !dashHeld && DashTime <= 0 && !Watching && !Flying)
        {
            dashBuffer = CounterIn <= BraceLead ? BraceLead + .0001f : .12f;
            dashVector = Unit(move, Forward);
        }
        dashHeld = dash;
        if (dashBuffer > 0 && CounterIn <= BraceLead)
        {
            pending = true;
            if (dashBuffer >= DashCooldown) Invulnerable = Math.Max(Invulnerable, DashCooldown);
        }
        if (attack && !strikeHeld && Enemies.Count > 0) freeSwing = .12f;
        else freeSwing -= dt;
        strikeHeld = attack;
        if (attack) strikeBuffer = .12f;
        else if (!pending && (Riposte<=0 || DashTime<=0)) strikeBuffer -= dt;
        if (Hired && !AtGallery && Vector2.DistanceSquared(Position,Site(Crew))>1200*1200) AtGallery = true;
        if (Flying) { Glide(dt); return; }
        if (Map.Cable is { } cable && Ride(cable,dt)) return;
        if (interacting) { StandStill(move); return; }
        if (PlayingSlide && dash)
        {
            Slide = CoinSlide.Idle;
            return;
        }
        if (LookingBack) visitedOverlook = true;
        if (Watch(dt,move)) return;
        Move(dt, move);
        if (risky && Exploring) FollowWreckTrail();
        if (Secret==Secret.Relay && HasCatch && Nearby==Stop.Market) passedMarket = true;
        passedCook = (Delivering || HasCatch) && (passedCook || Nearby==Stop.Cook || BeaconLit && Position.Y>Headlands.Port.Y+235);
        if ((GuideToLoft || Delivering) && Vector2.DistanceSquared(Position,Site(Stop.Canvas)) < 42*42)
        {
            if (BeaconLit) visitedLoft = true;
            else passedCloth = true;
        }
        if (Delivering && Vector2.DistanceSquared(Position,Site(Stop.Kite)) < 45*45) visitedKite = true;
        if (GuideToLine && Vector2.DistanceSquared(Position,Map.RunnerStart) < 46*46) visitedLine = true;
        if (!visitedOverlook && Vector2.DistanceSquared(Position,Site(Stop.Vista)) < 60*60) visitedOverlook = true;
        if (Exploring)
        {
            Riposte = 0;
            if (Map.BellSpan is { } span) RingSpan(span);
            if (Clear || Position.Length() > 449) return;
            passedCook = false;
            StartWave();
            Invulnerable = 1.25f;
            events.Add(new("summit",Position));
            return;
        }
        if (!pending && strikeBuffer > 0 && recovery <= 0 && DashTime <= 0 && (Enemies.Count > 0 || risky && InSignal)) Slash();
        if (DashTime <= 0 || strikeBuffer <= 0) Riposte = Math.Max(0, Riposte - dt);
        if (!risky && InSignal) ChargeSignal(dt);
        if (gift.HasFlag(Blessing.Ember)) Burn(dt);
        AdvanceEncounter(dt);
    }

    bool visitedKite, passedCook, passedMarket, passedCloth, visitedOverlook, visitedLoft, visitedLine;
    internal bool GuideToOverlook(bool back) => island!=2 && !back && !visitedOverlook;
    public bool GuideToLoft => island==0 && BeaconLit && !visitedLoft;
    public bool GuideToLine => !visitedLine && CanSlide;
    float ride;
    Vector2 boarding;
    bool descending;
    public bool Riding => ride>0;
    public float CarPosition { get; private set; }

    bool Ride(Crossing cable,float dt)
    {
        if (!Riding)
        {
            float progress = cable.Progress(Position);
            CarPosition = progress<.5f ? 0 : cable.UpperStation;
            if (progress<.015f || progress>cable.UpperStation-.015f || Vector2.Distance(Position,cable.Nearest(Position))>cable.Width) return false;
            boarding = Position;
            descending = progress>.5f;
            Heading = Angle(descending ? cable.Start-cable.End : cable.End-cable.Start);
            Velocity = default;
            DashTime = 0;
            events.Add(new("lift",Position));
        }
        dashBuffer = 0;
        ride = Math.Min(1,ride+dt/3.2f);
        float t = ride*ride*(3-2*ride);
        CarPosition = (descending ? 1-t : t)*cable.UpperStation;
        var platform = Vector2.Lerp(cable.Start,cable.End,CarPosition);
        float step = Math.Min(1,ride*12);
        Position = Vector2.Lerp(boarding,platform,step*step*(3-2*step));
        if (ride==1)
        {
            ride = 0;
            events.Add(new("moor",Position));
        }
        return true;
    }

    static Vector2 Unit(Vector2 v, Vector2 fallback) => v.LengthSquared() > .0001f ? Vector2.Normalize(v) : fallback;
    static float Angle(Vector2 v) => MathF.Atan2(v.X, -v.Y);
    Vector2 Forward => new(MathF.Sin(Heading), -MathF.Cos(Heading));

    Vector2 OnLand(Vector2 p, float radius)
    {
        void Slide(Vector2 center, float space)
        {
            if (Vector2.DistanceSquared(p,center) >= space*space) return;
            var step = p-Position;
            var next = Outside(p,center,space);
            if (DashTime<=0 && Vector2.DistanceSquared(next,Position) < step.LengthSquared()*.16f)
            {
                var side = new Vector2(-step.Y,step.X)*.56f;
                next = Outside(p + (Vector2.Dot(side,next-Position)<0 ? -side : side),center,space);
            }
            p = next;
        }
        if (Exploring)
        {
            p = Map.Walk(Position,p);
            void Pass(Stop stop, float space) => Slide(Site(stop),space);
            if (island==2) Pass(Stop.Sal,59);
            if (island==0)
            {
                Pass(Stop.Roe,59);
                Pass(Stop.Post,68);
                Pass(Stop.Tea,62);
            }
            if (Secret==Secret.Relay)
            {
                Pass(Stop.Weaver,58);
                Pass(Stop.Keeper,62);
                Pass(Stop.Market,65);
            }
            if (risky)
            {
                Pass(Stop.Diver,64);
                Pass(Stop.Hunter,64);
            }
            Pass(Stop.Cook,69);
            Pass(Stop.Inn,69);
            Pass(Stop.Rigger,69);
            if (!Dug && Secret!=Secret.Chest) Pass(Stop.Cache,64);
            if (p.LengthSquared() > 552*552) return p;
        }
        float rim = 552 - radius;
        if (!Exploring && p.LengthSquared() > rim * rim) p = Vector2.Normalize(p) * rim;
        p = Outside(p, Beacon, 35 + radius);
        foreach (var (center, size) in Rocks[island])
            if (Seeking || Clear) Slide(center,size+radius);
            else p = Outside(p, center, size + radius);
        return p;
    }

    static Vector2 Outside(Vector2 p, Vector2 center, float radius)
    {
        var d = p - center;
        return d.LengthSquared() < radius * radius ? center + Unit(d, Vector2.UnitY) * radius : p;
    }

    bool StepTo(Vector2 point, float dt)
    {
        Position = OnLand(point,17);
        if (Ladder is not { } path) return false;
        var axis = Vector2.Normalize(path.End-path.Start);
        float speed = Vector2.Dot(Velocity,axis);
        float along = path.Progress(Position)*path.Length;
        float edge = path.LadderStart + (speed>0 ? 0 : Crossing.LadderSpan);
        float travel = along-edge;
        float limit = path.ClimbSpeed;
        Position += axis*(Math.Clamp(travel,-limit*dt,limit*dt)-travel);
        Velocity = axis*Math.Clamp(speed,-limit,limit);
        Heading = Angle(axis);
        DashTime = dashBuffer = 0;
        return true;
    }

    void Move(float dt, Vector2 move)
    {
        if (move.LengthSquared() > 1) move = Vector2.Normalize(move);
        if (Ladder is { } path)
        {
            var axis = Unit(path.End-path.Start,Vector2.UnitY);
            Heading = Angle(axis);
            DashTime = dashBuffer = 0;
            Velocity = axis * (Vector2.Dot(move,axis)*path.ClimbSpeed);
            Position = Vector2.Lerp(Position,path.Nearest(Position),1-MathF.Exp(-dt*7)) + Velocity*dt;
            return;
        }
        if (dashBuffer > 0 && DashCooldown <= 0)
        {
            dashStart = Position;
            float lead = CounterIn;
            counterWindow = CounterWindow + (lead <= BraceLead ? lead : 0);
            Heading = Angle(dashVector);
            DashTime = DashDuration;
            DashCooldown = DodgeDelay;
            dashBuffer = Strike = 0;
            Invulnerable = Math.Max(Invulnerable, Math.Max(.27f, CounterWindow));
            events.Add(new("dash", Position, DashRange, OnLand(Position + dashVector * DashRange, 17)));
        }
        if (DashTime > 0)
        {
            Velocity = dashVector * (DashRange / DashDuration);
            if (StepTo(Position + Velocity * Math.Min(dt, DashTime),dt)) return;
            DashTime = Math.Max(0, DashTime - dt);
            if (DashTime == 0)
            {
                Velocity = dashVector * 190;
                if (!Exploring && gift.HasFlag(Blessing.Tide))
                {
                    events.Add(new("tidalWave", Position, 160));
                    foreach (var enemy in Enemies)
                    {
                        if (enemy.Emerging || Vector2.Distance(enemy.Position, Position) >= 160 + enemy.Radius) continue;
                        if (gift.HasFlag(Blessing.Storm)) events.Add(new("lightning",Position,0,enemy.Position));
                        Hit(enemy, gift.HasFlag(Blessing.Storm) ? 46 : 32);
                    }
                }
            }
            return;
        }
        if (Exploring && move!=default) move = Map.FollowTrail(Position,move);
        if (move.LengthSquared() > .01f && Strike <= 0) Heading = Angle(move);
        Velocity = Vector2.Lerp(Velocity, move * (Strike > 0 ? 165 : 235), 1 - MathF.Exp(-23 * dt));
        var step = Position + Velocity * dt;
        if (!Exploring)
            foreach (var e in Enemies)
            {
                if (e.Emerging) continue;
                bool boss = e.Kind == EnemyKind.Vesper;
                float space = boss ? 144 : e.Radius + 24;
                float gap = Vector2.Distance(Position,e.Position);
                if (boss && gap < 12 && dashVector != default) step = e.Position + Unit(Position-e.Position,dashVector);
                float separate = gap + (boss ? 500 : 125)*dt;
                step = Outside(step,e.Position,Math.Min(space,separate));
            }
        StepTo(step,dt);
    }

    const float FinisherReach = Reach + 35;
    bool CanEcho => riposteSource is { Health: > 0, Emerging: false } && Enemies.Contains(riposteSource);
    public bool CounterReady => CanEcho || risky && InSignal || StrikeTarget(FinisherReach,false,true).Target != null;

    (Enemy? Target, Vector2 Landing) StrikeTarget(float reach, bool strikingSignal, bool counter)
    {
        float range = strikingSignal && counter ? reach : reach + Lunge;
        var landing = Position;
        Enemy? target = null;
        float best = float.MaxValue;
        foreach (var e in Enemies)
        {
            if (e.Health <= 0 || e.Emerging) continue;
            var to = e.Position - Position;
            float gap = to.Length() - e.Radius;
            float score = gap - 25 * Vector2.Dot(Unit(to, Forward), Forward);
            if (gap > range || score >= best) continue;
            if (!strikingSignal)
            {
                var step = OnLand(Position + Unit(to, Forward) * Math.Clamp(gap - reach + 12, 0, 20), 17);
                if (Vector2.Distance(step, e.Position) > reach + e.Radius) continue;
                landing = step;
            }
            best = score;
            target = e;
        }
        return (target,landing);
    }

    void Slash()
    {
        bool counter = Riposte > 0;
        int next = counter ? 3 : comboTime <= 0 ? 1 : Combo % 3 + 1;
        float reach = next == 3 ? FinisherReach : Reach;
        bool strikingSignal = risky && InSignal;
        var (target,landing) = StrikeTarget(reach,strikingSignal,counter);
        bool echo = counter && target == null && CanEcho;
        if (echo) target = riposteSource;
        if (target == null && !strikingSignal && (counter || freeSwing <= 0)) return;
        Combo = next;
        comboTime = .78f;
        strikeBuffer = Riposte = 0;
        Strike = .22f;
        if (counter) Invulnerable = Math.Max(Invulnerable, Strike);
        recovery = Combo == 3 && !echo ? .48f : .32f;
        if (strikingSignal && !echo) Heading = Angle(Unit(Signal!.Value - Position, Forward));
        else if (target != null)
        {
            Heading = Angle(Unit(target.Position - Position, Forward));
            if (echo) events.Add(new("echo", Position, 0, target.Position));
            else Position = landing;
        }
        if (strikingSignal) ChargeSignal(1);
        var aim = Forward;
        Enemy? struck = null;
        foreach (var e in Enemies)
        {
            if (e.Health <= 0 || e.Emerging) continue;
            var to = e.Position - Position;
            if (echo ? e != target : to.Length() > reach + e.Radius || Combo != 3 && Vector2.Dot(to, aim) < -e.Radius) continue;
            if (struck == null || e == target) struck = e;
            Hit(e, (counter ? 54 : Combo == 3 ? 32 : 16) * (Rigged ? 1.15f : 1), contact: e.Position - Unit(to,aim)*e.Radius);
            if (e.Kind != EnemyKind.Vesper && e.Telegraph <= 0)
                e.Position = OnLand(e.Position + Unit(to, aim) * (Combo == 3 ? 24 : 6), e.Radius);
        }
        events.Add(new(counter && (strikingSignal || struck != null) ? "counter" : "slash", Position, Combo, Position + aim * reach));
        if (gift.HasFlag(Blessing.Storm) && struck != null)
        {
            Enemy? other = null;
            float distance = 350;
            foreach (var e in Enemies)
            {
                if (e == struck || e.Health <= 0 || e.Emerging) continue;
                float gap = Vector2.Distance(struck.Position, e.Position);
                if (gap >= distance) continue;
                other = e;
                distance = gap;
            }
            if (other != null)
            {
                events.Add(new("lightning", struck.Position, 0, other.Position));
                Hit(other, 18);
            }
            else if (struck.Health > 0 && Combo==3)
            {
                events.Add(new("lightning",Position,0,struck.Position));
                Hit(struck,24);
            }
        }
    }

    void Burn(float dt)
    {
        burnTick -= dt;
        if (burnTick > 0) return;
        burnTick += .45f;
        foreach (var e in Enemies)
        {
            if (e.Health <= 0 || e.Burn <= 0) continue;
            e.Burn = Math.Max(0, e.Burn - .45f);
            events.Add(new("ember", e.Position));
            Hit(e, 7, false);
        }
    }

    void Hit(Enemy e, float damage, bool ignite = true, Vector2? contact = null)
    {
        if (e.Health <= 0) return;
        if (ignite && gift.HasFlag(Blessing.Ember)) e.Burn = 1.8f;
        e.Health -= damage;
        if (ignite)
        {
            e.HitFlash = .12f;
            events.Add(new("hit", contact ?? e.Position, damage));
        }
        if (e.Health > 0) return;
        Kills++;
        events.Add(new("kill", e.Position, e.Kind == EnemyKind.Vesper ? 2 : 1));
    }
}
