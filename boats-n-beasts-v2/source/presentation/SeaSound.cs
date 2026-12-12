using Godot;
using BoatsNBeasts.Core;
namespace BoatsNBeasts;

public partial class SeaSound : Node
{
    const int Rate = 22050;
    readonly Dictionary<string, AudioStreamPlayer> voices = new();
    readonly Random random = new(821);
    AudioStreamPlayer sea = null!, wake = null!, strings = null!, drums = null!;
    float creakIn = 5, intensity;
    bool muted;

    static AudioStreamWav Render(float seconds, Func<float, float> sample, bool loop)
    {
        int count = (int)(seconds * Rate);
        var data = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            float edge = Math.Min(1, Math.Min(i, count - i) / 96f);
            short value = (short)(Math.Clamp(sample((float)i / Rate), -1, 1) * edge * 32000);
            data[2 * i] = (byte)value;
            data[2 * i + 1] = (byte)(value >> 8);
        }
        return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = count };
    }
    static float Wave(float cycles) => MathF.Sin(MathF.Tau * cycles);
    float Noise() => random.NextSingle() * 2 - 1;
    AudioStreamPlayer Voice(string name, float length, Func<float, float> sample, float db, bool loop = false)
    {
        var player = new AudioStreamPlayer { Stream = Render(length, sample, loop), VolumeDb = db };
        AddChild(player);
        voices.Add(name, player);
        return player;
    }
    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") return;
        float wash = 0, rush = 0, rumble = 0;
        sea = Voice("sea", 9, t => (wash += .075f * (Noise() - wash)) * (.6f + .25f * Wave(t / 4.5f) + .12f * Wave(t / 3)), -17, true);
        wake = Voice("wake", 3, t => (rush += .16f * (Noise() - rush)) * (.7f + .15f * Wave(t * 3)), -60, true);
        void Note(string name, float start, float end, float seconds, float breath, float db = -21) =>
            Voice(name, seconds, t => MathF.Exp(-5 * t / seconds) * (Wave(t * (start + (end - start) * t / (2 * seconds))) * (1 - breath) + breath * Noise()), db);
        Note("shot", 145, 38, .38f, .31f, -16);
        Note("magic", 620, 1120, .29f, .03f, -28);
        Note("arc", 950, 80, .14f, .54f, -26);
        Note("mineDrop", 260, 58, .26f, .15f);
        Note("harpoon", 400, 72, .20f, .36f);
        Note("aura", 155, 310, .37f, .04f, -26);
        Note("kill", 290, 90, .14f, .20f, -22);
        Note("hurt", 120, 42, .48f, .33f, -12);
        Note("boostStart", 80, 230, .55f, .58f, -20);
        Note("explosion", 92, 28, .7f, .45f, -13);
        Note("silver", 1420, 1780, .29f, .01f, -25);
        Note("bell", 665, 670, .9f, .01f, -20);
        Note("warp", 90, 990, 1.2f, .13f);
        Voice("creak", .85f, t => Wave(182 * t + 2 * Wave(2 * t) + .06f * Wave(39 * t)) * Wave(.588f * t), -35);
        Voice("thunder", 3.5f, t => (rumble += .028f * (Noise() - rumble)) * 6 * MathF.Exp(-t) * (.85f + .25f * Wave(3 * t)), -9);
        void Chime(string name, float a, float b, float c) =>
            Voice(name, 1.4f, t => .33f * (Pluck(t, a) + Pluck(t - .09f, b) + Pluck(t - .18f, c)), -13);
        Chime("level", 392, 494, 587);
        Chime("treasure", 523, 659, 784);
        Chime("victory", 294, 440, 587);
        Chime("defeat", 294, 233, 147);
        float[] roots = [146.83f, 116.54f, 174.61f, 130.81f, 146.83f, 196, 116.54f, 130.81f];
        float[] notes = [1, 1.5f, 2, 0, 3, 2, 1.5f, 0, 1, 2, 1.5f, 2, 0, 3, 4, 0];
        strings = Voice("strings", 32, t =>
        {
            int step = (int)(t * 2);
            float root = roots[Math.Min(step / 8, 7)];
            float tune = notes[step % notes.Length];
            return .46f * Pluck(t % 2, root * .5f) + (tune == 0 ? 0 : .34f * Pluck(t % .5f, root * tune));
        }, -22, true);
        drums = Voice("drums", 4, t =>
        {
            float beat = t % .5f;
            float pitch = (int)(t * 2) % 3 == 0 ? 88 : 129;
            return MathF.Exp(-beat * 16) * (.65f * Wave(beat * (pitch - 48 * beat)) + .11f * Noise());
        }, -60, true);
        sea.Play(); wake.Play(); strings.Play(); drums.Play();
    }
    public void StopAll()
    {
        foreach (var voice in voices.Values)
        {
            voice.Stop();
            voice.Stream = null;
        }
        voices.Clear();
    }
    static float Pluck(float t, float hz) => t <= 0 ? 0 :
        MathF.Min(1, t * 80) * MathF.Exp(-5.5f * t) * (.7f * Wave(t * hz) + .20f * Wave(t * hz * 2) + .1f * Wave(t * hz * 3));
    public void Play(string cue)
    {
        if (muted) return;
        string key = cue switch
        {
            "pufferExplosion" or "bossExplosion" => "explosion",
            "upgrade" or "heal" or "discovery" => "treasure",
            "bulwark" => "aura",
            "boss" => "thunder",
            _ => cue
        };
        if (!voices.TryGetValue(key, out var player)) return;
        if (player.Playing && player.GetPlaybackPosition() < .11f) return;
        player.PitchScale = key is "kill" or "shot" or "arc" ? .92f + random.NextSingle() * .16f : 1;
        player.Play();
    }
    public void Mix(float dt, Voyage r, bool menu, bool silent)
    {
        if (voices.Count == 0) return;
        if (silent != muted)
        {
            muted = silent;
            foreach (var voice in voices.Values) voice.StreamPaused = muted;
        }
        if (muted) return;
        bool sailing = r.IsActive && !menu;
        float target = sailing ? Math.Min(1, r.Enemies.Count * .05f + (r.FightingBoss ? .65f : 0)) : 0;
        intensity = Mathf.Lerp(intensity, target, dt * 1.6f);
        drums.VolumeDb = Mathf.LinearToDb(.001f + intensity * .17f);
        strings.VolumeDb = menu ? -20 : -21 + intensity * 5;
        sea.VolumeDb = r.Weather == SeaEvent.Storm ? -9 : -17;
        float speed = sailing ? Math.Min(1, r.Velocity.Length() / 470) : 0;
        wake.VolumeDb = Mathf.LinearToDb(.001f + speed * .115f);
        if (sailing && (creakIn -= dt) <= 0) { Play("creak"); creakIn = 6 + random.NextSingle() * 9; }
    }
}
