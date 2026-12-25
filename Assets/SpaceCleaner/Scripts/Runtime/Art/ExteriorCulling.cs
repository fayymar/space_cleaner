using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass B: a ready-made third-party hull (capsule / mother ship from the external overlay) is a closed model with its
    /// own inner parts, so seen from the cabin or the hall it would cut through the walls. While the camera is inside the
    /// vessel's interior volume the hull draws only its shadow (the lighting inside stays the same); outside it is drawn
    /// normally. Purely visual; added by <see cref="ArtDressing"/> only for hulls that come from the overlay.
    /// </summary>
    public sealed class ExteriorCulling : MonoBehaviour
    {
        private Renderer[] _hull = new Renderer[0];
        private readonly List<Bounds> _volumes = new List<Bounds>();
        private bool _inside;
        private bool _applied;

        public bool CameraInside => _inside;

        public static ExteriorCulling Attach(Transform vessel, GameObject hull, IEnumerable<Bounds> localVolumes)
        {
            var c = vessel.gameObject.GetComponent<ExteriorCulling>();
            if (c == null)
            {
                c = vessel.gameObject.AddComponent<ExteriorCulling>();
            }

            c._hull = hull != null ? hull.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            c._volumes.Clear();
            c._volumes.AddRange(localVolumes);
            c._applied = false;
            return c;
        }

        /// <summary>More renderers that follow the hull (stage modules installed after the hull).</summary>
        public void AddRenderers(IEnumerable<Renderer> more)
        {
            var list = new List<Renderer>(_hull);
            foreach (var r in more)
            {
                if (r != null && !list.Contains(r))
                {
                    list.Add(r);
                }
            }

            _hull = list.ToArray();
            _applied = false;
        }

        /// <summary>Renderers currently switched by this component (tests).</summary>
        public int RendererCount => _hull.Length;

        // V2.3: the reverse switch. The approved ready-made hull is smaller than the prototype hall it carries, so from outside the
        // hall's walls would poke through the hull; they are drawn only while the camera is inside (and the outside-only parts,
        // e.g. the closed inner door of the airlock corridor, only while it is outside).
        private Renderer[] _interiorOnly = new Renderer[0];
        private Renderer[] _outsideOnly = new Renderer[0];

        public int InteriorRendererCount => _interiorOnly.Length;

        public void SetInteriorOnly(IEnumerable<Renderer> interior, IEnumerable<Renderer> outsideOnly)
        {
            _interiorOnly = new List<Renderer>(interior).ToArray();
            _outsideOnly = outsideOnly != null ? new List<Renderer>(outsideOnly).ToArray() : new Renderer[0];
            _applied = false;
        }

        /// <summary>More renderers that are drawn only from inside (parts built after the hull was attached).</summary>
        public void AddInteriorOnly(IEnumerable<Renderer> more)
        {
            var list = new List<Renderer>(_interiorOnly);
            list.AddRange(more);
            _interiorOnly = list.ToArray();
            _applied = false;
        }

        /// <summary>Local-space bounds of all renderers under <paramref name="t"/> (as seen from <paramref name="space"/>).</summary>
        public static Bounds LocalBounds(Transform space, Transform t, float pad)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                var wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = space.InverseTransformPoint(corner);
                    if (!any)
                    {
                        b = new Bounds(p, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        b.Encapsulate(p);
                    }
                }
            }

            b.Expand(pad * 2f);
            return b;
        }

        /// <summary>Is a world point inside one of the interior volumes (tests and capture tools).</summary>
        public bool Contains(Vector3 world)
        {
            var p = transform.InverseTransformPoint(world);
            foreach (var v in _volumes)
            {
                if (v.Contains(p))
                {
                    return true;
                }
            }

            return false;
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.ExteriorCulling.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            bool inside = Contains(cam.transform.position);
            if (_applied && inside == _inside)
            {
                return;
            }

            _inside = inside;
            _applied = true;
            foreach (var r in _hull)
            {
                if (r != null)
                {
                    r.shadowCastingMode = inside ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
            }

            foreach (var r in _interiorOnly)
            {
                if (r != null)
                {
                    r.forceRenderingOff = !inside;
                }
            }

            foreach (var r in _outsideOnly)
            {
                if (r != null)
                {
                    r.forceRenderingOff = inside;
                }
            }
        }
    }
}
