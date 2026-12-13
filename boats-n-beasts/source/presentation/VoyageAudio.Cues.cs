using Godot;
namespace BoatsNBeasts;

public partial class VoyageAudio
{
    sealed class Sound(AudioStreamWav clip, float db, ulong gap, float variation)
    {
        public readonly AudioStreamWav Clip = clip;
        public AudioStreamWav? Left, Right;
        public readonly float Db = db, Variation = variation;
        public readonly ulong Gap = gap;
        public ulong Next;
    }

    public const float ImitationBeat = .28f, ImitationLength = 1.46f;

    static float Bell(float hz, float t)
    {
        if (t <= 0) return 0;
        float x = hz * t;
        float bronze = .24f * Sin(x * 2.67f) + .115f * Sin(x * 3.89f) + .04f * Sin(x * 5.41f);
        return Math.Min(t * 720, 1) * (.42f * Sin(x) * Decay(t, 2.1f) +
            bronze * Decay(t, 5) + .17f * Sin(x * .5f) * Decay(t, 3.6f));
    }

    static float Mara(float t) => Bell(440, t) + Bell(523.25f, t - .34f) + Bell(587.33f, t - .56f);

    static float VoicePair(float hz, float t)
    {
        if (t <= 0) return 0;
        float swell = Math.Min(1, t * 3.8f);
        float phase = hz * t - .24f * (1 - Decay(t, 12));
        float a = phase + .052f * Sin(t * 4.8f) * swell;
        float b = phase * 1.004f + .067f * Sin(t * 5.1f);
        return swell * (.36f * Sin(a) + .27f * Sin(b) + .21f * Sin(2 * a) +
            .12f * Sin(2 * b) + .08f * Sin(3 * a) + .036f * Sin(5 * b));
    }

    static float Wood(float hz, float t)
    {
        if (t <= 0) return 0;
        float x = hz * t;
        return Math.Min(1, t * 730) * (.72f * Sin(x) * Decay(t, 8) +
            (.26f * Sin(3.98f * x) + .13f * Sin(9.34f * x)) * Decay(t, 41));
    }

    static float Organ(float hz, float t)
    {
        if (t <= 0) return 0;
        float phase = hz * t + .043f * Sin(4.9f * t);
        return Math.Min(1, t * 10) * Decay(t, 2.7f) * (.46f * Sin(phase) + .31f * Sin(phase * 1.007f)
            + .22f * Sin(phase * 2) + .17f * Sin(phase * 3) + .091f * Sin(phase * 5));
    }

    void CreateCues()
    {
        var random = new Random(529);
        float rumble = 0, spray = 0;

        void Add(string name, float seconds, float db, Func<float, float> waveform, float variation = 0, ulong gap = 84)
        {
            int count = (int)(seconds * Rate);
            byte[] pcm = new byte[count * 2];
            rumble = spray = 0;
            for (int i = 0; i < count; i++)
            {
                float noise = 2 * random.NextSingle() - 1;
                rumble += .045f * (noise - rumble);
                spray += .45f * (noise - spray);
                float fade = Math.Min(1, Math.Min(i / 24f, (count - i) / 350f));
                float x = waveform((float)i / Rate) * fade;
                short sample = (short)(MathF.Tanh(x) * 32000);
                pcm[i * 2] = (byte)sample;
                pcm[i * 2 + 1] = (byte)(sample >> 8);
            }
            AudioStreamWav Clip(byte[] data, bool stereo = false) => new()
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = stereo, Data = data
            };
            var sound = new Sound(Clip(pcm), db, gap, variation);
            if (name is "knell" or "quill" or "bloom" or "cantor" or "vesper" or "fallingStars")
            {
                byte[] left = new byte[count * 4], right = new byte[count * 4];
                for (int i = 0; i < count; i++)
                {
                    int src = i * 2, dst = i * 4;
                    int far = (short)(pcm[src] | pcm[src + 1] << 8) >> 1;
                    left[dst] = right[dst + 2] = pcm[src];
                    left[dst + 1] = right[dst + 3] = pcm[src + 1];
                    left[dst + 2] = right[dst] = (byte)far;
                    left[dst + 3] = right[dst + 1] = (byte)(far >> 8);
                }
                sound.Left = Clip(left, true);
                sound.Right = Clip(right, true);
            }
            cues.Add(name, sound);
        }

