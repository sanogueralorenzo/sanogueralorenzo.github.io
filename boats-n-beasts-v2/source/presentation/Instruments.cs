namespace BoatsNBeasts;

enum Instrument { Piano, Mandolin, Whistle, Fiddle, Horn, Bass, Bell, Drum, Snare, Tambourine, Crash }

sealed class Instruments
{
    public const int Rate = 32000;
    readonly Dictionary<(Instrument,int),float[]> bank=new();
    public float[] Sample(Instrument voice,int key)
    {
        if (bank.TryGetValue((voice,key),out var sample)) return sample;
        float length=voice switch
        {
            Instrument.Crash=>1.45f, Instrument.Tambourine=>.12f, Instrument.Snare=>.24f, Instrument.Drum=>.44f,
            Instrument.Piano or Instrument.Bell=>1.65f, Instrument.Mandolin=>.42f,_=>1.12f
        };
        sample=new float[(int)(Rate*length)];
        float frequency=440*MathF.Pow(2,(key-69)/12f);
        var noise=new Random(32+key);
        float low=0, previous=0;
        for (int i=0;i<sample.Length;i++)
        {
            float t=i/(float)Rate;
            float x=MathF.Tau*frequency*t;
            float white=noise.NextSingle()*2-1;
            float high=white-previous;
            previous=white;
            low+=.19f*(white-low);
            float vibrato=x+.23f*MathF.Sin(33*t)*Math.Min(1,t*6);
            float s=MathF.Sin(x);
            float bright=MathF.Exp(-9*t);
            float wave=voice switch
            {
                Instrument.Piano=>(.72f*s+.23f*MathF.Sin(x*1.002f)+.32f*MathF.Sin(2.001f*x)*MathF.Exp(-2*t)
                    +bright*(.19f*MathF.Sin(3.009f*x)+.11f*MathF.Sin(5.026f*x)+.05f*low))*MathF.Exp(-3.6f*t),
                Instrument.Mandolin=>(.62f*s+.42f*MathF.Sin(1.005f*x)+.4f*MathF.Sin(2*x)+.28f*MathF.Sin(3*x)+
                    .19f*MathF.Sin(5*x)+low*.56f*MathF.Exp(-116*t))*bright,
                Instrument.Whistle=>(MathF.Sin(vibrato)+.14f*MathF.Sin(2*vibrato)+low*.074f)*MathF.Min(1,t*31),
                Instrument.Fiddle=>String(vibrato)+.37f*String(vibrato*1.006f)+.055f*low,
                Instrument.Horn=>.73f*MathF.Sin(x)+.48f*MathF.Sin(2*x)+.19f*MathF.Sin(3*x)+.1f*MathF.Sin(4*x),
                Instrument.Bass=>(s+.41f*MathF.Sin(x*2)+.17f*MathF.Sin(x*3))*MathF.Exp(-3*t),
                Instrument.Bell=>(s+.35f*MathF.Sin(x*2)+.24f*MathF.Sin(x*3.01f)*bright+.12f*MathF.Sin(x*5.1f)*bright)*MathF.Exp(-4*t),
                Instrument.Drum=>MathF.Sin(322*t+12*(1-MathF.Exp(-38*t)))*MathF.Exp(-11*t)+.3f*low*MathF.Exp(-62*t),
                Instrument.Snare=>(.74f*white+.53f*low+.49f*MathF.Sin(1150*t))*MathF.Exp(-21*t),
                Instrument.Tambourine=>(high*.68f+.24f*MathF.Sin(16031*t)+.2f*MathF.Sin(27858*t))*MathF.Exp(-36*t),
                _=>(.5f*white+.31f*high)*MathF.Exp(-4.4f*t)
            };
            sample[i]=wave*Math.Min(1,t*(voice is Instrument.Horn or Instrument.Fiddle ? 19 : 600))*Math.Min(1,(length-t)*24);
        }
        return bank[(voice,key)]=sample;
    }
    static float String(float x) => .54f*MathF.Sin(x)+.27f*MathF.Sin(2*x)+.15f*MathF.Sin(3*x)+.13f*MathF.Sin(4*x)
        +.10f*MathF.Sin(5*x)+.065f*MathF.Sin(7*x);
}
