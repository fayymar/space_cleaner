using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Helmet lamp toggled with F.</summary>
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

        public void Toggle()
        {
            Lamp.enabled = !Lamp.enabled;
            if (sfx != null)
            {
                sfx.Play(SfxKind.Click);
            }
        }

        private void Update()
        {
            if (input != null && input.Frame.FlashlightPressed)
            {
                Toggle();
            }
        }
    }
}
