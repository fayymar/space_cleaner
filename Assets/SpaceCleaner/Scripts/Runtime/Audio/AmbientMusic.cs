using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M8: calm background music synthesised in code (original, no files or licences): a slow pad over
    /// four chords with a soft shimmer, about 32 seconds, looping without a seam. Quieter while the
    /// world is paused. Created at runtime by <see cref="GameRoot"/>.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class AmbientMusic : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const float ChordSeconds = 8f;

        // Am – F – C – G, as frequencies of three notes each (A minor, a little melancholic).
        private static readonly float[][] Chords =
        {
            new[] { 220.00f, 261.63f, 329.63f },
            new[] { 174.61f, 220.00f, 261.63f },
            new[] { 196.00f, 261.63f, 329.63f },
            new[] { 196.00f, 246.94f, 293.66f },
        };

        private AudioSource _source;
        private float _volume = 0.45f;
        private float _duck = 1f;
        private GameRoot _root;

        public bool IsPlaying => _source != null && _source.isPlaying;

        public void Bind(GameRoot root)
        {
            _root = root;
            EnsurePlaying();
        }

        public void SetVolume(float volume)
        {
            _volume = Mathf.Clamp01(volume);
            Apply();
        }

        private void EnsurePlaying()
        {
            if (_source == null)
            {
                _source = GetComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.loop = true;
                _source.spatialBlend = 0f;
                _source.ignoreListenerPause = true;
                _source.clip = CreateClip();
            }

            Apply();
            if (!_source.isPlaying)
            {
                _source.Play();
            }
        }

        private void Update()
        {
            bool quiet = _root != null && (_root.IsPaused || _root.JournalOpen);
            float target = quiet ? 0.5f : 1f;
            _duck = Mathf.MoveTowards(_duck, target, Time.unscaledDeltaTime);
            Apply();
        }

        private void Apply()
        {
            if (_source != null)
            {
                _source.volume = 0.18f * _volume * _duck;
            }
        }

        private void OnDestroy()
        {
            if (_source != null && _source.clip != null)
            {
                Destroy(_source.clip);
            }
        }

        private const double LoopSeconds = ChordSeconds * 4;

        /// <summary>
        /// A sine whose frequency is nudged (by at most 1/64 Hz) to a whole number of periods per loop,
        /// so the end of the clip joins its start without a click. Double precision keeps the phase clean.
        /// </summary>
        private static float Sine(float frequency, double t)
        {
            double f = System.Math.Round(frequency * LoopSeconds) / LoopSeconds;
            return (float)System.Math.Sin(2.0 * System.Math.PI * f * t);
        }

        /// <summary>Builds the loop. Pure math, so it is the same on every machine.</summary>
        public static AudioClip CreateClip()
        {
            float[] data = Render();
            var clip = AudioClip.Create("music_ambient", data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>The samples of the loop (exposed for tests: finite, within [-1, 1], seamless).</summary>
        public static float[] Render()
        {
            int perChord = (int)(ChordSeconds * SampleRate);
            int total = perChord * Chords.Length;
            var data = new float[total];
            for (int i = 0; i < total; i++)
            {
                int c = i / perChord;
                float local = (i % perChord) / (float)SampleRate;
                double t = i / (double)SampleRate;

                // Cross-fade into the next chord over the last 1.5 s (the last one fades into the first: seamless loop).
                float fade = Mathf.Clamp01((local - (ChordSeconds - 1.5f)) / 1.5f);
                float v = Pad(Chords[c], t) * (1f - fade) + Pad(Chords[(c + 1) % Chords.Length], t) * fade;

                // A soft high shimmer that breathes once per chord.
                float shimmer = Sine(Chords[c][2] * 2f, t) * 0.05f * Mathf.Sin(Mathf.PI * local / ChordSeconds);
                data[i] = Mathf.Clamp((v + shimmer) * 0.9f, -1f, 1f);
            }

            return data;
        }

        private static float Pad(float[] chord, double t)
        {
            float sum = 0f;
            for (int n = 0; n < chord.Length; n++)
            {
                float f = chord[n];
                // Two slightly detuned voices per note make it "wide"; a slow tremolo makes it breathe.
                sum += Sine(f, t) + 0.6f * Sine(f * 1.003f, t);
            }

            float tremolo = 0.85f + 0.15f * Sine(0.125f, t);
            return sum / (chord.Length * 1.6f) * 0.6f * tremolo;
        }
    }
}
