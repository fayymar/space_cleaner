using System.Collections.Generic;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The course table in the hall (owner, 02.01.2027: "a table to choose the sector, a hologram like the shop"): the strategic
    /// table of the first version, smaller, with the Earth and the three sectors above it. E opens the course map. The hologram
    /// shows the run's real state, refreshed twice a second, and only while the camera is inside the ship.
    /// </summary>
    public sealed class V2CourseTable : MonoBehaviour, IV2Interactable
    {
        public const string ObjectName = "CourseTable";

        /// <summary>Right of the way from the airlock to the shop, opposite the oxygen bottles; the corridor is 1.5 m to each side.</summary>
        public static readonly Vector3 LocalPosition = new Vector3(2.4f, 0f, 3.3f);

        /// <summary>The first version's table is 2.7 m wide for a hall twice as large.</summary>
        private static readonly Vector3 TableScale = new Vector3(0.55f, 0.86f, 0.55f);
        private const float TopHeight = 1.04f * 0.86f, Width = 2.7f * 0.55f;
        private const float HoloHeight = 1.2f, EarthRadius = 0.12f, MarkerSize = 0.17f, ListHeight = 1.5f, LabelMetresPerUnit = 0.0011f;
        private const float SpinDegrees = 5f;

        private static readonly Color Line = new Color(0.22f, 0.87f, 0.92f, 0.22f);
        private static readonly Color Open = new Color(0.3f, 0.9f, 1f, 0.9f);
        private static readonly Color Here = new Color(1f, 0.62f, 0.2f, 1f);
        private static readonly Color Closed = new Color(0.4f, 0.5f, 0.58f, 0.3f);

        private sealed class Node
        {
            public Transform Marker;
            public MeshRenderer Model, Ring;
        }

        private V2Root _root;
        private ExteriorCulling _culling;
        private Transform _spin, _earth, _ship;
        private MeshRenderer _shipRenderer;
        private readonly Node[] _nodes = new Node[V2SectorMap.Count];
        private MaterialPropertyBlock _block;
        private bool _visible = true;
        private float _next;
        private Canvas _label;
        private Text _list;
        private readonly StringBuilder _sb = new StringBuilder();

        /// <summary>The list above the table (tests).</summary>
        public string ListText => _list.text;

        /// <summary>Where to look to press E.</summary>
        public Vector3 AimPoint => transform.position + Vector3.up * (TopHeight - 0.06f);

        public static V2CourseTable Create(Transform ship, V2Root root, PrototypeAssets assets)
        {
            var go = new GameObject(ObjectName);
            go.transform.SetParent(ship, false);
            go.transform.localPosition = LocalPosition;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, TopHeight * 0.5f, 0f);
            box.size = new Vector3(Width, TopHeight, Width);

            var t = go.AddComponent<V2CourseTable>();
            t._root = root;
            t._block = new MaterialPropertyBlock();
            t._culling = ship.GetComponent<ExteriorCulling>();
            t.BuildBody(assets);
            t.BuildHologram();
            if (t._culling != null && t._culling.InteriorRendererCount > 0)
            {
                t._culling.AddInteriorOnly(go.GetComponentsInChildren<Renderer>(true));
            }

            return t;
        }

        private void BuildBody(PrototypeAssets assets)
        {
            var art = ArtLibrary.Active;
            var mesh = art != null ? art.VariantMesh("ship:holotable", 0) : null;
            if (mesh == null)
            {
                PrototypeWorldBuilder.Decor("Body", transform, assets.HullDark, new Vector3(0f, TopHeight * 0.5f, 0f), new Vector3(Width, TopHeight, Width));
                return;
            }

            var body = new GameObject("Body");
            body.transform.SetParent(transform, false);
            body.transform.localScale = TableScale;
            body.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // its panel (+X) towards the middle of the hall
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            body.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
        }

        private static float RingRadius(int sector) => 0.28f + sector * 0.13f;

        private void BuildHologram()
        {
            var holo = new GameObject("Hologram").transform;
            holo.SetParent(transform, false);
            holo.localPosition = new Vector3(0f, HoloHeight, 0f);

            var beam = HoloMeshes.Part("Beam", holo, HoloMeshes.Beam(0.14f, 0.46f), HoloMeshes.Holo, 0);
            beam.transform.localPosition = new Vector3(0f, TopHeight - HoloHeight, 0f);
            beam.transform.localScale = new Vector3(1f, (HoloHeight - TopHeight) * 0.75f, 1f);
            HoloMeshes.Tint(beam, _block, new Color(0.22f, 0.87f, 0.92f, 0.14f));

            _spin = new GameObject("Spin").transform;
            _spin.SetParent(holo, false);
            _earth = HoloMeshes.Part("Earth", _spin, HoloMeshes.Sphere, HoloMeshes.Earth, 0).transform;
            _earth.localScale = Vector3.one * (EarthRadius * 2f);

            var art = ArtLibrary.Active;
            for (int s = 0; s < _nodes.Length; s++)
            {
                var n = new Node();
                var tilt = Quaternion.Euler(s * 7f - 5f, 0f, s * 5f - 4f);
                n.Ring = HoloMeshes.Part("Orbit" + s, _spin, HoloMeshes.Ring, HoloMeshes.Holo, 0);
                n.Ring.transform.localRotation = tilt;
                n.Ring.transform.localScale = Vector3.one * RingRadius(s);
                n.Marker = new GameObject("Sector" + s).transform;
                n.Marker.SetParent(_spin, false);
                n.Marker.localPosition = tilt * (Quaternion.Euler(0f, s * 125f, 0f) * Vector3.forward * RingRadius(s));

                // the sector's own junk in small, as on its card in the map
                var mesh = art != null ? art.VariantMesh(V2SectorLook.EmblemRoles[s], 0, 1) : null;
                if (mesh == null)
                {
                    mesh = HoloMeshes.Diamond;
                }

                n.Model = HoloMeshes.Part("Model", n.Marker, mesh, HoloMeshes.Holo, 0);
                var b = mesh.bounds;
                float size = MarkerSize / Mathf.Max(0.01f, b.size.x, b.size.y, b.size.z);
                n.Model.transform.localRotation = Quaternion.Euler(18f, s * 40f, 24f);
                n.Model.transform.localScale = Vector3.one * size;
                n.Model.transform.localPosition = n.Model.transform.localRotation * (-b.center * size);
                _nodes[s] = n;
            }

            BuildList();
            _shipRenderer = HoloMeshes.Part("Ship", _spin, HoloMeshes.Diamond, HoloMeshes.Holo, 0);
            _ship = _shipRenderer.transform;
            _ship.localScale = new Vector3(0.045f, 0.03f, 0.07f);
        }

        /// <summary>One list for all three: names at the turning markers ran into each other. Dark ground, so the closed ones read too.</summary>
        private void BuildList()
        {
            UiTheme.Ensure();
            var go = new GameObject("List");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, ListHeight, 0f);
            _label = go.AddComponent<Canvas>();
            _label.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(520f, 168f);
            rt.localScale = Vector3.one * LabelMetresPerUnit;
            var back = new GameObject("Back").AddComponent<Image>();
            back.transform.SetParent(rt, false);
            back.rectTransform.sizeDelta = rt.sizeDelta;
            back.color = new Color(0.015f, 0.05f, 0.09f, 0.78f);
            back.raycastTarget = false;
            _list = new GameObject("Text").AddComponent<Text>();
            _list.transform.SetParent(rt, false);
            _list.rectTransform.sizeDelta = rt.sizeDelta - new Vector2(28f, 12f);
            _list.font = UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _list.fontSize = 36;
            _list.lineSpacing = 1.1f;
            _list.alignment = TextAnchor.MiddleCenter;
            _list.supportRichText = true;
            _list.raycastTarget = false;
        }

        public bool CanInteract(V2Root root) => root != null && root.Game != null && root.PlayerInAir;

        public string Prompt(V2Root root) => V2Text.MapPrompt;

        public void Interact(V2Root root) => root.SetMapOpen(true);

        private void LateUpdate()
        {
            bool visible = _culling == null || _culling.InteriorRendererCount == 0 || _culling.CameraInside;
            if (visible != _visible)
            {
                _visible = visible;
                _next = 0f;
                _label.enabled = visible; // a canvas is not a renderer: the culling list does not hide it
            }

            if (!visible || _root == null || _root.Game == null)
            {
                return;
            }

            float t = Time.unscaledTime;
            _spin.localRotation = Quaternion.Euler(0f, t * SpinDegrees, 0f);
            _earth.localRotation = Quaternion.Euler(-23f, -t * 9f, 0f);
            var cam = Camera.main;
            if (cam != null)
            {
                var away = _label.transform.position - cam.transform.position;
                if (away.sqrMagnitude > 1e-4f)
                {
                    _label.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
                }
            }

            var g = _root.Game;
            int here = g.Sectors != null ? g.CurrentSector : 0;
            var at = _nodes[here].Marker.localPosition;
            _ship.localPosition = at * 0.72f + Vector3.up * 0.05f;
            _ship.localRotation = Quaternion.LookRotation(at.sqrMagnitude > 1e-4f ? at : Vector3.forward);
            HoloMeshes.Tint(_shipRenderer, _block, new Color(Here.r, Here.g, Here.b, 0.7f + 0.3f * Mathf.Sin(t * 3f)));
            if (t >= _next)
            {
                _next = t + 0.5f;
                Refresh(g, here);
            }
        }

        private void Refresh(V2Game g, int here)
        {
            _sb.Clear();
            for (int s = 0; s < _nodes.Length; s++)
            {
                bool open = g.Sectors != null && g.IsSectorOpen(s);
                var c = g.Sectors != null && s == here ? Here : open ? Open : Closed;
                HoloMeshes.Tint(_nodes[s].Model, _block, c);
                HoloMeshes.Tint(_nodes[s].Ring, _block, open ? Line : Closed);
                string tail = g.Sectors == null ? string.Empty : "  ·  " + (open ? (int)(100 * g.SectorShare(s) + 1e-9) + "%" : V2Text.SectorClosed);
                string ink = g.Sectors != null && s == here ? "#FFC46B" : open ? "#9EE0FF" : "#AEBBC6";
                _sb.Append(s > 0 ? "\n" : string.Empty).Append("<color=").Append(ink).Append('>').Append(V2Text.SectorName(s)).Append(tail).Append("</color>");
            }

            string text = _sb.ToString();
            if (_list.text != text)
            {
                _list.text = text;
            }
        }
    }
}
