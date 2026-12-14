using System.Numerics;
namespace BoatsNBeasts.Core;

public sealed partial class Survival
{
    enum School { Raiders, Hunters, Bloom, Fleet }

    public const float PulseTime=1.35f, PulseRadius=184, PulseDuration=.36f;
    const float FirstHammer=65, FirstCrown=130;
    float nextHammer=FirstHammer,nextCrown=FirstCrown,nextCrossing=183;
    int crossingSide=(seed&1)==0 ? -1 : 1;
    float nextPack=4,nextSerpent=122,nextSurge=15,surgeUntil,switchAt;
    int flank;
    School last;

    Maneuver Direct(Sailing boat)
    {
        bool finale=Time>=Duration-15;
        bool surge=Time<surgeUntil;
        var events=Kraken(boat);
        if (Remaining<.85f || !surge && Time<surgeUntil+4) return events;
        if (!surge && Time>=nextSurge)
        {
            surgeUntil=finale ? Duration : Time+rng.Range(4,6)+Tide*.5f;
            nextSurge=surgeUntil+rng.Range(14,21)-Tide;
            if (nextSurge>Duration-27) nextSurge=Duration-15;
            surge=true;
            nextPack=Time;
            events|=Maneuver.Rush;
        }
        if (Tide==3 && Time>=nextCrossing && !surge)
        {
            Send(boat,School.Fleet,crossingSide,false);
            Send(boat,School.Hunters,-crossingSide,false);
            crossingSide=-crossingSide;
            nextCrossing+=31;
            nextPack=Time+2.65f;
            nextSerpent=Math.Max(nextSerpent,nextPack);
            nextSurge=Math.Max(nextSurge,nextPack);
            last=School.Hunters;
            return events|Maneuver.Rush;
        }
        if (Time>=nextSerpent && Remaining>33 && !surge && LaunchSerpent(boat))
            events|=Maneuver.Warning;
        if (Time<nextPack) return events;
        if (Time>=switchAt)
        {
            flank=rng.Index(2)*2-1;
            switchAt=Time+rng.Range(2.6f,5);
        }
        float pressure=Time/Duration;
        float interval=float.Lerp(2.05f,.83f,MathF.Sqrt(pressure));
        nextPack=Time+interval*rng.Range(.83f,1.16f)*(finale?.56f:surge?.68f:1);
        float roll=rng.Unit();
        School school=Time<8 ? School.Raiders
            : roll<.23f && last!=School.Hunters ? School.Hunters
            : roll<.43f && Time>24 && last!=School.Bloom ? School.Bloom
            : roll<.65f && Tide>0 && last!=School.Fleet ? School.Fleet
            : School.Raiders;
        if (!surge && nextHammer==FirstHammer && Time>=FirstHammer) school=School.Raiders;
        if (!surge && nextCrown==FirstCrown && Time>=FirstCrown) school=School.Bloom;
        Send(boat,school,flank,surge);
        if (surge && school!=School.Hunters && last!=School.Hunters && count<52+Tide*17)
            Send(boat,School.Hunters,-flank,false);
        last=school;
        return events;
    }

    void Send(Sailing boat,School school,int sign,bool surge)
    {
        var forward=boat.Forward;
        var side=Side(forward)*sign;
        int number=7+2*Tide+rng.Index(4)+(surge?10:0)+(Tide>=2?2:0);
        float speed=530+Tide*64;
        float width=330+number*15;
        float depth=290;
        float commitment=0;
        Vector2 center,heading;
        Beast kind=Beast.Shark;
        switch(school)
        {
            case School.Hunters:
                center=-forward*1190+side*rng.Range(120,610);
                heading=Vector2.Normalize(forward*1750-center);
                speed=boat.Cruise+195;
                depth=390;
                break;
            case School.Fleet:
                kind=Beast.Phantom;
                number=number/3+1;
                speed=rng.Range(830,1040);
                center=forward*rng.Range(1150,1950)+side*1440;
                heading=Vector2.Normalize(forward*(Math.Min(boat.Speed,boat.Cruise)*1.5f+rng.Range(-360,360))-center);
                depth=440;
                break;
            case School.Bloom:
                kind=Beast.Jelly;
                speed=rng.Range(60,126);
                center=forward*rng.Range(1740,2010)+side*rng.Range(-230,620);
                heading=Vector2.Normalize(forward*rng.Range(-.6f,.6f)-side);
                depth=390;
                break;
            default:
                float angle=rng.Range(.08f,1.05f);
                center=(forward*MathF.Cos(angle)+side*MathF.Sin(angle))*rng.Range(1870,2170);
                heading=Vector2.Normalize(forward*(Math.Min(boat.Speed,boat.Cruise)*.92f)+side*rng.Range(-250,310)-center);
                commitment=rng.Range(.85f,1.35f);
                break;
        }
        var cross=Side(heading);
        int first=count;
        if (school==School.Raiders && Time>=nextHammer && (!surge || nextHammer!=FirstHammer))
        {
            float rush=1150+Tide*65;
            float lead=Math.Min(boat.Speed,boat.Cruise)*.96f;
            var line=Vector2.Normalize(forward+side*rng.Range(.35f,.95f));
            var at=boat.Position+forward*lead+line*(rush*.96f);
            if (Add(boat,Beast.Hammerhead,at,-line,rush,1.65f))
            {
                if (nextHammer==FirstHammer) number=5;
                nextHammer=Time+rng.Range(7,11);
            }
        }
        if (school==School.Bloom && Time>=nextCrown && Remaining>32 && (!surge || nextCrown!=FirstCrown))
        {
            var at=boat.Position+forward*(boat.Cruise*PulseTime)+side*rng.Range(40,275);
            if (Add(boat,Beast.Crown,at,-side,speed))
            {
                if (nextCrown==FirstCrown) number=5;
                nextCrown=Time+10;
            }
        }
        float spacing=kind==Beast.Phantom ? 210 : 105;
        for(int i=0;i<number*3 && count-first<number && count<Capacity;i++)
        {
            float angle=rng.Range(0,MathF.Tau);
            var offset=(cross*(width*MathF.Cos(angle))+heading*(depth*MathF.Sin(angle)))*MathF.Sqrt(rng.Unit());
            var at=boat.Position+center+offset;
            bool crowded=false;
            for(int j=first;j<count && !crowded;j++)
                if (Vector2.DistanceSquared(pack[j].At,at)<spacing*spacing) crowded=true;
            if (crowded) continue;
            var course=Vector2.Normalize(heading+cross*rng.Range(-.13f,.13f));
            Add(boat,kind,at,course,speed*rng.Range(.91f,1.09f),commitment);
        }
    }
}
