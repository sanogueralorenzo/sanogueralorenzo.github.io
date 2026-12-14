using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

partial class Soundtrack : AudioStreamPlayer
{
    readonly Shanty song=new();
    readonly SeaSounds sea=new();
    readonly Dictionary<Maneuver,AudioStreamPlayer> cues=new();
    readonly AudioStreamPlayer2D broadside=new(),burst=new();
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
            if (action is Maneuver.Broadside or Maneuver.Burst)
            {
                var voice=action==Maneuver.Broadside ? broadside : burst;
                voice.Stream=wave;
                voice.MaxDistance=6000;
                voice.PanningStrength=1.55f;
                AddChild(voice);
            }
            else AddChild(cues[action]=new AudioStreamPlayer { Stream=wave });
        }
        Stream=new AudioStreamGenerator{MixRate=Instruments.Rate,BufferLength=.3f};
    }
    public void Pause(bool pause)
    {
        StreamPaused=pause;
        if (pause) Silence();
    }
    void Silence()
    {
        broadside.Stop();
        burst.Stop();
        foreach(var cue in cues.Values) cue.Stop();
    }
    public async Task Drain()
    {
        Silence();
        StreamPaused=false;
        Stop();
        Stream=null;
        if (playback==null) return;
        ulong start=Time.GetTicksMsec();
        while (playback.GetReferenceCount()>1 && Time.GetTicksMsec()-start<400)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        playback.Dispose();
    }
    void PlaySide(AudioStreamPlayer2D voice,float pan,float gain,float pitch)
    {
        var size=GetViewport().GetVisibleRect().Size;
        voice.Position=size*new Vector2(.5f+.32f*pan,.5f);
        voice.VolumeLinear=VolumeLinear*gain;
        voice.PitchScale=pitch;
        voice.Play();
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
        song.Power=sea.Power;
        var pulse=cues[Maneuver.Pulse];
        float delay=-1;
        if (boat?.Hunt is { } hunt)
        {
            int nearby=0;
            foreach(ref readonly var enemy in hunt.Pack)
            {
                if ((enemy.At-boat.Position).LengthSquared()>=1250*1250) continue;
                nearby++;
                if (enemy.Kind==Beast.Crown) delay=Survival.PulseTime-enemy.Age;
            }
            song.Power=Math.Min(1,sea.Power*.74f+nearby*.012f);
            if ((boat.Events&Maneuver.Broadside)!=0)
                PlaySide(broadside,hunt.BroadsideDirection.X,.72f,1+.06f*MathF.Sin(boat.Time*12));
            if ((boat.Events&Maneuver.Burst)!=0 && (!burst.Playing || burst.GetPlaybackPosition()>.09f))
                PlaySide(burst,hunt.BroadsideDirection.X,.56f,1+.035f*Math.Min(hunt.Chain,8));
        }
        if (delay is >0 and <=.5f)
        {
            if (!pulse.Playing)
            {
                pulse.VolumeLinear=VolumeLinear*.68f;
                pulse.Play(.5f-delay);
            }
        }
        else if (pulse.Playing) pulse.Stop();
        sea.Bank=boat==null ? 0 : boat.Bank*boat.Heading.X;
        if (boat!=null && boat.Events!=Maneuver.None)
        {
            bool hit=(boat.Events&Maneuver.Impact)!=0;
            if (hit) cues[Maneuver.Dash].VolumeLinear*=.25f;
            foreach (var (action,cue) in cues)
            {
                if ((boat.Events&action)==0 || hit && action is Maneuver.Dash or Maneuver.Breaker) continue;
                if (action==Maneuver.Smash && cue.Playing && cue.GetPlaybackPosition()<.063f) continue;
                if (action==Maneuver.Haunt && cue.Playing && cue.GetPlaybackPosition()<.14f) continue;
                cue.VolumeLinear=VolumeLinear*(action switch
                {
                    Maneuver.Impact=>boat.Impact,
                    Maneuver.Haunt=>.54f,
                    Maneuver.Countdown=>.46f+.024f*(15-boat.Hunt!.Remaining),
                    _=>.83f
                });
                cue.PitchScale=action switch
                {
                    Maneuver.Haunt=>1+Math.Min(12,boat.Hunt!.Chain)*.023f,
                    Maneuver.Smash=>1+Math.Min(8,boat.Hunt!.Streak)*.066f,
                    Maneuver.Sunk or Maneuver.Victory or Maneuver.Repair or Maneuver.Warning=>1,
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
