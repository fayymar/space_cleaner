using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>Something in the V2 world the player can use with the interact key (E).</summary>
    public interface IV2Interactable
    {
        bool CanInteract(V2Root root);
        string Prompt(V2Root root);
        void Interact(V2Root root);
    }

    /// <summary>
    /// Intake of the external furnace module. The player unloads the suit cargo, the gravity container and the towed container
    /// here; processing is instant (V2.1). The chamber glow, sparks and sound are presentation only and never delay a reward:
    /// a burst of deliveries in one frame gives one flash whose strength grows with the burst size.
    /// </summary>
    public sealed class V2FurnaceIntake : MonoBehaviour, IV2Interactable
    {
        [SerializeField] private Light glow;
        [SerializeField] private Renderer mouth;
        [SerializeField] private ParticleSystem sparks;
        private float _flash;
        private MaterialPropertyBlock _mpb;

        public void Setup(Light glowLight, Renderer mouthRenderer, ParticleSystem sparkSystem = null)
        {
            glow = glowLight;
            mouth = mouthRenderer;
            sparks = sparkSystem;
        }

        public bool CanInteract(V2Root root) => root != null && root.Game != null;

        public string Prompt(V2Root root)
        {
            int n = root.CargoCount + root.GravityCount + root.ContainerCount;
            return n == 0 ? V2Text.FurnaceEmptyHands : V2Text.FurnaceUnload(n);
        }

        public void Interact(V2Root root) => root.UnloadToFurnace();

        public void Flash(int pieces = 1)
        {
            _flash = Mathf.Min(2.5f, Mathf.Max(_flash, 0.6f + 0.25f * Mathf.Log(1f + pieces, 2f)));
            if (sparks != null)
            {
                sparks.Emit(Mathf.Clamp(6 + pieces * 2, 6, 60)); // one burst per delivery batch, capped
            }
        }

        private void Update()
        {
            var root = V2Root.Active;
            bool busy = _flash > 0.05f;
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 2.5f);
            float target = (busy ? 2.2f : 0.6f) + _flash * 3f;
            if (glow != null)
            {
                glow.intensity = Mathf.Lerp(glow.intensity, target, Time.deltaTime * 6f);
            }

            if (mouth != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                mouth.GetPropertyBlock(_mpb);
                float k = busy ? 1f + 0.25f * Mathf.Sin(Time.time * 9f) + _flash : 0.35f;
                _mpb.SetColor("_EmissionColor", new Color(3f, 1.1f, 0.2f) * k);
                mouth.SetPropertyBlock(_mpb);
            }
        }
    }

    /// <summary>
    /// Re-renders the reflection probes once the space sky, the hull art and the lights have settled (frames 3 and 60).
    /// Probes captured earlier showed the default daytime sky in the hull glass ("blue openings" around the airlock).
    /// </summary>
    public sealed class V2ProbeRefresh : MonoBehaviour
    {
        private EnvironmentArt _env;
        private int _frame;

        public void Setup(EnvironmentArt env) => _env = env;

        private void Update()
        {
            _frame++;
            if ((_frame == 3 || _frame == 60) && _env != null && _env.Lighting != null)
            {
                _env.Lighting.RefreshProbes();
            }

            if (_frame > 60)
            {
                enabled = false;
            }
        }
    }

    /// <summary>The glowing gauge strip of the external fuel tank: its length follows the tank fill (presentation only).</summary>
    public sealed class V2FuelGauge : MonoBehaviour
    {
        [SerializeField] private Transform strip;
        [SerializeField] private float fullLength = 3.2f;
        private float _shown = -1f;

        public void Setup(Transform gaugeStrip, float length)
        {
            strip = gaugeStrip;
            fullLength = length;
        }

        private void Update()
        {
            var root = V2Root.Active;
            if (strip == null || root == null || root.Game == null)
            {
                return;
            }

            float k = Mathf.Clamp01((float)root.Game.Tank.Fraction);
            if (Mathf.Abs(k - _shown) < 0.002f)
            {
                return;
            }

            _shown = k;
            var s = strip.localScale;
            strip.localScale = new Vector3(Mathf.Max(0.001f, fullLength * k), s.y, s.z);
            strip.localPosition = new Vector3(-fullLength * 0.5f + fullLength * k * 0.5f, strip.localPosition.y, strip.localPosition.z);
        }
    }

    /// <summary>The shop terminal inside the ship (also offers "Return home" once both victory conditions hold).</summary>
    public sealed class V2ShopTerminal : MonoBehaviour, IV2Interactable
    {
        public bool CanInteract(V2Root root) => root != null && root.Game != null;

        public string Prompt(V2Root root) => root.Game.Endgame.State == V2EndState.Ready ? V2Text.TerminalReady : V2Text.TerminalShop;

        public void Interact(V2Root root) => root.SetShopOpen(true);
    }
}
