using BoatsNBeasts.Core;
using Godot;
using V2=System.Numerics.Vector2;
namespace BoatsNBeasts;

public partial class Game
{
    static readonly Color Danger=new("ff6260");
    static readonly string[] Tides=["Shark waters","The ghost fleet","Serpent crossing","The gathering storm","Last stand"];
    static readonly string[] HitNames=["a cursed shark","a jellyfish","a ghost ship","a sea serpent","a hammerhead","a crown jelly","the Kraken","a Kraken tentacle"];
    readonly List<(V2 At,float Age,Splash Kind)> bursts=new();
    readonly HashSet<Beast> introduced=new();
    string? encounterTip;
    float tipUntil,protectedTip;
    int chain,bestChain;
    bool firstHit;
    const float ResultDelay=.62f;
    float resultAge,repairFlash,chainFlash;
    bool record;

    void UpdateHunt(float dt,Survival hunt)
    {
        if (firstHit && (boat.Events&Maneuver.Damage)!=0)
        {
            firstHit=false;
            protectedTip=1.7f;
        }
        if (hunt.Dash>0) protectedTip=0;
        else protectedTip=Math.Max(0,protectedTip-dt);
        if ((boat.Events&Maneuver.Smash)!=0) chain=hunt.Streak;
        repairFlash=(boat.Events&Maneuver.Repair)!=0 ? 1.15f : Math.Max(0,repairFlash-dt);
        chainFlash=(boat.Events&Maneuver.Smash)!=0 ? .72f : Math.Max(0,chainFlash-dt);
        for(int i=bursts.Count-1;i>=0;i--)
        {
            var (at,age,kind)=bursts[i];
            if (age>.34f) bursts.RemoveAt(i);
            else bursts[i]=(at-boat.Shift,age+dt,kind);
        }
        foreach(var (at,kind) in hunt.Splashes)
            if (kind!=Splash.Burst) bursts.Add((at,0,kind));
    }

    void FinishHunt()
    {
        var hunt=boat.Hunt!;
        int time=hunt.Seconds;
        int longest=(int)save.GetValue("survival","time",0);
        int best=(int)save.GetValue("survival","banished",0);
        bestChain=Math.Max(hunt.BestStreak,(int)save.GetValue("survival","chain",0));
        save.SetValue("survival","chain",bestChain);
        record=time>longest || time==longest && hunt.Banished>best;
        if (record)
        {
            save.SetValue("survival","time",time);
            save.SetValue("survival","banished",hunt.Banished);
        }
        Save();
        Show(Page.Result);
    }

    static string ClockText(int seconds)=>$"{seconds/60}:{seconds%60:00}";
    void Result(Survival hunt)
    {
        var tint=hunt.Won?Gold:Danger;
        float fade=Math.Clamp(1-resultAge/ResultDelay,0,1);
        DrawRect(Canvas,new Color(tint,.22f*fade));
        var ship=sea.Project(boat.Position);
        if (fade>0)
        {
            for(int i=0;i<3;i++)
            {
                float radius=(1-fade)*(hunt.Won?1700:320)-i*89;
                if (radius>0) DrawArc(ship,radius,0,Mathf.Tau,96,new Color(tint,fade),fade*12,true);
            }
            Text(hunt.Won?"Clear seas!":"Shipwreck",720,300,59,Cream,title,true);
            return;
        }
        DrawRect(Canvas,new Color(Ink,.58f));
        Plate(new(397,66,646,768),new Color(Ink,.96f),new Color(Gold,.78f));
        Compass(720,134,35);
        Text(hunt.Won?"The curse is broken":"Lost at sea",720,221,54,Cream,title);
        Text(hunt.Won?"Five tides survived":$"Sunk by {HitNames[(int)hunt.LastHit]}  ·  Tide {hunt.Tide+1}",720,281,23,hunt.Won?Mint:Danger);
        void Stat(string label,string value,int x)
        {
            Text(value,x,356,38,Gold,number);
            Text(label,x,400,17,Dim);
        }
        Stat("Time afloat",ClockText(hunt.Seconds),495);
        Stat("Banished",$"{hunt.Banished}",640);
        Stat(Powers[(int)hunt.Power].Best,$"×{hunt.BestChain}",793);
        Stat("Best dash",$"×{hunt.BestStreak}",938);
        Text($"{hunt.AbilityKills} by {Powers[(int)hunt.Power].Name}    ·    {hunt.Banished-hunt.AbilityKills} by dash",720,438,18,Cream);
        string best=ClockText((int)save.GetValue("survival","time",0));
        Text(record?"New personal best":$"Best voyage   ·   {best}   ·   {(int)save.GetValue("survival","banished",0)} banished",720,474,20,Mint);
        Text($"All-time best dash   ×{bestChain}",720,507,18,Gold);
        Button("Retry this chart",720,594,()=>Start(true,true),404,68);
        Button("New chart",720,676,()=>Start(true),404);
        Button("Return to port",720,752,Port,404);
    }

