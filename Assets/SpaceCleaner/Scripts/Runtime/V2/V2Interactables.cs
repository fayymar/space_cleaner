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
    /// Intake of the molecular recycler built into the hull. The player unloads the backpack, the tool holds and the towed container here;
    /// processing is instant. V2.2: usable from the intake zone (distance + line of sight, see V2Root.FurnaceInReach) whatever
    /// debris floats nearby, highlighted while it is the E target. The chamber glow, sparks and sound are presentation only and never
    /// delay a reward: a burst of deliveries in one frame gives one flash whose strength grows with the burst size.
    /// </summary>
    public sealed class V2FurnaceIntake : MonoBehaviour, IV2Interactable
    {
        [SerializeField] private Light glow;
        [SerializeField] private Renderer mouth;
        [SerializeField] private ParticleSystem sparks;
        [SerializeField] private Transform intake;
        /// <summary>FX-01 A: particles of one burst at most, however large the batch.</summary>
        public const int MaxBurst = 40;

        /// <summary>FX-01 A: the approved blue of the mouth, linear HDR.</summary>
        public static readonly Color MouthBlue = new Color(0.35f, 1.6f, 3f);
        private const float RestLevel = 0.2f, PeakLevel = 0.65f;
        private static readonly int MouthColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>
        /// The mouth's own unlit material. It used to share V1's orange incinerator material (Lit): its orange base colour showed
        /// in any light, and the build has no plain Lit variant with emission, so the blue pulse was never drawn.
        /// </summary>
        public static Material CreateMouthMaterial() => RuntimeMaterials.CreateUnlit("V2_RecyclerMouth", (MouthBlue * RestLevel).gamma);
        private float _flash;
        private bool _highlighted;

        /// <summary>The point in front of the mouth the player and the drones deliver to (world space).</summary>
        public Vector3 IntakePoint => intake != null ? intake.position : transform.position;

        public bool Highlighted => _highlighted;

        public void SetHighlighted(bool on) => _highlighted = on;

        public void SetIntake(Transform point) => intake = point;
        private MaterialPropertyBlock _mpb;

        public void Setup(Light glowLight, Renderer mouthRenderer, ParticleSystem sparkSystem = null)
        {
            glow = glowLight;
            mouth = mouthRenderer;
            sparks = sparkSystem;
        }

        public bool CanInteract(V2Root root) => root != null && root.Game != null && root.FurnaceInReach(out _);

        public string Prompt(V2Root root)
        {
            int n = root.CarriedTotal;
            foreach (var c in root.Containers.Items)
            {
                if (c.Mode == SpaceCleaner.Core.V2.V2ContainerMode.Parked)
                {
                    n += c.Count;
                }
            }

            return n == 0 ? V2Text.FurnaceEmptyHands : V2Text.FurnaceUnload(n);
        }

        public void Interact(V2Root root) => root.UnloadToFurnace();

        public void Flash(int pieces = 1)
        {
            _flash = Mathf.Min(2.5f, Mathf.Max(_flash, 0.6f + 0.25f * Mathf.Log(1f + pieces, 2f)));
            if (sparks != null)
            {
                sparks.Emit(Mathf.Clamp(6 + pieces * 2, 6, MaxBurst)); // one burst per delivery batch, capped
            }
        }

        private void Update()
        {
            var root = V2Root.Active;
            bool busy = _flash > 0.05f;
            _flash = Mathf.MoveTowards(_flash, 0f, Time.deltaTime * 2.5f);
            float target = (busy ? 2.2f : 0.35f) + _flash * 3f + (_highlighted ? 1.4f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f) : 0f);
            if (glow != null)
            {
                glow.intensity = Mathf.Lerp(glow.intensity, target, Time.deltaTime * 6f);
            }

            if (mouth != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                mouth.GetPropertyBlock(_mpb);
                // capped: brighter than this and the tonemapping burns the approved blue out to white
                float k = busy ? Mathf.Min(PeakLevel, 0.4f + 0.08f * Mathf.Sin(Time.time * 9f) + 0.15f * _flash) : (_highlighted ? 0.34f + 0.1f * Mathf.Sin(Time.unscaledTime * 5f) : RestLevel);
                _mpb.SetVector(MouthColorId, MouthBlue * k); // a vector: linear HDR values, no sRGB conversion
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
