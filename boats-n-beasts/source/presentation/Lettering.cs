using Godot;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Paper = new("fff1c9"), Brass = new("f6c26b"), SeaGlass = new("7fe2cb"),
        Ink = new("082038"), Dark = new("041427"), Mist = new("c1d2d2"), Danger = new("ff8368");
    Font title = null!, text = null!, bold = null!;
    void LoadType()
    {
        title = new SystemFont { FontNames = ["Georgia", "Palatino", "DejaVu Serif"], FontWeight = 720 };
        text = new SystemFont { FontNames = ["Avenir Next", "Trebuchet MS", "DejaVu Sans"], FontWeight = 520 };
        bold = new SystemFont { FontNames = ["Avenir Next", "Trebuchet MS", "DejaVu Sans"], FontWeight = 710 };
    }

    void Label(string value, float x, float y, int size, Color color, Font? face = null, float width = 0, bool outline = false)
    {
        if (value.Length == 0) return;
        face ??= text;
        if (log.Large && size <= 24) size += 3;
        if (width > 0)
        {
            float measure = face.GetStringSize(value, fontSize:size).X;
            if (measure > width) size = Math.Max(13, (int)(size * width / measure));
        }
        var at = new Vector2(x - face.GetStringSize(value, fontSize:size).X / 2, y + (face.GetAscent(size) - face.GetDescent(size)) / 2).Round();
        if (outline) DrawStringOutline(face, at, value, fontSize:size, size:5, modulate:new(Dark, color.A * .86f));
        if (color != Dark) DrawString(face, at + new Vector2(0, size >= 44 ? 5 : 2), value, fontSize:size, modulate:new(Dark, color.A * .56f));
        DrawString(face, at, value, fontSize:size, modulate:color);
    }

    void Frame(Rect2 r, Color fill, Color edge, float cut = 10)
    {
        float x = r.Position.X, y = r.Position.Y, u = r.End.X, v = r.End.Y;
        Vector2[] points = [new(x+cut,y), new(u-cut,y), new(u,y+cut), new(u,v-cut), new(u-cut,v), new(x+cut,v), new(x,v-cut), new(x,y+cut)];
        DrawColoredPolygon(points, fill);
        if (edge.A > 0) DrawPolyline([.. points, points[0]], edge, 1.5f, true);
    }
    void Jewel(Vector2 p, float r, Color color)
    {
        DrawColoredPolygon([p + Vector2.Up*r*1.25f,p + Vector2.Right*r,p + Vector2.Down*r*1.25f,p + Vector2.Left*r], color);
    }
    void Rose(Vector2 p, float r, float angle)
    {
        DrawArc(p,r*.73f,0,Mathf.Tau,64,new(Brass,.67f),1.7f,true);
        for (int i=0;i<8;i++)
        {
            var axis = Vector2.FromAngle(angle + i*Mathf.Pi/4);
            var end = p+axis*r*(i%2==0 ? 1 : .62f);
            var side = axis.Orthogonal() * r * .16f;
            DrawColoredPolygon([p,end,p+side], Brass);
            DrawColoredPolygon([p,end,p-side], Paper);
        }
        DrawCircle(p,r*.13f,Ink);
        DrawCircle(p,r*.075f,Paper);
    }
    void Divider(float x, float y, float width)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            DrawLine(new(x + side*16,y), new(x + side*width/2,y), new(Brass,.72f),1.4f,true);
            Jewel(new(x+side*width/2,y),3,Brass);
        }
        Jewel(new(x,y),6,Brass);
    }
    void Bar(float x, float y, float width, float height, float progress, Color tint)
    {
        DrawRect(new(x-1,y-1,width+2,height+2), new(Brass,.68f));
        DrawRect(new(x,y,width,height),Dark);
        float w = (width - 4) * Mathf.Clamp(progress,0,1);
        DrawRect(new(x+2,y+2,w,height-4),tint);
        DrawRect(new(x+2,y+2,w,Math.Min(3,height-4)),new(Paper,.39f));
    }
}
