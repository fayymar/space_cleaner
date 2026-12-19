using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>A12: states of the capsule's side pressure hatch.</summary>
    public enum HatchState
    {
        Closed = 0,
        Opening = 1,
        Open = 2,
        Closing = 3,
    }

    /// <summary>
    /// A12: pure state machine of the side hatch (no Unity objects, tested in EditMode). Timing: a short unlock,
    /// then the leaf swings; closing ends with the lock. The hatch never closes onto the player: a blocked close
    /// reverses into opening. After the player has passed through the doorway it closes by itself after a delay.
    /// </summary>
    public sealed class HatchStateMachine
    {
        public const float OpenSeconds = 1.25f;
        public const float CloseSeconds = 1.1f;
        public const float AutoCloseDelay = 1.6f;
        public const float IdleCloseDelay = 10f;

        public HatchState State { get; private set; } = HatchState.Closed;

        /// <summary>0 = closed, 1 = fully open (the leaf angle follows an eased curve of this).</summary>
        public float Openness { get; private set; }

        /// <summary>Seconds until the automatic close (negative = none scheduled).</summary>
        public float AutoCloseIn { get; private set; } = -1f;

        /// <summary>Raised when the leaf starts to move (motor sound) and when it locks (lock sound).</summary>
        public event System.Action Started, Locked;

        /// <summary>E pressed (or the panel used): open / close / reverse. Returns false if refused (blocked close).</summary>
        public bool Toggle(bool blocked)
        {
            switch (State)
            {
                case HatchState.Closed:
                case HatchState.Closing:
                    State = HatchState.Opening;
                    AutoCloseIn = -1f;
                    Started?.Invoke();
                    return true;
                default:
                    if (blocked)
                    {
                        return false;
                    }

                    State = HatchState.Closing;
                    AutoCloseIn = -1f;
                    Started?.Invoke();
                    return true;
            }
        }

        /// <summary>The player went through the doorway: close after a short delay.</summary>
        public void PlayerPassed()
        {
            if (State == HatchState.Open || State == HatchState.Opening)
            {
                AutoCloseIn = AutoCloseDelay;
            }
        }

        /// <summary>Opened but nobody came through and the player is away: close eventually.</summary>
        public void ScheduleIdleClose()
        {
            if (State == HatchState.Open && AutoCloseIn < 0f)
            {
                AutoCloseIn = IdleCloseDelay;
            }
        }

        public void Tick(float dt, bool blocked)
        {
            if (dt <= 0f)
            {
                return;
            }

            switch (State)
            {
                case HatchState.Opening:
                    Openness = Mathf.MoveTowards(Openness, 1f, dt / OpenSeconds);
                    if (Openness >= 1f)
                    {
                        State = HatchState.Open;
                    }

                    break;
                case HatchState.Closing:
                    if (blocked)
                    {
                        State = HatchState.Opening; // safety: never close onto the player
                        Started?.Invoke();
                        break;
                    }

                    Openness = Mathf.MoveTowards(Openness, 0f, dt / CloseSeconds);
                    if (Openness <= 0f)
                    {
                        State = HatchState.Closed;
                        Locked?.Invoke();
                    }

                    break;
            }

            if (AutoCloseIn >= 0f && State == HatchState.Open)
            {
                if (blocked)
                {
                    AutoCloseIn = Mathf.Max(AutoCloseIn, 0.5f); // wait until the doorway is clear
                    return;
                }

                AutoCloseIn -= dt;
                if (AutoCloseIn <= 0f)
                {
                    AutoCloseIn = -1f;
                    State = HatchState.Closing;
                    Started?.Invoke();
                }
            }
        }

        /// <summary>Leaf angle progress (0..1) with the unlock pause at the start and soft ends.</summary>
        public static float SwingCurve(float openness)
        {
            float t = Mathf.Clamp01((openness - 0.16f) / 0.84f); // the first 16 % is the unlock (bolts retract)
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>
    /// A12: the capsule's side pressure hatch (approved: the entrance moves from the back to the right side and
    /// gets a real door). Swing-out plug door hinged on its forward edge; E opens/closes it from outside and inside
    /// (aim at the leaf, the doorway or either control panel). Closed: a solid collider fills the opening.
    /// Open: the leaf (and its collider) stands outside, clear of the doorway. Auto-closes after the player has
    /// passed; never closes onto the player. Status lenses: cyan = ready, orange = moving, red = locked (autopilot).
    /// The oxygen zone, the docking and the autopilot are unchanged; no pressure / air-loss mechanics.
    /// <see cref="Install"/> builds it (and converts the walls of scenes generated before A12) idempotently.
    /// </summary>
    public sealed class CapsuleHatch : MonoBehaviour, IInteractable
    {
        public const string ObjectName = "SideHatch";

        // ---- geometry, capsule local space (metres). Doorway in the right wall (+x).
        public const float DoorZMin = -1.0f, DoorZMax = 0.1f;
        public const float DoorYMin = -1.2f, DoorYMax = 0.85f;
        public static float DoorZCenter => (DoorZMin + DoorZMax) * 0.5f;

        /// <summary>Hinge axis (vertical) at the forward edge, just outside the hull.</summary>
        // Values below come from the Asset Factory build of Capsule_Exterior / Capsule_HatchDoor (a3_vessels.py,
        // render_hatch.py): tunnel x 1.425 … 2.08, frame face x 2.22, door slab x 2.005 … 2.19.
        public static Vector3 HingeLocal = new Vector3(2.33f, -0.175f, 0.14f);

        /// <summary>Opening angle about +Y (negative = the leaf swings out, then forward; clear of the hull up to −180°).</summary>
        public static float OpenAngle = -105f;

        /// <summary>Closed leaf collider (the door slab), relative to the hinge.</summary>
        public static Vector3 LeafCenterFromHinge = new Vector3(-0.2325f, 0f, -0.5675f);
        public static Vector3 LeafSize = new Vector3(0.185f, 2.13f, 1.225f);

        /// <summary>Status lenses (capsule local): outer panel, inner panel, strip above the door outside / inside.</summary>
        public static Vector3[] LensPositions =
        {
            new Vector3(2.305f, 0.285f, -1.28f),
            new Vector3(1.367f, 0.31f, -1.26f),
            new Vector3(2.226f, 1.065f, -0.45f),
            new Vector3(1.464f, 0.975f, -0.45f),
        };

        public static Vector3[] LensNormals = { Vector3.right, Vector3.left, Vector3.right, Vector3.left };
        public static Vector2[] LensSizes = { new Vector2(0.04f, 0.04f), new Vector2(0.04f, 0.04f), new Vector2(0.62f, 0.035f), new Vector2(0.6f, 0.035f) };

        /// <summary>Control panels (aim + E): outer and inner, capsule local centres.</summary>
        public static Vector3 OuterPanel = new Vector3(2.2f, 0.11f, -1.28f);
        public static Vector3 InnerPanel = new Vector3(1.42f, 0.15f, -1.26f);

        /// <summary>Outer face of the Asset Factory door frame (capsule local x).</summary>
        public const float DefaultFrameOuterX = 2.22f;

        /// <summary>Outer face of the door frame (capsule local x): the docking plane. Follows the active hull.</summary>
        public static float FrameOuterX { get; private set; } = DefaultFrameOuterX;

        private static readonly Vector3 DefaultHinge = HingeLocal;
        private static readonly Vector3[] DefaultLenses = (Vector3[])LensPositions.Clone();
        private static readonly Vector3 DefaultOuterPanel = OuterPanel;

        /// <summary>
        /// Full pass D: the hatch follows the hull it is cut through. A ready-made hull fitted around the cabin declares
        /// its docking face (outer face of the side-hatch portal) and its flat side next to the door; the hinge, the
        /// outer lenses and panel, the door jambs and the docking pose move with it. 0 = the Asset Factory hull.
        /// </summary>
        public static void ConfigureHull(float dockFaceX, float hullSideX)
        {
            if (dockFaceX <= DefaultFrameOuterX - 0.5f)
            {
                FrameOuterX = DefaultFrameOuterX;
                HingeLocal = DefaultHinge;
                LensPositions = (Vector3[])DefaultLenses.Clone();
                OuterPanel = DefaultOuterPanel;
                return;
            }

            float side = hullSideX > 0f ? hullSideX : dockFaceX;
            FrameOuterX = dockFaceX;
            HingeLocal = new Vector3(dockFaceX + (DefaultHinge.x - DefaultFrameOuterX), DefaultHinge.y, DefaultHinge.z);
            LensPositions = (Vector3[])DefaultLenses.Clone();
            LensPositions[0] = new Vector3(side + 0.005f, DefaultLenses[0].y, DefaultLenses[0].z);   // beside the portal, on the hull
            LensPositions[2] = new Vector3(dockFaceX + 0.004f, DoorYMax + 0.027f, DoorZCenter);    // on the portal face above the door
            OuterPanel = new Vector3(side, DefaultOuterPanel.y, DefaultOuterPanel.z);
        }

        /// <summary>Configures the hatch for the capsule hull the art overlay supplies (or the Asset Factory one).</summary>
        public static void ConfigureForActiveHull()
        {
            var e = ArtDressing.ExternalEntry("capsule:exterior");
            ConfigureHull(e != null ? e.dockFaceX : 0f, e != null ? e.hullSideX : 0f);
        }

        public static readonly Color ReadyColor = new Color(0.22f, 0.87f, 0.92f);
        public static readonly Color MovingColor = new Color(0.96f, 0.47f, 0.13f);
        public static readonly Color LockedColor = new Color(0.91f, 0.3f, 0.3f);

        private readonly HatchStateMachine _fsm = new HatchStateMachine();
        private GameRoot _root;
        private Transform _capsule;
        private Transform _pivot;
        private BoxCollider _leafCollider;
        private readonly MeshRenderer[] _lenses = new MeshRenderer[4];
        private MaterialPropertyBlock _block;
        private int _lastSide; // -1 inside, +1 outside, 0 unknown
        private static readonly int TintId = Shader.PropertyToID("_TintColor");

        public HatchState State => _fsm.State;
        public float Openness => _fsm.Openness;
        public HatchStateMachine Machine => _fsm;

        /// <summary>True while the autopilot flies (the hatch stays locked).</summary>
        public bool IsLocked => _root != null && _root.IsTraveling;

        public BoxCollider LeafCollider => _leafCollider;

        // ------------------------------------------------------------------ install

        /// <summary>
        /// Builds the hatch on a capsule (no-op when present). Converts scenes generated before A12: the right wall is
        /// split around the doorway and the old back opening is closed; the colliders keep their names' prefixes.
        /// </summary>
        public static CapsuleHatch Install(CapsuleVessel vessel, GameRoot root)
        {
            if (vessel == null)
            {
                return null;
            }

            var c = vessel.transform;
            ConfigureForActiveHull(); // full pass D: hinge, lenses, jambs and docking face follow the hull
            var existing = c.Find(ObjectName);
            if (existing != null)
            {
                var h = existing.GetComponent<CapsuleHatch>();
                if (h != null)
                {
                    h._root = root;
                }

                return h;
            }

            ConvertWalls(c);
            var go = new GameObject(ObjectName);
            go.layer = vessel.gameObject.layer;
            go.transform.SetParent(c, false);
            var hatch = go.AddComponent<CapsuleHatch>();
            hatch._root = root;
            hatch._capsule = c;
            hatch.Build();
            return hatch;
        }

        /// <summary>Right wall with a doorway, back wall closed (idempotent; works on old and new scenes).</summary>
        public static void ConvertWalls(Transform capsule)
        {
            var shell = capsule.Find("Shell");
            if (shell == null)
            {
                return;
            }

            const float w = 1.6f, f = -1.2f, top = 1.4f, l = 3f, t = 0.2f;
            float x = w + t * 0.5f, outerL = (l + t) * 2f;
            var right = shell.Find("WallRight");
            // the left wall is never removed, so its material / visibility (hidden under the art) is the template
            var left = shell.Find("WallLeft");
            var template = left != null ? left.gameObject : null;
            if (right != null)
            {
                Object.DestroyImmediate(right.gameObject);
                float aftLen = DoorZMin - (-outerL * 0.5f), foreLen = outerL * 0.5f - DoorZMax;
                Wall(shell, template, "WallRightAft", new Vector3(x, (top + f) * 0.5f, -outerL * 0.5f + aftLen * 0.5f), new Vector3(t, top - f, aftLen));
                Wall(shell, template, "WallRightFore", new Vector3(x, (top + f) * 0.5f, DoorZMax + foreLen * 0.5f), new Vector3(t, top - f, foreLen));
                Wall(shell, template, "WallRightAboveDoor", new Vector3(x, (DoorYMax + top) * 0.5f, DoorZCenter), new Vector3(t, top - DoorYMax, DoorZMax - DoorZMin));
            }

            // the art tunnel runs out to the frame (x ≈ 2.2): jambs so nobody slips around the closed door
            float jx0 = w + t, jx1 = FrameOuterX, jcx = (jx0 + jx1) * 0.5f, jw = jx1 - jx0;
            Wall(shell, template, "DoorJambAft", new Vector3(jcx, (top + f) * 0.5f, DoorZMin - 0.2f), new Vector3(jw, top - f, 0.4f));
            Wall(shell, template, "DoorJambFore", new Vector3(jcx, (top + f) * 0.5f, DoorZMax + 0.2f), new Vector3(jw, top - f, 0.4f));
            Wall(shell, template, "DoorJambHead", new Vector3(jcx, (DoorYMax + top) * 0.5f, DoorZCenter), new Vector3(jw, top - DoorYMax, DoorZMax - DoorZMin));

            if (shell.Find("BackClosed") == null && shell.Find("BackLeft") != null)
            {
                // the old back hatch opening (|x| < 0.7, floor .. 0.8) becomes solid wall
                Wall(shell, template, "BackClosed", new Vector3(0f, (f + 0.8f) * 0.5f, -l - t * 0.5f), new Vector3(1.4f, 0.8f - f, t));
            }

            var exterior = capsule.Find("Exterior");
            var oldFrame = exterior != null ? exterior.Find("HatchFrame") : null;
            if (oldFrame != null)
            {
                Object.DestroyImmediate(oldFrame.gameObject);
            }
        }

        private static void Wall(Transform shell, GameObject template, string name, Vector3 pos, Vector3 size)
        {
            var have = shell.Find(name);
            if (have != null)
            {
                if (name.StartsWith("DoorJamb", System.StringComparison.Ordinal))
                {
                    // the jambs run out to the active hull's docking face (full pass D)
                    have.localPosition = pos;
                    have.localScale = size;
                }

                return;
            }

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = shell.gameObject.layer;
            go.transform.SetParent(shell, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            var tr = template != null ? template.GetComponent<MeshRenderer>() : null;
            if (tr != null)
            {
                r.sharedMaterial = tr.sharedMaterial;
                r.enabled = tr.enabled; // art-dressed capsules hide the prototype boxes
            }
            else
            {
                r.enabled = false; // never a default (pink in URP) box: collider only
            }

            if (ArtLibrary.Active != null && ArtDressing.IsDressed(shell.parent))
            {
                r.enabled = false;
            }
        }

        private void Build()
        {
            var art = ArtLibrary.Active;
            _pivot = new GameObject("HingePivot").transform;
            _pivot.gameObject.layer = gameObject.layer;
            _pivot.SetParent(transform, false);
            _pivot.localPosition = HingeLocal;

            var leaf = new GameObject("Leaf");
            leaf.layer = gameObject.layer;
            leaf.transform.SetParent(_pivot, false);
            var mesh = art != null ? art.MeshFor("capsule:hatch_door", 0) : null;
            if (mesh != null)
            {
                leaf.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = leaf.AddComponent<MeshRenderer>();
                r.sharedMaterials = art.MaterialsFor(mesh);
            }
            else
            {
                // prototype leaf (no art library): a dark slab with the leaf's size
                var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = "LeafPrototype";
                slab.layer = gameObject.layer;
                Object.DestroyImmediate(slab.GetComponent<Collider>());
                slab.transform.SetParent(leaf.transform, false);
                slab.transform.localPosition = LeafCenterFromHinge;
                slab.transform.localScale = LeafSize;
                slab.GetComponent<MeshRenderer>().sharedMaterial = RuntimeMaterials.Debris(6);
            }

            _leafCollider = leaf.AddComponent<BoxCollider>();
            _leafCollider.center = LeafCenterFromHinge;
            _leafCollider.size = LeafSize;

            // aim targets: the doorway itself and both control panels (triggers, so they never block)
            // the doorway trigger spans the cabin wall and the portal out to the docking face (0.6 m deep on the old hull)
            float dx0 = 1.45f, dx1 = Mathf.Max(2.05f, FrameOuterX - 0.17f);
            Trigger("Doorway", new Vector3((dx0 + dx1) * 0.5f, (DoorYMin + DoorYMax) * 0.5f, DoorZCenter), new Vector3(dx1 - dx0, DoorYMax - DoorYMin, DoorZMax - DoorZMin));
            Trigger("OuterPanel", OuterPanel, new Vector3(0.3f, 0.45f, 0.35f));
            Trigger("InnerPanel", InnerPanel, new Vector3(0.3f, 0.45f, 0.35f));

            _block = new MaterialPropertyBlock();
            var lensMat = art != null ? art.HatchLens : null;
            for (int i = 0; i < _lenses.Length; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "StatusLens" + i;
                q.layer = gameObject.layer;
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(transform, false);
                q.transform.localPosition = LensPositions[i] + LensNormals[i] * 0.004f;
                q.transform.localRotation = Quaternion.LookRotation(-LensNormals[i], Vector3.up); // the quad faces along -forward
                float k = lensMat != null ? 3f : 1f; // the glow sprite's bright core is about a third of the quad
                q.transform.localScale = new Vector3(LensSizes[i].x * (i < 2 ? k : 1.15f), LensSizes[i].y * k, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = lensMat != null ? lensMat : RuntimeMaterials.CreateUnlit("HatchLens", ReadyColor);
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                _lenses[i] = r;
            }

            _fsm.Started += () => _root?.PlaySound(SfxKind.HatchMotor);
            _fsm.Locked += () => _root?.PlaySound(SfxKind.HatchLock);
            ApplyPose();
            ApplyLenses();
        }

        private void Trigger(string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
        }

        // ------------------------------------------------------------------ interaction

        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !IsLocked;

        public string GetPrompt(GameRoot root)
        {
            switch (_fsm.State)
            {
                case HatchState.Closed:
                    return UiText.HatchOpenPrompt;
                case HatchState.Open:
                    return PlayerBlocksDoor() ? UiText.HatchBlockedPrompt : UiText.HatchClosePrompt;
                default:
                    return UiText.HatchMovingPrompt;
            }
        }

        public void Interact(GameRoot root)
        {
            if (!_fsm.Toggle(PlayerBlocksDoor()))
            {
                root?.PlaySound(SfxKind.Denied);
            }
        }

        /// <summary>Opens at once (tests, screenshots).</summary>
        public void ForceOpen()
        {
            while (_fsm.State != HatchState.Open)
            {
                if (_fsm.State == HatchState.Closed || _fsm.State == HatchState.Closing)
                {
                    _fsm.Toggle(false);
                }

                _fsm.Tick(0.25f, false);
            }

            ApplyPose();
            ApplyLenses();
        }

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            if (_capsule == null)
            {
                _capsule = transform.parent;
            }

            bool blocked = PlayerBlocksDoor();
            TrackPassage();
            _fsm.Tick(Time.deltaTime, blocked);
            ApplyPose();
            ApplyLenses();
        }

        /// <summary>Player body inside the doorway tunnel or the swing area of the leaf (capsule local).</summary>
        public bool PlayerBlocksDoor()
        {
            var p = PlayerLocal(out bool ok);
            return ok && IsInDoorZone(p);
        }

        public static bool IsInDoorZone(Vector3 local)
        {
            const float body = 0.4f;
            bool tunnel = local.x > 1.15f && local.x < FrameOuterX + 0.45f
                          && local.z > DoorZMin - body && local.z < DoorZMax + body
                          && local.y > DoorYMin - 1.2f && local.y < DoorYMax + 1.2f;
            Vector2 d = new Vector2(local.x - HingeLocal.x, local.z - HingeLocal.z);
            bool swing = local.x > 2.0f && d.magnitude < LeafSize.z + 0.25f + body && local.y > DoorYMin - 1.2f && local.y < DoorYMax + 1.2f;
            return tunnel || swing;
        }

        private Vector3 PlayerLocal(out bool ok)
        {
            ok = false;
            var player = _root != null ? _root.Player : null;
            if (player == null || _capsule == null)
            {
                return Vector3.zero;
            }

            ok = true;
            return _capsule.InverseTransformPoint(player.transform.position);
        }

        private void TrackPassage()
        {
            var p = PlayerLocal(out bool ok);
            if (!ok)
            {
                return;
            }

            // inside the cabin / clearly outside / in between (the doorway is the only way between the first two)
            int side = InsideCabin(p) && p.x < 1.3f ? -1
                : p.x > FrameOuterX + 0.5f || p.x < -1.9f || Mathf.Abs(p.z) > 3.5f || p.y > 1.8f || p.y < -1.7f ? 1 : 0;
            if (side == 0)
            {
                return;
            }

            if (_lastSide != 0 && side != _lastSide)
            {
                _fsm.PlayerPassed();
            }

            _lastSide = side;
            if (_fsm.State == HatchState.Open && !IsInDoorZone(p) && (p - new Vector3(1.7f, 0f, DoorZCenter)).magnitude > 4f)
            {
                _fsm.ScheduleIdleClose();
            }
        }

        private void ApplyPose()
        {
            if (_pivot != null)
            {
                _pivot.localRotation = Quaternion.Euler(0f, OpenAngle * HatchStateMachine.SwingCurve(_fsm.Openness), 0f);
            }
        }

        private void ApplyLenses()
        {
            if (_block == null)
            {
                return;
            }

            Color c;
            if (IsLocked)
            {
                c = LockedColor;
            }
            else if (_fsm.State == HatchState.Opening || _fsm.State == HatchState.Closing)
            {
                c = MovingColor * (0.75f + 0.25f * Mathf.Sin(Time.time * 14f));
            }
            else if (_fsm.State == HatchState.Open && PlayerBlocksDoor() && _fsm.AutoCloseIn >= 0f)
            {
                c = LockedColor; // the close is held back by the player in the doorway
            }
            else
            {
                c = ReadyColor;
            }

            _block.SetColor(TintId, c);
            _block.SetColor("_BaseColor", c);
            foreach (var r in _lenses)
            {
                if (r != null)
                {
                    r.SetPropertyBlock(_block);
                }
            }
        }

        /// <summary>A12 save compatibility: the old back-hatch cabin box relative to the capsule (for pose recovery).</summary>
        public static bool InsideCabin(Vector3 capsuleLocal) =>
            Mathf.Abs(capsuleLocal.x) < 1.6f && capsuleLocal.y > -1.25f && capsuleLocal.y < 1.45f && Mathf.Abs(capsuleLocal.z) < 3.05f;
    }
}
