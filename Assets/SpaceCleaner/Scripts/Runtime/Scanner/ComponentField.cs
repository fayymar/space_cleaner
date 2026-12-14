using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M12: an optional title for the crosshair prompt of a device (the generic devices show only the action).</summary>
    public interface IInteractableTitle
    {
        string GetTitle(GameRoot root);
    }

    /// <summary>
    /// M12: the technical containers of <see cref="GameSession.ComponentSources"/> in the world. One GameObject per
    /// container (a few dozen in the whole game), shown only near the player, removed for good once opened.
    /// Components inside wrecks have no object of their own: they come out when the wreck is dismantled.
    /// </summary>
    public sealed class ComponentField : MonoBehaviour
    {
        /// <summary>Containers further than this from the camera are switched off.</summary>
        public const float ShowDistance = 450f;

        private GameRoot _root;
        private readonly List<ComponentContainer> _views = new List<ComponentContainer>();
        private Material _fallback;

        public IReadOnlyList<ComponentContainer> Views => _views;

        public void Bind(GameRoot root)
        {
            _root = root;
            foreach (var v in _views)
            {
                if (v != null)
                {
                    Destroy(v.gameObject);
                }
            }

            _views.Clear();
            var s = root.Session;
            if (s == null)
            {
                return;
            }

            var art = ArtLibrary.Active;
            Mesh mesh = art != null ? art.MeshFor("component:container", 0) : null;
            foreach (var src in s.ComponentSources)
            {
                if (!src.IsContainer || s.IsSourceTaken(src.Index))
                {
                    continue;
                }

                var go = new GameObject("ComponentContainer_" + src.Index);
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(src.Position.ToVector3(), Quaternion.Euler(src.Pitch, src.Yaw, src.Pitch * 0.5f));
                var view = go.AddComponent<ComponentContainer>();
                view.Init(src.Index, mesh, mesh != null ? art.MaterialsFor(mesh) : new[] { Fallback() });
                _views.Add(view);
            }
        }

        private Material Fallback()
        {
            if (_fallback == null)
            {
                _fallback = RuntimeMaterials.CreateLit("Container_Fallback", new Color(0.96f, 0.47f, 0.13f), new Color(0.3f, 0.12f, 0.02f), 0.4f);
            }

            return _fallback;
        }

        /// <summary>The container of a source was opened: a short "taken" animation, then it is gone.</summary>
        public void PlayTaken(int sourceIndex)
        {
            foreach (var v in _views)
            {
                if (v != null && v.SourceIndex == sourceIndex)
                {
                    v.PlayTaken(_root.Player != null ? _root.Player.Head : null);
                }
            }
        }

        private void Update()
        {
            var s = _root != null ? _root.Session : null;
            var cam = Camera.main;
            if (s == null)
            {
                return;
            }

            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            float max2 = ShowDistance * ShowDistance;
            for (int i = _views.Count - 1; i >= 0; i--)
            {
                var v = _views[i];
                if (v == null)
                {
                    _views.RemoveAt(i);
                    continue;
                }

                if (s.IsSourceTaken(v.SourceIndex) && !v.Animating)
                {
                    Destroy(v.gameObject);
                    _views.RemoveAt(i);
                    continue;
                }

                bool show = v.Animating || (v.transform.position - eye).sqrMagnitude < max2;
                if (v.gameObject.activeSelf != show)
                {
                    v.gameObject.SetActive(show);
                }
            }
        }
    }

    /// <summary>One technical container: drifts and turns slowly, opened with E.</summary>
    public sealed class ComponentContainer : MonoBehaviour, IInteractable, IInteractableTitle
    {
        private Vector3 _spin;
        private Vector3 _home;
        private float _phase;
        private Transform _flyTo;
        private float _taken = -1f;

        public int SourceIndex { get; private set; }
        /// <summary>The fly-to-the-suit animation is running (0.6 s); afterwards the field removes the object.</summary>
        public bool Animating => _taken >= 0f && _taken < 5f;

        public void Init(int sourceIndex, Mesh mesh, Material[] materials)
        {
            SourceIndex = sourceIndex;
            _home = transform.position;
            unchecked
            {
                uint h = (uint)sourceIndex * 2654435761u;
                _phase = (h % 1000u) / 1000f * 6.28f;
                _spin = new Vector3(((h >> 3) % 7u) - 3f, ((h >> 7) % 9u) - 4f, ((h >> 11) % 5u) - 2f) * 1.6f;
            }

            if (mesh == null)
            {
                mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                transform.localScale = new Vector3(0.9f, 0.55f, 0.55f);
            }

            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var box = gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size + Vector3.one * 0.25f; // easy to aim at
        }

        public Bounds MeshBounds => GetComponent<MeshFilter>().sharedMesh.bounds;

        public bool CanInteract(GameRoot root)
            => root != null && root.Session != null && !Animating && !root.Session.IsSourceTaken(SourceIndex);

        public string GetPrompt(GameRoot root) => root.Session.IsSectorUnlocked(root.Session.ComponentSources[SourceIndex].Sector)
            ? UiText.ContainerPrompt
            : UiText.ContainerClosedSector;

        public string GetTitle(GameRoot root) => UiText.ContainerTitle;

        public void Interact(GameRoot root) => root.OpenContainer(SourceIndex);

        public void PlayTaken(Transform head)
        {
            _flyTo = head;
            _taken = 0f;
            var col = GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_taken >= 0f)
            {
                _taken += dt;
                float k = Mathf.Clamp01(_taken / 0.6f);
                if (_flyTo != null)
                {
                    transform.position = Vector3.Lerp(transform.position, _flyTo.position + _flyTo.forward * 0.6f - _flyTo.up * 0.3f, k * 0.35f);
                }

                transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.05f, k);
                if (k >= 1f)
                {
                    gameObject.SetActive(false);
                    _taken = 10f; // stays "animating" until the field removes it
                    enabled = false;
                }

                return;
            }

            transform.Rotate(_spin * dt, Space.Self);
            transform.position = _home + Vector3.up * (Mathf.Sin(Time.time * 0.35f + _phase) * 0.25f);
        }
    }
}
