using Godot;
namespace BoatsNBeasts;

public partial class VoyageAudio
{
    sealed class Score
    {
        readonly record struct Chord(int Root, int Third, int Fifth);
        static readonly Chord Dm = new(38, 53, 57), Bb = new(34, 50, 53), F = new(41, 57, 60),
            C = new(36, 52, 55), Gm = new(43, 58, 62), Am = new(33, 48, 52);
        static readonly Chord[] Chart =
        [
            Dm, Bb, F, C, Gm, Dm, Bb, C,
            F, C, Bb, F, Gm, Bb, Am, Dm,
            Dm, C, Bb, Am, Gm, F, Bb, C,
            Bb, F, Gm, Dm, Bb, C, Dm, Dm
        ];
        static readonly int[][] Airs =
        [
            [69,0,72,74,0,0, 77,0,76,74,0,0, 72,0,0,69,0,67, 67,0,0,0,0,0],
            [67,0,70,74,0,0, 69,0,0,65,0,0, 62,0,65,70,0,69, 67,0,0,0,0,0],
            [72,0,69,77,0,0, 76,0,0,72,0,67, 70,0,72,74,0,0, 69,0,0,0,0,0],
            [67,0,69,70,0,0, 74,0,0,70,0,0, 69,0,67,64,0,0, 62,0,0,0,0,0],
            [74,0,0,72,0,69, 67,0,0,64,0,0, 65,0,0,70,0,0, 69,0,0,0,0,0],
            [70,0,0,67,0,62, 65,0,0,69,0,0, 74,0,72,70,0,69, 67,0,0,0,0,0],
            [65,0,0,69,0,70, 72,0,0,65,0,0, 67,0,70,74,0,0, 69,0,0,0,0,0],
            [70,0,74,77,0,0, 76,0,72,67,0,0, 69,0,72,74,0,0, 0,0,0,0,0,0]
        ];

        struct Voice
        {
            public float[] Clip;
            public float Cursor, Step;
            public Vector2 Level;
            public int Remaining;
        }

        readonly Voice[] voices = new Voice[32];
        int count;
        readonly Vector2[] echo = new Vector2[(int)(Rate * .374f)];
        int tap, pulse, untilPulse;
        float musicGain, seaGain, tide;
        readonly Random wind = new(1023);
        Vector2 swell, foam, breakwater;
        public Vector2 Cascade;

        public float Motion, Land, Danger, Storm, Glide, Blossom, Village, Wreck, Crown, Lanterns, Relay;

        static float[] Sample(float time, Func<float, float> waveform)
        {
            var clip = new float[(int)(Rate * time)];
            for (int i = 0; i < clip.Length; i++) clip[i] = waveform((float)i / Rate);
            return clip;
        }

        static float Flute(float t)
        {
            float phase = 440 * t - .16f * (1 - Decay(t, 20)) + .064f * Sin(t * 4.65f) * Math.Min(1, t * 4);
            float air = .044f * Sin(phase * 2.02f + .55f * Sin(t * 973) + .25f * Sin(t * 573));
            float edge = .14f * Sin(2 * phase) + .058f * Sin(3 * phase);
            return Math.Min(1, t * 19) * (.75f + .04f * Sin(t * 4.65f)) * (.65f * Sin(phase) + edge + air);
        }

