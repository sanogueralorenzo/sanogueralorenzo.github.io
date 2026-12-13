using Godot;
using static BoatsNBeasts.Instrument;
namespace BoatsNBeasts;

sealed class Shanty
{
    const int Pulse=Instruments.Rate*60/100;
    static readonly int[][] Chords = [[50,53,57,62],[46,50,53,58],[48,52,55,60],[45,49,52,57],[53,57,60,65],[43,46,50,55]];
    static readonly int[][] Changes = [
        [0,1,4,2,0,5,3,0], [0,2,1,3,0,4,2,0], [1,4,2,0,5,0,3,3],
        [0,5,1,3,0,2,3,0], [5,0,2,3,1,2,0,3]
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
    int count,head,sample;
    float swell,level;
    public float Volume,Power;

    public Shanty()
    {
        swell=1;
        for(int tick=0;tick<Changes.Length*8*16;tick++)
        {
            Arrange(tick);
            count=0;
        }
        swell=0;
    }

    void Play(Instrument part,int key,float gain,float pan=0,float duration=4)
    {
        if (gain<.001f || count>=voices.Length) return;
        var data=bank.Sample(part,key);
        voices[count++]=new Player{ Data=data,Length=Math.Min(data.Length,(int)(duration*Pulse)),Gain=new Vector2(1-pan,1+pan)*gain };
    }
    void Arrange(int tick)
    {
        int bar=tick/16, step=tick%16, eighth=step/2;
        int passage=bar/8;
        if (passage==Changes.Length || passage==2 && bar%8<4) return;
        int chord=Changes[passage][bar%8];
        var notes=Chords[chord];
        var tune=Tune[chord];
        float drums=Math.Clamp(swell*1.6f-.18f,0,1), strings=Math.Clamp(swell*1.8f-.48f,0,1);
        float horns=Math.Clamp(swell*3-1.9f,0,1);
        float melody=passage is 0 or 4 && bar%8<4 ? .45f+.42f*swell : 0;
        if (passage==1) { strings=0;drums*=.55f;horns=0; }
        if (passage==2) { strings=drums=horns=0; }
        if (passage==3) horns=0;
        bool answer=passage is 1 or 2 || bar%8 is 4 or 5;
        float accent=step%4==0 ? 1:.58f;
        if (step==0)
        {
            Play(Piano,notes[0]-12,.158f,-.18f);
            Play(Horn,notes[0],.082f*horns,-.21f,2.9f);
            Play(Fiddle,notes[1],.062f*strings,-.33f,2.85f);
        }
        if (step%2==0)
        {
            int pitch=notes[eighth switch {0 or 7=>0,1 or 5=>2,2 or 4=>1,_=>3}];
            if (step%4==0 || passage is 0 or 4) Play(Piano,pitch+12,.092f*accent,.22f);
            Play(Mandolin,pitch,.092f*drums,-.38f);
            int index=(eighth+(bar%4==2?2:0))%8;
            if (bar%8==7 && step>=8) index=step==8?2:0;
            int lead=tune[index];
            if (step is 0 or 4 or 6 or 8 or 12 or 14)
            {
                float length=step is 0 or 8 ? .94f:.43f;
                Play(Whistle,lead,.075f*melody,-.28f,length);
                if (answer) Play(Mandolin,lead,.102f,.32f);
                else if (bar%8!=7) Play(Fiddle,lead-12,.083f*strings,.27f,length);
            }
            if (step is 0 or 8 || step is 6 or 12 && passage!=2)
                Play(Bass,notes[step==6 ? 2:0]-12,.17f*(.42f+drums*.58f),0,step==0 ? 1.42f:.85f);
            Play(Tambourine,0,(step%4==0?.041f:.075f)*drums,.35f);
        }
        if (step is 0 or 8 || step==6 && bar%2==1 || step==14 && strings>.35f)
            Play(Drum,0,.20f*drums);
        if (step is 4 or 12 || step==15 && bar%4==3)
            Play(Snare,0,.148f*drums,-.09f);
        if (step is 3 or 7 or 11 or 15)
            Play(Mandolin,notes[(eighth+1)%4]+12,.082f*strings,.44f);
        if (bar%8==7 && step>=12) Play(Snare,0,.125f*strings);
    }
    public Vector2 Next()
    {
        const int unit=Pulse/4;
        if (sample%unit==0) Arrange(sample/unit);
        sample=(sample+1)%(Pulse*4*8*(Changes.Length+1));
        swell+=(Power-swell)*.000065f;
        level+=(Volume-level)*.001f;
        Vector2 sum=default;
        for(int i=count-1;i>=0;i--)
        {
            ref var v=ref voices[i];
            sum+=v.Gain*(v.Data[v.Age]*Math.Min(1,(v.Length-v.Age)/950f));
            if (++v.Age>=v.Length) voices[i]=voices[--count];
        }
        var delay=echo[head];
        echo[head]=sum+new Vector2(delay.Y,delay.X)*.31f;
        head=(head+1)%echo.Length;
        sum=(sum+delay*.205f)*level;
        return new(sum.X/(1+.55f*Math.Abs(sum.X)),sum.Y/(1+.55f*Math.Abs(sum.Y)));
    }
}
