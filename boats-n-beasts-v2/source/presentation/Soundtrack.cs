using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

partial class Soundtrack : AudioStreamPlayer
{
    readonly Shanty song=new();
    readonly SeaSounds sea=new();
    readonly Dictionary<Maneuver,AudioStreamPlayer> cues=new();
    readonly Vector2[] block=new Vector2[256];
    AudioStreamGeneratorPlayback? playback;
    int framesUntilMusic=3;
    int capacity;
    public override void _Ready()
    {
        foreach (var action in Enum.GetValues<Maneuver>())
        {
            if (action is Maneuver.None or Maneuver.Ready) continue;
            var wave=new AudioStreamWav { Format=AudioStreamWav.FormatEnum.Format16Bits, MixRate=Instruments.Rate,Data=SeaSounds.Cue(action) };
            AddChild(cues[action]=new AudioStreamPlayer { Stream=wave });
        }
        Stream=new AudioStreamGenerator{MixRate=Instruments.Rate,BufferLength=.3f};
    }
    public void Pause(bool pause)
    {
        StreamPaused=pause;
        if (pause) foreach(var cue in cues.Values) cue.Stop();
    }
    public async Task Drain()
    {
        foreach(var cue in cues.Values) cue.Stop();
        StreamPaused=false;
        Stop();
        Stream=null;
        if (playback==null) return;
        ulong start=Time.GetTicksMsec();
        while (playback.GetReferenceCount()>1 && Time.GetTicksMsec()-start<400)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        playback.Dispose();
    }
    public void Mix(Sailing? boat,float volume)
    {
        if (playback==null)
        {
            if (framesUntilMusic>0) { framesUntilMusic--;return; }
            Play();
            playback=(AudioStreamGeneratorPlayback)GetStreamPlayback();
            capacity=playback.GetFramesAvailable();
        }
        song.Volume=volume;
        sea.Power=boat?.Power??0;
        song.Power=boat?.Hunt is { } hunt ? Math.Clamp(sea.Power*.74f+hunt.Pack.Length*.012f,0,1) : sea.Power;
        sea.Bank=boat==null ? 0 : boat.Bank*boat.Heading.X;
        if (boat!=null && boat.Events!=Maneuver.None)
        {
            bool hit=(boat.Events&Maneuver.Impact)!=0;
            if (hit) cues[Maneuver.Dash].VolumeLinear*=.25f;
            foreach (var (action,cue) in cues)
            {
                if ((boat.Events&action)==0 || hit && action is Maneuver.Dash or Maneuver.Breaker) continue;
                if (action==Maneuver.Smash && cue.Playing && cue.GetPlaybackPosition()<.063f) continue;
                cue.VolumeLinear=VolumeLinear*(action switch
                {
                    Maneuver.Impact=>boat.Impact,
                    Maneuver.Countdown=>.46f+.024f*(15-boat.Hunt!.Remaining),
                    Maneuver.Escape when (boat.Events&Maneuver.Repair)!=0=>.35f,
                    _=>.83f
                });
                cue.PitchScale=action switch
                {
                    Maneuver.Smash=>1+Math.Min(8,boat.Hunt!.Streak)*.066f,
                    Maneuver.Sunk or Maneuver.Victory or Maneuver.Repair or Maneuver.Warning or Maneuver.Escape=>1,
                    _=>.97f+.06f*Mathf.Sin(boat.Time*21)
                };
                cue.Play();
            }
        }
        int wanted=playback.GetFramesAvailable()-capacity+5632;
        for(;wanted>=block.Length;wanted-=block.Length)
        {
            for(int i=0;i<block.Length;i++)
            {
                var (left,right)=sea.Next();
                block[i]=song.Next()+new Vector2(left,right);
            }
            playback.PushBuffer(block);
        }
    }
}
