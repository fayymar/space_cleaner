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
            Done,
        }

        private V2Root _root;
        private ScriptedInputSource _input;
        private Phase _phase = Phase.Start;
        private float _phaseTime;
        private int _target = -1;
        private float _targetTime;
        private float _stuckTimer;
        private Vector3 _lastPos;
        private float _unstickLeft;
        private Vector3 _unstickDir;
        private float _actionCooldown;
        private readonly StringBuilder _trace = new StringBuilder("game_min,real_min,phase,credits,cleared,backpack,tool,manual,automated,purchases,fps\n");
        private readonly StringBuilder _events = new StringBuilder();
        private float _traceTimer;
        private float _realStart;
        private int _frames;
        private float _fpsAcc;
        private readonly Dictionary<string, double> _firsts = new Dictionary<string, double>();
        private double _firstPurchase = -1;
        private bool _wantShop;
        private int _shopFailures;

        // geometry of the ship (world): the hall, the corridor, the airlock and the point in front of it
        private static readonly Vector3 AirlockInside = new Vector3(0f, 1.0f, -6.5f);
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
                case Phase.Shop:
                    held = TickShop();
                    break;
            }

            _input.Held = held;
        }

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
                if (_stuckTimer > 1.5f)
                {
                    _stuckTimer = 0f;
                    _unstickLeft = 0.8f;
                    _unstickDir = new Vector3(UnityEngine.Random.value < 0.5f ? -1f : 1f, UnityEngine.Random.value < 0.5f ? -1f : 1f, 0f);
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
            if ((closest - c).sqrMagnitude >= r * r || t <= 0f || t >= 1f || (from - c).sqrMagnitude < r * r || (to - c).sqrMagnitude < r * r)
            {
                return to; // clear, or one end is at the ship itself (airlock, hall: a direct approach is meant)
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

            bool gravity = _root.Owns(V2Tool.Gravity) && _root.GravityCount < _root.GravityCapacity;
            bool grabber = _root.Owns(V2Tool.Grabber) && _root.GrabberCount < _root.GrabberCapacity;
            return Room <= 0 && !gravity && !grabber;
        }

        private V2Tool ChooseTool(out V2SizeClass min, out V2SizeClass max, out bool metal)
        {
            min = V2SizeClass.Small;
            metal = false;
            if (_root.Owns(V2Tool.Grabber) && _root.GrabberCount < _root.GrabberCapacity && NearestOf(V2SizeClass.Large, _root.MaxSizeOf(V2Tool.Grabber), false, 50f) >= 0)
            {
                min = V2SizeClass.Large;
                max = _root.MaxSizeOf(V2Tool.Grabber);
                return V2Tool.Grabber;
            }

            if (_root.Owns(V2Tool.Gravity) && _root.GravityCount < _root.GravityCapacity)
            {
                max = _root.MaxSizeOf(V2Tool.Gravity);
                return V2Tool.Gravity;
            }

            if (_root.Owns(V2Tool.Net) && Room >= 3)
            {
                max = _root.MaxSizeOf(V2Tool.Net);
                return V2Tool.Net;
            }

            if (_root.Owns(V2Tool.Magnet) && Room >= 2 && NearestOf(V2SizeClass.Small, _root.MaxSizeOf(V2Tool.Magnet), true, 25f) >= 0)
            {
                max = _root.MaxSizeOf(V2Tool.Magnet);
                metal = true;
                return V2Tool.Magnet;
            }

            max = _root.MaxSizeOf(V2Tool.Hands);
            return V2Tool.Hands;
        }

        private int NearestOf(V2SizeClass min, V2SizeClass max, bool metal, float radius)
        {
            var head = _root.Player.Head.position;
            V2Space.ToField(head, out float fx, out float fy, out float fz);
            var l = _root.Game.Ledger;
            return _root.Field.Nearest(fx, fy, fz, radius, id => l.StateOf(id) == V2PieceState.InWorld && l.SizeOf(id) >= min && l.SizeOf(id) <= max && (!metal || l.IsMetal(id)), min, max);
        }

        private PlayerInputFrame TickWork(float dt)
        {
            var f = default(PlayerInputFrame);
            if (ShouldReturn())
            {
                SetPhase(Phase.ToFurnace);
                return f;
            }

            HandleEquipment(ref f);
            var tool = ChooseTool(out var min, out var max, out bool metal);
            if (_root.SelectedTool != tool)
            {
                _input.Press(new PlayerInputFrame { ToolSlotPressed = (int)tool + 1 });
                return f;
            }

            if (_target < 0 || !_root.IsVisible(_target) || _targetTime > 25f)
            {
                _target = NearestOf(min, max, metal, 400f);
                _targetTime = 0f;
                if (_target < 0)
                {
                    SetPhase(Phase.ToFurnace); // nothing this tool can take: unload, shop, try the next tool
                    return f;
                }
            }

            _targetTime += dt;
            var tp = _root.PositionOf(_target);
            float range;
            switch (tool)
            {
                case V2Tool.Magnet: range = (float)_root.Game.Stats[V2Stat.MagnetRangeM] * 0.55f; break;
                case V2Tool.Net: range = (float)_root.Game.Stats[V2Stat.NetRangeM] * 0.6f; break;
                case V2Tool.Gravity: range = (float)_root.Game.Stats[V2Stat.GravityRadiusM]; break;
                case V2Tool.Grabber: range = (float)_root.Game.Stats[V2Stat.GrabberRangeM] * 0.6f; break;
                default: range = (float)_root.Game.Stats[V2Stat.HandReachM] * 0.7f; break;
            }

            range += _root.RadiusOf(_target);
            if (!FlyTo(ref f, tp, range))
            {
                if (tool == V2Tool.Gravity)
                {
                    f.PrimaryHeld = true; // sweeping while flying
                }

                return f;
            }

            float angle = LookAt(ref f, tp, 400f);
            switch (tool)
            {
                case V2Tool.Hands:
                    if (angle < 3f && _root.AimPiece == _target && _actionCooldown <= 0f)
                    {
                        _input.Press(new PlayerInputFrame { PrimaryPressed = true });
                        _actionCooldown = 0.25f;
                    }

                    break;
                case V2Tool.Magnet:
                    f.PrimaryHeld = angle < 10f;
                    break;
                case V2Tool.Net:
                    if (angle < 4f && _root.ToolCooldown <= 0f && _actionCooldown <= 0f)
                    {
                        _input.Press(new PlayerInputFrame { PrimaryPressed = true });
                        _actionCooldown = 0.5f;
                    }

                    break;
                case V2Tool.Gravity:
                    f.PrimaryHeld = true;
                    f.Move = new Vector2(0f, 0.35f); // keep sweeping forward slowly
                    break;
                case V2Tool.Grabber:
                    if (_root.GrabTarget < 0 && angle < 3f && _root.AimPiece == _target && _actionCooldown <= 0f)
                    {
                        _input.Press(new PlayerInputFrame { PrimaryPressed = true });
                        _actionCooldown = 1f;
                    }

                    break;
            }

            return f;
        }

        /// <summary>Buoys go out with B where the bot works; the first container is towed (E at it), anchored later for the drones.</summary>
        private void HandleEquipment(ref PlayerInputFrame f)
        {
            var head = _root.Player.Head.position;
            float fromShip = Vector3.Distance(head, V2Space.FieldOrigin);
            if (_root.Buoys.Owned > 0 && _root.Buoys.Unplaced > 0 && fromShip > 40f && _actionCooldown <= 0f)
            {
                _input.Press(new PlayerInputFrame { DeployPressed = true });
                _actionCooldown = 1f;
                Log("buoy placed (B)");
            }

            var tow = _root.TowedContainer;
            bool haveTransport = _root.Game.Stats[V2Stat.TransporterCount] > 0;
            if (tow != null && haveTransport && fromShip > 45f && _actionCooldown <= 0f
                && _root.AimInteractable is V2ContainerInteractable ci && ci.Index == tow.Index)
            {
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                _actionCooldown = 1f;
                Log("container anchored (E)");
            }
        }

        private PlayerInputFrame TickToFurnace(float dt)
        {
            var f = default(PlayerInputFrame);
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
                SetPhase(_wantShop ? Phase.ToShop : Phase.ToAirlock);
                if (!_wantShop)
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
            if (!_root.PlayerInAir && head.z < AirlockInside.z - 0.5f)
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

            var stand = _terminal.position + _terminal.forward * 1.8f;
            stand.y = head.y;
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
            _trace.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1:0.00},{2},{3},{4:0.000},{5},{6},{7},{8},{9},{10:0.0}\n",
                GameMin, (Time.realtimeSinceStartup - _realStart) / 60f, _phase, g.Wallet.WholeCredits, Cleared(), _root.BackpackCount, _root.SelectedTool,
                g.ManualOriginalsBurned, g.AutomatedOriginalsBurned, g.Shop.TotalPurchases, fps));
            File.WriteAllText(Path.Combine(_dir, "trace.csv"), _trace.ToString());
            File.WriteAllText(Path.Combine(_dir, "events.txt"), _events.ToString());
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
            sb.AppendLine("drone_idle collector/transporter/heavy=" + string.Join("/", Array.ConvertAll(idle, v => v.ToString("0.000", CultureInfo.InvariantCulture))));
            sb.AppendLine("tank_full=" + g.Tank.IsFull + " overflow_credits=" + V2Units.CentsToCredits(g.OverflowCreditsCents));
            sb.AppendLine("no_cheats=true (input only: no teleport, no granted credits, no direct unload, the ending through the terminal)");
            File.WriteAllText(Path.Combine(_dir, "result.txt"), sb.ToString());
            File.WriteAllText(Path.Combine(_dir, "trace.csv"), _trace.ToString());
            File.WriteAllText(Path.Combine(_dir, "events.txt"), _events.ToString());
            Time.timeScale = 1f;
            Application.Quit(0);
            return true;
        }
    }
}