        float Impact(float t, float hz) =>
            (.62f * Sin(t * hz + .96f * (1 - Decay(t, 77))) + .56f * rumble) * Decay(t, 16) + spray * Decay(t, 70);
        float Swish(float t, float hz) =>
            (.85f * spray + 1.24f * rumble + .19f * Sin(t * hz / (1 + 1.8f * t))) * Math.Min(1, t * 21) * Decay(t, 9);
        float Blast(float t) => Impact(t, 93) + (1.58f * rumble + .36f * Sin(t * 47)) * Decay(t, 5.6f);
        float Spark(float t) => (.33f * Sin(780 * t + 4 * Sin(119 * t)) + spray) * Decay(t, 20);
        float Timber(float t) => t <= 0 ? 0 : (.33f * Sin(184 * t) + .18f * Sin(327 * t) + .66f * spray) * Decay(t, 41);

        float Windlass(float t)
        {
            float turn = t * 4 - .34f * Sin(t / 3.2f);
            float tooth = (turn % 1) * .25f;
            float rope = Sin(154 * t + .48f * Sin(turn * .5f)) + .45f * Sin(310 * t);
            return .64f * Timber(tooth) + .18f * rope * Decay(tooth, 13) + .33f * rumble;
        }

        float Paper(float t) => Timber(t)*.52f + spray*MathF.Sin(t*26)*Decay(t,9);
        Add("unseal",.46f,-14,Paper);
        Add("fourth",3.2f,-14,t => Paper(t)+Mara(t-.23f)+Bell(698.46f,t-1.85f));
        Add("click", .17f, -15, t => Pluck(t, 659) * Decay(t, 12) + .34f * Timber(t));
        Add("choice", .68f, -15, t => Pluck(t, 440) + Pluck(t - .068f, 659));
        Add("answer",1.6f,-11,t => Pluck(t,220) + .6f*Bell(293.66f,t-.14f));
        Add("signal", 2.72f, -10, t => Mara(t) + .21f * Mara(t - .85f), gap: 1250);
        float Answer(float hz, float t) => t <= 0 ? 0 : VoicePair(hz, t) * Decay(t, 2.7f);
        Add("chorus", 3.7f, -10, t => Mara(t) + Answer(220, t - .83f) +
            Answer(261.63f, t - 1.25f) + Answer(293.66f, t - 1.55f), gap: 2600);
        float Soar(float hz,float t,float duration=2.4f) => t<=0 || t>=duration ? 0 :
            VoicePair(hz,t)*MathF.Sin(MathF.PI*t/duration);
        Add("songflight",5.6f,-13,t => Swish(t,196)*.35f + Soar(220,t-.56f) +
            Soar(261.63f,t-1.66f) + Soar(293.66f,t-2.76f) + .48f*Bell(587.33f,t-4.65f));
        Add("note1", 1.63f, -10, t => Bell(440, t));
        Add("note2", 1.63f, -10, t => Bell(523.25f, t));
        Add("note3", 1.83f, -10, t => Bell(587.33f, t));
        Add("distress", 1.62f, -12, t => Bell(440, t) + Bell(440, t - .21f) + Bell(440, t - .42f));
        Add("bell", 1.83f, -13, t => Bell(587.33f, t));
        Add("letter",1.52f,-13,t=>Pluck(t,440)+Pluck(t-.13f,659)+Bell(880,t-.31f));
        Add("delivered",2.1f,-12,t=>Mara(t));
        Add("vista",3.4f,-13,t=>Bell(880,t)+.59f*Bell(1046.5f,t-.47f)+.42f*Bell(1174.66f,t-.83f));
        Add("canvas",.81f,-14,t=>Swish(t,285)+Pluck(t-.21f,392));
        Add("whistle",.74f,-19,t => Sin(917*t+184*t*t)*Math.Min(1,t*17)*Decay(t,5));
        Add("tea",1.03f,-13,t=>Pluck(t,329.63f)+Bell(987.77f,t-.17f)*.42f);
        Add("bottle",1.2f,-12,t=>Pluck(t,392)+Bell(784,t-.14f)*.61f+Bell(987.77f,t-.26f)*.49f);
        Add("honey",.9f,-13,t=>Pluck(t,523)+Pluck(t-.1f,784));
        Add("kite",2.4f,-14,t=>Swish(t,246)+.48f*rumble*MathF.Sin(t*MathF.PI/2.4f)+Bell(659,t-.24f));
        Add("landed",.55f,-15,t=>Timber(t)+Swish(t,198));
        Add("cast", .53f, -16, t => Swish(t,320));
        Add("bite", .72f, -11, t => Pluck(t,784)+Pluck(t-.09f,988));
        Add("catch", 1.41f, -13, t => Bell(660,t)+Bell(880,t-.18f));
        Add("buried", 1.5f, -13, t => Timber(t)+Bell(784,t-.23f));
        Add("fitted", 1.2f, -13, t => Timber(t)+Timber(t-.15f)+Bell(587,t-.3f));
        Add("drink", .64f, -14, t => Wood(196,t) + .87f*Spoon(1046.5f,t-.16f) + .53f*Spoon(1568,t-.186f) +
            .79f*Drop(t-.28f,319) + .66f*Drop(t-.352f,528) + .42f*Drop(t-.45f,773));
        Add("dock", 1.44f, -12, t => Impact(t, 125) + .7f * Swish(t, 200) +
            Timber(t - .119f) + Bell(440, t - .23f));
        Add("return", 3.22f, -11, t => .57f * Mara(t) + Pluck(t, 146.83f) + Pluck(t - .56f, 220) +
            Pluck(t - 1.16f, 293.66f) + Pluck(t - 1.48f, 349.23f) + Pluck(t - 1.73f, 440));
        Add("wave", 1.22f, -12, t => (rumble * 2 + spray * .55f) * Math.Min(1, t * 4) * Decay(t, 2.65f));
        Add("step", .16f, -24, t => Timber(t) * .66f + .54f * Impact(t, 102), .14f);
        Add("dash", .51f, -14, t => Swish(t, 180) + .43f * Impact(t, 81), .085f);
        Add("slash", .34f, -13, t => Swish(t, 520) + .29f * Bell(970, t - .043f) * Decay(t, 14), .19f, 105);
        Add("counter",.76f,-12,t => Swish(t,690) + .63f*Bell(1318.51f,t-.04f) + .41f*Bell(1760,t-.09f));
        Add("riposte", .89f, -14, t => Spark(t) + Bell(880, t) + Bell(1174.66f, t - .052f));
        Add("slam", .8f, -11, t => Blast(t) + .63f * Swish(t, 230), .12f);
        Add("knell", .84f, -15, t => Bell(174.61f, t) + .71f * Bell(146.83f, t - .4f), gap: 240);
        Add("bloom", 1.06f, -15, t => Pluck(t,293.66f) + Pluck(t - .21f,440) + Pluck(t - .42f,587.33f)
            + .64f * Organ(698.46f,t - .64f), gap: 240);
        Add("quill", .75f, -15, t => .7f * Swish(t,720) + .44f * Bell(880,t)
            + .33f * Sin(329.63f*t + 314*t*t) * Sin(t*.67f), gap: 205);
        Add("cantor", 1.46f, -15, t => Organ(220,t) + Organ(261.63f,t - .28f) + Organ(329.63f,t - .88f), gap: 240);
        Add("vesper", 1.49f, -13, t => Organ(146.83f,t) + Organ(130.81f,t - .22f) + Organ(110,t - .56f)
            + .81f * rumble * Sin(.36f*t), gap: 400);
        Add("note", .49f, -16, t => Bell(329.63f,t) + .41f * Blast(t), gap: 154);
        Add("swipe", .45f, -14, t => Swish(t,367) + .73f * Impact(t, 94), .08f, 120);
        Add("arc", .28f, -18, Spark, .14f, 115);
        Add("arcane", .56f, -15, t => Swish(t, 290) + Decay(t, 6) *
            (.28f * Sin(380 * t + 420 * t * t) + .16f * Sin(570 * t + 630 * t * t)), .08f);
        Add("lightning", .54f, -12, t => Spark(t) + .4f * Blast(t) + (t > .069f ? Spark(t - .069f) : 0), .12f, 190);
        Add("ember", .63f, -12, t => Swish(t, 245) + spray * Decay(t, 7) * Sin(27 * t), .1f, 210);
        Add("tide", .92f, -11, t => Swish(t, 316) + (.51f * rumble + .22f * Sin(121 * t + 134 * t * t)) * Decay(t, 4), .08f, 200);
        Add("chord", 2.14f, -12, t => Bell(440, t) + Bell(523.25f, t-.07f) + Bell(587.33f, t-.14f));
        float Pulse(float t) => Impact(t, 132) + Decay(t, 4) *
            (.33f * Sin(293.66f * t + .87f * Sin(11 * t)) + .23f * Sin(t * 440) + .7f * rumble);
        Add("pulse", .84f, -12, Pulse);
        Add("interrupt", .68f, -12, t => Bell(1174.66f, t) + .84f * Bell(1760, t - .079f), gap: 320);
        Add("shot", .39f, -14, t => Impact(t, 82) + .29f * Blast(t), .14f, 115);
        Add("harpoon", .38f, -15, t => Timber(t) + Swish(t, 860), .08f);
        Add("ricochet", .31f, -19, t => .65f * Bell(1198, t) * Decay(t, 12), .18f);
        Add("mineDrop", .42f, -15, t => Swish(t, 330) + .42f * Timber(t), .14f);
        Add("hit", .18f, -19, t => Impact(t, 172) + .66f * Timber(t), .19f, 100);
        Add("kill", .65f, -16, t => Impact(t, 116) + Swish(t, 492) + .55f * Pluck(t - .07f, 392), .1f, 130);
        Add("hurt", .56f, -10, t => Blast(t) + .38f * Sin(152 * t - 131 * t * t) * Decay(t, 7), .05f);
        Add("explosion", .84f, -12, Blast, .12f, 160);
        Add("boss", 2.16f, -11, t => Blast(t) + 1.27f * rumble * Decay(t, 1.72f) +
            (.36f * Sin(73 * t) + .19f * Sin(109.4f * t)) * Sin(t * .23f) * Decay(t, .86f));
        Add("surge", 1.66f, -12, t => (1.73f * rumble + .36f * Sin(71 * t + 11 * t * t) +
            .21f * Sin(108 * t + 16 * t * t)) * Sin(t * .31f) * Decay(t, .59f));
        Add("burrow", 1.13f, -12, t => Blast(t) + (.42f * Sin(116 * t - 42 * t * t) +
            1.18f * rumble) * Decay(t, 2.8f) * (.72f + .27f * Sin(15 * t)));
        Add("rise", 1.13f, -12, t => Swish(t, 95) + .72f * Swish(t, 320) +
            (t > .18f ? Blast(t - .18f) : 0));
        Add("silver", .62f, -18, t => Bell(880, t) + Bell(1318.51f, t - .058f));
        Add("treasure", 1.16f, -13, t => Pluck(t, 392) + Pluck(t - .08f, 587.33f) + Pluck(t - .16f, 880));
        Add("heal", 1.1f, -13, t => Pluck(t, 349.23f) + Bell(523.25f, t - .12f));
        Add("clear", 1.85f, -12, t => Pluck(t, 146.83f) + Pluck(t - .07f, 220) +
            Pluck(t - .14f, 293.66f) + Bell(880, t - .31f));
        Add("rescue", 2.65f, -10, t => Blast(t) + Mara(t - .18f));
        Add("victory", 3.8f, -10, t => Mara(t) + .56f * Pluck(t, 146.83f) + .48f * Pluck(t - .34f, 220) +
            .45f * Pluck(t - .56f, 293.66f) + Bell(698.46f, t - 1.6f) + Answer(293.66f, t - 1.6f));
        Add("defeat", 2.84f, -11, t => .56f * Blast(t) + Bell(293.66f, t) + Bell(261.63f, t - .42f) +
            Bell(220, t - .87f) + Pluck(t - 1.24f, 146.83f));

