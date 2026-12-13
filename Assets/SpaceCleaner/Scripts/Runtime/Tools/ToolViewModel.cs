using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass (A1/A4/A11/A12): the right hand seen in first person. Purely visual.
    /// <list type="bullet">
    /// <item>Tools (magnet / cutter): the factory model of the selected tool (variant = tool tier) held in the
    /// skinned EVA glove, raised when equipped, trigger squeezed while working, gives the beams their emitter.</item>
    /// <item>A12 bare hands: a relaxed glove low at the bottom right; it opens and lifts slightly when a collectable
    /// piece is in reach (prepare), reaches towards the piece, closes on it, holds it while retracting and releases
    /// it (grab → hold → release on every pickup); points at terminals and consoles, grips the hatch handle;
    /// a short push on E. Finger poses come from the rig table (EvaHandRig), blended smoothly; no camera shake.</item>
    /// </list>
    /// Placement is FOV-compensated so the hand stays in the same corner of the screen at any field of view.
    /// </summary>
    public sealed class ToolViewModel : MonoBehaviour
    {
        /// <summary>Rest pose of the tool origin (its grip) in head space.</summary>
        public static readonly Vector3 RestPosition = new Vector3(0.20f, -0.235f, 0.52f);
        public static readonly Vector3 RestEuler = new Vector3(-4f, -10f, -10f);

        /// <summary>The factory tools are modelled at real size; in first person they read better slightly smaller.</summary>
        public const float ViewScale = 0.7f;

        /// <summary>A12 bare glove (head space, at ViewScale): relaxed idle low right, and the reach pose.</summary>
        public static readonly Vector3 HandIdlePosition = new Vector3(0.15f, -0.165f, 0.29f);
        public static readonly Vector3 HandIdleEuler = new Vector3(-4f, -18f, 55f);
        public static readonly Vector3 HandReachPosition = new Vector3(0.10f, -0.085f, 0.40f);
        public static readonly Vector3 HandReachEuler = new Vector3(-24f, -12f, 35f);

        /// <summary>Shoulder point the sleeve aims at (head space).</summary>
        private static readonly Vector3 Shoulder = new Vector3(0.19f, -0.32f, -0.06f);

        /// <summary>Emitter of each tool in model space (from Tools/AssetFactory, Blender (x,y,z) → Unity (x,z,y)).</summary>
        private static readonly Vector3 MagnetEmitter = new Vector3(0f, 0.08f, 0.21f);
        private static readonly Vector3 CutterEmitter = new Vector3(0f, 0.075f, 0.36f);

        /// <summary>Hand root in tool space for the pistol grip (Tools/AssetFactory/HANDS.md, A12 glove).</summary>
        private static readonly Vector3 GripHandPosition = new Vector3(0.0455f, 0.002f, -0.05f);
        private static readonly Vector3 GripHandEuler = new Vector3(8f, 0f, 0f);
        /// <summary>Sleeve direction in tool space (back, down, to the right: towards the shoulder).</summary>
        private static readonly Vector3 SleeveDirection = new Vector3(0.30f, -0.42f, -1.0f);

        /// <summary>A12: what the bare hand is doing (tests and screenshots read it).</summary>
        public enum HandAction { None, Idle, Prepare, Grab, Point, Handle }

        public HandAction CurrentAction { get; private set; } = HandAction.None;

        private EvaHandRig _rig;
        private float _grab = -1f;     // grab timeline 0..1 after a bare-hand pickup (-1 = none)
        private Vector3 _grabDir;      // head-space direction to the grabbed piece
        private float _prepare;        // 0..1 open-and-lift while a piece is in reach
        private float _press = -1f;    // short push on E (terminals, hatch)
        private EvaHandRig.Pose _context = EvaHandRig.Pose.Relaxed;
        private float _contextBlend;
        private long _lastUnits = -1;

        private Transform _head;
        private Camera _camera;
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

            var art = ArtLibrary.Active;
            _rig = art != null ? EvaHandRig.Create(art.HandRightRig, _model, true, art) : null;
            PlaceRig(false);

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
            _camera = _head.GetComponent<Camera>();
        }

        /// <summary>Tool in hand: the glove sits on the pistol grip; bare hand: the glove IS the view model origin.</summary>
        private void PlaceRig(bool onTool)
        {
            if (_rig == null)
            {
                return;
            }

            _rig.Root.localPosition = onTool ? GripHandPosition : Vector3.zero;
            _rig.Root.localRotation = onTool ? Quaternion.Euler(GripHandEuler) : Quaternion.identity;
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

            // lower the old tool, swap at the bottom, raise the new one (bare glove when "hands" is selected)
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
                PlaceRig(mesh != null);
            }

            bool show = target > 0f || _raise > 0.001f;
            if (_model.gameObject.activeSelf != show)
            {
                _model.gameObject.SetActive(show);
            }

            bool bare = _shown == ToolKind.Hands && _rig != null;
            TrackHandEvents(session, bare);

            bool working = _tools != null && (_tools.IsCutting || (_tools.IsMagnetActive && _tools.PulledCount > 0));
            bool trying = _tools != null && (_tools.IsMagnetActive || _tools.IsCutting);
            _work = Mathf.MoveTowards(_work, working ? 1f : trying ? 0.4f : 0f, Time.deltaTime * 5f);

            // view sway: the hand lags slightly behind fast head turns (small, no nausea)
            var delta = Quaternion.Inverse(_head.rotation) * _lastHeadRotation;
            _lastHeadRotation = _head.rotation;
            Vector3 e = delta.eulerAngles;
            Vector3 turn = new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), 0f);
            _sway = Vector3.Lerp(_sway, Vector3.ClampMagnitude(turn * 0.6f, 4f), Time.deltaTime * 10f);

            float t = Time.time;
            float ease = 1f - (1f - _raise) * (1f - _raise);
            Vector3 bob = new Vector3(Mathf.Sin(t * 1.1f) * 0.003f, Mathf.Sin(t * 2.2f) * 0.003f, 0f);
            float fovK = FovFactor();
            if (bare)
            {
                PoseBareHand(ease, bob, fovK);
            }
            else
            {
                CurrentAction = HandAction.None;
                Vector3 hum = _work > 0f ? Random.insideUnitSphere * 0.0012f * _work : Vector3.zero;
                Vector3 pos = RestPosition + bob + hum + new Vector3(0f, -0.28f * (1f - ease), -0.04f * _work);
                transform.localPosition = new Vector3(pos.x * fovK, pos.y * fovK, pos.z);
                transform.localRotation = Quaternion.Euler(RestEuler + new Vector3(_sway.x - 18f * (1f - ease) - 2.5f * _work, _sway.y, -_sway.y * 0.5f));
            }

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
                    float sharp = 1f - Mathf.Exp(-Time.deltaTime * 16f);
                    if (bare)
                    {
                        ApplyBareFingers(sharp);
                        _rig.AimSleeve(_head.TransformPoint(Shoulder) - _rig.Root.position);
                    }
                    else
                    {
                        var grip = _shown == ToolKind.Magnet ? EvaHandRig.Pose.MagnetGrip : EvaHandRig.Pose.CutterGrip;
                        _rig.Apply(EvaHandRig.Pose.Open, grip, ease, 14f * _work, 0f, sharp);
                        _rig.AimSleeve(_model.TransformDirection(SleeveDirection));
                    }

                    if (_rig.Renderer != null)
                    {
                        _block.SetColor(EmissionColorId, new Color(2.5f, 2.5f, 2.5f, 1f)); // wrist display
                        _rig.Renderer.SetPropertyBlock(_block);
                    }
                }
            }
        }

        /// <summary>Keeps the hand in the same screen corner at any FOV (the 70° layout is the reference).</summary>
        private float FovFactor()
        {
            float fov = _camera != null ? _camera.fieldOfView : 70f;
            return Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(35f * Mathf.Deg2Rad);
        }

        private void TrackHandEvents(GameSession session, bool bare)
        {
            // pickup with bare hands: inventory grew while hands are selected → grab timeline towards the piece
            long units = session != null ? session.Inventory.UsedUnits : 0;
            if (_lastUnits >= 0 && units > _lastUnits && bare)
            {
                _grab = 0f;
                var it = _root.Interactor;
                Vector3 dir = Vector3.forward;
                if (it != null && it.Target is DebrisPiece p && p != null)
                {
                    dir = _head.InverseTransformPoint(p.transform.position).normalized;
                }

                _grabDir = dir;
            }

            _lastUnits = units;
            if (_grab >= 0f)
            {
                _grab += Time.deltaTime / 0.9f;
                if (_grab >= 1f)
                {
                    _grab = -1f;
                }
            }

            // what the hand is aimed at: a piece in reach (prepare), a terminal (point), the hatch (handle)
            var target = bare && _root != null && _root.Interactor != null ? _root.Interactor.Target : null;
            bool piece = target is DebrisPiece;
            _prepare = Mathf.MoveTowards(_prepare, piece && _grab < 0f ? 1f : 0f, Time.deltaTime * 4f);
            var ctx = target is CapsuleHatch ? EvaHandRig.Pose.Handle : target != null && !piece ? EvaHandRig.Pose.Point : EvaHandRig.Pose.Relaxed;
            if (ctx != EvaHandRig.Pose.Relaxed)
            {
                _context = ctx;
            }

            _contextBlend = Mathf.MoveTowards(_contextBlend, ctx != EvaHandRig.Pose.Relaxed ? 1f : 0f, Time.deltaTime * 4f);
            if (bare && target != null && !piece && _root.Input != null && _root.Input.Frame.InteractPressed)
            {
                _press = 0f;
            }

            if (_press >= 0f)
            {
                _press += Time.deltaTime / 0.4f;
                if (_press >= 1f)
                {
                    _press = -1f;
                }
            }
        }

        /// <summary>Bare glove placement in head space: idle low right ↔ reach, plus grab / press motions.</summary>
        private void PoseBareHand(float ease, Vector3 bob, float fovK)
        {
            float reach = _prepare * 0.45f + _contextBlend * 0.35f;
            Vector3 grabOffset = Vector3.zero;
            if (_grab >= 0f)
            {
                // 0–0.3 reach out towards the piece, 0.3–0.65 close and pull back holding it, then settle
                float outW = _grab < 0.3f ? Smooth(_grab / 0.3f) : 1f - Smooth(Mathf.Clamp01((_grab - 0.3f) / 0.5f));
                reach = Mathf.Max(reach, outW);
                Vector3 toward = Vector3.ClampMagnitude(new Vector3(_grabDir.x, _grabDir.y, 0f), 0.6f) * 0.14f;
                grabOffset = toward * outW + new Vector3(0f, 0f, 0.06f * outW);
            }

            float press = _press >= 0f ? Mathf.Sin(_press * Mathf.PI) : 0f;
            Vector3 pos = Vector3.Lerp(HandIdlePosition, HandReachPosition, reach) + grabOffset + bob
                          + new Vector3(0f, -0.25f * (1f - ease), 0.05f * press);
            transform.localPosition = new Vector3(pos.x * fovK, pos.y * fovK, pos.z);
            transform.localRotation = Quaternion.Euler(Vector3.Lerp(HandIdleEuler, HandReachEuler, reach)
                                                       + new Vector3(_sway.x - 14f * (1f - ease), _sway.y, -_sway.y * 0.5f));
            CurrentAction = _grab >= 0f ? HandAction.Grab
                : _contextBlend > 0.5f ? (_context == EvaHandRig.Pose.Handle ? HandAction.Handle : HandAction.Point)
                : _prepare > 0.5f ? HandAction.Prepare : HandAction.Idle;
        }

        private void ApplyBareFingers(float sharp)
        {
            if (_grab >= 0f)
            {
                // reach (open) → close on the piece (hold) → keep holding → release (open) → relaxed
                if (_grab < 0.22f)
                {
                    _rig.Apply(EvaHandRig.Pose.Relaxed, EvaHandRig.Pose.Reach, Smooth(_grab / 0.22f), 0f, 0f, sharp);
                }
                else if (_grab < 0.65f)
                {
                    _rig.Apply(EvaHandRig.Pose.Reach, EvaHandRig.Pose.Hold, Smooth(Mathf.Clamp01((_grab - 0.22f) / 0.12f)), 0f, 0f, sharp);
                }
                else
                {
                    _rig.Apply(EvaHandRig.Pose.Open, EvaHandRig.Pose.Relaxed, Smooth((_grab - 0.65f) / 0.35f), 0f, 0f, sharp);
                }

                return;
            }

            if (_contextBlend > 0.001f)
            {
                _rig.Apply(EvaHandRig.Pose.Relaxed, _context, _contextBlend, 0f, 0f, sharp);
                return;
            }

            // idle: the relaxed pose plus a soft extra curl (a glove at rest is never splayed)
            _rig.Apply(EvaHandRig.Pose.Relaxed, EvaHandRig.Pose.Reach, _prepare, 0f, 12f * (1f - _prepare), sharp);
        }

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