        readonly float[] lute = Sample(1.9f, t => Pluck(t, 293.665f) + .33f * Pluck(t - .009f, 294.38f));
        readonly float[] keel = Sample(1.7f,t => Math.Min(1,28*t)*Decay(t,2.8f)*
            (.63f*Sin(110*t+.11f*Sin(3.8f*t))+.35f*Sin(221.1f*t)+.19f*Sin(330.3f*t)+.11f*Sin(554*t)));
        readonly float[] reeds = Sample(1, t => Organ(220, t));
        readonly float[] choir = Sample(3, t => VoicePair(293.66f, t));
        readonly float[] bars = Sample(.76f, t => Wood(523.25f, t));
        readonly float[] chime = Sample(1.6f, t => Bell(880, t));
        readonly float[] pipe = Sample(3, Flute);
        readonly float[] fiddle = Sample(3, t => Math.Min(1, 7 * t) *
            (.47f * Sin(110 * t + .036f * Sin(4 * t)) + .28f * Sin(110.48f * t) +
             .14f * Sin(220 * t) + .09f * Sin(330.12f * t)));
        readonly float[] drum = Sample(.62f, t => Decay(t, 9) *
            (.78f * Sin(73 * t + 1.05f * (1 - Decay(t, 47))) + .18f * Sin(137 * t)));
        readonly float[] rim = Sample(.32f, t => Decay(t, 24) *
            (.46f * Sin(381 * t) + .21f * Sin(587 * t) + .32f * Sin(903 * t)));
        readonly float[] brush = Sample(.21f, t => Decay(t, 24) *
            Sin(5291 * t + 4 * Sin(1217 * t) + .8f * Sin(367 * t)));

        void Strike(float[] clip, int semitones, float seconds, float volume, float pan = 0)
        {
            if (volume < .001f || count == voices.Length) return;
            float step = MathF.Pow(2, semitones / 12f);
            voices[count++] = new Voice
            {
                Clip = clip, Step = step, Level = new(volume * (1 - pan), volume * (1 + pan)),
                Remaining = (int)Math.Min(seconds * Rate, (clip.Length - 2) / step)
            };
        }

        void NextPulse()
        {
            int bar = pulse / 6;
            int eighth = pulse % 6;
            int phrase = bar / 4;
            var chord = Chart[bar % Chart.Length];
            float stride = Math.Max(Land, Motion) * (1 - Glide);
            float drive = Math.Max(stride * (.55f - .38f * Crown) + .33f * Relay, Danger);
            float beat = .29f - .035f * stride - .04f * Danger - .02f * Storm - .045f * Relay;
            untilPulse = (int)(Rate * beat);
            bool reply = (phrase % 4 == 1 || phrase % 4 == 3) && (phrase / 8 + phrase) % 3 != 0;

            if (eighth == 0)
            {
                Strike(fiddle, chord.Root - 45, beat * 6.25f, .074f + .036f * Danger);
                Strike(lute, chord.Root + 12 - 62, 1.65f, .14f, -.25f);
                Strike(choir, chord.Third - 62, beat * 6.3f, .11f * Crown, -.39f);
            }
            if (eighth == 1)
                Strike(choir, chord.Fifth + 12 - 62, beat * 4.8f, .082f * Crown * Crown, .39f);
            if (eighth is 1 or 3 or 5)
            {
                int pitch = eighth == 3 ? chord.Fifth : chord.Third;
                if (eighth == 5 && bar % 2 == 1) pitch = chord.Root + 24;
                float gain = eighth == 5 ? .066f * stride : .088f;
                Strike(lute, pitch - 62, beat * 3.75f, gain, eighth == 1 ? -.38f : .32f);
            }
            if (eighth is 2 or 4)
            {
                int pitch = eighth == 2 ? chord.Fifth : chord.Third;
                Strike(lute, pitch + 12 - 62, beat * 2.15f, .08f * drive, .18f);
            }

            if (bar % 2 == 1 && eighth is 2 or 3 or 5)
            {
                int pitch = eighth == 2 ? chord.Third + 12 : eighth == 3 ? chord.Fifth + 12 : chord.Root + 36;
                Strike(bars, pitch - 72, .63f, .11f * Blossom, eighth == 5 ? .42f : -.37f);
            }
            if (eighth is 2 or 5)
            {
                float push = Village * (eighth == 2 ? .064f : .048f);
                Strike(reeds, chord.Third - 57, beat * 1.45f, push, -.45f);
                Strike(reeds, chord.Fifth - 57, beat * 1.45f, push, -.18f);
            }
            if (eighth == 0 || eighth == 4 && bar % 2 == 0)
            {
                int pitch = eighth == 0 ? chord.Root + 48 : chord.Fifth + 24;
                Strike(chime, pitch - 81, 1.5f, .085f * Lanterns, eighth == 0 ? .48f : -.48f);
            }

            if (eighth is 0 or 3 or 5)
            {
                int bass = eighth==3 ? chord.Fifth-12 : chord.Root;
                Strike(keel,bass-45,beat*(eighth==5 ? .92f : 2.87f),Wreck*(eighth==5 ? .052f : .118f),-.24f);
                Strike(rim,eighth==3 ? -10 : -17,.34f,.085f*Wreck,.45f);
            }
            var phraseNotes = Airs[phrase % Airs.Length];
            int at = pulse % 24;
            int note = phraseNotes[at];
            if (note != 0 && (phrase % 8 == 0 || (phrase + phrase / 8) % 5 != 3))
            {
                int length = 1;
                while (at + length < 24 && length < 5 && phraseNotes[at + length] == 0) length++;
                if (reply || Storm > .5f)
                    Strike(lute, note - 62, 1.12f, .082f, -.22f);
                else
                    Strike(pipe, note - 69, beat * length * .93f, .082f - .018f * Danger - .04f * Crown, .16f);
            }
            if (eighth is 0 or 3)
                Strike(drum, eighth == 0 ? 0 : 5, .54f, drive * (eighth == 0 ? .17f : .12f));
            if (eighth is 2 or 5)
                Strike(brush, eighth == 2 ? -6 : -3, .14f, .035f * drive, -.41f);
            if (eighth == 3 || (eighth == 5 && bar % 2 == 1))
                Strike(rim, 0, .22f, .047f * Land * (1 - Glide) + .035f * Danger, .39f);
            if (eighth is 2 or 5 || (bar % 4 == 3 && eighth == 4))
                Strike(drum, eighth == 2 ? 12 : 7, .24f, .092f * Storm, -.15f);
            if (eighth is 0 or 2 or 3 or 4)
                Strike(fiddle, chord.Root + (eighth == 4 ? 7 : 0) - 45, beat * .96f, .075f * Danger);
            pulse++;
        }

