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

        // Switchable graphics pass, effect 8: one light envelope however many deliveries arrive.
        /// <summary>Seconds in which the flash dies away after the last delivery.</summary>
        public const float FadeSeconds = 0.5f;
        /// <summary>Ceiling of the light: bright enough to reach nearby junk and the hull, never blinding.</summary>
        public const float MaxFlashLight = 30f;
        private const float HoldSeconds = 0.12f, FlashRange = 28f, BurstGap = 0.3f;
        private float _peak, _hold, _fade, _burstWait, _baseRange;
        private int _burstPieces;
        private ParticleSystem.MinMaxCurve _baseSize;
        private static readonly int FlashId = Shader.PropertyToID("_ScFlash");
        private Vector3 _basePosition;
        private ParticleSystem _dust;

        /// <summary>0 at rest, up to 1 in the flash (tests).</summary>
        public float FlashLevel => _peak * _fade * _fade;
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
            _dust = null;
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
            if (LookSettings.IsOn(LookEffects.Recycler))
            {
                // deliveries that arrive while it burns only keep it burning; a bigger one may raise it, nothing makes it blink
                _peak = Mathf.Max(FlashLevel, Mathf.Min(1f, 0.45f + 0.09f * Mathf.Log(1f + pieces, 2f)));
                _fade = 1f;
                _hold = HoldSeconds;
                _burstPieces += pieces;
                return;
            }

            _flash = Mathf.Min(2.5f, Mathf.Max(_flash, 0.6f + 0.25f * Mathf.Log(1f + pieces, 2f)));
            if (sparks != null)
            {
                sparks.Emit(Mathf.Clamp(6 + pieces * 2, 6, MaxBurst)); // one burst per delivery batch, capped
            }
        }

        private void Update()
        {
            bool look = LookSettings.IsOn(LookEffects.Recycler);
            if (glow != null && look != _lookOn)
            {
                SwitchLight(look);
            }

            if (look)
            {
                UpdateFlash();
                return;
            }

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

        private bool _lookOn;

        private void OnDisable() => Shader.SetGlobalVector(FlashId, Vector4.zero);

        private void SwitchLight(bool on)
        {
            _lookOn = on;
            if (on)
            {
                _baseRange = glow.range;
                _basePosition = glow.transform.localPosition;
            }

            // further out and above the player at the mouth, so that the light spreads over the junk and the hull instead of burning a spot beside the mouth
            glow.range = on ? FlashRange : _baseRange;
            glow.transform.localPosition = on ? _basePosition + new Vector3(0f, 3f, -2f) : _basePosition;
            _peak = _fade = _hold = _flash = 0f;
            _burstPieces = 0;
            Shader.SetGlobalVector(FlashId, Vector4.zero);
            if (sparks != null)
            {
                var r = sparks.GetComponent<ParticleSystemRenderer>();
                r.renderMode = on ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard; // short straight streaks
                r.lengthScale = on ? 7f : 2f;
                var main = sparks.main;
                if (on)
                {
                    _baseSize = main.startSize;
                }

                main.startSize = on ? new ParticleSystem.MinMaxCurve(0.012f, 0.03f) : _baseSize; // thin streaks, not slabs
            }
        }

        private void UpdateFlash()
        {
            _hold -= Time.deltaTime;
            if (_hold <= 0f)
            {
                _fade = Mathf.MoveTowards(_fade, 0f, Time.deltaTime / FadeSeconds);
            }

            _burstWait -= Time.deltaTime;
            if (_burstPieces > 0 && _burstWait <= 0f)
            {
                if (sparks != null)
                {
                    sparks.Emit(Mathf.Clamp(6 + _burstPieces * 2, 6, MaxBurst));
                    Dust().Emit(Mathf.Clamp(4 + _burstPieces, 4, 18));
                }

                _burstPieces = 0;
                _burstWait = BurstGap;
            }

            float level = FlashLevel;
            var at = IntakePoint;
            Shader.SetGlobalVector(FlashId, new Vector4(at.x, at.y, at.z, 1.8f * level));
            float aim = _highlighted ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f) : 0f;
            if (glow != null)
            {
                // the light rises in 0.06 s and then follows the fade
                float target = 0.35f + 1.2f * aim + MaxFlashLight * level;
                glow.intensity = target > glow.intensity ? Mathf.MoveTowards(glow.intensity, target, Time.deltaTime * MaxFlashLight / 0.06f) : target;
            }

            if (mouth != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                mouth.GetPropertyBlock(_mpb);
                _mpb.SetVector(MouthColorId, MouthBlue * Mathf.Min(0.8f, RestLevel + 0.14f * aim + 0.6f * level));
                mouth.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Slow dust from the mouth: straight lines at a constant speed, no weight and no swirl, because there is no air.</summary>
        private ParticleSystem Dust()
        {
            if (_dust != null)
            {
                return _dust;
            }

            var go = Instantiate(sparks.gameObject, sparks.transform.parent);
            go.name = "Dust";
            _dust = go.GetComponent<ParticleSystem>();
            _dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _dust.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
            main.gravityModifier = 0f;
            main.maxParticles = 150;
            var size = _dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = RuntimeMaterials.CreateLit("V2Dust_Mat", new Color(0.5f, 0.52f, 0.56f), Color.black, 0.1f);
            return _dust;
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
