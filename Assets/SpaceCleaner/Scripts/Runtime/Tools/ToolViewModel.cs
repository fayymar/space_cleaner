using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Dual Hand System: both gloves and the held tool in first person. Purely visual (no gameplay numbers here).
    /// <list type="bullet">
    /// <item>Rendering: a separate overlay camera (URP camera stack) draws only the view-model layer, with its own fixed
    /// field of view and a 1 cm near plane: the hands never sink into walls, never flicker at the near plane, and keep the
    /// same framing whatever FOV the player chooses. It also runs the post-processing for the whole stack so hands and
    /// world are tone-mapped alike.</item>
    /// <item>Right hand: holds the magnet / cutter (finger grips from the rig table, trigger squeeze while working, a small
    /// kick when the magnet locks new pieces) or works bare: reaches, grabs and holds collected pieces, presses buttons,
    /// pulls the hatch handle.</item>
    /// <item>Left hand: relaxed low left; reaches for pieces on the left or helps with bulky ones; carries the wrist
    /// computer: on a scanner pulse it lifts and turns the wrist to the eyes, the display shows the live scanner state.</item>
    /// <item>Inside the ship / capsule the hands drop out of view while walking and come up for buttons and terminals.</item>
    /// <item>Decorative motion (idle sway, flight inertia, camera lag) scales with <see cref="GameSettings.HandMotion"/>;
    /// functional animations always play. No camera shake.</item>
    /// </list>
    /// </summary>
    public sealed class ToolViewModel : MonoBehaviour
    {
        /// <summary>Layer only the view-model camera renders.</summary>
        public const int ViewModelLayer = 29;

        /// <summary>Vertical field of view of the view-model camera (independent of the player's FOV setting).</summary>
        public const float ViewFov = 60f;

        /// <summary>The factory tools and gloves are modelled at real size; in first person they read better slightly smaller.</summary>
        public const float ViewScale = 0.7f;

        /// <summary>Rendering layer only the hands and the held tool use: a soft fill light reaches nothing else.</summary>
        public const uint HandFillLayer = 4u;

        /// <summary>Rest pose of the tool origin (its grip) in head space.</summary>
        public static readonly Vector3 RestPosition = new Vector3(0.185f, -0.205f, 0.58f);
        public static readonly Vector3 RestEuler = new Vector3(-4f, -10f, -10f);

        /// <summary>Wrist (hand root) placements in head space, view FOV 60°, 16:9 (x is widened on wider screens).</summary>
        // V2.4.3 (owner: "crooked hand, especially the fingers"): the half-rolled wrists of V2.3 showed the suit glove from its
        // thumb side, with the fingers folded behind each other. The backs of the hands now face the eyes, the fingers point
        // forward and up in one row and the wrist computer on the left cuff can be read at rest.
        public static readonly Vector3 RightIdlePosition = new Vector3(0.175f, -0.140f, 0.330f);
        public static readonly Vector3 RightIdleEuler = new Vector3(-38f, 8f, 70f);
        public static readonly Vector3 LeftIdlePosition = new Vector3(-0.178f, -0.144f, 0.336f);
        public static readonly Vector3 LeftIdleEuler = new Vector3(-37f, -8f, -71f);
        public static readonly Vector3 RightReachPosition = new Vector3(0.122f, -0.088f, 0.42f);
        public static readonly Vector3 RightReachEuler = new Vector3(-26f, 4f, 66f);
        public static readonly Vector3 LeftReachPosition = new Vector3(-0.126f, -0.092f, 0.42f);
        public static readonly Vector3 LeftReachEuler = new Vector3(-26f, -4f, -66f);
        /// <summary>Left wrist lifted to read the wrist computer (the rotation is solved so the screen faces the eyes).</summary>
        /// <summary>Extra finger curl at rest, degrees (the relaxed pose already has all of it).</summary>
        public const float IdleExtraCurl = 0f;

        public static readonly Vector3 LeftScanPosition = new Vector3(-0.105f, -0.110f, 0.270f);

        /// <summary>Shoulder points the sleeves aim at (head space).</summary>
        private static readonly Vector3 ShoulderRight = new Vector3(0.19f, -0.32f, -0.06f);
        private static readonly Vector3 ShoulderLeft = new Vector3(-0.19f, -0.32f, -0.06f);

        /// <summary>Emitter of each tool in model space (from Tools/AssetFactory, Blender (x,y,z) → Unity (x,z,y)).</summary>
        private static readonly Vector3 MagnetEmitter = new Vector3(0f, 0.08f, 0.21f);
        private static readonly Vector3 CutterEmitter = new Vector3(0f, 0.075f, 0.36f);

        // M13 tools (emitters from Tools/AssetFactory/generators/m13_equipment.py, Unity model space)
        private static readonly Vector3 WinchEmitter = new Vector3(0f, 0.080f, 0.375f);
        private static readonly Vector3 GravityEmitter = new Vector3(0f, 0.085f, 0.252f);
        private static readonly Vector3 NetEmitter = new Vector3(0f, 0.115f, 0.196f);
        private static readonly Vector3 ShredderEmitter = new Vector3(0f, 0.105f, 0.214f);

        /// <summary>M13: the left glove on the foregrip of a two-handed tool (head space, before the aspect squeeze).</summary>
        public static readonly Vector3 LeftSupportPosition = new Vector3(0.075f, -0.215f, 0.70f);
        public static readonly Vector3 LeftSupportEuler = new Vector3(-18f, 18f, -70f);

        private static Vector3 EmitterFor(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Cutter: return CutterEmitter;
                case ToolKind.Winch: return WinchEmitter;
                case ToolKind.GravityCollector: return GravityEmitter;
                case ToolKind.CaptureNet: return NetEmitter;
                case ToolKind.Shredder: return ShredderEmitter;
                default: return MagnetEmitter;
            }
        }

        /// <summary>Hand root in tool space for the pistol grip (Tools/AssetFactory/HANDS.md).</summary>
        private static readonly Vector3 GripHandPosition = new Vector3(0.0455f, 0.002f, -0.05f);
        private static readonly Vector3 GripHandEuler = new Vector3(8f, 0f, 0f);
        private static readonly Vector3 SleeveDirection = new Vector3(0.30f, -0.42f, -1.0f);

        /// <summary>Pieces of at least this many units are taken with both hands.</summary>
        public const long BulkyUnits = 3;

        public enum HandAction { None, Idle, Prepare, Grab, Point, Handle, Scan, Lowered, Recycle, Support, Pda, Letter }

        /// <summary>M13: the tool in hand is held with both hands (winch, gravity collector, net, shredder).</summary>
        public bool TwoHanded => _shown != ToolKind.Hands && _host != null && _host.TwoHanded(_shown);

        /// <summary>What the right hand does (tests and screenshots read it).</summary>
        public HandAction CurrentAction { get; private set; } = HandAction.None;

        /// <summary>What the left hand does.</summary>
        public HandAction LeftAction { get; private set; } = HandAction.None;

        /// <summary>Grabs played since start: one per real collection with bare hands (never for a failed pickup).</summary>
        public int GrabCount { get; private set; }

        public bool LastGrabTwoHanded { get; private set; }

        /// <summary>The details that upgrades add to the held tool (tests and screenshots read it).</summary>
        public ToolTierKit Upgrades => _kit;

        /// <summary>The view-model overlay camera.</summary>
        public Camera ViewCamera => _vmCamera;

        public EvaHandRig RightRig => _rigR;
        public EvaHandRig LeftRig => _rigL;

        /// <summary>Text currently on the wrist computer (tests compare it with the scanner state).</summary>
        public string WristText { get; private set; } = string.Empty;

        // ------------------------------------------------------------------ state

        private EvaHandRig _rigR, _rigL;
        private Transform _right;   // right wrist anchor (or the tool grip when a tool is held)
        private Transform _left;    // left wrist anchor
        private Transform _leftModel;
        private Transform _model;   // tool model (scale ViewScale); the right glove sits on it
        private Transform _muzzle;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private ToolTierKit _kit;   // details added by upgrades

        private Transform _head;
        private Camera _camera;
        private Camera _vmCamera;
        private UniversalAdditionalCameraData _mainData, _vmData;
        private bool _basePost;
        private IViewModelHost _host;

        private ToolKind _shown = ToolKind.Hands;
        private string _shownKit;
        private int _shownStage;
        private float _raise;
        private float _work;
        private float _lower;          // 0 = in view, 1 = dropped out of view (walking inside)
        private Vector3 _sway;
        private Vector3 _inertia;
        private Vector3 _lastVelLocal;
        private Quaternion _lastHeadRotation;
        private float _kick;
        private int _shots = -1;       // shots seen so far
        private float _recoilTime = 99f, _recoilStrength;

        /// <summary>A shot throws the tool back in this time and lets it glide home in the second one. The camera never moves.</summary>
        public const float RecoilAttackSeconds = 0.045f, RecoilReturnSeconds = 0.34f;

        /// <summary>Recoil now, 0..1, already scaled by the hand motion setting (0 when it is off).</summary>
        public float Recoil { get; private set; }

        /// <summary>Shape of one recoil over time: a hard push, then an eased return.</summary>
        public static float RecoilCurve(float seconds)
        {
            if (seconds < 0f || seconds >= RecoilAttackSeconds + RecoilReturnSeconds)
            {
                return 0f;
            }

            return seconds < RecoilAttackSeconds ? seconds / RecoilAttackSeconds : 1f - Smooth((seconds - RecoilAttackSeconds) / RecoilReturnSeconds);
        }

        private float _grab = -1f;     // grab timeline 0..1 (-1 none)
        private Vector3 _grabDir;
        private bool _grabLeft, _grabBoth;
        private float _prepare;
        private float _press = -1f;
        private EvaHandRig.Pose _context = EvaHandRig.Pose.Relaxed;
        private float _contextBlend;
        private float _scan = -1f;     // wrist computer timeline 0..1
        private float _pda;            // M16: 0 lowered … 1 raised for the PDA (real time)

        /// <summary>M16: seconds the wrist takes to come up for the PDA (and to go down again).</summary>
        public const float PdaRaiseSeconds = 0.22f;

        private static readonly Vector3 PdaLiftOffset = new Vector3(0.03f, -0.035f, 0.02f);

        /// <summary>The PDA with the projector: the left wrist in head space; the arm lies across the view under the hologram.</summary>
        public static readonly Vector3 PdaArmPosition = new Vector3(0.085f, -0.145f, 0.380f);
        private static readonly Vector3 PdaArmFingers = new Vector3(0.96f, 0.14f, 0.20f);

        /// <summary>How much the back of the arm turns up from the eyes, towards the hologram.</summary>
        private const float PdaArmUp = 0.5f;

        /// <summary>How far the right hand or the tool sinks while the PDA is open: nothing hangs behind the letters.</summary>
        private const float PdaToolDrop = 0.42f;

        /// <summary>A letter arrives: the arm comes up, blinks and goes down again in this time.</summary>
        public const float LetterSignalSeconds = 3.4f;
        private const float LetterBlinksPerSecond = 1.8f;

        /// <summary>The arm under the hologram: fingers to the right, the back of the forearm (the projector) to the eyes and a little up.</summary>
        public static Quaternion PdaArmRotation
        {
            get
            {
                Vector3 fingers = PdaArmFingers.normalized;
                Vector3 projector = PdaArmPosition - fingers * (PdaProjector.BehindWrist * ViewScale);
                Vector3 face = Vector3.ProjectOnPlane(-projector.normalized + Vector3.up * PdaArmUp, fingers).normalized;
                return Quaternion.LookRotation(fingers, Vector3.Cross(fingers, -face)); // the back of the left hand is −X
            }
        }

        private PdaProjector _projector;
        private float _letter = -1f;   // letter signal timeline 0..1
        private int _lastLetters = -1;
        private GameObject _wristLetter;
        private Text _wristLetterText;

        /// <summary>The PDA's projector on the left forearm (V2), or null.</summary>
        public PdaProjector Projector => _projector;

        /// <summary>M16: how far the wrist is raised for the PDA (0–1); the holographic panel fades in with it.</summary>
        public float PdaRaise => _pda;
        private float _recycle = -1f;
        private long _lastUnits = -1;
        private int _lastPulses = -1;

        private Transform _screenBone;
        /// <summary>Out of the wrist display, left hand-root space.</summary>
        public static readonly Vector3 WristScreenNormal = new Vector3(-0.766f, 0.643f, 0f); // left hand-root space: out of the wrist computer glass (HANDS.md, Gloves v2)
        private Canvas _wristCanvas;
        private Text _wristLine1, _wristLine2, _wristLine3;
        private Image _wristBar;
        private float _wristRefresh;

        private MaterialPropertyBlock _block;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>World-space emitter of the visible tool, or null when no tool model is shown.</summary>
        public Transform Muzzle => _model != null && _model.gameObject.activeInHierarchy && _filter.sharedMesh != null && _raise > 0.6f ? _muzzle : null;

        /// <summary>
        /// Converts a point of the view model (drawn by the view-model camera with its own FOV) to the world point the
        /// player camera shows at the same place on screen: beams and effects drawn in the world start at the tool tip.
        /// </summary>
        public Vector3 ToMain(Vector3 viewModelWorld)
        {
            if (_vmCamera == null || _camera == null)
            {
                return viewModelWorld;
            }

            Vector3 vp = _vmCamera.WorldToViewportPoint(viewModelWorld);
            return _camera.ViewportToWorldPoint(vp);
        }
        public static ToolViewModel Create(Transform head, GameRoot root, ToolController tools) => Create(head, new GameRootViewModelHost(root, tools));

        /// <summary>V2.2: the same gloves, tools and animations for any game that implements the host (V1 and V2).</summary>
        public static ToolViewModel Create(Transform head, IViewModelHost host)
        {
            var go = new GameObject("ToolViewModel");
            go.layer = ViewModelLayer;
            go.transform.SetParent(head, false);
            var vm = go.AddComponent<ToolViewModel>();
            vm._head = head;
            vm._host = host;
            vm.Build();
            return vm;
        }

        // ------------------------------------------------------------------ building

        private void Build()
        {
            _camera = _head.GetComponent<Camera>();
            BuildCamera();

            _right = NewChild("Right", transform);
            _left = NewChild("Left", transform);
            _model = NewChild("Model", _right);
            _model.localScale = Vector3.one * ViewScale;
            _filter = _model.gameObject.AddComponent<MeshFilter>();
            _renderer = _model.gameObject.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;
            _renderer.renderingLayerMask = ArtLighting.ExteriorLayer | ArtLighting.InteriorLayer | HandFillLayer;
            _renderer.enabled = false;
            if (ArtLibrary.Active != null && ArtLibrary.Active.Atlas != null)
            {
                _renderer.sharedMaterial = ArtLibrary.Active.Atlas;
            }

            _kit = new ToolTierKit(_model, _renderer, ArtLibrary.Active != null ? ArtLibrary.Active.Atlas : null, ArtLibrary.Active != null ? ArtLibrary.Active.Glass : null);
            _muzzle = NewChild("Emitter", _model);
            _leftModel = NewChild("LeftModel", _left);
            _leftModel.localScale = Vector3.one * ViewScale;

            var art = ArtLibrary.Active;
            _rigR = EvaHandRig.Create(art?.HandRightRig, _model, true, art);
            _rigL = EvaHandRig.Create(art?.HandLeftRig, _leftModel, false, art);
            PlaceRightRig(false);
            BuildWristScreen();
            BuildFillLight();
            if (_host.ArmProjector && art != null)
            {
                _projector = PdaProjector.Create(_rigL, art.Atlas, art.SleeveMaterial);
            }

            _block = new MaterialPropertyBlock();
            _lastHeadRotation = _head.rotation;
            _right.localPosition = RightIdlePosition + Vector3.down * 0.3f;
            _left.localPosition = LeftIdlePosition + Vector3.down * 0.3f;
        }

        private Transform NewChild(string name, Transform parent)
        {
            var go = new GameObject(name) { layer = ViewModelLayer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private void BuildCamera()
        {
            if (_camera == null)
            {
                return;
            }

            var go = new GameObject("ViewModelCamera") { layer = ViewModelLayer };
            go.transform.SetParent(_head, false);
            _vmCamera = go.AddComponent<Camera>();
            _vmCamera.clearFlags = CameraClearFlags.Depth;
            _vmCamera.cullingMask = 1 << ViewModelLayer;
            _vmCamera.fieldOfView = ViewFov;
            _vmCamera.nearClipPlane = 0.01f;
            _vmCamera.farClipPlane = 4f;
            _vmCamera.allowHDR = _camera.allowHDR;
            _vmCamera.useOcclusionCulling = false;
            _camera.cullingMask &= ~(1 << ViewModelLayer);

            _mainData = _camera.GetUniversalAdditionalCameraData();
            _vmData = _vmCamera.GetUniversalAdditionalCameraData();
            _vmData.renderType = CameraRenderType.Overlay;
            _vmData.renderShadows = false;
            _vmData.requiresDepthTexture = false;
            _vmData.requiresColorTexture = false;
            if (_mainData != null)
            {
                _basePost = _mainData.renderPostProcessing;
                if (_mainData.renderType == CameraRenderType.Base && !_mainData.cameraStack.Contains(_vmCamera))
                {
                    _mainData.cameraStack.Add(_vmCamera);
                }
            }
        }

        /// <summary>
        /// Post-processing runs once, on the last camera of the stack (this overlay), so the hands get the same tone
        /// mapping, bloom and anti-aliasing as the world.
        /// </summary>
        private void SyncPost()
        {
            if (_mainData == null || _vmData == null)
            {
                return;
            }

            bool want = GraphicsPresets.PostWanted ?? (_basePost || _mainData.renderPostProcessing);
            _basePost = want;
            if (_mainData.renderPostProcessing)
            {
                _mainData.renderPostProcessing = false;
            }

            _vmData.renderPostProcessing = want;
            _vmData.antialiasing = _mainData.antialiasing;
            _vmData.antialiasingQuality = _mainData.antialiasingQuality;
            _vmData.volumeLayerMask = _mainData.volumeLayerMask;
            _vmData.volumeTrigger = _mainData.volumeTrigger != null ? _mainData.volumeTrigger : _head;
            _vmCamera.allowHDR = _camera.allowHDR;
        }

        private void OnDestroy()
        {
            _kit?.Dispose();
            _projector?.Dispose();
            if (_mainData != null && _vmCamera != null)
            {
                _mainData.cameraStack.Remove(_vmCamera);
                _mainData.renderPostProcessing = _basePost;
            }
        }

        /// <summary>Tool in hand: the right glove sits on the pistol grip; bare hand: the glove is the anchor itself.</summary>
        private void PlaceRightRig(bool onTool)
        {
            if (_rigR == null)
            {
                return;
            }

            _rigR.Root.localPosition = onTool ? GripHandPosition : Vector3.zero;
            _rigR.Root.localRotation = onTool ? Quaternion.Euler(GripHandEuler) : Quaternion.identity;
        }

        public const string FillLightName = "HandFillLight";

        /// <summary>
        /// A soft, shadowless fill from above-front for the hands and the tool: on the night side of the Earth the gloves would
        /// otherwise be black silhouettes. ArtLighting also lets it light the exterior (the junk near the player), not the rooms.
        /// </summary>
        private void BuildFillLight()
        {
            foreach (var rig in new[] { _rigR, _rigL })
            {
                if (rig != null && rig.Renderer != null)
                {
                    rig.Renderer.renderingLayerMask |= HandFillLayer;
                }
            }

            var go = new GameObject(FillLightName);
            go.transform.SetParent(_head, false);
            go.transform.localRotation = Quaternion.Euler(38f, -18f, 0f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.86f, 0.9f, 1f);
            light.intensity = 1.8f;
            light.shadows = LightShadows.None;
            light.renderingLayerMask = (int)HandFillLayer;
            var data = light.GetUniversalAdditionalLightData();
            if (data != null)
            {
                data.renderingLayers = HandFillLayer;
            }
        }

        /// <summary>The live display of the wrist computer: a tiny world-space canvas on the left cuff's screen.</summary>
        private void BuildWristScreen()
        {
            if (_rigL == null)
            {
                return;
            }

            _screenBone = _rigL.Find("wrist_screen_L");
            Transform parent = _screenBone != null ? _screenBone : (_rigL.Forearm != null ? _rigL.Forearm : _rigL.Root);
            var go = new GameObject("WristScreen", typeof(RectTransform)) { layer = ViewModelLayer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(340f, 220f);
            _wristCanvas = go.AddComponent<Canvas>();
            _wristCanvas.renderMode = RenderMode.WorldSpace;
            _wristCanvas.sortingOrder = 5;

            if (_screenBone != null)
            {
                // the generator gives the screen centre; its normal is the bone axis closest to "out of the cuff"
                // the normal comes from the generator data, not from the imported bone axes (FBX may re-orient bones)
            }

            PlaceWristCanvas(rt, parent);
            UiTheme.Ensure();
            var bg = UiKit.Rect("Bg", rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Fill(bg, new Color(0.01f, 0.05f, 0.07f, 0.92f));
            bg.gameObject.layer = ViewModelLayer;
            _wristLine1 = WristLabel(rt, "L1", 42, new Vector2(0f, 62f), HudPalette.EmissiveCyan, true);
            _wristLine2 = WristLabel(rt, "L2", 40, new Vector2(0f, 8f), HudPalette.OffWhite, true);
            _wristLine3 = WristLabel(rt, "L3", 34, new Vector2(0f, -46f), HudPalette.EmissiveCyan, false);
            var barBack = UiKit.Rect("BarBack", rt, new Vector2(0.08f, 0f), new Vector2(0.92f, 0f), new Vector2(0f, 26f), new Vector2(0f, 12f));
            UiKit.Fill(barBack, new Color(0.2f, 0.85f, 1f, 0.18f));
            _wristBar = UiKit.Fill(UiKit.Rect("Bar", barBack, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, new Vector2(0f, 0.5f)),
                new Color(0.3f, 0.95f, 1f, 0.95f));
            if (_host.ArmProjector)
            {
                BuildWristLetter(rt);
            }

            foreach (Transform c in rt.GetComponentsInChildren<Transform>(true))
            {
                c.gameObject.layer = ViewModelLayer;
            }
        }

        /// <summary>The envelope that covers the wrist screen while a letter waits.</summary>
        private void BuildWristLetter(RectTransform screen)
        {
            var panel = UiKit.Rect("Letter", screen, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Fill(panel, new Color(0.22f, 0.08f, 0.01f, 1f));
            var icon = UiKit.Icon(panel, "Icon", HudIcon.Mail, new Vector2(0.5f, 0.5f), new Vector2(0f, 26f), 118f, HudPalette.WarmAmber);
            icon.Stroke = 9f;
            _wristLetterText = WristLabel(panel, "Text", 42, new Vector2(0f, -74f), HudPalette.WarmAmber, true);
            _wristLetter = panel.gameObject;
            _wristLetter.SetActive(false);
        }

        private void PlaceWristCanvas(RectTransform rt, Transform parent)
        {
            // everything in world space (FBX bones may carry their own scale): 34 × 22 mm on the glove at view scale
            float glove = _leftModel.lossyScale.x;
            Vector3 n = _rigL.Root.TransformDirection(WristScreenNormal).normalized;
            Vector3 up = Perpendicular(n, _rigL.Root.forward);
            Vector3 centre = _screenBone != null
                ? _screenBone.position
                : _rigL.Root.position + _rigL.Root.TransformDirection(Vector3.back) * 0.055f * glove + n * 0.047f * glove; // older glove: on the cuff
            rt.position = centre + n * 0.0008f * glove; // just above the glass
            rt.rotation = Quaternion.LookRotation(-n, up);
            float worldScale = 0.034f * glove / 340f;
            rt.localScale = Vector3.one * (worldScale / Mathf.Max(1e-6f, parent.lossyScale.x));
        }

        private static Vector3 Perpendicular(Vector3 n, Vector3 up)
        {
            Vector3 u = up - Vector3.Dot(up, n) * n;
            return u.sqrMagnitude > 1e-6f ? u.normalized : Vector3.Cross(n, Vector3.right).normalized;
        }

        private static Vector3 ClosestAxis(Transform bone, Transform root, Vector3 expectedRootSpace)
        {
            Vector3 best = expectedRootSpace;
            float bestDot = -2f;
            foreach (var axis in new[] { bone.right, -bone.right, bone.up, -bone.up, bone.forward, -bone.forward })
            {
                Vector3 local = root.InverseTransformDirection(axis);
                float d = Vector3.Dot(local.normalized, expectedRootSpace.normalized);
                if (d > bestDot)
                {
                    bestDot = d;
                    best = local.normalized;
                }
            }

            return best;
        }

        private static Text WristLabel(RectTransform parent, string name, int size, Vector2 pos, Color color, bool bold)
        {
            var t = UiKit.Label(parent, name, size, color, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(320f, 56f), bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        // ------------------------------------------------------------------ per frame

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.ToolViewModel.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            SyncPost();
            if (_vmCamera != null && _camera != null)
            {
                _vmCamera.enabled = _camera.enabled;
            }

            var art = ArtLibrary.Active;
            bool hidden = _host == null || _host.Hidden;
            var wanted = hidden ? ToolKind.Hands : _host.SelectedTool;
            int tier = hidden ? 0 : _host.ToolTier(wanted) - 1;
            string role = wanted == ToolKind.Hands ? null : "tool:" + ToolIds.Of(wanted); // M13: every tool by its stable id
            Mesh mesh = role != null && art != null ? art.VariantMesh(role, Mathf.Clamp(tier, 0, 2), 0) : null;
            Vector3 emitter = EmitterFor(wanted);
            string kit = null;
            int stage = mesh != null ? _host.UpgradeStage(out kit) : 0;
            if (mesh != null && _host.OwnModel(out string ownRole, out Vector3 ownEmitter))
            {
                var own = art.VariantMesh(ownRole, 0, 0);
                if (own != null)
                {
                    mesh = own;
                    emitter = ownEmitter;
                }
                else
                {
                    stage = 0; // the details fit the tool's own model only
                }
            }

            if (stage == 0)
            {
                kit = null;
            }

            // lower the old tool, swap at the bottom, raise the new one
            bool swapPending = mesh != _filter.sharedMesh || wanted != _shown || kit != _shownKit || stage != _shownStage;
            float target = !hidden && (mesh != null || _rigR != null) && !swapPending ? 1f : 0f;
            _raise = Mathf.MoveTowards(_raise, target, Time.deltaTime * 4.5f);
            if (swapPending && _raise <= 0.001f)
            {
                _shown = wanted;
                _filter.sharedMesh = mesh;
                if (mesh != null)
                {
                    _renderer.sharedMaterials = art.MaterialsFor(mesh);
                    _muzzle.localPosition = emitter;
                }

                _renderer.enabled = mesh != null;
                _shownKit = kit;
                _shownStage = stage;
                _kit.Show(kit, stage);
                PlaceRightRig(mesh != null);
            }

            bool show = !hidden || _raise > 0.001f;
            SetActive(_right, show);
            SetActive(_left, show && _rigL != null);

            bool bare = _shown == ToolKind.Hands;
            TrackEvents(bare, hidden);

            bool working = _host != null && _host.ToolWorking;
            bool trying = _host != null && _host.ToolTrying;
            _work = Mathf.MoveTowards(_work, working ? 1f : trying ? 0.4f : 0f, Time.deltaTime * 5f);
            if (_host != null && _host.CapturedThisFrame > 0)
            {
                _kick = Mathf.Min(1f, _kick + 0.6f); // the magnet "bites": a small, quick nudge of the tool
            }

            _kick = Mathf.MoveTowards(_kick, 0f, Time.deltaTime * 5f);
            _recoilTime += Time.deltaTime;
            int shots = _host != null ? _host.Shots : 0;
            if (_shots >= 0 && shots > _shots)
            {
                _recoilTime = 0f;
                _recoilStrength = Mathf.Clamp01(_host.ShotStrength);
            }

            _shots = shots;
            Recoil = RecoilCurve(_recoilTime) * _recoilStrength * GameSettings.HandMotionScale;

            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            float motion = GameSettings.HandMotionScale;
            UpdateSwayAndInertia(dt, motion);

            // inside the ship / capsule the hands drop while walking and come up for buttons and grabs
            bool inside = _host != null && _host.InsideShip;
            // M16: the PDA raises the left wrist (real clock: the world runs slowed while it is open)
            bool pdaWanted = _host != null && _host.PdaOpen && !hidden;
            _pda = Mathf.MoveTowards(_pda, pdaWanted ? 1f : 0f, Mathf.Max(1e-4f, Time.unscaledDeltaTime) / PdaRaiseSeconds);
            bool needed = _grab >= 0f || _press >= 0f || _scan >= 0f || _recycle >= 0f || _letter >= 0f || _contextBlend > 0.05f || !bare || _pda > 0f;
            _lower = Mathf.MoveTowards(_lower, inside && !needed ? 1f : 0f, dt * 3f);

            float ease = 1f - (1f - _raise) * (1f - _raise);
            float aspectK = Mathf.Clamp((_vmCamera != null ? _vmCamera.aspect : 1.78f) / 1.7778f, 0.85f, 1.3f);
            float time = Time.time;

            if (bare)
            {
                PoseRightBare(ease, aspectK, time, motion);
            }
            else
            {
                PoseRightTool(ease, aspectK, time, motion);
            }

            if (_projector != null && _pda > 0f)
            {
                _right.localPosition += Vector3.down * (PdaToolDrop * Smooth(_pda));
            }

            PoseLeft(ease, aspectK, time, motion, bare);
            ApplyFingersAndSleeves(bare, dt);
            UpdateWrist(dt);
        }

        private static void SetActive(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on)
            {
                t.gameObject.SetActive(on);
            }
        }

        private void UpdateSwayAndInertia(float dt, float motion)
        {
            // camera-turn lag (small) and flight inertia: the hands lean against acceleration, settle when cruising
            var delta = Quaternion.Inverse(_head.rotation) * _lastHeadRotation;
            _lastHeadRotation = _head.rotation;
            Vector3 e = delta.eulerAngles;
            Vector3 turn = new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), 0f) * motion;
            _sway = Vector3.Lerp(_sway, Vector3.ClampMagnitude(turn * 0.6f, 4f), 1f - Mathf.Exp(-dt * 10f));

            Vector3 vel = _host != null ? _host.HeadVelocity : Vector3.zero;
            Vector3 velLocal = _head.InverseTransformDirection(vel);
            Vector3 accel = (velLocal - _lastVelLocal) / dt;
            _lastVelLocal = velLocal;
            Vector3 wantInertia = Vector3.ClampMagnitude(-accel * 0.0022f - velLocal * 0.0009f, 0.035f) * motion;
            _inertia = Vector3.Lerp(_inertia, wantInertia, 1f - Mathf.Exp(-dt * 4f));
        }

        private void TrackEvents(bool bare, bool hidden)
        {
            float dt = Time.deltaTime;
            long units = _host != null ? _host.HeldUnits : 0;

            // a real pickup with bare hands (the hold grew): grab towards the piece; never on a failed pickup
            if (_lastUnits >= 0 && units > _lastUnits && bare && !hidden && (_host == null || !_host.MagnetActive))
            {
                _grab = 0f;
                GrabCount++;
                Vector3 dir = Vector3.forward;
                if (_host != null && _host.HasTarget && _host.TargetIsPiece)
                {
                    dir = _head.InverseTransformPoint(_host.TargetPosition).normalized;
                }

                _grabDir = dir;
                _grabBoth = units - _lastUnits >= BulkyUnits;
                _grabLeft = !_grabBoth && dir.x < -0.12f && _scan < 0f;
                LastGrabTwoHanded = _grabBoth;
            }

            // the hold was emptied at the recycler: both hands push the load in
            if (_lastUnits > 0 && units < _lastUnits && _host != null && (_host.InsideShip || _host.HasTarget))
            {
                _recycle = 0f;
            }

            _lastUnits = units;
            Advance(ref _grab, 0.9f);
            Advance(ref _recycle, 0.65f);

            // scanner pulse (F tap): the left wrist comes up to the eyes
            int pulses = _host != null ? _host.ScannerPulses : 0;
            if (_lastPulses >= 0 && pulses > _lastPulses && !hidden)
            {
                _scan = 0f;
            }

            _lastPulses = pulses;
            Advance(ref _scan, 1.5f);

            // a letter arrived: the same lift, held longer; opening the PDA ends it
            int letters = _host != null ? _host.LetterSignals : 0;
            if (_lastLetters >= 0 && letters > _lastLetters && !hidden)
            {
                _letter = 0f;
            }

            _lastLetters = letters;
            Advance(ref _letter, LetterSignalSeconds);
            if (_pda > 0f)
            {
                _letter = -1f;
            }

            // context: a piece in reach (prepare), a terminal / button / table (point), the hatch (handle)
            bool hasTarget = !hidden && _host != null && _host.HasTarget;
            bool piece = hasTarget && _host.TargetIsPiece;
            _prepare = Mathf.MoveTowards(_prepare, bare && piece && _grab < 0f ? 1f : 0f, dt * 4f);
            var ctx = hasTarget && _host.TargetIsHandle ? EvaHandRig.Pose.Handle : hasTarget && !piece ? EvaHandRig.Pose.Point : EvaHandRig.Pose.Relaxed;
            if (ctx != EvaHandRig.Pose.Relaxed)
            {
                _context = ctx;
            }

            _contextBlend = Mathf.MoveTowards(_contextBlend, ctx != EvaHandRig.Pose.Relaxed && bare ? 1f : 0f, dt * 4f);
            if (bare && hasTarget && !piece && _host.InteractPressed)
            {
                _press = 0f;
            }

            Advance(ref _press, 0.4f);
        }

        private static void Advance(ref float timeline, float seconds)
        {
            if (timeline < 0f)
            {
                return;
            }

            timeline += Time.deltaTime / seconds;
            if (timeline >= 1f)
            {
                timeline = -1f;
            }
        }

        // ------------------------------------------------------------------ placement

        private Vector3 Idle(float time, float seed, float motion)
        {
            // slow, independent breathing of each hand (a few millimetres)
            return new Vector3(
                (Mathf.PerlinNoise(time * 0.23f, seed) - 0.5f) * 0.008f,
                Mathf.Sin(time * 0.9f + seed) * 0.0035f + (Mathf.PerlinNoise(seed, time * 0.19f) - 0.5f) * 0.006f,
                0f) * motion;
        }

        private void Place(Transform t, Vector3 pos, Vector3 euler, float ease, float aspectK)
        {
            pos.x *= aspectK;
            pos += _inertia + new Vector3(0f, -0.26f * (1f - ease) - 0.24f * Smooth(_lower), 0f);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(euler + new Vector3(_sway.x - 16f * (1f - ease) - 20f * Smooth(_lower), _sway.y, -_sway.y * 0.5f));
        }

        private float GrabOut()
        {
            if (_grab < 0f)
            {
                return 0f;
            }

            // 0–0.3 reach towards the piece, 0.3–0.8 close and pull back holding it, then settle
            return _grab < 0.3f ? Smooth(_grab / 0.3f) : 1f - Smooth(Mathf.Clamp01((_grab - 0.3f) / 0.5f));
        }

        private void PoseRightBare(float ease, float aspectK, float time, float motion)
        {
            bool grabbing = _grab >= 0f && (!_grabLeft || _grabBoth);
            float reach = _prepare * 0.45f + _contextBlend * 0.35f;
            Vector3 offset = Vector3.zero;
            if (grabbing)
            {
                float w = GrabOut();
                reach = Mathf.Max(reach, w);
                Vector3 toward = Vector3.ClampMagnitude(new Vector3(_grabDir.x, _grabDir.y, 0f), 0.6f) * 0.14f;
                offset = toward * w + new Vector3(_grabBoth ? 0.03f * w : 0f, 0f, 0.06f * w);
            }

            float press = _press >= 0f ? Mathf.Sin(_press * Mathf.PI) : 0f;
            float push = _recycle >= 0f ? Mathf.Sin(_recycle * Mathf.PI) : 0f;
            Vector3 pos = Vector3.Lerp(RightIdlePosition, RightReachPosition, reach) + offset + Idle(time, 1.3f, motion)
                          + new Vector3(0f, 0.04f * push, 0.05f * press + 0.09f * push);
            Place(_right, pos, Vector3.Lerp(RightIdleEuler, RightReachEuler, Mathf.Max(reach, push * 0.6f)), ease, aspectK);
            CurrentAction = _lower > 0.6f ? HandAction.Lowered
                : grabbing ? HandAction.Grab
                : _recycle >= 0f ? HandAction.Recycle
                : _contextBlend > 0.5f ? (_context == EvaHandRig.Pose.Handle ? HandAction.Handle : HandAction.Point)
                : _prepare > 0.5f ? HandAction.Prepare : HandAction.Idle;
        }

        private void PoseRightTool(float ease, float aspectK, float time, float motion)
        {
            Vector3 hum = _work > 0f ? Random.insideUnitSphere * 0.0010f * _work : Vector3.zero;
            Vector3 pos = RestPosition + Idle(time, 1.3f, motion) * 0.6f + hum + new Vector3(0f, 0.004f * _kick + 0.008f * Recoil, -0.04f * _work - 0.012f * _kick - 0.055f * Recoil);
            Place(_right, pos, RestEuler + new Vector3(-2.5f * _work - 3f * _kick - 6f * Recoil, 0f, 0f), ease, aspectK);
            CurrentAction = HandAction.None;
        }

        private void PoseLeft(float ease, float aspectK, float time, float motion, bool bare)
        {
            if (_rigL == null)
            {
                return;
            }

            float scanW = 0f;
            if (_scan >= 0f)
            {
                // 0–0.25 lift and turn, hold while the pulse runs, 0.75–1 back down
                scanW = _scan < 0.25f ? Smooth(_scan / 0.25f) : _scan > 0.75f ? 1f - Smooth((_scan - 0.75f) / 0.25f) : 1f;
            }

            bool grabbing = _grab >= 0f && (_grabLeft || _grabBoth);
            float reach = bare ? _prepare * 0.25f : 0f;
            Vector3 offset = Vector3.zero;
            if (grabbing)
            {
                float w = GrabOut();
                reach = Mathf.Max(reach, w);
                Vector3 toward = Vector3.ClampMagnitude(new Vector3(_grabDir.x, _grabDir.y, 0f), 0.6f) * 0.14f;
                offset = toward * w + new Vector3(_grabBoth ? -0.03f * w : 0f, 0f, 0.06f * w);
            }

            float push = _recycle >= 0f ? Mathf.Sin(_recycle * Mathf.PI) : 0f;
            Vector3 basePos = Vector3.Lerp(LeftIdlePosition, LeftReachPosition, reach) + offset + Idle(time, 7.9f, motion)
                              + new Vector3(0f, 0.04f * push, 0.09f * push);
            if (!bare)
            {
                basePos += new Vector3(-0.012f, -0.012f, 0f); // with a tool in the right hand the left one rests a bit lower
            }

            Vector3 baseEuler = Vector3.Lerp(LeftIdleEuler, LeftReachEuler, Mathf.Max(reach, push * 0.6f));
            if (!bare && TwoHanded)
            {
                // M13: two-handed tools: the left glove holds the foregrip and follows the tool's recoil
                Vector3 hum = _work > 0f ? Random.insideUnitSphere * 0.0010f * _work : Vector3.zero;
                basePos = LeftSupportPosition + Idle(time, 1.3f, motion) * 0.6f + hum + new Vector3(0f, 0.004f * _kick + 0.008f * Recoil, -0.04f * _work - 0.012f * _kick - 0.055f * Recoil);
                baseEuler = LeftSupportEuler + new Vector3(-2.5f * _work - 3f * _kick - 6f * Recoil, 0f, 0f);
            }

            Place(_left, basePos, baseEuler, ease, aspectK);
            float letterW = _letter < 0f ? 0f : _letter < 0.1f ? Smooth(_letter / 0.1f) : _letter > 0.88f ? 1f - Smooth((_letter - 0.88f) / 0.12f) : 1f;
            bool letterLift = letterW > scanW;
            scanW = Mathf.Max(scanW, letterW);
            float pdaW = _projector != null ? 0f : Smooth(_pda);
            bool pdaLift = pdaW > scanW;
            scanW = Mathf.Max(scanW, pdaW);
            if (scanW > 0f)
            {
                // lift the wrist to the eyes and turn the screen towards them (the PDA holds it a little lower and nearer
                // the middle, where the holographic panel is projected from)
                Vector3 lifted = pdaLift ? LeftScanPosition + PdaLiftOffset : LeftScanPosition;
                lifted.x *= aspectK;
                _left.localPosition = Vector3.Lerp(_left.localPosition, lifted, scanW);
                Quaternion baseRot = _left.localRotation;
                Vector3 n = baseRot * WristScreenNormal;
                Vector3 toEye = (-lifted).normalized;
                Quaternion facing = Quaternion.FromToRotation(n, toEye) * baseRot;
                _left.localRotation = Quaternion.Slerp(baseRot, facing, scanW);
            }

            float armW = _projector != null ? Smooth(_pda) : 0f;
            if (armW > 0f)
            {
                // the PDA: the forearm with the projector lies across the view, the hologram hangs above it
                _left.localPosition = Vector3.Lerp(_left.localPosition, PdaArmPosition + Idle(time, 7.9f, motion) * 0.35f, armW);
                _left.localRotation = Quaternion.Slerp(_left.localRotation, PdaArmRotation, armW);
            }

            LeftAction = _lower > 0.6f ? HandAction.Lowered : armW > 0.5f || (pdaLift && scanW > 0.5f) ? HandAction.Pda
                : scanW > 0.5f ? (letterLift ? HandAction.Letter : HandAction.Scan) : grabbing ? HandAction.Grab
                : _recycle >= 0f ? HandAction.Recycle : !bare && TwoHanded ? HandAction.Support : HandAction.Idle;
        }

        // ------------------------------------------------------------------ fingers, sleeves, glow

        private void ApplyFingersAndSleeves(bool bare, float dt)
        {
            float sharp = 1f - Mathf.Exp(-dt * 16f);
            float t = Time.time;
            float motion = GameSettings.HandMotionScale;
            if (_rigR != null && _right.gameObject.activeSelf)
            {
                if (bare)
                {
                    ApplyBareFingers(_rigR, !_grabLeft || _grabBoth, _contextBlend, _context, _prepare, sharp, t, 0.4f, motion);
                }
                else
                {
                    var grip = _shown == ToolKind.Cutter ? EvaHandRig.Pose.CutterGrip : EvaHandRig.Pose.MagnetGrip;
                    _rigR.Apply(EvaHandRig.Pose.Open, grip, 1f - (1f - _raise) * (1f - _raise), 14f * _work, 0f, sharp);
                }

                _rigR.AimSleeve(_head.TransformPoint(ShoulderRight) - _rigR.Root.position);
            }

            if (_rigL != null && _left.gameObject.activeSelf)
            {
                if (_scan >= 0f || _letter >= 0f || _pda > 0f)
                {
                    // the wrist is the point: the glove relaxed and a little closed; the robo hand, bent by its own shape, a little opened
                    _rigL.Apply(EvaHandRig.Pose.Relaxed, _rigL.IsRobo ? EvaHandRig.Pose.Open : EvaHandRig.Pose.Fist, _rigL.IsRobo ? 0.4f : 0.18f, 0f, 0f, sharp);
                }
                else if (!bare && TwoHanded)
                {
                    _rigL.Apply(EvaHandRig.Pose.Open, EvaHandRig.Pose.MagnetGrip, 1f - (1f - _raise) * (1f - _raise), 10f * _work, 0f, sharp); // M13: foregrip
                }
                else
                {
                    ApplyBareFingers(_rigL, _grabLeft || _grabBoth, 0f, EvaHandRig.Pose.Relaxed, bare ? _prepare * 0.5f : 0f, sharp, t, 2.1f, motion);
                }

                Vector3 toShoulder = (_head.TransformPoint(ShoulderLeft) - _rigL.Root.position).normalized;
                _rigL.AimSleeve(_projector != null && _pda > 0f
                    ? Vector3.Slerp(toShoulder, -_rigL.Root.forward, Smooth(_pda)) // under the hologram the forearm runs straight on from the hand
                    : toShoulder);
            }

            // glow: tool emitters brighten while working; the gloves' indicators pulse gently
            float glow = 3.2f * _kit.Glow * (1f + 1.4f * _work + 0.15f * Mathf.Sin(t * 3f));
            if (_kit.Stage > 0)
            {
                glow = Mathf.Min(glow, ToolTierKit.MaxToolGlow);
            }

            if (_renderer.enabled)
            {
                _block.Clear();
                _block.SetColor(EmissionColorId, new Color(glow, glow, glow, 1f));
                _renderer.SetPropertyBlock(_block);
                _kit.Animate(glow, _work, Time.deltaTime);
            }

            float handGlow = 2.4f + 0.4f * Mathf.Sin(t * 1.7f) + (_scan >= 0f ? 1.2f : 0f) + 1.6f * _pda; // M16: the projector lights up
            _block.Clear();
            _block.SetColor(EmissionColorId, new Color(handGlow, handGlow, handGlow, 1f));
            if (_rigR != null && _rigR.Renderer != null)
            {
                _rigR.Renderer.SetPropertyBlock(_block);
            }

            if (_rigL != null && _rigL.Renderer != null)
            {
                _rigL.Renderer.SetPropertyBlock(_block);
            }

            if (_projector != null)
            {
                float lamps = _letter >= 0f ? (LetterBlink(_letter * LetterSignalSeconds) ? 7f : 0.3f)
                    : _host.LetterWaiting ? 1.2f + 1.2f * Mathf.Sin(Time.unscaledTime * 3f) : 0.8f + 1.2f * _pda;
                _projector.Animate(1.2f + 2.4f * _pda + (_letter >= 0f ? 1.5f : 0f), lamps, _pda > 0f);
            }
        }

        /// <summary>On or off now; starts with on. Under three flashes a second.</summary>
        private static bool LetterBlink(float seconds) => Mathf.Repeat(seconds * LetterBlinksPerSecond, 1f) < 0.6f;

        private void ApplyBareFingers(EvaHandRig rig, bool grabs, float contextBlend, EvaHandRig.Pose context, float prepare, float sharp, float t, float seed, float motion)
        {
            if (_grab >= 0f && grabs)
            {
                // reach (open) → close on the piece (hold) → keep holding → release (open) → relaxed
                if (_grab < 0.22f)
                {
                    rig.Apply(EvaHandRig.Pose.Relaxed, EvaHandRig.Pose.Reach, Smooth(_grab / 0.22f), 0f, 0f, sharp);
                }
                else if (_grab < 0.65f)
                {
                    rig.Apply(EvaHandRig.Pose.Reach, _grabBoth ? EvaHandRig.Pose.Handle : EvaHandRig.Pose.Hold, Smooth(Mathf.Clamp01((_grab - 0.22f) / 0.12f)), 0f, 0f, sharp);
                }
                else
                {
                    rig.Apply(EvaHandRig.Pose.Open, EvaHandRig.Pose.Relaxed, Smooth((_grab - 0.65f) / 0.35f), 0f, 0f, sharp);
                }

                return;
            }

            if (_recycle >= 0f)
            {
                rig.Apply(EvaHandRig.Pose.Relaxed, EvaHandRig.Pose.Open, Mathf.Sin(_recycle * Mathf.PI), 0f, 0f, sharp);
                return;
            }

            if (contextBlend > 0.001f)
            {
                rig.Apply(EvaHandRig.Pose.Relaxed, context, contextBlend, 0f, 0f, sharp);
                return;
            }

            // idle: the relaxed pose plus a soft, slowly breathing curl (a glove at rest is never splayed)
            // V2.3: the constant extra curl was 12° (plus ±5° breathing): with the relaxed pose it read as hooked fingers
            float breathe = (Mathf.PerlinNoise(t * 0.35f, seed) - 0.5f) * 4f * motion;
            rig.Apply(EvaHandRig.Pose.Relaxed, EvaHandRig.Pose.Reach, prepare, 0f, IdleExtraCurl * (1f - prepare) + breathe, sharp);
        }

        // ------------------------------------------------------------------ wrist computer

        private void UpdateWrist(float dt)
        {
            if (_wristCanvas == null || _host == null)
            {
                return;
            }

            bool visible = _left.gameObject.activeInHierarchy;
            if (_wristCanvas.enabled != visible)
            {
                _wristCanvas.enabled = visible;
            }

            if (_wristLetter != null)
            {
                // the signal blinks; afterwards an unread letter shows itself for a second every five
                bool envelope = _letter >= 0f ? LetterBlink(_letter * LetterSignalSeconds) : _host.LetterWaiting && Mathf.Repeat(Time.unscaledTime, 5f) < 1f;
                if (_wristLetter.activeSelf != envelope)
                {
                    _wristLetterText.text = UiText.WristLetter; // the language may have changed since
                    _wristLetter.SetActive(envelope);
                }
            }

            if (!visible || (_wristRefresh -= dt) > 0f && _scan < 0f)
            {
                return;
            }

            _wristRefresh = 0.2f;
            if (!_host.Wrist(out string l1, out string l2, out string l3, out float bar))
            {
                return;
            }

            SetWristLine(_wristLine1, l1, 42);
            SetWristLine(_wristLine2, l2, 40);
            SetWristLine(_wristLine3, l3, 34);
            _wristBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(bar), 1f);
            WristText = _wristLine1.text + " | " + l2 + " | " + _wristLine3.text;
        }

        /// <summary>One line on the tiny screen: a long word («ПЕРЕЗАРЯДКА 12 С») shrinks to the screen width instead of running off it.</summary>
        private static void SetWristLine(Text t, string text, int maxSize)
        {
            if (t.text == text)
            {
                return;
            }

            t.text = text;
            t.fontSize = maxSize;
            float width = t.preferredWidth;
            if (width > WristLineWidth)
            {
                t.fontSize = Mathf.Max(20, Mathf.FloorToInt(maxSize * WristLineWidth / width));
            }
        }

        private const float WristLineWidth = 320f;

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
