using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C (owner requirement 10): positional machine hum — drones, the recycling station, the salvage vessel.
    /// A looping recorded clip (CC0 Kenney "Sci-Fi Sounds": Resources/Sfx/Loop_Drone, Loop_Station) on a 3D source with
    /// linear roll-off, heard through the suit (a fixed low-pass: in vacuum the hum reaches the helmet as structure-borne
    /// sound only when close). The level follows the ambience volume every second. Purely audio; no clip = silent.
    /// </summary>
    public sealed class SpatialHum : MonoBehaviour
    {
        private AudioSource _src;
        private float _level;
        private float _next;

        /// <summary>Tests: the hum source of this object (null when no clip was found).</summary>
        public AudioSource Source => _src;

        public static SpatialHum Attach(GameObject host, string resourceFolder, float level, float pitch, float maxDistance)
        {
            if (host == null || !ProceduralSfx.RecordedEnabled)
            {
                return null;
            }

            var clips = Resources.LoadAll<AudioClip>(resourceFolder);
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            var h = host.GetComponent<SpatialHum>();
            if (h == null)
            {
                h = host.AddComponent<SpatialHum>();
            }

            var src = host.GetComponent<AudioSource>();
            if (src == null)
            {
                src = host.AddComponent<AudioSource>();
            }

            src.clip = clips[0];
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = Mathf.Max(0.5f, maxDistance * 0.08f);
            src.maxDistance = maxDistance;
            src.dopplerLevel = 0.3f;
            src.pitch = pitch;
            src.time = Random.Range(0f, Mathf.Max(0f, clips[0].length - 0.05f)); // several drones never phase together
            var lp = host.GetComponent<AudioLowPassFilter>();
            if (lp == null)
            {
                lp = host.AddComponent<AudioLowPassFilter>();
            }

            lp.cutoffFrequency = 2200f;
            h._src = src;
            h._level = level;
            h.Apply();
            return h;
        }

        private void Apply()
        {
            if (_src != null)
            {
                _src.volume = _level * AudioMix.Gain(AudioBus.Ambience);
            }
        }

        private void OnEnable()
        {
            if (_src != null && !_src.isPlaying)
            {
                _src.Play();
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _next)
            {
                return;
            }

            _next = Time.unscaledTime + 1f;
            Apply();
            if (_src != null && !_src.isPlaying && isActiveAndEnabled)
            {
                _src.Play();
            }
        }
    }
}