        float Gull(float t,float hz)
        {
            if (t is <= 0 or >= .49f) return 0;
            float phase = hz*t + 12*Sin(t*1.36f-.16f) + .21f*Sin(t*22);
            float breath = MathF.Sin(t*MathF.PI/.49f);
            return breath*breath*(.52f*Sin(phase)+.29f*Sin(phase*2)+.18f*spray);
        }
        Add("gull",1.27f,-16,t => Gull(t,886)+.6f*Gull(t-.41f,1050));
        Add("gulls",2.7f,-20,t => Gull(t-.94f,886)+.67f*Gull(t-1.37f,760)+.31f*Gull(t-2.09f,872));
        Add("runner",3.3f,-14,t=>Impact(t,125)+(.65f*rumble+.12f*spray+.15f*Sin(t*(87+42*t)))*MathF.Sin(t*MathF.PI/3.3f));
        Add("lift", 3.2f, -16, t => Impact(t, 98) + Windlass(t) * Math.Min(1, (3.2f - t) * 4));
        Add("moor", 1.3f, -15, t => Impact(t, 78) + Timber(t - .09f) + .64f * Bell(659.25f, t - .14f));

        Add("order", .38f, -16, t => Wood(392, t) + Wood(523.25f, t - .095f), gap: 420);
        Add("miss", .42f, -16, t => Wood(392, t) + Wood(261.63f, t - .12f));
        Add("beat", .43f, -12, t => Wood(880, t));
        Add("watch", 2.12f, -15, t => Bell(220, t) + Bell(293.66f, t - .46f));
        Add("aura", .48f, -17, t => Math.Min(1,t*22)*Decay(t,7) *
            (1.8f*rumble + .38f*spray + .31f*Sin(164*t-145*t*t) + .13f*Sin(246*t-210*t*t)), .09f, 180);
        cues["rig"] = cues["post"] = cues["wick"] = cues["articles"] = cues["order"];
        cues["pikeLine"] = cues["minnowLine"] = cues["search"] = cues["order"];
        cues["missed"] = cues["offbeat"] = cues["miss"];
        cues["supper"] = cues["treasure"];
        cues["charter"] = cues["letter"];
        cues["sal"] = cues["watch"];
        cues["bloomExplosion"] = cues["bossExplosion"] = cues["explosion"];
        cues["relic"] = cues["treasure"];
        cues["squall"] = cues["surge"];
        cues["ambush"] = cues["rise"];
        cues["saved"] = cues["clear"];
        cues["pip"] = cues["silver"];
        cues["calm"] = cues["wave"];
        cues["pull"] = cues["mineDrop"];
        cues["barrel"] = cues["heal"];
        Add("brace", .19f, -13, t => Wood(987.77f,t) + .45f*Wood(1480,t-.047f), gap: 290);
        Add("backhand", .3f, -14, t => Swish(t, 690) + .23f * Wood(1174.66f,t-.034f), .08f);
        Add("finish", .52f, -13, t => Swish(t, 310) + .64f * Impact(t, 94) + .38f * Bell(587.33f,t-.055f), .06f);
        Add("fallingStars", 1.25f, -13, t => Organ(146.83f,t) + .78f * Organ(130.81f,t-.4f) + .72f * Organ(110,t-.8f)
            + .78f * (Wood(587.33f,t) + Wood(523.25f,t-.4f) + Wood(440,t-.8f))
            + .13f * Sin(1174.66f*t - 360*t*t) * Sin(.4f*t), gap: 400);
        float FillSail(float t) => .38f*Impact(t,78) + .53f*Timber(t-.09f) + .28f*Timber(t-.16f) +
            Math.Min(1,t*8)*Decay(t,4.5f)*(2.25f*rumble + .25f*spray +
            (.22f + .09f*Sin(17*t))*Sin(105*t - 46*t*t) + .13f*Sin(210*t + 244*t*t));
        float Wick(float t) => Bell(659.26f,t-.04f) + .78f*Bell(987.77f,t-.19f);
        Add("oil",1.8f,-14,t => .82f*Wick(t) + .51f*Pluck(t,220));
        Add("boostStart",.83f,-14,FillSail,.06f,180);
        Add("silk",1.1f,-14,t => Wood(587,t)+Wood(880,t-.1f)+Bell(1175,t-.22f));
        Add("veil",1.85f,-13,t => Bell(587,t)+Bell(880,t-.16f)+Bell(1175,t-.32f));
        Add("silkBoost",1.1f,-14,t => FillSail(t)+.23f*(Bell(880,t)+Bell(1175,t-.11f)),gap:180);
        Add("windBoost",1.25f,-14,t => FillSail(t) + .18f*Wick(t),gap:180);
        Add("pulseReady", .32f, -14, t => (Bell(587.33f,t) + Bell(880,t-.085f))*Decay(t,5), gap: 390);
        Add("rung", .16f, -24, t => .86f*Timber(t) + .54f*Wood(246,t)*Decay(t,16)
            + .21f*Timber(t-.033f), .095f, 65);
        Add("hoard",1.8f,-13,t => .68f*Timber(t)+.84f*Pluck(t,440)+.67f*Bell(1046.5f,t-.29f)+.61f*Bell(1174.66f,t-.51f));
        Add("voices",3.35f,-11,t => Pluck(t,146.83f) + .46f*Pluck(t-.12f,293.66f) +
            1.24f*(Answer(220,t-.4f) + Answer(261.63f,t-.9f) + Answer(293.66f,t-1.4f)) +
            .4f*Bell(587.33f,t-1.48f));
        Add("homeward",2.2f,-12,t => Pluck(t,146.83f) + Answer(220,t-.04f) +
            Answer(261.63f,t-.24f) + Answer(293.66f,t-.44f) + .6f*Bell(587.33f,t-.72f));
        Add("ghostFlag",2.5f,-13,t => FillSail(t) + Answer(196,t-.22f) + Answer(293.66f,t-.54f) + .5f*Bell(587.33f,t-.76f));
        Add("mend",1.56f,-14,t => Answer(174.61f,t-.07f) + Answer(261.63f,t-.22f));
        Add("lastVerse",2.4f,-10,t => Mara(t) + .57f*Soar(349.23f,t-.96f,1.36f));
        Add("plank",.24f,-24,t => .68f*Timber(t) + .54f*Wood(136,t)*Decay(t,9) +
            .21f*Wood(219,t-.024f)*Decay(t,16) + .32f*Timber(t-.038f),.13f,65);
        float Drop(float t, float hz) => t<=0 ? 0 : Math.Min(1,t*560) * Decay(t,32) * Sin(hz*t*(1+3*t));
        Add("bob",.34f,-16,t => .86f*Drop(t,346) + .4f*Drop(t-.065f,623) + spray*Decay(t,25));
        Add("refill",.64f,-19,t => Gull((t-.18f)*1.32f,798));
        float Spoon(float hz,float t) => t<=0 ? 0 : Math.Min(1,t*920)*(
            .53f*Sin(hz*t)*Decay(t,8)+.34f*Sin(2.36f*hz*t)*Decay(t,15)+.19f*spray*Decay(t,74));
        float Minnow(float t) => Spoon(880,t)+.71f*Spoon(880,t-.078f)+Spoon(1174.66f,t-.29f)+
            .82f*Pluck(t-.29f,293.66f)+.65f*Bell(587.33f,t-.48f);
        float Pike(float t) => Wood(220,t)+.74f*Wood(146.83f,t-.25f)+Pluck(t-.34f,220)+
            .88f*Pluck(t-.55f,293.66f)+.73f*Organ(146.83f,t-.55f);
        Add("diver",1.77f,-13,Minnow);
        Add("hunter",1.95f,-12,Pike);
        Add("minnowPost",2,-14,t => Paper(t)+.81f*Minnow(t-.22f));
        Add("pikePost",2.17f,-14,t => Paper(t)+.85f*Pike(t-.22f));
        Add("firstWatch",1.44f,-14,t => .6f*Swish(t,246) + Answer(220,t-.026f) +
            .9f*Answer(293.66f,t-.145f) + .7f*Answer(349.23f,t-.264f));
        Add("homeBell",1.83f,-14,t => Bell(698.46f,t));
        Add("toast",1.6f,-15,t => Spoon(1174.66f,t) + .8f*Spoon(1479.98f,t-.094f) +
            Pluck(t-.25f,196) + Pluck(t-.34f,293.66f) + Pluck(t-.42f,392) + .75f*Pluck(t-.63f,587.33f));
        Add("slide", .59f, -17, t => Swish(t,330)+Timber(t));
        Add("tap", .27f, -15, t => Pluck(t,880));
        Add("rim", .46f, -15, t => Timber(t)+Timber(t-.15f));
        Add("coin", 1.2f, -12, t => Pluck(t,659)+Bell(988,t-.1f)+Bell(1318,t-.23f));
        float[] imitation = [440,523.25f,587.33f,698.46f];
        for (int i=0;i<imitation.Length;i++)
        {
            float hz = imitation[i];
            Add($"imitation{i}",ImitationLength-i*ImitationBeat,-10,t => Bell(hz,t));
        }
        Add("brine",2.35f,-13,t =>
        {
            float breath = (.32f*spray+.81f*rumble)*Math.Min(1,t*11)*Decay(t,5);
            float u = Math.Max(0,t-.12f);
            float voice = 137*u+81*u*u-25*u*u*u+.09f*Sin(3.3f*u);
            float swell = MathF.Sin(MathF.PI*u/2.23f);
            return breath+swell*(.48f*Sin(voice)+.26f*Sin(voice*2+.18f*Sin(u))+.085f*Sin(voice*3));
        },gap:2500);
        Add("pipPulse",1.08f,-12,t => Pulse(t)+.74f*Bell(659.25f,t-.078f));
    }
}
