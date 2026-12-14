using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Helmet lamp. M12: toggled by holding F (a short F press fires the scanner; see <see cref="ScannerController"/>).</summary>
    [RequireComponent(typeof(Light))]
    public sealed class Flashlight : MonoBehaviour
    {
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private ProceduralSfx sfx;

        private Light _light;

        public bool IsOn => Lamp.enabled;

        private Light Lamp => _light != null ? _light : (_light = GetComponent<Light>());

        public void Setup(PlayerInputHub inputHub, ProceduralSfx sound)
        {
            input = inputHub;
            sfx = sound;
        }

        /// <summary>M6: lamp upgrades. Range in metres; brighter with each tier.</summary>
        public void SetRange(float range, int tier)
        {
            var lamp = Lamp;
            if (range > 0f && !Mathf.Approximately(lamp.range, range))
            {
                lamp.range = range;
                lamp.intensity = 6f + 3f * Mathf.Max(0, tier);
                lamp.spotAngle = 55f + 5f * Mathf.Max(0, tier);
            }
        }

        public void Toggle()
        {
            Lamp.enabled = !Lamp.enabled;
            if (sfx != null)
            {
                sfx.Play(SfxKind.Click);
            }
        }

        /// <summary>M12: the F key belongs to the scanner controller (tap = pulse, hold = this lamp).</summary>
        public void SetOn(bool on)
        {
            if (Lamp.enabled != on)
            {
                Toggle();
            }
        }
    }
}
