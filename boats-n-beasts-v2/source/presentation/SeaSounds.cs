using BoatsNBeasts.Core;
namespace BoatsNBeasts;

sealed class SeaSounds
{
    struct Channel(uint seed)
    {
        float wash,wind,foam;
        public float Water(float swell,float speed,float turn)
        {
            seed=unchecked(seed*1664525+1013904223);
            float white=seed/2147483648f-1;
            wash+=(white-wash)*(.028f+swell*.022f);
            wind+=(wash-wind)*.005f;
            foam+=(white-foam)*.155f;
            float surge=.56f+swell*.44f;
            return (wash-wind)*(.066f+speed*.21f)*surge+wind*(.27f+speed*.3f)
                +(foam-wash)*(.056f*speed+.064f*turn)*surge;
        }
    }
    Channel port=new(179),starboard=new(941);
    float speed,pan;
    int phase;
    public float Power,Bank;

    public (float Left,float Right) Next()
    {
        speed+=(Power-speed)*.0006f;
        pan+=(Bank-pan)*.00046f;
        phase=(phase+1)%(Instruments.Rate*32);
        float t=phase*(MathF.Tau/(Instruments.Rate*32));
        float swell=.5f+.24f*MathF.Sin(9*t)+.26f*MathF.Cos(14*t);
        float roll=.5f+.25f*MathF.Cos(8*t)+.25f*MathF.Sin(13*t);
        return (port.Water(swell,speed,Math.Max(0,pan)),starboard.Water(roll,speed,Math.Max(0,-pan)));
    }

