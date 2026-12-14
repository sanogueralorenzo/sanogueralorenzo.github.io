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
            Maneuver.Call=>1.7f,Maneuver.Carrier=>4.6f,Maneuver.Chorus=>.86f,Maneuver.Awaken=>2.6f,_=>.88f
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
                Maneuver.Call=>.82f*Bell(t,293.66f)+.75f*Bell(t-.36f,440)
                    +.125f*MathF.Sin(x*146.83f+5*MathF.Sin(t*3))*MathF.Sin(MathF.PI*t/length),
                Maneuver.Carrier=>(.18f*MathF.Sin(x*146.83f+11*MathF.Sin(t*1.9f))+.105f*MathF.Sin(x*220+4*MathF.Sin(3*t)))
                    *MathF.Sin(MathF.PI*t/length)+Bell(t,293.66f)+Bell(t-.58f,440)+Bell(t-1.1f,349.23f),
                Maneuver.Chorus=>Bell(t,587.33f)+.42f*Bell(t-.075f,1174.66f),
                Maneuver.Awaken=>Bell(t,587.33f)+Bell(t-.115f,698.46f)+Bell(t-.23f,880)+Bell(t-.37f,1174.66f)
                    +.7f*Bell(t-.62f,1396.91f)+.5f*Bell(t-.92f,880)
                    +.085f*MathF.Sin(x*293.66f+1.7f*MathF.Sin(6*t))*MathF.Sin(MathF.PI*t/length),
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

    public static byte[] Greeting(Star resident,bool duet)
    {
        float first=resident==Star.Calf?293.66f:587.33f;
        float second=resident==Star.Calf?880:220;
        var pcm=new byte[Instruments.Rate*3];
        for(int i=0;i<pcm.Length/2;i++)
        {
            float t=i/(float)Instruments.Rate;
            float tone=Bell(t,first)+.62f*Bell(t-.17f,first*1.5f);
            if (duet) tone+=Bell(t-.31f,second)+.68f*Bell(t-.48f,first*1.19f)+.58f*Bell(t-.56f,first*2);
            short sample=(short)(tone*24500*Math.Clamp((1.5f-t)*18,0,1));
            pcm[2*i]=(byte)sample;
            pcm[2*i+1]=(byte)(sample>>8);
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
