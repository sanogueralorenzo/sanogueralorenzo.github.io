using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

partial class Soundtrack : AudioStreamPlayer
{
    readonly Shanty song=new();
    readonly Vector2[] block=new Vector2[256];
    AudioStreamGeneratorPlayback playback=null!;
    int capacity;
    public override void _Ready()
    {
        Stream=new AudioStreamGenerator{MixRate=Instruments.Rate,BufferLength=.3f};
        Play();
        playback=(AudioStreamGeneratorPlayback)GetStreamPlayback();
        capacity=playback.GetFramesAvailable();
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
    public void Mix(Sailing? boat,float volume)
    {
        song.Volume=volume;
        song.Power=boat?.Power??0;
        song.Spray=boat==null ? 0 : Math.Abs(boat.Bank)*.35f+boat.Boost+boat.Impact;
        int ahead=playback.GetSkips()==0 ? 3072 : 5632;
        int wanted=playback.GetFramesAvailable()-capacity+ahead;
        for(;wanted>=block.Length;wanted-=block.Length)
        {
            for(int i=0;i<block.Length;i++) block[i]=song.Next();
            playback.PushBuffer(block);
        }
    }
}
