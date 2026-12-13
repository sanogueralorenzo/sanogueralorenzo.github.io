using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class VoyageAudio : Node
{
    const int Rate = 24000;
    readonly Random variation = new(841);
    readonly Dictionary<string, Sound> cues = new();
    AudioStreamPlayer effectsPlayer = null!;
    AudioStreamPlaybackPolyphonic? effectsPlayback;
    AudioStreamGeneratorPlayback? backing;
    readonly Vector2[] buffer = new Vector2[1024];
    readonly Score score = new();
    float musicLevel, effectsLevel, duck;
    bool paused, onBeat, bracing;
    int limiter = -1, capacity;
    float lookahead;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") return;
        CreateCues();
        limiter = AudioServer.GetBusEffectCount(0);
        AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -1.25f });
        effectsPlayer = Start(new AudioStreamPolyphonic { Polyphony = 20 });
        effectsPlayback = (AudioStreamPlaybackPolyphonic)effectsPlayer.GetStreamPlayback();
        var music = Start(new AudioStreamGenerator { MixRate = Rate, BufferLength = .3f });
        backing = (AudioStreamGeneratorPlayback)music.GetStreamPlayback();
        capacity = backing.GetFramesAvailable();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationApplicationFocusOut && what != NotificationApplicationFocusIn) return;
        foreach (AudioStreamPlayer player in GetChildren()) player.StreamPaused = what == NotificationApplicationFocusOut;
    }

    public override void _ExitTree()
    {
        if (limiter >= 0) AudioServer.RemoveBusEffect(0, limiter);
    }

    AudioStreamPlayer Start(AudioStream stream)
    {
        var player = new AudioStreamPlayer { Stream = stream };
        AddChild(player);
        player.Play();
        return player;
    }

    public void Mix(float dt, float speed, Shore? shore, bool battle, bool boss, bool paused, float music, float effects)
    {
        if (backing == null) return;
        this.paused = paused;
        if (effects<=0 && effectsPlayback!=null)
        {
            effectsPlayer.Stop();
            effectsPlayback = null;
            duck = 0;
        }
        effectsPlayer.VolumeLinear = effects;
        if (effects>0 && effectsPlayback==null)
        {
            effectsPlayer.Play();
            effectsPlayback = (AudioStreamPlaybackPolyphonic)effectsPlayer.GetStreamPlayback();
            Cue("click");
        }
        float ease = 1 - MathF.Exp(-dt * 2.7f);
        bool ashore = shore != null;
        float village = 0, lanterns = 0, relay = 0;
        if (shore is { Secret: Secret.Relay, Exploring: true, Flying: false })
        {
            village = 1;
            lanterns = .6f * shore.Elevation / shore.Map.Peak + .1f * shore.Lights;
            relay = shore.Searching ? 1 : 0;
        }
        bool beat = shore is { Secret: Secret.Chimes, Searching: true, OnBeat: true };
        if (beat && !onBeat) Cue("beat");
        onBeat = beat;
        bool brace = shore is { CounterIn: <= Shore.BraceLead };
        if (brace && !bracing && !paused) Cue("brace");
        bracing = brace;
        float blossom = shore is { Secret: Secret.Chest, Exploring: true, Flying: false, LookingBack: false }
            ? .32f + .68f * shore.Elevation / shore.Map.Peak : 0;
        score.Blossom = Mathf.Lerp(score.Blossom, blossom, ease);
        var cascade = Vector2.Zero;
        if (blossom>0)
        {
            var water = EnvironmentArt3D.BlossomSpring(Itinerary.Islands[0].Shape!) - shore!.Position;
            float pan = .55f*Mathf.Clamp(water.X/520,-1,1);
            float near = 1-Mathf.SmoothStep(300,1200,water.Length());
            cascade = new Vector2(1-pan,1+pan)*near;
        }
        score.Cascade = score.Cascade.Lerp(cascade,ease);
        float wreck = shore is { Secret: Secret.Salvage, Exploring:true, Flying:false } ? .48f+.52f*shore.Elevation/shore.Map.Peak : 0;
        float crown = shore is { Secret: Secret.Chimes, Exploring: true }
            ? .28f + .72f * Math.Min(1, shore.Elevation / shore.Map.Peak) : 0;
        score.Crown = Mathf.Lerp(score.Crown, crown, ease);
        score.Wreck = Mathf.Lerp(score.Wreck, wreck, ease);
        score.Village = Mathf.Lerp(score.Village, village, ease);
        score.Lanterns = Mathf.Lerp(score.Lanterns, lanterns, ease);
        score.Relay = Mathf.Lerp(score.Relay, relay, ease);
        score.Land = Mathf.Lerp(score.Land, ashore ? 1 : 0, ease);
        score.Glide = Mathf.Lerp(score.Glide, shore?.Flying == true ? 1 : 0, ease);
        score.Motion = Mathf.Lerp(score.Motion, Mathf.Clamp(speed, 0, 1), ease);
        score.Danger = Mathf.Lerp(score.Danger, battle || boss ? 1 : 0, ease);
        score.Storm = Mathf.Lerp(score.Storm, boss ? 1 : 0, ease);
        musicLevel = shore is { Secret: Secret.Chimes, Searching: true } ? music - .7f * Math.Min(music,effects) : music;
        effectsLevel = effects;
    }

    public void Cue(string kind, float offset = 0)
    {
        if (effectsPlayback == null || !cues.TryGetValue(kind, out var cue)) return;
        ulong now = Time.GetTicksMsec();
        if (now < cue.Next) return;
        cue.Next = now + cue.Gap;
        if (kind is "signal" or "imitation0" or "lastVerse" or "return" or "rescue" or "defeat") duck = 2.3f;
        if (kind is "chorus" or "victory") duck = 3.3f;
        float pitch = 1 + cue.Variation * (variation.NextSingle() * 2 - 1);
        var side = offset < -50 ? cue.Left : offset > 50 ? cue.Right : null;
        effectsPlayback.PlayStream(side ?? cue.Clip, 0, cue.Db + (side == null ? 0 : 2), pitch);
    }

    public async Task StopAll()
    {
        var music = backing;
        var effects = effectsPlayback;
        backing = null;
        effectsPlayback = null;
        foreach (AudioStreamPlayer player in GetChildren())
        {
            player.Stop();
            player.Stream = null;
        }
        cues.Clear();
        var start = Time.GetTicksMsec();
        while ((music?.GetReferenceCount()>1 || effects?.GetReferenceCount()>1) && Time.GetTicksMsec()-start<400)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        music?.Dispose();
        effects?.Dispose();
    }

    public override void _Process(double delta)
    {
        if (backing == null || effectsPlayer.StreamPaused) return;
        duck = Math.Max(0, duck - (float)delta);
        int free = backing.GetFramesAvailable();
        int queued = capacity - free;
        if (lookahead > 0 && queued < Rate / 20) lookahead = .3f;
        else lookahead = Math.Max(.17f, lookahead - (float)delta * .015f);
        int available = Math.Min(free, (int)(Rate * lookahead) - queued);
        float gain = paused ? musicLevel * .34f : musicLevel - .65f * Math.Min(musicLevel,effectsLevel) * Math.Min(duck,1);
        while (available > 0)
        {
            int count = Math.Min(buffer.Length, available);
            var block = buffer.AsSpan(0, count);
            score.Render(block, gain, effectsLevel * (paused ? .42f : 1));
            backing.PushBuffer(block);
            available -= count;
        }
    }

    static float Sin(float turns) => MathF.Sin(MathF.Tau * turns);
    static float Decay(float t, float rate) => MathF.Exp(-rate * t);
    static float Pluck(float t, float hz)
    {
        if (t < 0) return 0;
        float x = t * hz;
        float tone = .55f * Sin(x) + .21f * Sin(x * 1.997f);
        float pick = .14f * Sin(x * 3.004f) + .1f * Sin(x * 5.012f);
        return Math.Min(t * 350, 1) * Decay(t, 3.25f) * (tone + pick * Decay(t, 10));
    }
}