    public static byte[] Cue(Maneuver action)
    {
        float length=action switch
        {
            Maneuver.Dash=>.53f,Maneuver.Impact=>.58f,Maneuver.Breaker=>.69f,
            Maneuver.Broadside=>.46f,Maneuver.Burst=>.30f,
            Maneuver.Pulse=>.5f,Maneuver.Rumble=>Survival.BreachTime,Maneuver.Breach=>1.12f,
            Maneuver.Haunt=>.42f,Maneuver.Thunder=>.64f,
            Maneuver.Smash=>.25f, Maneuver.Sunk or Maneuver.Victory=>1.48f,_=>.88f
        };
        var pcm=new byte[2*(int)(Instruments.Rate*length)];
        var rng=new Random(51+(int)action);
        float water=0,low=0,rush=0;
        for (int i=0;i<pcm.Length/2;i++)
        {
            float t=i/(float)Instruments.Rate;
            float x=t*MathF.Tau;
            float white=rng.NextSingle()*2-1;
            water+=.11f*(white-water);
            low+=.026f*(water-low);
            rush+=(.046f+.145f*MathF.Sin(MathF.PI*t/length))*(white-rush);
            float foam=water-low;
            float tone=action switch
            {
                Maneuver.Dash=>.135f*(white-water)*MathF.Exp(-59*t)
                    +.119f*MathF.Sin(x*(128+280*t)+water*2)*MathF.Exp(-5*t)
                    +(rush*.31f+low*.47f)*MathF.Sin(MathF.PI*MathF.Sqrt(t/length)),
                Maneuver.Impact=>(.52f*MathF.Sin(x*68+10*(1-MathF.Exp(-61*t)))+
                    .25f*MathF.Sin(x*236)+.39f*white)*MathF.Exp(-29*t)
                    +(foam*.69f+low*1.15f)*Math.Min(1,t*18)*MathF.Exp(-4*t),
                Maneuver.Breaker=>(.46f*foam+low+.075f*MathF.Sin(x*(355+184*t)+water*2)
                    +.035f*MathF.Sin(x*(716+356*t)))*MathF.Sin(MathF.PI*MathF.Sqrt(t/length)),
                Maneuver.Smash=>(.29f*MathF.Sin(680*t+10*(1-MathF.Exp(-60*t)))+foam*.77f)*MathF.Exp(-16*t)
                    +.078f*MathF.Sin(x*(420+560*t))*MathF.Exp(-11*t),
                Maneuver.Broadside=>(.48f*MathF.Sin(x*65+8*(1-MathF.Exp(-48*t)))+.65f*rush)*MathF.Exp(-12*t)
                    +(.5f*foam+.07f*MathF.Sin(x*(340+910*t)))*MathF.Sin(MathF.PI*t/length)*MathF.Exp(-3*t),
                Maneuver.Burst=>(.57f*white+.35f*MathF.Sin(x*128+water*4))*MathF.Exp(-35*t)
                    +(.85f*foam+.13f*MathF.Sin(x*(570-1100*t)))*MathF.Exp(-12*t),
                Maneuver.Haunt=>(.48f*foam+.14f*MathF.Sin(x*(288+320*t)))*MathF.Exp(-9*t)
                    +.65f*Bell(t,587)+.34f*Bell(t-.04f,880),
                Maneuver.Thunder=>(.49f*white+.3f*MathF.Sin(x*1410+white))*MathF.Exp(-47*t)
                    +(1.1f*rush+.33f*MathF.Sin(x*(92-76*t)+low*6))*MathF.Exp(-6*t)
                    +.47f*foam*MathF.Exp(-39*Math.Abs(t-.085f)),
                Maneuver.Damage=>(.39f*white+.51f*MathF.Sin(x*109+water*2))*MathF.Exp(-21*t)
                    +(.38f*MathF.Sin(x*68)+.25f*MathF.Sin(x*91)+.35f*water)*MathF.Exp(-6*t),
                Maneuver.Warning=>(.15f*MathF.Sin(x*(186+88*t)+2*MathF.Sin(x*5))+.09f*MathF.Sin(x*(372+176*t))
                    +.27f*rush)*MathF.Sin(MathF.PI*t/length)*(.73f+.27f*MathF.Sin(19*t)),
                Maneuver.Repair=>Bell(t,587)+Bell(t-.084f,740)+Bell(t-.17f,880),
                Maneuver.Pulse=>(.15f*MathF.Sin(x*(414+490*t))+.052f*MathF.Sin(x*(828+980*t))+.09f*foam)
                    *(.72f+.28f*MathF.Sin(x*(6+9*t)))*Math.Min(1,6*t),
                Maneuver.Rumble=>(.26f*MathF.Sin(x*(57+28*t)+low*2)+.19f*MathF.Sin(x*(114+56*t))
                    +low*1.35f+rush*.42f)*MathF.Sin(MathF.PI*t/length),
                Maneuver.Breach=>(.54f*MathF.Sin(x*(91-37*t)+low*3)+.28f*MathF.Sin(x*(182-74*t))+.92f*rush)
                    *MathF.Exp(-4*t)+(low*1.26f+foam*.61f)*MathF.Sin(MathF.PI*MathF.Sqrt(t/length)),
                Maneuver.Rush=>(.16f*MathF.Sin(x*147)+.081f*MathF.Sin(x*220)+.052f*MathF.Sin(x*294)+.16f*low)
                    *Math.Min(1,t*19)*MathF.Exp(-3.7f*t),
                Maneuver.Countdown=>.32f*MathF.Sin(390*t+7*(1-MathF.Exp(-45*t)))*MathF.Exp(-11*t)
                    +.16f*foam*MathF.Exp(-21*t),
                Maneuver.Victory=>Bell(t,294)+Bell(t-.12f,370)+Bell(t-.24f,440)+Bell(t-.4f,587)+Bell(t-.58f,880),
                Maneuver.Sunk=>Bell(t,220)+Bell(t-.15f,175)+Bell(t-.35f,147)+low*1.2f*MathF.Exp(-1.5f*t),
                _=>(low*1.6f+.27f*water+.13f*MathF.Sin(x*(61+98*t)+water*.57f))*
                    MathF.Sin(MathF.PI*t/length)*(.75f+.25f*MathF.Cos(25*t))
            };
            float envelope=Math.Clamp(Math.Min(t*420,(length-t)*16),0,1);
            if (action==Maneuver.Impact) envelope*=.8f;
            short sample=(short)(MathF.Tanh(tone)*envelope*32000);
            pcm[i*2]=(byte)sample;
            pcm[i*2+1]=(byte)(sample>>8);
        }
        return pcm;
    }

    static float Bell(float time,float pitch)
    {
        if (time<=0) return 0;
        float wave=time*MathF.Tau*pitch;
        return (.19f*MathF.Sin(wave)+.073f*MathF.Sin(wave*2.01f)+.034f*MathF.Sin(wave*3.98f))
            *Math.Min(1,time*330)*MathF.Exp(-4.3f*time);
    }
}