    void HuntHud(Survival hunt)
    {
        var ship=sea.Project(boat.Position);
        bool nearCaption=false;
        foreach(ref readonly var e in hunt.Pack)
        {
            if (e.Kind==Beast.Serpent) ChargeLane(e);
            if (e.Kind==Beast.Crown || e.Breaching) Undertow(e,ship,hunt.DoubleStrike);
            if (e.Kind is not (Beast.Hammerhead or Beast.Crown or Beast.Kraken or Beast.Tentacle)) continue;
            var at=sea.Project(e.At);
            if (Math.Abs(at.X-720)<360 && at.Y>684) nearCaption=true;
            if ((e.Kind is Beast.Hammerhead or Beast.Crown) &&
                !introduced.Contains(e.Kind) && Canvas.Grow(-45).HasPoint(at))
            {
                introduced.Add(e.Kind);
                tipUntil=hunt.Time+2.8f;
                encounterTip=e.Kind==Beast.Crown ? "Leave the ring before the crown jelly pulses"
                    : "Gold hammerheads charge straight. Turn aside.";
            }
            if (e.Kind==Beast.Kraken && e.Winding && hunt.DoubleStrike && introduced.Add(Beast.Kraken))
            {
                tipUntil=hunt.Time+Survival.BreachTime+Survival.StrikeDuration;
                encounterTip="Double ring · Dash through the breach to stop the tentacle";
            }
        }
        foreach(var (at,age,kind) in bursts)
        {
            var center=sea.Project(at);
            float fade=1-age/.4f;
            if (kind==Splash.Foam)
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
            var tint=new Color(kind switch { Splash.Damage=>Danger, Splash.Shield=>Gold, _=>Mint },fade);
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
        if (chainFlash>0 && chain>1)
        {
            float alpha=Math.Min(1,chainFlash*4);
            bool big=chain>=6;
            int size=30+(int)(Math.Max(0,chainFlash-.58f)*60)+(big?10:0);
            var at=ship+new Vector2(0,-122+chainFlash*23);
            if (big)
                for(int i=0;i<6;i++)
                    Diamond(at+Vector2.FromAngle(i*Mathf.Tau/6+chainFlash)*new Vector2(63,34),5*alpha,Gold);
            Text($"×{chain}",at.X,at.Y,size,new Color(big?Gold:Cream,alpha),number,true);
        }

        bool damaged=hunt.Hull<Survival.MaxHull;
        Plate(new(32,31,234,damaged?77:56),new Color(Ink,.89f),new Color(Gold,.66f));
        Text("HULL",79,59,16,hunt.Hull==1?Danger:Cream);
        for(int i=0;i<Survival.MaxHull;i++)
        {
            float x=121+29*i;
            Diamond(new(x,58),14,i<hunt.Hull?(hunt.Hull==1?Danger:Gold):new Color(Dim,.28f));
        }
        if (damaged)
        {
            Text("REPAIR",79,88,13,Dim);
            for(int i=0;i<Survival.RepairCost;i++)
            {
                float x=111+i*23;
                DrawLine(new(x,88),new(x+18,88),i<hunt.Repairs?Mint:new Color(Dim,.27f),5);
            }
        }
        if (repairFlash>0)
            Text("+1 HULL",147,damaged?133:112,21,new Color(Mint,Math.Min(1,repairFlash*3)),number,true);
        Plate(new(607,24,226,90),new Color(Ink,.89f),new Color(Gold,.68f));
        Text(ClockText((int)Math.Ceiling(hunt.Remaining)),720,56,hunt.Remaining<=10?43:39,hunt.Remaining<=10?Gold:Cream,number);
        Text($"TIDE  {hunt.Tide+1}   /   5",720,94,15,Mint);
        Plate(new(1220,31,188,62),new Color(Ink,.89f),new Color(Gold,.66f));
        Text("BANISHED",1278,62,15,Dim);
        Text($"{hunt.Banished}",1362,62,28,chainFlash>0?Gold:Cream,number);
        if (hunt.Chain>=5 && hunt.SinceHit<.85f)
            Text($"{Powers[(int)hunt.Power].Name} ×{hunt.Chain}",1314,122,20,new Color(Powers[(int)hunt.Power].Tint,Math.Min(1,(.85f-hunt.SinceHit)*4)),number,true);
        float part=hunt.Time%60;
        if (hunt.Remaining<=15)
        {
            float pulse=hunt.Remaining%1;
            DrawArc(new(720,56),40+12*(1-pulse),0,Mathf.Tau,48,new Color(Gold,pulse*.37f),2,true);
        }
        if (part<2.5f) Text(Tides[hunt.Tide],720,160,32,new Color(Cream,Math.Min(1,2.5f-part)),title,true);
        else if (hunt.Time is >=268 and <270) Text("The Kraken stirs",720,160,33,Cream,title,true);
        else if (hunt.Time is >=285 and <286) Text("FINAL ESCAPE",720,156,24,Gold,number,true);
        string? tip=hunt.Time switch
        {
            <4=>$"{SteerTip}    ·    Survive five minutes",
            <9=>Powers[(int)hunt.Power].Tip,
            <13=>$"{DashTip} through enemies",
            <17=>"Skim the shore to recharge your dash",
            >19 and <24 when damaged=>"Dash through enemies to repair your hull",
            >27 and <31=>"Ride whirlpools to scatter pursuers",
            >48 and <53=>"Lose the pack by skimming the shallows",
            >60 and <65=>"Ghost ships cut across your course",
            >268 and <274=>"Leave the red circle or dash as the Kraken rises",
            >120 and <125=>"Turn away from red serpent trails",
            _=>null
        };
        if (hunt.Time<tipUntil && encounterTip!=null) tip=encounterTip;
        if (protectedTip>0) tip="Protected   ·   Dash ready";
        if (tip!=null) Text(tip,720,nearCaption?211:821,22,protectedTip>0?Gold:Cream,body,true);
    }

    void Undertow(in Pursuer enemy,Vector2 ship,bool paired)
    {
        bool kraken=enemy.Breaching;
        float delay=kraken?Survival.BreachTime:Survival.PulseTime;
        float t=enemy.Age-delay;
        if (t>(kraken?.88f:Survival.PulseDuration)) return;
        var center=sea.Project(enemy.At);
        float radius=kraken?enemy.Size:Survival.PulseRadius;
        float width=sea.Project(enemy.At+V2.UnitX*radius).X-center.X;
        if (!Canvas.Grow(width*1.6f).HasPoint(center)) return;
        float progress=Math.Min(1,enemy.Age/delay);
        var size=new Vector2(width,width*NativeStage3D.Foreshortening);
        if (!enemy.Spent && t<(kraken?Survival.StrikeDuration:Survival.PulseDuration))
        {
            DrawSetTransform(center,0,size);
            DrawCircle(Vector2.Zero,1,new Color(Danger,t<0?.05f+.14f*progress:kraken?.04f:.36f));
            DrawArc(Vector2.Zero,1,0,Mathf.Tau,72,new Color(Ink,.63f),7/width,true);
            DrawArc(Vector2.Zero,1,0,Mathf.Tau,72,Danger,4/width,true);
            if (paired && enemy.Winding)
                DrawArc(Vector2.Zero,.89f,0,Mathf.Tau,72,Danger,4/width,true);
            if (t<0) DrawArc(Vector2.Zero,1.46f-.46f*progress,0,Mathf.Tau,72,new Color(Cream,.45f+.55f*progress),4/width,true);
            DrawSetTransform(Vector2.Zero);
        }
        if (!kraken) return;
        float fade=t<0?progress:Math.Max(0,1-t/.88f);
        if (t>=0)
        {
            DrawSetTransform(center,0,size*(1+t*.67f));
            for(int i=0;i<13;i++)
            {
                float start=i*Mathf.Tau/13+enemy.Phase;
                var mid=center+Vector2.FromAngle(start+.16f)*size*(1+t*.67f);
                if (mid.DistanceSquaredTo(ship)<122*122) continue;
                DrawArc(Vector2.Zero,1+.05f*MathF.Sin(i*7),start,start+.32f,9,new Color(Mint,.68f*fade),5/width,true);
            }
            DrawSetTransform(Vector2.Zero);
        }
        for(int i=0;i<32;i++)
        {
            float a=i*2.4f+enemy.Phase;
            var dir=Vector2.FromAngle(a);
            var at=center+dir*size*(t<0?.82f-.45f*progress:1+t*(.42f+i%4*.22f));
            if (t<0) DrawArc(at,3+i%6,0,Mathf.Tau,9,new Color(Cream,fade),2,true);
            else
            {
                at.Y-=t*fade*(181+i%5*80);
                if (at.DistanceSquaredTo(ship)<96*96) continue;
                DrawLine(at,at-dir*(19*fade),new Color(Mint,fade),6*fade,true);
                DrawCircle(at,4*fade,new Color(Cream,fade));
            }
        }
    }

    void ChargeLane(in Pursuer enemy)
    {
        var start=sea.Project(enemy.At);
        float travel=Math.Max(0,enemy.Age-Survival.WarningTime)*enemy.Speed;
        var line=sea.Project(enemy.At+enemy.Heading*(enemy.ChargeLength-travel))-start;
        var cross=line.Normalized().Orthogonal();
        float progress=Math.Min(1,enemy.Age/Survival.WarningTime);
        float pulse=.5f-.5f*MathF.Cos(progress*progress*Mathf.Tau*3);
        float fade=enemy.Winding?1:Math.Max(.23f,1-travel/1450);
        DrawLine(start,start+line,new Color(Danger,(.16f+.22f*progress)*fade),54);
        for(int side=-1;side<=1;side+=2)
        {
            var edge=start+cross*(27*side);
            DrawLine(edge,edge+line,new Color(Danger,fade),2+2*pulse,true);
        }
        if (enemy.Winding)
            DrawArc(start,37,-Mathf.Pi*.5f,Mathf.Tau*progress-Mathf.Pi*.5f,32,Gold,5,true);
    }
}
