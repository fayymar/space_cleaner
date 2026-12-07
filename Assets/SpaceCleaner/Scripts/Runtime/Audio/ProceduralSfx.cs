using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    public enum SfxKind
    {
        Pickup = 0,
        Recycle = 1,
        Purchase = 2,
        Warning = 3,
        Click = 4,
        Death = 5,
        Denied = 6,
    }

    /// <summary>
    /// Temporary sound effects synthesised in code (no audio files, no licences to track).
    /// They will be replaced by real sounds in M8.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class ProceduralSfx : MonoBehaviour
    {
        private const int SampleRate = 44100;

        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;

        private AudioSource _source;
        private AudioClip[] _clips;

        public void Play(SfxKind kind)
        {
            EnsureClips();
            if (_source == null)
            {
                _source = GetComponent<AudioSource>();
            }

            var clip = _clips[(int)kind];
            if (clip != null)
            {
                _source.PlayOneShot(clip, volume);
            }
        }

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            EnsureClips();
        }

        private void EnsureClips()
        {
            if (_clips != null)
            {
                return;
            }

            _clips = new AudioClip[7];
            _clips[(int)SfxKind.Pickup] = Make("sfx_pickup", 0.14f, t => Tone(t, Mathf.Lerp(520f, 1040f, t / 0.14f)) * Env(t, 0.14f, 0.005f));
            _clips[(int)SfxKind.Recycle] = Make("sfx_recycle", 0.8f, t => (Noise(t) * 0.6f + Tone(t, Mathf.Lerp(180f, 60f, t / 0.8f)) * 0.4f) * Env(t, 0.8f, 0.02f));
            _clips[(int)SfxKind.Purchase] = Make("sfx_purchase", 0.45f, t => (Tone(t, 660f) + Tone(t, t < 0.15f ? 880f : 1320f)) * 0.5f * Env(t, 0.45f, 0.01f));
            _clips[(int)SfxKind.Warning] = Make("sfx_warning", 0.5f, t => Square(t, 440f) * 0.35f * (t % 0.25f < 0.12f ? 1f : 0f));
            _clips[(int)SfxKind.Click] = Make("sfx_click", 0.05f, t => Noise(t) * Env(t, 0.05f, 0.001f));
            _clips[(int)SfxKind.Death] = Make("sfx_death", 1.2f, t => Tone(t, Mathf.Lerp(300f, 50f, t / 1.2f)) * Env(t, 1.2f, 0.02f));
            _clips[(int)SfxKind.Denied] = Make("sfx_denied", 0.2f, t => Square(t, 140f) * 0.4f * Env(t, 0.2f, 0.005f));
        }

        private static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            int samples = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                data[i] = Mathf.Clamp(wave(i / (float)SampleRate), -1f, 1f);
            }

            var clip = AudioClip.Create(name, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float Tone(float t, float freq) => Mathf.Sin(2f * Mathf.PI * freq * t);
        private static float Square(float t, float freq) => Mathf.Sign(Mathf.Sin(2f * Mathf.PI * freq * t));

        private static float Noise(float t)
        {
            unchecked
            {
                uint x = (uint)(t * SampleRate) * 747796405u + 2891336453u;
                x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
                return ((x >> 22) ^ x) / (float)uint.MaxValue * 2f - 1f;
            }
        }

        private static float Env(float t, float length, float attack)
        {
            float a = Mathf.Clamp01(t / attack);
            float r = Mathf.Clamp01(1f - t / length);
            return a * r * r;
        }
    }
}
