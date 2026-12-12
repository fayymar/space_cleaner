using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass (A1/A4): the tool held in the right hand, seen in first person. Purely visual: it shows
    /// the factory model of the selected tool (variant = tool tier, same stats), sways with the view,
    /// raises when equipped, kicks and hums while working, and gives the beams their emitter point.
    /// Created at runtime by <see cref="ToolController"/>, so older generated scenes get it too.
    /// Kept low and to the right so it never covers the crosshair.
    /// </summary>
    public sealed class ToolViewModel : MonoBehaviour
    {
        /// <summary>Rest pose of the tool origin (its grip) in head space.</summary>
        public static readonly Vector3 RestPosition = new Vector3(0.21f, -0.235f, 0.36f);
        public static readonly Vector3 RestEuler = new Vector3(3f, -6f, 0f);

        /// <summary>The factory tools are modelled at real size; in first person they read better slightly smaller.</summary>
        public const float ViewScale = 0.72f;

        /// <summary>Emitter of each tool in model space (from Tools/AssetFactory, Blender (x,y,z) → Unity (x,z,y)).</summary>
        private static readonly Vector3 MagnetEmitter = new Vector3(0f, 0.08f, 0.21f);
        private static readonly Vector3 CutterEmitter = new Vector3(0f, 0.075f, 0.36f);

        private Transform _head;
        private GameRoot _root;
        private ToolController _tools;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private MeshRenderer _handRenderer;
        private Transform _model;
        private Transform _muzzle;
        private ToolKind _shown = ToolKind.Hands;
        private float _raise;          // 0 = lowered out of view, 1 = in hand
        private float _work;           // smoothed "tool is working" amount
        private Vector3 _sway;
        private Quaternion _lastHeadRotation;
        private MaterialPropertyBlock _block;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>World-space emitter of the visible tool, or null when no tool model is shown.</summary>
        public Transform Muzzle => _model != null && _model.gameObject.activeInHierarchy && _raise > 0.6f ? _muzzle : null;

        public static ToolViewModel Create(Transform head, GameRoot root, ToolController tools)
        {
            var go = new GameObject("ToolViewModel");
            go.layer = head.gameObject.layer;
            go.transform.SetParent(head, false);
            var vm = go.AddComponent<ToolViewModel>();
            vm._head = head;
            vm._root = root;
            vm._tools = tools;
            vm.Build();
            return vm;
        }

        private void Build()
        {
            var model = new GameObject("Model");
            model.layer = gameObject.layer;
            _model = model.transform;
            _model.SetParent(transform, false);
            _filter = model.AddComponent<MeshFilter>();
            _renderer = model.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;
            var muzzle = new GameObject("Emitter");
            _muzzle = muzzle.transform;
            _muzzle.SetParent(_model, false);

            // A4: the right EVA glove and sleeve wrapped around the grip (same origin as the tools).
            var art = ArtLibrary.Active;
            var handMesh = art != null ? art.VariantMesh("gear:hand_right", 0, 0) : null;
            if (handMesh != null)
            {
                var hand = new GameObject("Hand");
                hand.layer = gameObject.layer;
                hand.transform.SetParent(_model, false);
                hand.AddComponent<MeshFilter>().sharedMesh = handMesh;
                _handRenderer = hand.AddComponent<MeshRenderer>();
                _handRenderer.sharedMaterials = art.MaterialsFor(handMesh);
                _handRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _handRenderer.receiveShadows = false;
                _handRenderer.lightProbeUsage = LightProbeUsage.Off;
            }
            model.SetActive(false);
            _block = new MaterialPropertyBlock();
            transform.localPosition = RestPosition;
            transform.localRotation = Quaternion.Euler(RestEuler);
            _model.localScale = Vector3.one * ViewScale;
            _lastHeadRotation = _head.rotation;
        }

        private void LateUpdate()
        {
            var art = ArtLibrary.Active;
            var session = _root != null ? _root.Session : null;
            var wanted = ToolKind.Hands;
            bool hidden = session == null || _root.IsTraveling || (_root.Player != null && _root.Player.IsSeated);
            if (!hidden)
            {
                wanted = session.SelectedTool;
            }

            int tier = 0;
            if (session != null)
            {
                tier = wanted == ToolKind.Magnet ? session.MagnetTier - 1 : wanted == ToolKind.Cutter ? session.CutterTier - 1 : 0;
            }

            string role = wanted == ToolKind.Magnet ? "tool:magnet" : wanted == ToolKind.Cutter ? "tool:cutter" : null;
            Mesh mesh = role != null && art != null ? art.VariantMesh(role, Mathf.Clamp(tier, 0, 2), 0) : null;

            // lower the old tool, swap at the bottom, raise the new one
            bool swapPending = mesh != _filter.sharedMesh || wanted != _shown;
            float target = mesh != null && !swapPending ? 1f : 0f;
            _raise = Mathf.MoveTowards(_raise, target, Time.deltaTime * 4.5f);
            if (swapPending && _raise <= 0.001f)
            {
                _shown = wanted;
                _filter.sharedMesh = mesh;
                if (mesh != null)
                {
                    _renderer.sharedMaterials = art.MaterialsFor(mesh);
                    _muzzle.localPosition = wanted == ToolKind.Cutter ? CutterEmitter : MagnetEmitter;
                }

                _model.gameObject.SetActive(mesh != null);
            }

            bool working = _tools != null && (_tools.IsCutting || (_tools.IsMagnetActive && _tools.PulledCount > 0));
            bool trying = _tools != null && (_tools.IsMagnetActive || _tools.IsCutting);
            _work = Mathf.MoveTowards(_work, working ? 1f : trying ? 0.4f : 0f, Time.deltaTime * 5f);

            // view sway: the tool lags slightly behind fast head turns (small, no nausea)
            var delta = Quaternion.Inverse(_head.rotation) * _lastHeadRotation;
            _lastHeadRotation = _head.rotation;
            Vector3 e = delta.eulerAngles;
            Vector3 turn = new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), 0f);
            _sway = Vector3.Lerp(_sway, Vector3.ClampMagnitude(turn * 0.6f, 4f), Time.deltaTime * 10f);

            float t = Time.time;
            float ease = 1f - (1f - _raise) * (1f - _raise);
            Vector3 bob = new Vector3(Mathf.Sin(t * 1.1f) * 0.003f, Mathf.Sin(t * 2.2f) * 0.003f, 0f);
            Vector3 hum = _work > 0f ? Random.insideUnitSphere * 0.0012f * _work : Vector3.zero;
            transform.localPosition = RestPosition + bob + hum + new Vector3(0f, -0.28f * (1f - ease), -0.04f * _work);
            transform.localRotation = Quaternion.Euler(RestEuler + new Vector3(_sway.x - 18f * (1f - ease) - 2.5f * _work, _sway.y, -_sway.y * 0.5f));

            if (_model.gameObject.activeSelf)
            {
                // the cyan glow brightens while working (per-renderer block, shared material untouched)
                float glow = 3.2f * (1f + 1.4f * _work + 0.15f * Mathf.Sin(t * 3f));
                _block.SetColor(EmissionColorId, new Color(glow, glow, glow, 1f));
                _renderer.SetPropertyBlock(_block);
                if (_handRenderer != null)
                {
                    _handRenderer.SetPropertyBlock(_block);
                }
            }
        }
    }
}
