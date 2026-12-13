using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

partial class Soundtrack : AudioStreamPlayer
{
    readonly Shanty song=new();
    readonly Vector2[] block=new Vector2[256];
    AudioStreamGeneratorPlayback playback=null!;
    int capacity, sounded;
    float lastFlight,lastShake;
    float latency;
    public override void _Ready()
    {
        Stream=new AudioStreamGenerator{MixRate=Instruments.Rate,BufferLength=.3f};
        latency=(float)AudioServer.GetOutputLatency();
        Start(false,0);
    }
    public async Task Drain()
    {
        StreamPaused=false;
        Stop();
        Stream=null;
        ulong start=Time.GetTicksMsec();
        while (playback.GetReferenceCount()>1 && Time.GetTicksMsec()-start<400)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        playback.Dispose();
    }
    public void Start(bool race,int variation)
    {
        Stop();
        playback?.Dispose();
        sounded=0;
        lastFlight=lastShake=0;
        song.Start(race,variation);
        Play();
        playback=(AudioStreamGeneratorPlayback)GetStreamPlayback();
        capacity=playback.GetFramesAvailable();
        Fill();
    }
    public float PositionSeconds => (song.Sample-capacity+playback.GetFramesAvailable())/(float)Instruments.Rate
        + (float)AudioServer.GetTimeSinceLastMix()-latency;
    public void Mix(Regatta? run)
    {
        song.Power=run==null ? 0:Math.Clamp(run.Chain/48f+run.Power*.49f,0,1);
        song.Motion=run?.Speed/1000 ?? 0;
        song.Route=run?.Part ?? Voice.Gold;
        if (run!=null)
        {
            foreach (var hit in run.Hits)
                if (hit.Beat>sounded) song.Chime(hit.Beat,hit.Voice,hit.Perfect);
            if (lastFlight>0 && run.Flight==0) song.Splash();
            if (run.Shake>lastShake) song.CrashWave();
            lastFlight=run.Flight;
            lastShake=run.Shake;
        }
        Fill(run);
    }
    public void Reward(int key) => song.Chime(key,Voice.Pearl,true);
    void Fill(Regatta? run=null)
    {
        int ahead=playback.GetSkips()==0 ? 5632 : 7424;
        int wanted=playback.GetFramesAvailable()-capacity+ahead;
        for(;wanted>=block.Length;wanted-=block.Length)
        {
            int strike=-1;
            Note target=default;
            if (run is { Notes.Count:>0 })
            {
                target=run.Target;
                strike=target.Beat*Shanty.Pulse-song.Sample;
                if (strike>=0 && strike<block.Length)
                {
                    var predicted=run.Position+run.Forward*(run.Speed*(target.Beat*Regatta.Beat-run.Time));
                    float d=System.Numerics.Vector2.Distance(predicted,target.At);
                    if (d<run.Radius*.95f) sounded=target.Beat;
                    else strike=-1;
                }
            }
            for(int i=0;i<block.Length;i++)
            {
                if (i==strike) song.Chime(target.Beat,target.Voice,true);
                block[i]=song.Next();
            }
            playback.PushBuffer(block);
        }
    }
}
