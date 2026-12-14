using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Danger=new("ff6260");
    static readonly string[] Tides=["Shark waters","The ghost fleet","Serpent crossing","The gathering storm","Last stand"];
    static readonly string[] HitNames=["a cursed shark","a jellyfish","a ghost ship","a sea serpent"];
    readonly List<(V2 At,float Age,bool Foam)> bursts=new();
    float resultAge,repairFlash,chainFlash;
    bool record;

    void UpdateHunt(float dt,Survival hunt)
    {
        repairFlash=(boat.Events&Maneuver.Repair)!=0 ? 1.15f : Math.Max(0,repairFlash-dt);
        chainFlash=(boat.Events&Maneuver.Smash)!=0 ? .72f : Math.Max(0,chainFlash-dt);
        for(int i=bursts.Count-1;i>=0;i--)
        {
            var (at,age,foam)=bursts[i];
            if (age>.34f) bursts.RemoveAt(i);
            else bursts[i]=(at-boat.Shift,age+dt,foam);
        }
        foreach(var (at,foam) in hunt.Splashes) bursts.Add((at,0,foam));
    }

    void FinishHunt()
    {
        var hunt=boat.Hunt!;
        int time=(int)hunt.Time;
        int longest=(int)save.GetValue("survival","time",0);
        int best=(int)save.GetValue("survival","banished",0);
        record=time>longest || time==longest && hunt.Banished>best;
        if (record)
        {
            save.SetValue("survival","time",time);
            save.SetValue("survival","banished",hunt.Banished);
            Save();
        }
        Show(Page.Result);
    }

    static string ClockText(int seconds)=>$"{seconds/60}:{seconds%60:00}";
    void Result(Survival hunt)
    {
        if (resultAge<.36f)
        {
            DrawRect(Canvas,new Color(hunt.Won?Gold:Danger,.24f*(1-resultAge/.36f)));
            return;
        }
        DrawRect(Canvas,new Color(Ink,.58f));
        Plate(new(397,100,646,700),new Color(Ink,.96f),new Color(Gold,.78f));
        Compass(720,174,35);
        Text(hunt.Won?"The curse is broken":"Lost at sea",720,271,54,Cream,title);
        Text(hunt.Won?"Five tides survived":$"Sunk by {HitNames[(int)hunt.LastHit]}  ·  Tide {hunt.Tide+1}",720,335,23,hunt.Won?Mint:Danger);
        void Stat(string label,string value,int x)
        {
            Text(value,x,420,42,Gold,number);
            Text(label,x,464,18,Dim);
        }
        Stat("Time afloat",ClockText((int)hunt.Time),535);
        Stat("Banished",$"{hunt.Banished}",720);
        Stat("Best dash",$"×{hunt.BestStreak}",905);
        string best=ClockText((int)save.GetValue("survival","time",0));
        Text(record?"New personal best":$"Best voyage   ·   {best}   ·   {(int)save.GetValue("survival","banished",0)} banished",720,535,21,Mint);
        Button("Sail again",720,628,()=>Start(true),404,68);
        Button("Return to port",720,712,Port,404);
    }

    void HuntHud(Survival hunt)
    {
        var ship=sea.Project(boat.Position);
        foreach(ref readonly var e in hunt.Pack)
        {
            if (!e.Winding) continue;
            var start=sea.Project(e.At);
            var line=sea.Project(e.At+e.Heading*e.ChargeLength)-start;
            var n=line.Normalized();
            float progress=e.Age/Survival.WarningTime;
            var cross=n.Orthogonal();
            DrawLine(start,start+line,new Color(Danger,.17f+.18f*progress),54);
            for(int side=-1;side<=1;side+=2)
            {
                var edge=start+cross*(27*side);
                DrawLine(edge,edge+line,Danger,2,true);
            }
            for(float i=progress*85;i<line.Length();i+=85)
            {
                var p=start+n*i;
                DrawPolyline([p-cross*9,p+n*12,p+cross*9],Cream,3,true);
            }
            DrawArc(start,37,-Mathf.Pi*.5f,Mathf.Tau*progress-Mathf.Pi*.5f,32,Gold,5,true);
        }
        foreach(var (at,age,foam) in bursts)
        {
            var center=sea.Project(at);
            float fade=1-age/.4f;
            if (foam)
            {
                var radius=new Vector2(11+age*65,7+age*32);
                for(int i=0;i<5;i++)
                {
                    var drop=center+Vector2.FromAngle(i*2.4f)*radius;
                    drop.Y-=MathF.Sin(age*8)*(9+i*3);
                    DrawCircle(drop,fade*3,new Color(Colors.White,.85f*fade));
                }
                continue;
            }
            var tint=new Color(hunt.Shield>0 && hunt.Dash<=0?Danger:Mint,fade);
            DrawArc(center,18+age*165,0,Mathf.Tau,24,tint,4*fade,true);
            for(int j=0;j<7;j++)
            {
                var ray=Vector2.FromAngle(j*Mathf.Tau/7+age);
                var point=center+ray*(15+age*(135+j%3*68));
                DrawLine(point,point+ray*fade*19,new Color(Cream,fade),4*fade,true);
            }
        }
        bool protectedDash=hunt.Dash>0;
        if (boat.Charge<1)
        {
            var from=ship+new Vector2(-22,74);
            DrawLine(from,from+Vector2.Right*44,new Color(Ink,.84f),7);
            DrawLine(from,from+Vector2.Right*(44*boat.Charge),Mint,3);
        }
        if (protectedDash || hunt.Shield>0)
        {
            float time=protectedDash ? hunt.Dash/Survival.DashTime : hunt.Shield/Survival.Grace;
            var tint=protectedDash ? Mint : Gold;
            DrawArc(ship,56,0,Mathf.Tau,64,new Color(tint,.26f),4,true);
            DrawArc(ship,56,-Mathf.Pi*.5f,Mathf.Tau*time-Mathf.Pi*.5f,64,tint,4,true);
        }
        float hit=Math.Max(0,1-(Survival.Grace-hunt.Shield)*2.6f);
        if (hit>0)
        {
            DrawRect(Canvas,new Color(Danger,.12f*hit));
            DrawRect(Canvas,new Color(Danger,hit*.54f),false,24);
        }
        if (repairFlash>0) Text("+1 HULL",ship.X,ship.Y-145+repairFlash*30,23,new Color(Mint,Math.Min(1,repairFlash*3)),number,true);
        else if (chainFlash>0 && hunt.Streak>1)
            Text($"×{hunt.Streak}",ship.X,ship.Y-122+chainFlash*23,33,new Color(Gold,Math.Min(1,chainFlash*4)),number,true);

        Plate(new(32,31,234,77),new Color(Ink,.89f),new Color(Gold,.66f));
        Text("HULL",79,59,16,hunt.Hull==1?Danger:Cream);
        for(int i=0;i<Survival.MaxHull;i++)
        {
            float x=121+29*i;
            Diamond(new(x,58),14,i<hunt.Hull?(hunt.Hull==1?Danger:Gold):new Color(Dim,.28f));
        }
        Text("REPAIR",79,88,13,Dim);
        for(int i=0;i<Survival.RepairCost;i++)
        {
            float x=111+i*23;
            DrawLine(new(x,88),new(x+18,88),i<hunt.Repairs || hunt.Hull==Survival.MaxHull?Mint:new Color(Dim,.27f),5);
        }
        Plate(new(607,24,226,90),new Color(Ink,.89f),new Color(Gold,.68f));
        Text(ClockText((int)Math.Ceiling(hunt.Remaining)),720,56,39,hunt.Remaining<=10?Gold:Cream,number);
        Text($"TIDE  {hunt.Tide+1}   /   5",720,94,15,Mint);
        Plate(new(1220,31,188,62),new Color(Ink,.89f),new Color(Gold,.66f));
        Text("BANISHED",1278,62,15,Dim);
        Text($"{hunt.Banished}",1362,62,28,chainFlash>0?Gold:Cream,number);
        float part=hunt.Time%60;
        if (part<3) Text(Tides[hunt.Tide],720,163,32,new Color(Cream,Math.Min(1,3-part)),title,true);
        else if (hunt.Time is >=270 and <273) Text("FINAL RUSH",720,158,24,Gold,number,true);
        else if (hunt.RushIn is >0 and <1.9f) Text("SHARK RUSH",720,158,24,Gold,number,true);
        string? tip=hunt.Time switch
        {
            <4=>$"{SteerTip}    ·    Survive five minutes",
            <10=>$"{DashTip} through enemies",
            <15=>"Skim the shore to recharge your dash",
            <20=>$"Dash through {Survival.RepairCost} foes to repair the hull",
            >25 and <30=>"Watch for drifting jellyfish",
            >60 and <65=>"Ghost ships cut across your course",
            >120 and <125=>"Steer clear of red serpent trails",
            _=>null
        };
        if (tip!=null) Text(tip,720,821,22,Cream,body,true);
    }
}
