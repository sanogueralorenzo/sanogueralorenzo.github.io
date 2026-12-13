using BoatsNBeasts.Core;
using Godot;
using static BoatsNBeasts.Instrument;
namespace BoatsNBeasts;

sealed class Shanty
{
    public const int Pulse=(int)(Instruments.Rate*Regatta.Beat);
    static readonly int[][] Chords = [[50,53,57,62],[46,50,53,58],[48,52,55,60],[45,49,52,57],[53,57,60,65],[43,46,50,55]];
    static readonly int[][] Changes = [
        [0,1,4,2,0,5,3,0], [0,2,1,3,0,4,2,0], [1,4,2,0,5,0,3,3],
        [0,5,1,3,0,2,3,0], [5,0,2,3,1,2,0,3], [0,1,4,2,5,0,3,0]
    ];
    static readonly int[][] Tune = [
        [74,77,81,79,77,74,72,74], [77,74,70,72,74,77,79,77],
        [72,76,79,81,79,76,74,72], [73,76,81,82,81,79,76,73],
        [77,81,84,81,79,77,76,72], [79,82,79,77,74,70,72,74]
    ];
    struct Player
    {
        public float[] Data;
        public int Age, Length;
        public Vector2 Gain;
    }
    readonly Instruments bank=new();
    readonly Player[] voices=new Player[64];
    readonly Vector2[] echo=new Vector2[Pulse*3/4];
    int count,head;
    float swell, speed, blend, color;
    uint noise=179;
    float wash;
    public int Sample;
    public bool Racing;
    public int Variation;
    public float Power, Motion;
    public Voice Route;
    public void Start(bool race,int variation)
    {
        Racing=race;
        Variation=variation;
        Sample=race ? -4*Pulse : 0;
        count=head=0;
        swell=blend=speed=Power=Motion=0;
        Route=Voice.Gold;
        Array.Clear(echo);
    }
    void Play(Instrument part,int key,float gain,float pan=0,float duration=4)
    {
        if (gain<.001f || count>=voices.Length) return;
        var data=bank.Sample(part,key);
        voices[count++]=new Player{ Data=data,Length=Math.Min(data.Length,(int)(duration*Pulse)),Gain=new Vector2(1-pan,1+pan)*gain };
    }
    public void Splash() => Play(Crash,0,.103f);
    public void CrashWave()
    {
        Play(Drum,0,.24f);
        Play(Crash,0,.19f);
    }
    int Chord(int bar) => Changes[bar/8%6][bar%8];
    public void Chime(int beat,Voice voice,bool perfect)
    {
        int chord=Chord(beat/4);
        int key=Tune[chord][beat%4*2];
        Play(Bell,key,.14f,voice==Voice.Harmony?-.25f:.18f);
        if (perfect) Play(Mandolin,key-12,.083f,-.23f);
        switch (voice)
        {
            case Voice.Harmony: Play(Whistle,Chords[chord][2]+12,.087f,.38f,.84f);break;
            case Voice.Drum: Play(Drum,0,.27f);Play(Snare,0,.12f);break;
            case Voice.Ribbon: Play(Fiddle,key-12,.11f,.35f,1.13f);break;
            case Voice.Pearl: Play(Bell,key+12,.11f,-.34f);Play(Crash,0,.13f);break;
        }
    }
    void Arrange(int tick)
    {
        if (tick<0)
        {
            if (tick%4==0) { Play(Drum,0,.18f);Play(Bell,tick==-4?69:62,.10f); }
            return;
        }
        int bar=tick/16, step=tick%16, eighth=step/2;
        var chord=Chord(bar);
        var notes=Chords[chord];
        var tune=Tune[chord];
        float drums=Math.Clamp(swell*4,0,1), strings=Math.Clamp(swell*2.2f-.35f,0,1);
        float finale=Math.Clamp(swell*2.1f-1.08f,0,1);
        float melody=Racing ? 1:.64f;
        float accent=step%4==0 ? 1:.58f;
        if (step==0)
        {
            Play(Piano,notes[0]-12,.158f,-.18f);
            Play(Horn,notes[0],.082f*finale,-.21f,2.9f);
            Play(Fiddle,notes[1],.062f*strings,-.33f,2.85f);
            if (Racing && bar%8==0) Play(Crash,0,.098f);
        }
        if (step%2==0)
        {
            int pitch=notes[eighth switch {0 or 7=>0,1 or 5=>2,2 or 4=>1,_=>3}];
            Play(Piano,pitch+12,.103f*accent,.18f);
            Play(Mandolin,pitch,.092f*drums,-.38f);
            int index=(eighth+(bar%4==2?2:0))%8;
            if (bar%8==7 && step>=8) index=step==8?2:0;
            int lead=tune[index];
            if (step is 0 or 4 or 6 or 8 or 12 or 14)
            {
                float length=step is 0 or 8 ? .94f:.43f;
                Play(Whistle,lead,.075f*melody*(Route==Voice.Harmony?1.29f:1),-.28f,length);
                Play(Fiddle,lead-12,.12f*strings,.27f,length);
                if (Variation==1) Play(Mandolin,lead,.072f,.3f);
            }
            if (step is 0 or 6 or 8 or 12)
                Play(Bass,notes[step==6 ? 2:0]-12,.17f*(.42f+drums*.58f),0,step==0 ? 1.42f:.85f);
            Play(Tambourine,0,(step%4==0?.041f:.075f)*drums,.35f);
        }
        if (!Racing) return;
        if (step is 0 or 8 || step==6 && bar%2==1 || step==14 && strings>.35f)
            Play(Drum,0,.23f*(.3f+.7f*drums));
        if (step is 4 or 12 || step==15 && bar%4==3)
            Play(Snare,0,.148f*drums,-.09f);
        if (step is 3 or 7 or 11 or 15)
            Play(Mandolin,notes[(eighth+1)%4]+12,.082f*strings,.44f);
        if (step is 2 or 10 && Route==Voice.Drum) Play(Drum,0,.165f);
        if (step is 6 or 12 && Variation==2) Play(Horn,notes[2],.081f,.2f,.71f);
        if (bar%8==7 && step>=12) Play(Snare,0,.125f*strings);
    }
    public Vector2 Next()
    {
        int unit=Racing ? Pulse/4 : Pulse*3/8;
        if (Sample%unit==0) Arrange(Sample/unit);
        Sample++;
        swell+=(Power-swell)*.00021f;
        speed+=(Motion-speed)*.00025f;
        blend=Math.Min(1,blend+.00066f);
        Vector2 sum=default;
        for(int i=count-1;i>=0;i--)
        {
            ref var v=ref voices[i];
            sum+=v.Gain*(v.Data[v.Age]*Math.Min(1,(v.Length-v.Age)/950f));
            if (++v.Age>=v.Length) voices[i]=voices[--count];
        }
        noise=unchecked(noise*1664525+1013904223);
        float white=noise/2147483648f-1;
        wash+=(white-wash)*.095f;
        color+=(wash-color)*.012f;
        sum+=Vector2.One*((wash-color)*(.024f+speed*.117f)+color*.18f);
        var delay=echo[head];
        echo[head]=sum+new Vector2(delay.Y,delay.X)*.31f;
        head=(head+1)%echo.Length;
        sum=(sum+delay*.205f)*blend*(Racing?1.32f:1.02f);
        return new(sum.X/(1+.55f*Math.Abs(sum.X)),sum.Y/(1+.55f*Math.Abs(sum.Y)));
    }
}
