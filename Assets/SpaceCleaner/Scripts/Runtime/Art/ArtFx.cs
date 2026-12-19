using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A7: pooled visual effects. A handful of world-space particle systems (one per effect kind,
    /// created once, emitted on demand, hard particle caps) shared by all tools and stations - no per-event
    /// GameObjects, no garbage. Purely visual; created by <see cref="GameRoot"/> only when the art library exists,
    /// so callers use <c>ArtFx.Instance?.…</c>. Camera shake is intentionally not used (comfort).
    /// </summary>
    public sealed class ArtFx : MonoBehaviour
    {
        public static ArtFx Instance { get; private set; }

        public static readonly Color Cyan = new Color(0.3f, 0.9f, 1f);
        public static readonly Color Orange = new Color(1f, 0.55f, 0.2f);
        public static readonly Color Amber = new Color(1f, 0.75f, 0.4f);

        private ParticleSystem _sparks, _flash, _ring, _puff, _motes;
        private GameRoot _root;
        private Transform[] _capsuleEngines = new Transform[0];
        private float _engineTimer;

        public static ArtFx Create(Transform parent, GameRoot root)
        {
            var art = ArtLibrary.Active;
            if (art == null || art.FxGlow == null)
            {
                return null;
            }

            var go = new GameObject("ArtFx");
            go.transform.SetParent(parent, false);
            var fx = go.AddComponent<ArtFx>();
            fx._root = root;
            fx._sparks = fx.System("Sparks", art.FxSpark, 600, ParticleSystemRenderMode.Stretch);
            fx._flash = fx.System("Flash", art.FxGlow, 60, ParticleSystemRenderMode.Billboard);
            fx._ring = fx.System("Rings", art.FxRing, 40, ParticleSystemRenderMode.Billboard);
            fx._puff = fx.System("Puffs", art.FxPuff, 300, ParticleSystemRenderMode.Billboard);
            fx._motes = fx.System("Motes", art.FxGlow, 400, ParticleSystemRenderMode.Billboard);
            Instance = fx;
            return fx;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private ParticleSystem System(string name, Material mat, int max, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.5f;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = name == "Rings" || name == "Puffs"
                ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1f))
                : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 2f;
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                r.velocityScale = 0.04f;
                r.lengthScale = 1.5f;
            }

            if (name == "Rings")
            {
                r.alignment = ParticleSystemRenderSpace.View;
            }

            ps.Play();
            return ps;
        }

        private static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, Color c, float size, float life)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startColor = c,
                startSize = size,
                startLifetime = life,
                applyShapeToPosition = false,
            };
            ps.Emit(p, 1);
        }

        // ---------------------------------------------------------------- public effects

        /// <summary>Hot streaks flying out of a point, mostly along <paramref name="dir"/>.</summary>
        public void Sparks(Vector3 pos, Vector3 dir, int count, Color color, float speed = 6f)
        {
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            for (int i = 0; i < count; i++)
            {
                var v = (dir + Random.insideUnitSphere * 0.9f).normalized * speed * Random.Range(0.4f, 1.2f);
                Emit(_sparks, pos, v, Color.Lerp(color, Color.white, Random.value * 0.5f), Random.Range(0.025f, 0.06f), Random.Range(0.25f, 0.7f));
            }
        }

        public void Flash(Vector3 pos, Color color, float size, float life = 0.18f)
        {
            Emit(_flash, pos, Vector3.zero, color, size, life);
        }

        public void Ring(Vector3 pos, Color color, float size, float life = 0.45f)
        {
            Emit(_ring, pos, Vector3.zero, color, size, life);
        }

        public void Puff(Vector3 pos, Vector3 vel, Color color, float size, float life = 1.2f)
        {
            Emit(_puff, pos, vel + Random.insideUnitSphere * 0.3f, color, size, life);
        }

        /// <summary>Energy motes travelling along a magnet beam towards the emitter.</summary>
        public void Motes(Vector3 from, Vector3 to, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var p = Vector3.Lerp(from, to, Random.value * 0.7f) + Random.insideUnitSphere * 0.08f;
                var v = (to - p) * Random.Range(2.5f, 4f);
                Emit(_motes, p, v, Cyan, Random.Range(0.03f, 0.07f), 0.25f);
            }
        }

        /// <summary>Recycling: a hot flash in the burn chamber, embers and smoke out of the mouth.</summary>
        public void Incinerate(Vector3 mouth, Vector3 outward)
        {
            Flash(mouth, Orange, 1.4f, 0.35f);
            Ring(mouth, Amber, 1.2f, 0.5f);
            Sparks(mouth, outward + Vector3.up * 0.5f, 40, Amber, 3f);
            for (int i = 0; i < 8; i++)
            {
                Puff(mouth + outward * 0.1f, outward * 0.4f + Vector3.up * 0.3f, new Color(0.35f, 0.3f, 0.28f), Random.Range(0.25f, 0.5f), 1.4f);
            }
        }

        /// <summary>A piece reached the suit: small cyan pop at the piece and a ring at the emitter.</summary>
        public void Collected(Vector3 piece, Vector3 emitter)
        {
            Flash(piece, Cyan, 0.5f, 0.15f);
            Ring(emitter, Cyan, 0.35f, 0.3f);
        }

        // ---------------------------------------------------------------- capsule engines

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.ArtFx.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            if (_root == null || _root.Capsule == null)
            {
                return;
            }

            if (_capsuleEngines.Length == 0)
            {
                var c = _root.Capsule.transform;
                _capsuleEngines = new Transform[4];
                int k = 0;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        var t = new GameObject("EngineFx").transform;
                        t.SetParent(c, false);
                        t.localPosition = new Vector3(sx * 1.35f, 0.15f + sy * 0.9f, -3.65f);
                        _capsuleEngines[k++] = t;
                    }
                }
            }

            if (!_root.IsTraveling)
            {
                return;
            }

            // Autopilot flight: engine plumes (glow + exhaust), throttled to ~30 emissions per second.
            _engineTimer -= Time.deltaTime;
            if (_engineTimer > 0f)
            {
                return;
            }

            _engineTimer = 0.033f;
            var back = -_root.Capsule.transform.forward;
            foreach (var e in _capsuleEngines)
            {
                Flash(e.position, Cyan, Random.Range(0.6f, 0.9f), 0.08f);
                Puff(e.position, back * 6f, new Color(0.35f, 0.75f, 0.9f), 0.35f, 0.5f);
            }
        }
    }
}
