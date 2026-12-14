using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

partial class Soundtrack : AudioStreamPlayer
{
    readonly Shanty song=new();
    readonly SeaSounds sea=new();
    readonly Dictionary<Maneuver,AudioStreamPlayer> cues=new();
    readonly AudioStreamPlayer greeting=new();
    readonly Dictionary<(Star,bool),AudioStreamWav> voices=new();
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
            AddChild(cues[action]=new AudioStreamPlayer { Stream=wave, MaxPolyphony=action==Maneuver.Chorus?3:1 });
        }
        AddChild(greeting);
        Stream=new AudioStreamGenerator{MixRate=Instruments.Rate,BufferLength=.3f};
    }
    public void Greet(Haven home,bool duet)
    {
        var key=(home.Resident,duet);
        if (!voices.TryGetValue(key,out var wave))
            voices[key]=wave=new AudioStreamWav {Format=AudioStreamWav.FormatEnum.Format16Bits,
                MixRate=Instruments.Rate,Data=SeaSounds.Greeting(home.Resident,duet)};
        greeting.Stream=wave;
        greeting.VolumeLinear=VolumeLinear*.78f;
        greeting.PitchScale=(home.Index%3) switch {1=>1.19f,2=>1.5f,_=>1};
        greeting.Play();
    }
    public void Celebrate()
    {
        var chord=cues[Maneuver.Awaken];
        chord.VolumeLinear=VolumeLinear*.75f;
        chord.Play();
    }
    public void Charted(Isle isle)
    {
        var bell=cues[Maneuver.Chorus];
        bell.VolumeLinear=VolumeLinear*.8f;
        bell.PitchScale=isle switch { Isle.Moonwell=>1,Isle.Glass=>1.5f,_=>1.19f };
        bell.Play();
    }
    public void Pause(bool pause)
    {
        StreamPaused=pause;
        if (pause) Silence();
    }
    void Silence()
    {
        greeting.Stop();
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
        sea.Bank=boat==null ? 0 : boat.Bank*boat.Heading.X;
        if (boat!=null && boat.Events!=Maneuver.None)
        {
            bool hit=(boat.Events&Maneuver.Impact)!=0;
            if (hit) cues[Maneuver.Dash].VolumeLinear*=.25f;
            foreach (var (action,cue) in cues)
            {
                if ((boat.Events&action)==0 || hit && action is Maneuver.Dash or Maneuver.Breaker) continue;
                cue.VolumeLinear=VolumeLinear*(action==Maneuver.Impact?boat.Impact:.83f);
                cue.PitchScale=action switch
                {
                    Maneuver.Chorus=>MathF.Pow(2,boat.Song.Note/12f),
                    Maneuver.Awaken=>1,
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
