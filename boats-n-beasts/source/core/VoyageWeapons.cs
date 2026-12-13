using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Voyage
{
    public int ArcaneCasts { get; private set; }
    public bool TooSlowForMines => Velocity.Length() < Speed * .2f;
    public int MinesDropped { get; private set; }
    public int MinesExploded { get; private set; }
    public int CannonRicochets { get; private set; }
    public int HarpoonPulls { get; private set; }

    Enemy? NearestTarget(Vector2 point, float range, bool includeRadius = false)
    {
        Enemy? nearest = null;
        float closest = float.MaxValue;
        foreach (var e in Enemies)
        {
            if (e.Health <= 0) continue;
            float distance = Vector2.DistanceSquared(e.Position,point);
            float limit = includeRadius ? range + e.Radius : range;
            if (distance >= closest || distance >= limit * limit) continue;
            closest = distance;
            nearest = e;
        }
        return nearest;
    }

    void UpdateWeapons(float dt)
    {
        var forward = new Vector2(MathF.Sin(Heading), -MathF.Cos(Heading));
        for (int w = 0; w < Weapons.Length; w++)
        {
            Cooldowns[w] = Math.Max(0, Cooldowns[w] - dt * FireRateMultiplier);
            int rank = Weapons[w];
            if (rank == 0 || Cooldowns[w] > 0 || Shots.Count >= 360) continue;
            if (w == 2)
            {
                if (TooSlowForMines || Shots.Count(s => !s.Hostile && s.Kind == WeaponKind.Mine && s.Life > 0) >= 8) continue;
                var stern = Position - forward * 70;
                if (!World.IsWater(stern, 12)) continue;
                Shots.Add(new() { Kind = WeaponKind.Mine, Position = stern, Previous = stern, Damage = 48 * rank, Life = 10, Radius = (109+(rank-1)*30)*Area });
                MinesDropped++; Events.Add(new("mineDrop",stern));
            }
            else
            {
                float range = w == 4 ? WhirlpoolRadius : w == 3 ? CoilRadius : 570;
                var target = NearestTarget(Position,range,w == 4);
                if (target == null) continue;
                float damage = w switch { 0 => 15, 1 => 23 * rank, 4 => 12 * rank, 5 => 26, _ => 23 * rank };
                if (w == 5)
                {
                    var aim = OceanWorld.Unit(target.Position-Position);
                    for (int orb = 0; orb < rank; orb++)
                    {
                        float spread = (orb-(rank-1)/2f)*.3f;
                        var dir = new Vector2(aim.X*MathF.Cos(spread)-aim.Y*MathF.Sin(spread),aim.X*MathF.Sin(spread)+aim.Y*MathF.Cos(spread));
                        var start = Position + dir*55;
                        Shots.Add(new() { Kind=WeaponKind.Arcane, Position=start, Previous=start, Velocity=dir*400, Damage=damage, Life=2.4f, Radius=9 });
                    }
                    ArcaneCasts++;
                    Events.Add(new("arcane", Position));
                }
                else if (w == 4)
                {
                    Events.Add(new("aura", Position, range));
                    foreach (var e in Enemies) if (e.Health > 0 && Vector2.Distance(e.Position,Position) < range + e.Radius) Hit(e,damage);
                }
                else if (w == 3)
                {
                    Vector2 from = Position; var chain = new HashSet<int>(); Enemy? hit = target;
                    for (int i = 0; i < 2 + rank && hit != null; i++)
                    {
                        chain.Add(hit.Id); Events.Add(new("arc", from, 0, hit.Position)); Hit(hit, damage);
                        from = hit.Position;
                        hit = Enemies.Where(e => e.Health > 0 && !chain.Contains(e.Id) && Vector2.DistanceSquared(e.Position,from) < MathF.Pow(180*Area,2)).OrderBy(e => Vector2.DistanceSquared(e.Position,from)).FirstOrDefault();
                    }
                }
                else
                {
                    var mount = Position + forward * 48;
                    var dir = OceanWorld.Unit(target.Position-mount);
                    int count = w == 0 ? rank : 1;
                    for (int i=0;i<count;i++)
                    {
                        var start = mount + dir*24 + new Vector2(-dir.Y,dir.X)*((i-(count-1)/2f)*9);
                        Shots.Add(new() { Kind=(WeaponKind)w, Position=start, Previous=start, Velocity=dir*(w==1?580:650), Damage=damage, Life=w==0?2.4f:1.15f, Radius=6, Pierce=w==1?1:0, Bounces=w==0?1:0 });
                    }
                    Events.Add(new(w==0?"shot":"harpoon",mount));
                }
            }
            Cooldowns[w] = (w==0?.85f:w==1?1.1f:w==2?1.65f:w==4?.6f:w==5?1.3f:1.25f)
                / (1+ReloadRank*.12f);
        }
    }
    static float SegmentDistance(Vector2 p,Vector2 a,Vector2 b)
    {
        var v=b-a; float t=v.LengthSquared()>0?Math.Clamp(Vector2.Dot(p-a,v)/v.LengthSquared(),0,1):0;
        return Vector2.Distance(p,a+t*v);
    }
    void UpdateShots(float dt)
    {
        foreach (var s in Shots)
        {
            if (s.Life<=0) continue;
            if (s.Kind == WeaponKind.Arcane && !s.Hostile)
            {
                var target = NearestTarget(s.Position,650);
                if (target != null) s.Velocity = OceanWorld.Unit(Vector2.Lerp(s.Velocity/400,OceanWorld.Unit(target.Position-s.Position),1-MathF.Exp(-dt*7)))*400;
            }
            s.Previous=s.Position; s.Position+=s.Velocity*dt; s.Life-=dt; s.Age+=dt;
            if (s.Hostile)
            {
                // Boss bombs pass over boats and terrain, then burst at their fixed landing point.
                if (s.Life <= 0)
                {
                    s.Position = s.Target;
                    BossExplosions++;
                    Events.Add(new("bossExplosion", s.Target, s.Radius));
                    if (Vector2.Distance(Position, s.Target) < s.Radius)
                    {
                        float before = Health;
                        DamagePlayer(s.Damage);
                        if (Health < before) BossBlastHits++;
                    }
                }
                continue;
            }
            if (s.Life<=0) continue;
            if (s.Kind==WeaponKind.Mine)
            {
                if (s.Age < .5f) continue;
                var target = NearestTarget(s.Position,290);
                if (target == null) continue;
                var delta = target.Position - s.Position;
                if (delta.Length() > 69 + target.Radius)
                    s.Position = World.Slide(s.Position,s.Position + OceanWorld.Unit(delta) * (62 * dt),12);
                else
                {
                    s.Life=0; MinesExploded++; Events.Add(new("explosion",s.Position,s.Radius));
                    foreach(var e in Enemies) if(e.Health>0 && Vector2.Distance(e.Position,s.Position)<s.Radius+e.Radius) Hit(e,s.Damage);
                }
                continue;
            }
            var obstacle=World.Places.FirstOrDefault(p=>OceanWorld.IsSolid(p) && OceanWorld.Overlap(p,s.Position,2,out _,out _));
            if(obstacle!=null)
            {
                if(s.Kind==WeaponKind.Cannon && s.Bounces>0)
                {
                    OceanWorld.Overlap(obstacle,s.Position,2,out var normal,out _);
                    s.Velocity=Vector2.Reflect(s.Velocity,normal); s.Position=s.Previous+normal*3; s.Bounces--;
                    CannonRicochets++; Events.Add(new("ricochet",s.Position));
                }
                else s.Life=0;
                continue;
            }
            foreach(var e in Enemies)
            {
                if(e.Health<=0 || s.Hit.Contains(e.Id) || SegmentDistance(e.Position,s.Previous,s.Position)>e.Radius+s.Radius) continue;
                s.Hit.Add(e.Id); Hit(e,s.Damage);
                if(s.Kind==WeaponKind.Harpoon && e.Health>0)
                {
                    e.Pull=.4f; HarpoonPulls++; Events.Add(new("pull",Position,Weapons[1],e.Position));
                }
                if(s.Kind==WeaponKind.Cannon && s.Bounces>0)
                {
                    var next=Enemies.Where(other=>other.Health>0 && !s.Hit.Contains(other.Id) && Vector2.DistanceSquared(other.Position,e.Position)<320*320).OrderBy(other=>Vector2.DistanceSquared(other.Position,e.Position)).FirstOrDefault();
                    // An isolated hit ends here; reversing looks like the monster firing back.
                    if(next==null) { s.Life=0; break; }
                    s.Position=e.Position;
                    s.Velocity=OceanWorld.Unit(next.Position-e.Position)*650;
                    s.Bounces--; CannonRicochets++; Events.Add(new("ricochet",s.Position)); break;
                }
                if(s.Pierce--<=0) { s.Life=0; break; }
            }
        }
    }
}
