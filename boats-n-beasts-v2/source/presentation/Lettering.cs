using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Ink = new("101d34"), Panel = new("154055"), Gold = new("ffd174"),
        Ivory = new("fff2d1"), Mint = new("8eefd9"), Red = new("ff725a"), Grey = new("afcbd0");
    readonly Font serif = new SystemFont { FontNames = ["Georgia", "Palatino", "DejaVu Serif"], FontWeight = 700 };
    readonly Font sans = new SystemFont { FontNames = ["Avenir Next", "Trebuchet MS", "DejaVu Sans"], FontWeight = 650 };
    static Color Alpha(Color c, float a) => new(c, Math.Clamp(a, 0, 1));
    static Vector2 Rad(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));
    void Text(string text, float x, float y, int size, Color c, bool display = false, int shadow = 0)
    {
        var font = display ? serif : sans;
        var at = new Vector2(x - font.GetStringSize(text, fontSize: size).X / 2, y + (font.GetAscent(size) - font.GetDescent(size)) / 2).Round();
        if (shadow > 0)
        {
            DrawStringOutline(font, at + new Vector2(0, shadow), text, fontSize: size, size: shadow * 2, modulate: Alpha(Ink, .93f));
            DrawStringOutline(font, at, text, fontSize: size, size: shadow, modulate: Ink);
        }
        DrawString(font, at, text, fontSize: size, modulate: c);
    }
    void Line(Vector2 a, Vector2 b, Color c, float w = 2) => DrawLine(a, b, c, w, true);
    void Disc(Vector2 p, float r, Color c) => DrawCircle(p, r, c, true, -1, true);
    void Ring(Vector2 p, float r, Color c, float w = 2) => DrawArc(p, r, 0, Mathf.Tau, 64, c, w, true);
    void Star(Vector2 p, float r, Color c)
    {
        Vector2[] pts = new Vector2[8];
        for (int i = 0; i < 8; i++) pts[i] = p + Rad(i * Mathf.Pi / 4) * r * (i % 2 == 0 ? 1 : .3f);
        DrawColoredPolygon(pts, c);
    }
    void Rule(float x, float y, float length, Color color)
    {
        Star(new(x, y), 7, color);
        foreach (int sign in new[] { -1, 1 }) Line(new(x + sign * 14, y), new(x + sign * length, y), color, 1.4f);
    }
    void Frame(Rect2 box, Color fill, Color edge, float r = 13, int weight = 2)
    {
        var p = box.Position;
        var q = box.End;
        Vector2[] outline = [new(p.X + r, p.Y), new(q.X - r, p.Y), new(q.X, p.Y + r), new(q.X, q.Y - r),
            new(q.X - r, q.Y), new(p.X + r, q.Y), new(p.X, q.Y - r), new(p.X, p.Y + r), new(p.X + r, p.Y)];
        var light = Alpha(fill.Lerp(Ivory, .064f), fill.A);
        var shade = Alpha(fill.Lerp(Ink, fill == Gold || fill == Ivory ? .17f : .35f), fill.A);
        DrawPolygon(outline, [light, light, light, shade, shade, shade, shade, light, light]);
        if (weight > 0) DrawPolyline(outline, edge, weight, true);
    }
    void Plate(Rect2 box)
    {
        Frame(new(box.Position + new Vector2(0, 5), box.Size), Alpha(Ink, .46f), Ink, 15, 0);
        Frame(box, Ink, new("c49758"), 15);
        Frame(box.Grow(-5), Panel, Alpha(Gold, .38f), 12, 1);
        foreach(int side in new[]{-1,1})
        {
            var p = box.GetCenter() + Vector2.Right * side * (box.Size.X * .5f - 5);
            Disc(p, 8, Ink);
            Star(p, 6, Gold);
            for (int i = -1; i <= 1; i += 2)
                Disc(p + Vector2.Down * i * 13, 1.7f, Gold);
        }
    }
    bool Hot(Rect2 box, Action act)
    {
        bool hot = keyboard ? focus == buttons.Count : box.HasPoint(pointer);
        buttons.Add((box, act));
        return hot;
    }
    void Button(float x, float y, float w, string label, Action act, bool main = false)
    {
        Rect2 box = new(x - w / 2, y - 30, w, 60);
        bool hot = Hot(box, act);
        float dy = hot ? down == buttons.Count - 1 ? 2 : -3 : 0;
        var fill = main ? hot ? Ivory : Gold : hot ? new Color("256174") : Ink;
        var edge = main ? Ivory : hot ? Mint : new Color("6e9298");
        Frame(new(box.Position + Vector2.Down * 5, box.Size), main ? new("a26031") : Alpha(Ink, .5f), Ink, 13, 2);
        box.Position += Vector2.Down * dy;
        Frame(box, fill, edge, 13, 2);
        if (main)
        {
            Frame(box.Grow(-5), fill, Alpha(Ink, .26f), 10, 1);
            foreach (int s in new[] { -1, 1 }) Star(new(x + s * (w / 2 - 26), y + dy), 7, Ink);
        }
        Text(label, x, y + dy, main ? 23 : 20, main ? Ink : Ivory);
    }
    void Pearl(Vector2 p, float r)
    {
        Disc(p, r, new("bb672c"));
        Disc(p - Vector2.Down * r * .14f, r * .91f, Gold);
        Disc(p + new Vector2(-.13f, -.32f) * r, r * .55f, new("ffe8a4"));
        Disc(p + new Vector2(-.3f, -.5f) * r, r * .23f, Colors.White);
    }
    void Heart(Vector2 p, float r, Color c)
    {
        Disc(p + new Vector2(-.43f, -.26f) * r, r * .57f, c);
        Disc(p + new Vector2(.43f, -.26f) * r, r * .57f, c);
        DrawColoredPolygon([p + new Vector2(-.91f, .04f) * r, p + Vector2.Down * r,
            p + new Vector2(.91f, .04f) * r, p + Vector2.Up * .3f * r], c);
        Disc(p + new Vector2(-.48f, -.46f) * r, .146f*r, Alpha(Ivory, c.A*.64f));
    }
    void Seal(Vector2 p, float r, Charm charm)
    {
        var color = charm switch { Charm.Heart or Charm.Shell => Red, Charm.Hourglass or Charm.Spool or Charm.Wings => Mint, _ => Gold };
        Disc(p, r, Ink);
        Ring(p, r, color, 2.3f);
        Ring(p, r * .86f, Alpha(color, .35f), 1);
        Vector2 P(float x, float y) => p + new Vector2(x, y) * r;
        void Stroke(float x, float y, float a, float b) => Line(P(x,y), P(a,b), color, r * .09f);
        switch (charm)
        {
            case Charm.Heart:
                Heart(p, r * .52f, color);
                break;
            case Charm.Fortune:
                Pearl(p, r * .42f);
                Star(P(.36f,-.36f), r * .27f, Ivory);
                break;
            case Charm.Wings:
                for (int i = 0; i < 3; i++) Stroke(-.56f + .11f * i, -.24f + .26f * i, .61f - .24f * i, -.43f + .33f * i);
                break;
            case Charm.Spool:
                for (int i = -1; i <= 1; i++) Ring(P(i * .17f, 0), .34f * r, color, .068f * r);
                Stroke(.42f, .22f, .57f, .52f);
                break;
            case Charm.Hourglass:
                foreach (int i in new[] { -1, 1 })
                {
                    Stroke(-.37f, i * .51f, .37f, i * .51f);
                    Stroke(-.31f, i * .47f, .31f, -i * .47f);
                }
                break;
            case Charm.Magnet:
                DrawArc(p, r * .41f, -.3f, Mathf.Pi + .3f, 24, color, .17f * r, true);
                for (int s = -1; s <= 1; s += 2) Stroke(s * .39f, -.14f, s * .39f, -.5f);
                Star(P(0,-.35f), .2f * r, Ivory);
                break;
            case Charm.Twin:
                for (int s = -1; s <= 1; s += 2)
                    DrawArc(P(.29f * s, -.09f), r * .24f, -.82f, Mathf.Pi + .82f, 30, color, .14f * r, true);
                Stroke(-.28f, .1f, -.17f, .46f);
                Stroke(.28f, .1f, .17f, .46f);
                break;
            case Charm.Shell:
                for (int i = -3; i <= 3; ++i)
                    Line(P(0,.44f), P(.54f * Mathf.Sin(i * .38f), .09f - .55f * Mathf.Cos(i * .38f)), color, r * .105f);
                break;
            case Charm.Surge:
                DrawColoredPolygon([P(.19f,-.67f), P(-.4f,.1f), P(-.04f,.1f), P(-.19f,.67f), P(.4f,-.1f), P(.04f,-.1f)], color);
                break;
        }
    }
}
