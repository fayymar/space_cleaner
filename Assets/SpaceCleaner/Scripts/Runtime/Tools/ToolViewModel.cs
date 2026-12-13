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
        public static readonly Vector3 RestPosition = new Vector3(0.20f, -0.235f, 0.52f);
        public static readonly Vector3 RestEuler = new Vector3(-4f, -10f, -10f); // A11: lower and rolled so the glove on the grip shows

        /// <summary>The factory tools are modelled at real size; in first person they read better slightly smaller.</summary>
        public const float ViewScale = 0.7f;

        /// <summary>Emitter of each tool in model space (from Tools/AssetFactory, Blender (x,y,z) → Unity (x,z,y)).</summary>
        private static readonly Vector3 MagnetEmitter = new Vector3(0f, 0.08f, 0.21f);
        private static readonly Vector3 CutterEmitter = new Vector3(0f, 0.075f, 0.36f);

        /// <summary>A11: hand root in tool space for the pistol grip (Tools/AssetFactory/HANDS.md).</summary>
        private static readonly Vector3 GripHandPosition = new Vector3(0.042f, 0.019f, -0.051f);
        private static readonly Vector3 GripHandEuler = new Vector3(14f, 0f, 0f);
        /// <summary>Sleeve direction in tool space (back, down, to the right: towards the shoulder).</summary>
        private static readonly Vector3 SleeveDirection = new Vector3(0.30f, -0.42f, -1.0f);
        /// <summary>Empty glove (hands selected): a little lower and turned palm-forward.</summary>
        private static readonly Vector3 EmptyHandPosition = new Vector3(0.0f, -0.03f, -0.02f);
        private static readonly Vector3 EmptyHandEuler = new Vector3(10f, -25f, -20f);

        private EvaHandRig _rig;
        private float _grab;          // 1 right after a pickup with bare hands, decays
        private long _lastUnits = -1;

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
        public Transform Muzzle => _model != null && _model.gameObject.activeInHierarchy && _filter.sharedMesh != null && _raise > 0.6f ? _muzzle : null;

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
            if (ArtLibrary.Active != null && ArtLibrary.Active.Atlas != null)
            {
                _renderer.sharedMaterial = ArtLibrary.Active.Atlas; // never an empty slot (bare-hand mode has no tool mesh)
            }

            var muzzle = new GameObject("Emitter");
            _muzzle = muzzle.transform;
            _muzzle.SetParent(_model, false);

            // A11: skinned EVA glove (bones driven from code) holding the grip; A4 static glove as fallback.
            var art = ArtLibrary.Active;
            _rig = art != null ? EvaHandRig.Create(art.HandRightRig, _model, true, art) : null;
            if (_rig != null)
            {
                _rig.Root.localPosition = GripHandPosition;
                _rig.Root.localRotation = Quaternion.Euler(GripHandEuler);
            }

            var handMesh = art != null && _rig == null ? art.VariantMesh("gear:hand_right", 0, 0) : null;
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

            // lower the old tool, swap at the bottom, raise the new one (A11: bare glove when "hands" is selected)
            bool handsOnly = _rig != null && wanted == ToolKind.Hands && !hidden;
            bool swapPending = mesh != _filter.sharedMesh || wanted != _shown;
            float target = (mesh != null || handsOnly) && !swapPending ? 1f : 0f;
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

                _renderer.enabled = mesh != null;
                if (_rig != null)
                {
                    _rig.Root.localPosition = mesh != null ? GripHandPosition : EmptyHandPosition;
                    _rig.Root.localRotation = Quaternion.Euler(mesh != null ? GripHandEuler : EmptyHandEuler);
                }
            }

            bool show = target > 0f || _raise > 0.001f;
            if (_model.gameObject.activeSelf != show)
            {
                _model.gameObject.SetActive(show);
            }

            // bare-hand pickup: the glove reaches forward and closes (inventory grew while hands are selected)
            long units = session != null ? session.Inventory.UsedUnits : 0;
            if (_lastUnits >= 0 && units > _lastUnits && _shown == ToolKind.Hands)
            {
                _grab = 1f;
            }

            _lastUnits = units;
            _grab = Mathf.MoveTowards(_grab, 0f, Time.deltaTime * 2.4f);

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
            float reach = Mathf.Sin(_grab * Mathf.PI);
            transform.localPosition = RestPosition + bob + hum + new Vector3(-0.03f * reach, -0.28f * (1f - ease) + 0.04f * reach, -0.04f * _work + 0.13f * reach);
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

                if (_rig != null)
                {
                    // fingers: wrap the grip as the tool comes up, squeeze the trigger while working;
                    // bare hand: relaxed, closes into a fist on a pickup
                    var grip = _shown == ToolKind.Magnet ? EvaHandRig.Pose.MagnetGrip : _shown == ToolKind.Cutter ? EvaHandRig.Pose.CutterGrip : EvaHandRig.Pose.Fist;
                    float close = _shown == ToolKind.Hands ? 0.15f + 0.85f * reach : ease;
                    float sharp = 1f - Mathf.Exp(-Time.deltaTime * 18f);
                    _rig.Apply(EvaHandRig.Pose.Open, grip, close, _shown == ToolKind.Hands ? 0f : 14f * _work, 0f, sharp);
                    _rig.AimSleeve(_model.TransformDirection(SleeveDirection));
                    if (_rig.Renderer != null)
                    {
                        _rig.Renderer.SetPropertyBlock(_block);
                    }
                }
            }
        }
    }
}