        Vector2 Band()
        {
            if (untilPulse <= 0) NextPulse();
            untilPulse--;
            var sample = Vector2.Zero;
            for (int i = count - 1; i >= 0; i--)
            {
                ref var v = ref voices[i];
                int j = (int)v.Cursor;
                float x = Mathf.Lerp(v.Clip[j], v.Clip[j + 1], v.Cursor - j);
                sample += v.Level * (x * Math.Min(1, v.Remaining / (Rate * .088f)));
                v.Cursor += v.Step;
                if (--v.Remaining <= 0 || v.Cursor >= v.Clip.Length - 1) v = voices[--count];
            }
            var old = echo[tap];
            echo[tap] = sample + new Vector2(old.Y, old.X) * .36f;
            if (++tap == echo.Length) tap = 0;
            return sample + old * .24f;
        }

        public void Render(Span<Vector2> output, float music, float effects)
        {
            float wash = (.049f + .026f * Sin(tide) + .013f * Sin(tide * 1.51f)) * (1 - .56f * Land);
            float wake = Motion * (1 - Land);
            float gust = Glide * (.096f + .038f * Sin(tide * 2.1f) + .017f * Sin(tide * 4.7f));
            var rush = Cascade*(1+.12f*Sin(tide*3.3f)+.06f*Sin(tide*8.2f));
            tide += output.Length / (5.2f * Rate);
            for (int i = 0; i < output.Length; i++)
            {
                var noise = new Vector2(2 * wind.NextSingle() - 1, 2 * wind.NextSingle() - 1);
                foam += (noise - foam) * .31f;
                swell += (noise - swell) * .043f;
                breakwater += (swell - breakwater) * .012f;
                var coast = (swell - breakwater) * (wash * 1.62f + .064f * Storm) + (foam - swell) * (wash * .27f + .031f * wake);
                musicGain += (music - musicGain) * .0014f;
                seaGain += (effects - seaGain) * .0014f;
                coast += gust * (2.4f * (swell - breakwater) + .38f * (foam - swell));
                coast += rush*(.24f*(swell-breakwater)+.07f*(foam-swell)+.16f*breakwater);
                output[i] = musicGain * Band() + seaGain * coast;
            }
        }
    }
}
