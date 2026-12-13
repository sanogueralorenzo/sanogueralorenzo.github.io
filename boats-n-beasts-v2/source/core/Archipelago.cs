using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed class Archipelago
{
    const float Spacing = 1270;
    const int Across = 5;
    const float Period = Across * Spacing;
    public static readonly Vector2 Home = new(-120,-490), Spawn = new(195,-195);
    public readonly Place[] Islands;
    readonly Vector2[] origins;
    public Archipelago()
    {
        var map = new List<Place>();
        uint[] styles = [590, 282, 14, 197, 95, 514, 32, 921, 748, 34, 4, 17, 71];
        var rng = new SeedRandom(24016);
        for (int y=-2;y<=2;y++)
        for (int x=-2;x<=2;x++)
        {
            var at = new Vector2(Spacing*x+rng.Range(-240,240),Spacing*y+rng.Range(-300,300));
            var kind = rng.Index(8) switch { 0=>PlaceKind.Whirlpool, 1=>PlaceKind.Rock, _=>PlaceKind.Island };
            float radius = kind switch { PlaceKind.Whirlpool=>172, PlaceKind.Rock=>72, _=>rng.Range(148,305) };
            uint style = styles[map.Count%styles.Length];
            if (x==0 && y==0) { kind=PlaceKind.Harbor; at=Home; radius=280; style=147; }
            if (x==1 && y==0) { kind=PlaceKind.Island; at=new(1110,-670); radius=205; style=282; }
            if (x==1 && y==1) { kind=PlaceKind.Island; at=new(830,348); radius=159; style=921; }
            if (x==2 && y==0) { kind=PlaceKind.Island; at=new(2480,335); radius=282; style=590; }
            if (x==-1 && y==0) { kind=PlaceKind.Whirlpool; at=new(-1050,-30); radius=182; }
            map.Add(new($"{x}:{y}",kind,at,radius,style));
        }
        Islands = map.ToArray();
        origins = Islands.Select(p=>p.Position).ToArray();
    }
    public void Center(Vector2 at)
    {
        for (int i=0;i<Islands.Length;i++)
        {
            Vector2 n = (at-origins[i])/Period;
            Vector2 position = origins[i] + new Vector2(MathF.Round(n.X),MathF.Round(n.Y))*Period;
            if (Islands[i].Position!=position) Islands[i]=Islands[i] with {Position=position};
        }
    }
    public bool Clear(Vector2 from,Vector2 to)
    {
        var d = to-from;
        foreach (var p in Islands)
        {
            if (p.Kind==PlaceKind.Whirlpool) continue;
            var near = from + d*Math.Clamp(Vector2.Dot(p.Position-from,d)/Math.Max(1,d.LengthSquared()),0,1);
            float radius = p.Radius+105;
            if (Vector2.DistanceSquared(near,p.Position)>=radius*radius) continue;
            if (d.LengthSquared()<1 || Vector2.Dot(d,from-p.Position)<=0 || Vector2.DistanceSquared(to,p.Position)<radius*radius) return false;
        }
        return true;
    }
}
