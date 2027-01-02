using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2 REALISTIC autoplayer (prompt 19.3), QA mode only:
    /// <c>-sc-qa &lt;dir&gt; -sc-v2-autoplay &lt;dir&gt; [-sc-v2-minutes 90] [-sc-v2-speed 1] [-sc-v2-strategy Normal] [-sc-v2-full]</c>.
    /// It plays through the game's own input only: the scripted input source feeds movement, mouse look, boost, the left mouse
    /// button, E, B and the tool keys exactly as a player would. It walks to the airlock, flies, aims, clicks, flies back and
    /// unloads at the furnace with E (the real interaction, never a direct call), walks to the terminal, opens the shop with E,
    /// buys with the same call the shop's Buy button makes, and closes it with Esc. No teleport, no free credits, no direct
    /// unload, no forced ending. Speed 1 is the realistic run; any other speed is an ACCELERATED run and is labelled so in the
    /// output. Purchases follow the economy model's plan for the chosen strategy (V2EconomySim.Wanted).
    /// </summary>
    public sealed class V2AutoPlay : MonoBehaviour
    {
        private static string _dir;
        private static float _minutes = 90f;
        private static float _speed = 1f;
        private static bool _full;
        private static V2SimStrategy _strategy = V2SimStrategy.Normal;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-autoplay");
            if (_dir == null || !V2QaMode.TryEnter("V2AutoPlay"))
            {
                _dir = null;
                return;
            }

            float.TryParse(V2QaMode.Value("-sc-v2-minutes") ?? "90", NumberStyles.Float, CultureInfo.InvariantCulture, out _minutes);
            float.TryParse(V2QaMode.Value("-sc-v2-speed") ?? "1", NumberStyles.Float, CultureInfo.InvariantCulture, out _speed);
            _speed = Mathf.Clamp(_speed, 1f, 20f);
            _full = V2QaMode.Has("-sc-v2-full");
            if (Enum.TryParse(V2QaMode.Value("-sc-v2-strategy") ?? "Normal", out V2SimStrategy s))
            {
                _strategy = s;
            }

            Directory.CreateDirectory(_dir);
            var go = new GameObject("V2AutoPlay");
            DontDestroyOnLoad(go);
            go.AddComponent<V2AutoPlay>();
        }

        private enum Phase
        {
            Start,
            ToAirlock,
            Work,
            ToFurnace,
            Unload,
            ToShop,
            Shop,
            ToMap,
            Refill,
            Done,
        }

        private V2Root _root;
        private ScriptedInputSource _input;
        private int _stucks;
        private readonly Dictionary<int, float> _skip = new Dictionary<int, float>();
        private float _debugTimer;
        private Phase _phase = Phase.Start;
        private float _phaseTime;
        private int _target = -1;
        private float _targetTime;
        private float _flightTime;
        private float _stuckTimer;
        private Vector3 _lastPos;
        private float _unstickLeft;
        private Vector3 _unstickDir;
        private float _actionCooldown;
        private readonly StringBuilder _trace = new StringBuilder("game_min,real_min,phase,credits,cleared,backpack,tool,manual,automated,purchases,fps,x,y,z,skips\n");
        private readonly StringBuilder _events = new StringBuilder();
        private float _traceTimer;
        private float _realStart;
        private int _frames;
        private float _fpsAcc;
        private readonly Dictionary<string, double> _firsts = new Dictionary<string, double>();
        private double _firstPurchase = -1;
        private bool _wantShop;
        private int _shopFailures;
        private int _skips;

        // geometry of the ship (world): the hall, the corridor, the airlock and the point in front of it
        private static readonly Vector3 AirlockInside = new Vector3(0f, 1.6f, -6.5f); // eye height: the body just clears the corridor floor
        private static readonly Vector3 AirlockOutside = new Vector3(0f, 1.6f, -13f);
        private static readonly Vector3 Approach = new Vector3(3f, 1.8f, -22f);

        private void Start()
        {
            _realStart = Time.realtimeSinceStartup;
        }

        private double GameMin => _root.Game.PlaySeconds / 60.0;

        private void Log(string e)
        {
            _events.AppendLine(GameMin.ToString("0.00", CultureInfo.InvariantCulture) + " " + e);
        }

        private void Update()
        {
            if (_root == null)
            {
                _root = V2Root.Active;
                if (_root == null)
                {
                    return;
                }

                _input = new ScriptedInputSource();
                _root.Input.SetSource(_input);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 120;
                Time.timeScale = _speed;
                Log("start strategy=" + _strategy + " speed=" + _speed + (Mathf.Approximately(_speed, 1f) ? " (realistic x1)" : " (ACCELERATED)"));
                return;
            }

            if (Time.timeScale != _speed && !_root.IsModalOpen)
            {
                Time.timeScale = _speed;
            }

            _frames++;
            _fpsAcc += Time.unscaledDeltaTime;
            if (Time.unscaledDeltaTime > 0.2f && _spikes < 200)
            {
                _spikes++;
                var hp = _root.Player.Head.position;
                Log(string.Format(CultureInfo.InvariantCulture, "SPIKE frame_ms={0:0} root_ms={1:0.0} field_ms={2:0.0} bot_ms={3:0.0} phase={4} pos=({5:0.0},{6:0.0},{7:0.0}) vel={8:0.0} target={9} pulls={10} near={11} inAir={12}",
                    Time.unscaledDeltaTime * 1000f, V2Root.LastUpdateMs, _root.FieldView.LastCpuMs, _botMs, _phase, hp.x, hp.y, hp.z, _root.Player.Velocity.magnitude,
                    _target, _root.PullCount, _root.FieldView.ActiveNearCount, _root.PlayerInAir));
            }

            _botWatch.Restart();
            float dt = Time.deltaTime;
            _phaseTime += dt;
            _actionCooldown -= dt;
            Trace(dt);
            if (Finished())
            {
                return;
            }

            var held = default(PlayerInputFrame);
            switch (_phase)
            {
                case Phase.Start:
                    if (!_root.TitleOpen)
                    {
                        SetPhase(Phase.ToAirlock);
                    }

                    break;
                case Phase.ToAirlock:
                    held = TickToAirlock(dt);
                    break;
                case Phase.Work:
                    held = TickWork(dt);
                    break;
                case Phase.ToFurnace:
                    held = TickToFurnace(dt);
                    break;
                case Phase.Unload:
                    held = TickUnload();
                    break;
                case Phase.ToShop:
                    held = TickToShop(dt);
                    break;
                case Phase.ToMap:
                    held = TickToMap();
                    break;
                case Phase.Shop:
                    held = TickShop();
                    break;
                case Phase.Refill:
                    held = TickRefill();
                    break;
            }

            _input.Held = held;
            _botMs = _botWatch.Elapsed.TotalMilliseconds;
        }

        private int _spikes;
        private double _botMs;
        private readonly System.Diagnostics.Stopwatch _botWatch = new System.Diagnostics.Stopwatch();

        private void SetPhase(Phase p)
        {
            _phase = p;
            _phaseTime = 0f;
            _target = -1;
        }

        // ------------------------------------------------------------------ steering (mouse look + WASD, like a player)

        /// <summary>Turns the view towards a point (limited turn speed) and returns the angle still to go, degrees.</summary>
        private float LookAt(ref PlayerInputFrame f, Vector3 point, float maxDegPerSec = 300f)
        {
            var head = _root.Player.Head;
            var to = point - head.position;
            if (to.sqrMagnitude < 1e-4f)
            {
                return 0f;
            }

            float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float wantPitch = -Mathf.Asin(Mathf.Clamp(to.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            var look = _root.Player.Look;
            float dyaw = Mathf.DeltaAngle(look.Yaw, wantYaw);
            float dpitch = wantPitch - look.Pitch;
            float step = maxDegPerSec * Mathf.Max(Time.deltaTime, 1e-3f);
            dyaw = Mathf.Clamp(dyaw, -step, step);
            dpitch = Mathf.Clamp(dpitch, -step, step);
            float sens = Mathf.Max(1e-4f, _root.Player.LookSensitivity);
            f.LookDelta = new Vector2(dyaw / sens, (GameSettings.InvertY ? dpitch : -dpitch) / sens);
            return Vector3.Angle(head.forward, to);
        }

        /// <summary>Flies (or walks) towards a point; true on arrival. Routes around the hull; unsticks itself when blocked.</summary>
        private bool FlyTo(ref PlayerInputFrame f, Vector3 point, float arrive, bool allowBoost = true)
        {
            var head = _root.Player.Head.position;
            var goal = Detour(head, point);
            float dist = Vector3.Distance(head, goal);
            float finalDist = Vector3.Distance(head, point);
            if (finalDist <= arrive)
            {
                return true;
            }

            float angle = LookAt(ref f, goal);
            if (_unstickLeft > 0f)
            {
                _unstickLeft -= Time.deltaTime;
                f.Move = new Vector2(_unstickDir.x, -0.5f);
                f.Vertical = _unstickDir.y;
                return false;
            }

            var vel = _root.Player.Velocity;
            float speed = vel.magnitude;
            float brake = speed * speed / (2f * 5f) + 0.5f; // the V1 flight model brakes at 5 m/s²
            bool walking = _root.Player.Mode == PlayerMoveMode.Walking;
            if (angle < 35f || walking)
            {
                f.Move = new Vector2(0f, dist > brake || walking ? 1f : 0f);
                f.Boost = allowBoost && dist > 14f && angle < 15f && !walking;
            }

            // walls and the hull: a body that does not move while pushing is stuck
            if ((head - _lastPos).sqrMagnitude < 0.0004f && f.Move.y > 0f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer > 1.0f)
                {
                    // pressed against the hull or a module: back off sideways and up/down for a moment, like a player would
                    _stuckTimer = 0f;
                    _unstickLeft = 1.0f;
                    _unstickDir = new Vector3(UnityEngine.Random.value < 0.5f ? -1f : 1f, head.y >= V2Space.FieldOrigin.y ? 1f : -1f, 0f);
                    _stucks++;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            _lastPos = head;
            return false;
        }

        /// <summary>A waypoint beside the hull when the straight line from <paramref name="from"/> to <paramref name="to"/> would cross it.</summary>
        private Vector3 Detour(Vector3 from, Vector3 to)
        {
            var c = V2Space.FieldOrigin;
            float r = _root.Field.Config.HullRadiusM + 2f;
            var u = to - from;
            float len2 = u.sqrMagnitude;
            if (len2 < 1e-4f)
            {
                return to;
            }

            float t = Mathf.Clamp01(Vector3.Dot(c - from, u) / len2);
            var closest = from + u * t;
            float fromDist = (from - c).magnitude;
            // the line crosses the ship when it passes nearer to the centre than both ends do; an end close to the hull is no exception:
            // a target right behind the stern used to pull the player from the airlock back into the corridor, for hours
            float clear = Mathf.Min(r, Mathf.Min(fromDist, (to - c).magnitude) - 2f);
            if (t <= 0f || t >= 1f || (closest - c).magnitude >= clear || InsideShip(from) || InsideShip(to))
            {
                return to; // clear, or the way leads through the airlock (a straight line is meant)
            }

            if (fromDist < r)
            {
                return c + (from - c).normalized * (r + 6f); // beside the hull: away from it first, then around
            }

            var away = closest - c;
            if (away.sqrMagnitude < 1e-3f)
            {
                away = Vector3.up;
            }

            return c + away.normalized * (r + 6f);
        }

        // ------------------------------------------------------------------ phases

        private PlayerInputFrame TickToAirlock(float dt)
        {
            var f = default(PlayerInputFrame);
            if (!_root.PlayerInAir && (_root.Player.Head.position - AirlockOutside).sqrMagnitude < 16f)
            {
                SetPhase(Phase.Work);
                return f;
            }

            var head = _root.Player.Head.position;
            var goal = head.z > AirlockInside.z + 1f ? new Vector3(0f, head.y, AirlockInside.z) : AirlockOutside;
            FlyTo(ref f, goal, 1.2f, false);
            if (_phaseTime > 90f)
            {
                Log("stuck on the way out at " + head);
                _phaseTime = 0f;
            }

            return f;
        }

        private int Room => _root.PickupRoom;

        private bool ShouldReturn()
        {
            var head = _root.Player.Head.position;
            float back = Vector3.Distance(head, _root.Furnace.IntakePoint) / (6f * 2.2f * (float)_root.Game.Stats[V2Stat.JetpackSpeedK]);
            if (_root.Oxygen.Current < back * 1.6f + 14f)
            {
                return true;
            }

            bool graviton = _root.Owns(V2Tool.Graviton) && _root.GravitonCount < _root.GravitonCapacity;
            return Room <= 0 && !graviton;
        }

        private V2Tool ChooseTool(out V2SizeClass min, out V2SizeClass max)
        {
            min = V2SizeClass.Small;
            if (_root.Owns(V2Tool.Relay) && _root.CooldownLeft(V2Tool.Relay) <= 0f)
            {
                max = _root.MaxSizeOf(V2Tool.Relay); // past every hold: use it whenever it is ready
                return V2Tool.Relay;
            }

            if (_root.Owns(V2Tool.Graviton) && _root.GravitonCount < _root.GravitonCapacity)
            {
                max = _root.MaxSizeOf(V2Tool.Graviton);
                return V2Tool.Graviton;
            }

            if (_root.Owns(V2Tool.Gravity) && Room >= 1)
            {
                max = _root.MaxSizeOf(V2Tool.Gravity);
                return V2Tool.Gravity;
            }

            if (_root.Owns(V2Tool.Phase) && Room >= 3)
            {
                max = _root.MaxSizeOf(V2Tool.Phase);
                return V2Tool.Phase;
            }

            if (_root.Owns(V2Tool.Net) && Room >= 3)
            {
                max = _root.MaxSizeOf(V2Tool.Net);
                return V2Tool.Net;
            }

            max = _root.MaxSizeOf(V2Tool.Hands);
            return V2Tool.Hands;
        }

        private int NearestOf(V2SizeClass min, V2SizeClass max, float radius)
        {
            // near first: one search over the whole field looks at far chunks before the near ones and took half a second
            for (float r = 25f; r < radius; r *= 2f)
            {
                int near = NearestWithin(min, max, r);
                if (near >= 0)
                {
                    return near;
                }
            }

            return NearestWithin(min, max, radius);
        }

        private int NearestWithin(V2SizeClass min, V2SizeClass max, float radius)
        {
            var head = _root.Player.Head.position;
            V2Space.ToField(head, out float fx, out float fy, out float fz);
            var l = _root.Game.Ledger;
            float now = Time.time;
            return _root.Field.Nearest(fx, fy, fz, radius, id => l.StateOf(id) == V2PieceState.InWorld && l.SizeOf(id) >= min && l.SizeOf(id) <= max
                && (!_skip.TryGetValue(id, out float until) || until < now), min, max);
        }

        private PlayerInputFrame TickWork(float dt)
        {
            var f = default(PlayerInputFrame);
            if (LeaveShipFirst(ref f))
            {
                _flightTime += dt; // a target that keeps leading back into the ship is given up too
                return f;
            }

            if (ShouldReturn())
            {
                SetPhase(Phase.ToFurnace);
                return f;
            }

            HandleEquipment(ref f);
            var tool = ChooseTool(out var min, out var max);
            if (_root.SelectedTool != tool)
            {
                _input.Press(new PlayerInputFrame { ToolSlotPressed = (int)tool + 1 });
                return f;
            }

            // could not take it in 10 s at the target (hidden behind others, an awkward spot) or could not reach it in 60 s: try another.
            // Only the time spent at the target counts towards the 10 s: once the near field is cleared, every target is a long flight away.
            if (_target >= 0 && (_targetTime > 10f || _flightTime > 60f) && _root.IsVisible(_target))
            {
                if (_flightTime > 60f)
                {
                    _skips++;
                    Log("skip target=" + _target + " (not reached in 60 s, dist=" + Vector3.Distance(_root.Player.Head.position, _root.PositionOf(_target)).ToString("0", CultureInfo.InvariantCulture) + " m)");
                }

                _skip[_target] = Time.time + 90f;
                _target = -1;
            }

            if (_target < 0 || !_root.IsVisible(_target))
            {
                _target = NearestOf(min, max, 400f);
                _targetTime = 0f;
                _flightTime = 0f;
                if (_target < 0)
                {
                    _foundNothing++;
                    SetPhase(Phase.ToFurnace); // nothing this tool can take: unload, shop, try the next tool
                    return f;
                }
            }

            _foundNothing = 0;
            var tp = _root.PositionOf(_target);
            float range;
            switch (tool)
            {
                case V2Tool.Net: range = (float)_root.Game.Stats[V2Stat.NetRangeM] * 0.6f; break;
                case V2Tool.Gravity: range = (float)_root.Game.Stats[V2Stat.GravityRadiusM]; break;
                case V2Tool.Graviton: range = (float)_root.Game.Stats[V2Stat.GravitonRadiusM]; break;
                case V2Tool.Phase: range = (float)_root.Game.Stats[V2Stat.PhaseRangeM] * 0.6f; break;
                case V2Tool.Relay: range = (float)_root.Game.Stats[V2Stat.RelayRangeM] * 0.7f; break;
                default: range = (float)_root.Game.Stats[V2Stat.HandReachM] * 0.7f; break;
            }

            range += _root.RadiusOf(_target);
            if (!FlyTo(ref f, tp, range))
            {
                _flightTime += dt;
                if (tool == V2Tool.Gravity || tool == V2Tool.Graviton)
                {
                    f.PrimaryHeld = true; // sweeping while flying
                }

                return f;
            }

            _targetTime += dt;
            float angle = LookAt(ref f, tp, 400f);
            _debugTimer -= dt;
            if (_debugTimer <= 0f)
            {
                _debugTimer = 30f;
                Log("work tool=" + tool + " target=" + _target + " dist=" + Vector3.Distance(_root.Player.Head.position, tp).ToString("0.0", CultureInfo.InvariantCulture)
                    + " aim=" + _root.AimPiece + " angle=" + angle.ToString("0", CultureInfo.InvariantCulture) + " stucks=" + _stucks);
            }

            // any takeable object under the crosshair is taken, like a player would (not only the planned one)
            int aimed = _root.AimPiece;
            bool aimedOk = aimed >= 0 && _root.Game.Ledger.SizeOf(aimed) <= max && _root.Game.Ledger.SizeOf(aimed) >= min;
            switch (tool)
            {
                case V2Tool.Hands:
                    if (aimedOk && _root.AimDistance <= _root.HandReach(aimed) && _actionCooldown <= 0f)
                    {
                        _input.Press(new PlayerInputFrame { PrimaryPressed = true });
                        _actionCooldown = 0.25f;
                    }

                    break;
                case V2Tool.Net:
                case V2Tool.Phase:
                case V2Tool.Relay:
                    if (angle < 4f && _root.ToolCooldown <= 0f && _actionCooldown <= 0f)
                    {
                        _input.Press(new PlayerInputFrame { PrimaryPressed = true });
                        _actionCooldown = 0.5f;
                    }

                    break;
                case V2Tool.Gravity:
                case V2Tool.Graviton:
                    f.PrimaryHeld = true;
                    f.Move = new Vector2(0f, 0.35f); // keep sweeping forward slowly
                    break;
            }

            return f;
        }

        /// <summary>The first container is towed (E at it), anchored later for the drones.</summary>
        private void HandleEquipment(ref PlayerInputFrame f)
        {
            var head = _root.Player.Head.position;
            float fromShip = Vector3.Distance(head, V2Space.FieldOrigin);
            var tow = _root.TowedContainer;
            bool haveDrones = _root.Game.Stats[V2Stat.CollectorCount] > 0;
            if (tow != null && haveDrones && fromShip > 45f && _actionCooldown <= 0f
                && _root.AimInteractable is V2ContainerInteractable ci && ci.Index == tow.Index)
            {
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                _actionCooldown = 1f;
                Log("container anchored (E)");
            }
        }

        /// <summary>
        /// In the hall (air) or in the airless airlock corridor. The field surrounds the ship, so z alone does not tell inside from outside:
        /// the space beside, above and behind the hull has z greater than the airlock's too.
        /// </summary>
        private bool InsideShip(Vector3 head) =>
            _root.PlayerInAir || (head.z > AirlockInside.z - 1f && head.z < V2WorldBuilder.HallMidZ
                                  && Mathf.Abs(head.x) < 3f && Mathf.Abs(head.y - AirlockInside.y) < 3f);

        /// <summary>Inside the ship (after a respawn or the shop) every way out goes through the corridor and the airlock.</summary>
        private bool LeaveShipFirst(ref PlayerInputFrame f)
        {
            var head = _root.Player.Head.position;
            if (!InsideShip(head))
            {
                return false;
            }

            var goal = head.z > AirlockInside.z + 1f ? new Vector3(0f, head.y, AirlockInside.z) : AirlockOutside;
            FlyTo(ref f, goal, 1.2f, false);
            return true;
        }

        /// <summary>Into the airlock until the suit's oxygen is full again (the furnace is outside, the air is inside).</summary>
        private PlayerInputFrame TickRefill()
        {
            var f = default(PlayerInputFrame);
            if (!_root.PlayerInAir)
            {
                var head = _root.Player.Head.position;
                FlyTo(ref f, !InsideShip(head) ? ((head - AirlockOutside).sqrMagnitude > 9f ? AirlockOutside : AirlockInside) : new Vector3(0f, 1.6f, 1.5f), 1.0f, (head - AirlockOutside).sqrMagnitude > 64f);
                return f;
            }

            if (_root.Oxygen.Fraction >= 0.98 || _phaseTime > 30f)
            {
                SetPhase(_wantShop ? Phase.ToShop : Phase.ToAirlock);
            }

            return f;
        }

        private PlayerInputFrame TickToFurnace(float dt)
        {
            var f = default(PlayerInputFrame);
            if (LeaveShipFirst(ref f))
            {
                return f;
            }

            var intake = _root.Furnace.IntakePoint;
            var stand = intake + new Vector3(0f, 0f, -3.5f);
            if (FlyTo(ref f, stand, 2.0f))
            {
                SetPhase(Phase.Unload);
            }

            if (_phaseTime > 120f)
            {
                Log("slow return to the furnace (" + _phaseTime.ToString("0") + " s)");
                _phaseTime = 0f;
            }

            return f;
        }

        private PlayerInputFrame TickUnload()
        {
            var f = default(PlayerInputFrame);
            LookAt(ref f, _root.Furnace.IntakePoint);
            // the first container waits parked at the furnace: take it on the tow line (E at it) before work
            if (_root.CarriedTotal == 0 && !_root.HasSomethingForTheFurnace())
            {
                if (TryTowParked(ref f))
                {
                    return f;
                }

                var wanted = V2EconomySim.Wanted(_root.Game, _strategy);
                _wantShop = wanted != null && _root.Game.Catalog.NextPriceCents(wanted, _root.Game.Shop) <= _root.Game.Wallet.CreditsCents;
                if (_wantShop)
                {
                    SetPhase(Phase.ToShop);
                }
                else if (V2SectorTravel.NextFor(_root.Game, _foundNothing >= 3) >= 0)
                {
                    SetPhase(Phase.ToMap);
                }
                else if (_root.Oxygen.Fraction < 0.75)
                {
                    SetPhase(Phase.Refill);
                }
                else
                {
                    SetPhase(Phase.Work);
                }

                return f;
            }

            if (_root.FurnaceTargeted && _actionCooldown <= 0f)
            {
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                _actionCooldown = 0.4f;
            }
            else if (!_root.FurnaceTargeted && _phaseTime > 3f)
            {
                // too far or the line of sight is blocked: move closer
                FlyTo(ref f, _root.Furnace.IntakePoint + new Vector3(0f, 0f, -2.2f), 0.8f, false);
            }

            if (_phaseTime > 20f)
            {
                Log("furnace not reachable for 20 s: retry");
                SetPhase(Phase.ToFurnace);
            }

            return f;
        }

        private bool TryTowParked(ref PlayerInputFrame f)
        {
            if (_root.TowedContainer != null || _root.Containers.Owned == 0)
            {
                return false;
            }

            V2StorageContainer parked = null;
            foreach (var c in _root.Containers.Items)
            {
                if (c.Mode == V2ContainerMode.Parked)
                {
                    parked = c;
                    break;
                }
            }

            if (parked == null || _phaseTime > 25f)
            {
                return false;
            }

            var cp = V2ContainerView.Instance != null ? V2ContainerView.Instance.WorldPositionOf(parked.Index) : V2Space.ToWorld(parked.X, parked.Y, parked.Z);
            if (!FlyTo(ref f, cp, 4f, false))
            {
                return true;
            }

            LookAt(ref f, cp);
            if (_root.AimInteractable is V2ContainerInteractable ci && ci.Index == parked.Index && _actionCooldown <= 0f)
            {
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                _actionCooldown = 1f;
                Log("container " + parked.Index + " towed (E)");
            }

            return true;
        }

        private Transform _terminal;

        private PlayerInputFrame TickToShop(float dt)
        {
            var f = default(PlayerInputFrame);
            if (_terminal == null)
            {
                var t = FindAnyObjectByType<V2ShopTerminal>();
                _terminal = t != null ? t.transform : null;
            }

            if (_terminal == null)
            {
                SetPhase(Phase.Work);
                return f;
            }

            var head = _root.Player.Head.position;
            if (!InsideShip(head))
            {
                // outside: the point in front of the airlock first, then straight in
                if ((head - AirlockOutside).sqrMagnitude > 9f)
                {
                    FlyTo(ref f, AirlockOutside, 2.5f);
                }
                else
                {
                    FlyTo(ref f, AirlockInside, 1f, false);
                }

                return f;
            }

            // stand 1.8 m from the terminal towards the middle of the hall (whatever way the model faces)
            var hallMid = new Vector3(0f, _terminal.position.y, V2WorldBuilder.HallMidZ);
            var toMid = hallMid - _terminal.position;
            toMid.y = 0f;
            var stand = _terminal.position + (toMid.sqrMagnitude > 0.01f ? toMid.normalized : Vector3.forward) * 1.8f;
            stand.y = head.y;
            _debugTimer -= dt;
            if (_debugTimer <= 0f)
            {
                _debugTimer = 5f;
                Log(string.Format(CultureInfo.InvariantCulture, "to shop: head=({0:0.0},{1:0.0},{2:0.0}) stand=({3:0.0},{4:0.0},{5:0.0}) terminal=({6:0.0},{7:0.0},{8:0.0}) mode={9} inAir={10} aim={11}",
                    head.x, head.y, head.z, stand.x, stand.y, stand.z, _terminal.position.x, _terminal.position.y, _terminal.position.z, _root.Player.Mode, _root.PlayerInAir,
                    _root.AimInteractable != null ? _root.AimInteractable.GetType().Name : "-"));
            }
            if (head.z < 0.5f)
            {
                FlyTo(ref f, new Vector3(0f, head.y, 2f), 1f, false); // along the corridor into the hall
                return f;
            }

            if (FlyTo(ref f, stand, 1.6f, false))
            {
                LookAt(ref f, _terminal.position);
                if (_root.AimInteractable is V2ShopTerminal && _actionCooldown <= 0f)
                {
                    _input.Press(new PlayerInputFrame { InteractPressed = true });
                    _actionCooldown = 1f;
                    SetPhase(Phase.Shop);
                }
            }

            if (_phaseTime > 90f)
            {
                _shopFailures++;
                Log("could not reach the terminal (" + _shopFailures + ")");
                SetPhase(Phase.ToAirlock);
            }

            return f;
        }

        private int _foundNothing;
        private Transform _map;

        /// <summary>To the course screen beside the airlock, E, and the "Fly there" button (the button calls exactly TryFlyTo).</summary>
        private PlayerInputFrame TickToMap()
        {
            var f = default(PlayerInputFrame);
            if (_root.Flying)
            {
                return f;
            }

            int to = V2SectorTravel.NextFor(_root.Game, _foundNothing >= 3);
            if (_root.MapOpen)
            {
                if (to < 0 || !_root.TryFlyTo(to))
                {
                    _input.Press(new PlayerInputFrame { PausePressed = true }); // Esc closes the map
                    SetPhase(Phase.ToAirlock);
                    return f;
                }

                Log("flies to sector " + to + " cleared=" + Cleared().ToString("0.00", CultureInfo.InvariantCulture) + "%");
                _foundNothing = 0;
                _skip.Clear();
                return f;
            }

            if (_map == null)
            {
                var m = FindAnyObjectByType<V2CourseScreen>();
                _map = m != null ? m.transform : null;
            }

            if (to < 0 || _map == null || _phaseTime > 90f)
            {
                if (to >= 0)
                {
                    Log("could not reach the course screen");
                }

                SetPhase(Phase.ToAirlock); // there already, or not reachable
                return f;
            }

            var head = _root.Player.Head.position;
            if (!InsideShip(head))
            {
                bool far = (head - AirlockOutside).sqrMagnitude > 9f;
                FlyTo(ref f, far ? AirlockOutside : AirlockInside, far ? 2.5f : 1f, far);
                return f;
            }

            var stand = new Vector3(_map.position.x * 0.8f, head.y, _map.position.z + 2f);
            if (head.z < 1.2f && Mathf.Abs(head.x) < 1.4f)
            {
                FlyTo(ref f, new Vector3(0f, head.y, 2.2f), 0.6f, false); // out of the corridor first
                return f;
            }

            if (FlyTo(ref f, stand, 0.9f, false))
            {
                LookAt(ref f, _map.position);
                if (_root.AimInteractable is V2CourseScreen && _actionCooldown <= 0f)
                {
                    _input.Press(new PlayerInputFrame { InteractPressed = true });
                    _actionCooldown = 1f;
                }
            }

            return f;
        }

        private PlayerInputFrame TickShop()
        {
            var f = default(PlayerInputFrame);
            if (!_root.ShopOpen)
            {
                if (_phaseTime > 3f)
                {
                    SetPhase(Phase.ToAirlock);
                }

                return f;
            }

            if (_root.Game.Endgame.State == V2EndState.Ready)
            {
                Log("RETURN HOME pressed at the terminal");
                _root.TryLaunchHome(); // the terminal's RETURN HOME button calls exactly this
                return f;
            }

            // buy what the plan wants while it is affordable (the shop's Buy button calls the same V2Root.TryBuy)
            for (int guard = 0; guard < 20; guard++)
            {
                var it = V2EconomySim.Wanted(_root.Game, _strategy);
                if (it == null || _root.Game.Catalog.NextPriceCents(it, _root.Game.Shop) > _root.Game.Wallet.CreditsCents)
                {
                    break;
                }

                int level = _root.Game.Shop.LevelOf(it.Id) + 1;
                if (!_root.TryBuy(it.Id))
                {
                    break;
                }

                if (_firstPurchase < 0)
                {
                    _firstPurchase = GameMin;
                }

                if (!_firsts.ContainsKey(it.Id))
                {
                    _firsts[it.Id] = GameMin;
                }

                Log("bought " + it.Id + " L" + level + " cleared=" + Cleared().ToString("0.00", CultureInfo.InvariantCulture) + "%");
            }

            _input.Press(new PlayerInputFrame { PausePressed = true }); // Esc closes the terminal
            SetPhase(Phase.ToAirlock);
            return f;
        }

        // ------------------------------------------------------------------ telemetry and the end

        private double Cleared() => 100.0 * _root.Game.Ledger.BurnedOriginals / _root.Game.Ledger.OriginalCount;

        private void Trace(float dt)
        {
            _traceTimer -= Time.unscaledDeltaTime;
            if (_traceTimer > 0f)
            {
                return;
            }

            _traceTimer = 10f;
            var g = _root.Game;
            float fps = _fpsAcc > 0f ? _frames / _fpsAcc : 0f;
            _frames = 0;
            _fpsAcc = 0f;
            var at = _root.Player.Head.position - V2Space.FieldOrigin; // from the ship's centre: shows which sides were worked
            if (g.ManualOriginalsBurned != _lastManual)
            {
                _lastManual = g.ManualOriginalsBurned;
                _lastManualMin = GameMin;
            }
            else if (GameMin - _lastManualMin > 10.0)
            {
                _lastManualMin = GameMin;
                Log("STALL: nothing burned by hand for 10 min, phase=" + _phase + " target=" + _target + " tool=" + _root.SelectedTool);
            }

            _trace.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1:0.00},{2},{3},{4:0.000},{5},{6},{7},{8},{9},{10:0.0},{11:0.0},{12:0.0},{13:0.0},{14}\n",
                GameMin, (Time.realtimeSinceStartup - _realStart) / 60f, _phase, g.Wallet.WholeCredits, Cleared(), _root.BackpackCount, _root.SelectedTool,
                g.ManualOriginalsBurned, g.AutomatedOriginalsBurned, g.Shop.TotalPurchases, fps, at.x, at.y, at.z, _skips));
            // not on the main thread: a busy hard disk held these writes for up to 4 s and froze the game
            string trace = _trace.ToString(), events = _events.ToString(), dir = _dir;
            if (_writing == null || _writing.IsCompleted)
            {
                _writing = System.Threading.Tasks.Task.Run(() =>
                {
                    File.WriteAllText(Path.Combine(dir, "trace.csv"), trace);
                    File.WriteAllText(Path.Combine(dir, "events.txt"), events);
                });
            }
        }

        private System.Threading.Tasks.Task _writing;
        private int _lastManual = -1;
        private double _lastManualMin;

        private void FinishWriting()
        {
            try
            {
                _writing?.Wait(30000);
            }
            catch (AggregateException e)
            {
                Debug.LogWarning("[V2AutoPlay] trace not written: " + e.InnerException);
            }
        }

        private bool Finished()
        {
            var g = _root.Game;
            bool timeUp = !_full && GameMin >= _minutes;
            bool ended = g.Endgame.State == V2EndState.Ready || _root.ResultOpen || _root.CutsceneRunning;
            if (!timeUp && !ended && _phase != Phase.Done)
            {
                return false;
            }

            if (_phase == Phase.Done)
            {
                return true;
            }

            if (g.Endgame.State == V2EndState.Ready && !_root.CutsceneRunning && !_root.ResultOpen)
            {
                // the real way home: walk to the terminal and press its RETURN HOME button (TickShop)
                if (_phase != Phase.ToShop && _phase != Phase.Shop)
                {
                    Log("ready to launch: cleared=" + Cleared().ToString("0.000", CultureInfo.InvariantCulture) + "% tank=" + g.Tank.Fraction.ToString("0.000", CultureInfo.InvariantCulture));
                    SetPhase(Phase.ToShop);
                }

                return false;
            }

            if (_root.CutsceneRunning)
            {
                return true;
            }

            _phase = Phase.Done;
            var sb = new StringBuilder();
            sb.AppendLine("mode=" + (Mathf.Approximately(_speed, 1f) ? "realistic_x1" : "ACCELERATED_x" + _speed.ToString("0.#", CultureInfo.InvariantCulture)));
            sb.AppendLine("strategy=" + _strategy);
            sb.AppendLine("game_minutes=" + GameMin.ToString("0.00", CultureInfo.InvariantCulture));
            sb.AppendLine("real_minutes=" + ((Time.realtimeSinceStartup - _realStart) / 60f).ToString("0.00", CultureInfo.InvariantCulture));
            sb.AppendLine("cleared_pct=" + Cleared().ToString("0.000", CultureInfo.InvariantCulture));
            sb.AppendLine("finished=" + (_root.ResultOpen || g.Endgame.State == V2EndState.Result));
            sb.AppendLine("first_purchase_min=" + _firstPurchase.ToString("0.00", CultureInfo.InvariantCulture));
            foreach (var kv in _firsts)
            {
                sb.AppendLine("first_" + kv.Key + "_min=" + kv.Value.ToString("0.00", CultureInfo.InvariantCulture));
            }

            sb.AppendLine("credits_earned=" + V2Units.CentsToCredits(g.Wallet.TotalEarnedCents) + " spent=" + V2Units.CentsToCredits(g.Wallet.TotalSpentCents));
            sb.AppendLine("manual=" + g.ManualOriginalsBurned + " automated=" + g.AutomatedOriginalsBurned);
            for (int h = 0; h < V2Game.HourBuckets; h++)
            {
                int n = g.ManualByHour[h] + g.AutomatedByHour[h];
                if (n > 0)
                {
                    sb.AppendLine("hour_" + (h + 1) + " manual=" + g.ManualByHour[h] + " automated=" + g.AutomatedByHour[h] + " share=" + (g.AutomatedByHour[h] / (double)n).ToString("0.000", CultureInfo.InvariantCulture));
                }
            }

            var idle = _root.Fleet.IdleShare();
            sb.AppendLine("drone_idle=" + idle.ToString("0.000", CultureInfo.InvariantCulture));
            sb.AppendLine("tank_full=" + g.Tank.IsFull + " overflow_credits=" + V2Units.CentsToCredits(g.OverflowCreditsCents));
            sb.AppendLine("no_cheats=true (input only: no teleport, no granted credits, no direct unload, the ending through the terminal)");
            FinishWriting();
            File.WriteAllText(Path.Combine(_dir, "result.txt"), sb.ToString());
            File.WriteAllText(Path.Combine(_dir, "trace.csv"), _trace.ToString());
            File.WriteAllText(Path.Combine(_dir, "events.txt"), _events.ToString());
            Time.timeScale = 1f;
            Application.Quit(0);
            return true;
        }
    }
}
