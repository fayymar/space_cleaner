using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Small code-built effects: spark bursts and beams. Temporary art until M8.</summary>
    public static class EffectFactory
    {
        /// <summary>A particle system for sparks, emitted on demand (no looping emission).</summary>
        public static ParticleSystem CreateSparks(string name, Transform parent, Material material, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.gravityModifier = 0f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }

            return ps;
        }

        /// <summary>Emits a burst at a world position.</summary>
        public static void Burst(ParticleSystem ps, Vector3 position, int count)
        {
            if (ps == null)
            {
                return;
            }

            ps.transform.position = position;
            ps.Emit(count);
        }

        /// <summary>A thin straight beam (cutter, magnet). Hidden until <see cref="SetBeam"/> is called.</summary>
        public static LineRenderer CreateBeam(string name, Transform parent, Material material, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = width;
            line.endWidth = width * 0.4f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            if (material != null)
            {
                line.sharedMaterial = material;
            }

            line.enabled = false;
            return line;
        }

        public static void SetBeam(LineRenderer line, Vector3 from, Vector3 to)
        {
            if (line == null)
            {
                return;
            }

            line.enabled = true;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
        }
    }
}
