using Godot;
using BoatsNBeasts.Core;
using V2 = System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    public override void _Draw()
    {
        if (Playing || paused) DrawVoyage();
        if (!Playing) DrawMenu();
        if (log.Unsaved)
        {
            Frame(new(1100,21,320,84),Dark,Danger,12);
            Label("Could not save progress",1260,63,20,Danger,bold,300);
        }
    }
    string Port => run.Stage switch { 0 => "Blossom Key", 1 => run.Risky ? "Red Wreck" : "Lantern Village", _ => "Crown Reef" };
    string Use => Pad ? "A" : "E";
    string Dash => Pad ? "B" : "Space";
    string Strike => Pad ? "X" : "F";
    string Goal()
    {
        if (run.Choosing) return "Choose a passage";
        if (run.Mode == VoyageMode.Landing) return Port;
        if (run.Mode == VoyageMode.Returning) return "Casting off";
        if (run.Beach is { } shore)
        {
            if (run.LitHere) return run.AtPier ? $"[ {Use} ]   Board ship" : "Return to the pier";
            if (run.AtBell) return $"[ {Use} ]   Light the beacon";
            return shore.Objective;
        }
        if (run.Lanterns.Count > 0) return $"Collect Pip’s lanterns   ·   {3-run.Lanterns.Count}/3";
        if (run.Ambush) return run.Cover < 1 ? "Protect Pip inside the circle" : "Finish off the ambush";
        if (run.PipTarget.HasValue) return "Answer Pip’s distress call";
        if (run.CanDock) return $"[ {Use} ]   Go ashore";
        if (run.SeaClear) return "Approach the pier";
        if (run.Boss) return "Drive Vesper ashore";
        if (run.Stage == 2 && run.Wave == run.Waves - 1 && !Battle) return "Find Vesper at the reef";
        if (run.Wave == 0) return run.Stage == 0 ? (Pad ? "Left stick" : "WASD") + "   ·   Sail to the bell" : "Cross the channel";
        return $"Clear the channel   ·   {run.Wave}/{run.Waves}";
    }
    void DrawVoyage()
    {
        var beach = run.Beach;
        if (run.Mode is VoyageMode.Landing or VoyageMode.Returning)
        {
            if (run.Mode == VoyageMode.Landing)
            {
                Label(Port,720,114,45,Paper,title,690,true);
                Divider(720,164,408);
            }
            return;
        }
        if (ocean.Impact > 0)
            DrawRect(new(0,0,1440,900),new(Danger,.18f*ocean.Impact),false,48);
        Frame(new(25,25,270,74),new(Dark,.88f),new(Brass,.80f),15);
        Rose(new(65,62),25,run.Charm == Keepsake.Compass && run.Rescued ? .75f : 0);
        Bar(103,44,168,16,run.Health / Voyage.MaxHealth,run.Health < 30 ? Danger : new("e35a52"));
        Label($"{Math.Ceiling(run.Health)} / 100",151,78,17,Paper,bold,100);
        DrawCircle(new(226,78),8,Mist);
        DrawCircle(new(226,78),6,Ink);
        Jewel(new(226,78),3,Paper);
        Label($"{banked}",252,78,17,Paper,bold,34);
        var boss = beach?.Crown ?? run.Enemies.Find(e => e.Kind == EnemyKind.Vesper);
        Frame(new(513,25,414,60),new(Dark,.86f),new(Brass,.65f),14);
        Label(Goal(),720,53,22,run.CanDock || run.AtBell && !run.LitHere || run.AtPier && run.LitHere ? Brass : Paper,bold,377);
        if (boss is { Health: > 0 }) Bar(535,79,370,10,boss.Health/boss.MaxHealth,Danger);
        else for (int i=0;i<3;i++)
        {
            float x = 692+i*28;
            Jewel(new(x,85),9,Dark);
            Jewel(new(x,85),6,i < run.Lit ? Brass : i == run.Stage ? SeaGlass : new("54777c"));
        }
        Label(run.Choosing ? "The Fork" : Port,1263,54,25,Paper,title,254,true);
        Label($"LIGHT   {run.Stage+1}   /   3",1263,84,15,Brass,bold,254,true);
        if (beach == null)
        {
            if (run.Ambush) Bar(602,105,236,12,run.Cover,SeaGlass);
            if (run.Choosing)
            {
                Marker(Itinerary.Village,"Village   ·   Heal",SeaGlass);
                Marker(Itinerary.Wreck,"Wreck   ·   Power",Brass);
            }
            else if (run.PipTarget is { } next && (!run.Ambush || !run.BesidePip && run.Cover < 1)) Marker(next,run.Stage == 1 ? "Lantern" : "Pip",SeaGlass);
            else if (!run.CanDock && !Battle && !run.Ambush) Marker(run.Dock,run.SeaClear ? "Pier" : "Bell",Brass);
        }
        else if (run.Mode == VoyageMode.Ashore)
        {
            if (beach.Signal.HasValue) Bar(602,105,236,12,beach.SignalProgress,run.Risky ? Brass : SeaGlass);
            if (beach.Seeking) Marker(run.Island.Position+beach.Relic,"Chart scrap",Brass);
            else if (beach.Clear && !run.LitHere && !run.AtBell) Marker(run.Island.Position+Shore.Beacon,"Beacon",Brass);
            else if (run.LitHere && !run.AtPier) Marker(run.Island.Position+new V2(0,471),"Board",SeaGlass);
            if (beach.Riposte > 0) Label("COUNTER",720,182,22,Brass,bold,320,true);
        }
        var enemies = beach?.Enemies ?? run.Enemies;
        foreach(var e in enemies)
        {
            if (e.Health >= e.MaxHealth || e.Kind == EnemyKind.Vesper) continue;
            var p = ocean.Screen(e.Position + (beach == null ? V2.Zero : run.Island.Position),(beach == null ? 1.01f : 1.28f) + (e.Kind == EnemyKind.Cantor ? .34f : 0));
            if (p.Y > 104 && p.Y < 775) Bar(p.X-21,p.Y,42,7,e.Health/e.MaxHealth,Danger);
        }
        string action = beach == null ? "Pulse" : log.Hold ? "Hold to strike" : "Strike";
        string mobile = beach != null ? "Dodge" : run.BoostExhausted ? "Release to boost again" : "Boost";
        Frame(new(27,793,318,80),new(Dark,.87f),new(Brass,.5f),13);
        Label($"[ {Dash} ]   {mobile}",186,819,20,Paper,bold,282);
        Bar(54,844,264,10,beach == null ? run.Boost/100 : 1 - beach.DashCooldown/Shore.DashDelay,SeaGlass);
        Frame(new(1095,793,318,80),new(Dark,.87f),new(Brass,.5f),13);
        Label($"[ {Strike} ]   {action}",1254,819,20,Paper,bold,286);
        if (beach == null) Bar(1122,844,264,10,1-run.PulseCooldown/Voyage.PulseDelay,Brass);
        else Label(beach.Clear || beach.Seeking ? "Explore" : run.Gift == Blessing.None ? "Dodge as red fills" : run.Gift.ToString(),1254,850,17,Brass,bold,286);
        if (messageLife > 0)
        {
            Frame(new(365,789,710,88),new(Dark,.93f),new(Brass,.45f),13);
            Label(speaker.ToUpperInvariant(),720,812,15,Brass,bold,636);
            Label(message,720,847,21,Paper,title,664);
        }
        else if (beach == null && run.Stage == 0 && run.Wave < 2)
            Label((Pad ? "Left stick" : "WASD") + " to sail   ·   Ship fires automatically",720,834,21,Paper,bold,680,true);
        else if (beach == null && run.Stage == 0 && run.Wave == 2)
            Label("Pulse interrupts nearby attacks   ·   Boost to dodge",720,834,21,Paper,bold,680,true);
        else if (run.Gift != Blessing.None && beach == null)
            Label($"{Arms[run.Weapon]}   ·   {run.Gift}",720,834,20,Brass,bold,580,true);
    }

    void Marker(V2 target, string name, Color color)
    {
        var p = ocean.Screen(target,run.Beach == null ? .1f : .5f);
        Vector2 center = new(720,450);
        var delta = p-center;
        float ratio = Math.Max(1,Math.Max(Math.Abs(delta.X)/597,Math.Abs(delta.Y)/282));
        var pos = center + delta / ratio;
        var dir = ratio > 1 ? delta.Normalized() : Vector2.Down;
        if (ratio == 1) pos -= Vector2.Down*46;
        var tip = pos + dir * (7 + Mathf.Sin(clock * 3)*3);
        DrawColoredPolygon([tip+dir*17,tip-dir*4+dir.Orthogonal()*10,tip-dir*4-dir.Orthogonal()*10],color);
        pos.Y += dir.Y < -.5f ? 30 : -30;
        pos.X = Mathf.Clamp(pos.X,120,1320);
        Frame(new(pos.X-101,pos.Y-19,202,38),new(Dark,.86f),new(color,.66f),9);
        Label(name,pos.X,pos.Y,18,color,bold,190);
    }
}
