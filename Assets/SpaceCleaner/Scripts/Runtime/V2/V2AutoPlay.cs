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
    /// QA autoplayer for V2 builds:
    /// <c>-sc-v2-autoplay &lt;dir&gt; [-sc-v2-minutes 90] [-sc-v2-speed 10] [-sc-v2-seed N] [-sc-v2-strategy greedy] [-sc-v2-full]</c>.
    /// A scripted player inside the REAL runtime (real tools, hand timings, instant furnace, oxygen, drones, buoys, towed container,
    /// shop and ledger). It flies at boost speed, picks the best credits-per-second piece nearby, works it with the hand, magnet,
    /// cutter or gravity collector, places and empties buoys, returns to unload before oxygen or space runs out, refills in the
    /// airlock and walks to the terminal to buy in the purchase order the economy model's player follows on the same seed and
    /// strategy. With <c>-sc-v2-full</c> it plays until both victory conditions hold, launches home and records the result.
    /// It never grants credits, fuel or progress: everything comes from real deliveries. It is an automated integration run,
    /// NOT a human playtest (no hesitation, perfect routes). Uses a temporary V2 profile, never the player's.
    /// </summary>
    public sealed class V2AutoPlay : MonoBehaviour
    {
        private enum Phase
        {
            Choose,
            Fly,
            Work,
            ToFurnace,
            Unload,
            ToShop,
            Refill,
            ToBuoy,
            Launch,
        }

        private const float FlySpeed = 11f; // between cruise (6) and boost (13.2) of the existing flight model

        private static string _dir;
        private static float _minutes = 70f;
        private static float _speed = 10f;
        private static string _strategy = "greedy";
        private static bool _full;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                bool hasValue = i + 1 < args.Length;
                if (args[i] == "-sc-v2-full")
                {
                    _full = true;
                }
                else if (!hasValue)
                {
                    continue;
                }
                else if (args[i] == "-sc-v2-autoplay")
                {
                    _dir = args[i + 1];
                }
                else if (args[i] == "-sc-v2-minutes")
                {
                    float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out _minutes);
                }
                else if (args[i] == "-sc-v2-speed")
                {
                    float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out _speed);
                }
                else if (args[i] == "-sc-v2-strategy")
                {
                    _strategy = args[i + 1];
                }
                else if (args[i] == "-sc-v2-seed" && ulong.TryParse(args[i + 1], out ulong s))
                {
                    V2Root.SeedOverride = s;
                }
            }

            if (_dir == null)
            {
                return;
            }

            if (_full && _minutes < 600f)
            {
                _minutes = 600f; // safety stop only; a full run ends at the result screen
            }

            Directory.CreateDirectory(_dir);
            string profile = Path.Combine(_dir, "profile");
            if (Directory.Exists(profile))
            {
                Directory.Delete(profile, true);
            }

            V2Root.SaveDirectoryOverride = profile;
            V2Root.SkipTitle = true;
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2AutoPlay");
            DontDestroyOnLoad(go);
            go.AddComponent<V2AutoPlay>();
        }

        private V2Root _root;
        private ScriptedInputSource _input;
        private Phase _phase = Phase.Choose;
        private int _target = -1;
        private V2Buoy _buoyTarget;
        private float _workTimer;
        private float _phaseTimer;
        private List<string> _plan;
        private int _buyIndex;
        private double _nextSample;
        private readonly StringBuilder _timeline = new StringBuilder("minute,ids_burned,manual_ids,auto_ids,earned,wallet,credits_per_min,ids_per_min,fuel_pct,purchases,collectors,transporters,dismantlers,buoys,cargo_l,rare_bonus,overflow_credits\n");
        private readonly StringBuilder _buys = new StringBuilder("minute,item,level,price_credits,plan_index\n");
        private readonly HashSet<int> _skip = new HashSet<int>();
        private string _firstPurchase = "-", _firstDrone = "-", _finished = "-", _tankFull = "-";
        private readonly double[] _phaseSeconds = new double[9];
        private int _trips, _cuts, _buoyEmpties, _buoysPlaced, _globalSearches;
        private readonly double[] _toolSeconds = new double[V2Root.ToolCount];
        private readonly Dictionary<int, double> _buoyRetry = new Dictionary<int, double>();
        private double _lastRelocate = -1000;
        private int _unloadMisses;
        private long _lastSignature;
        private float _stuckSeconds;
        private int _watchdogTrips;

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
                Time.timeScale = _speed;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
                var cfg = new V2SimConfig { Strategy = _strategy, RunSeed = _root.Game.World.Seed };
                _plan = V2EconomySim.PlanPurchaseOrder(_root.Game.World, V2ShopCatalog.CreateDefault(), cfg);
            }

            if (_root.ResultOpen)
            {
                if (_finished == "-")
                {
                    _finished = (_root.Game.PlaySeconds / 60.0).ToString("0.0", CultureInfo.InvariantCulture);
                }

                Sample(_root.Game.PlaySeconds / 60.0);
                Finish();
                return;
            }

            if (_root.CutsceneRunning)
            {
                return;
            }

            if (Time.timeScale != _speed && !_root.IsModalOpen)
            {
                Time.timeScale = _speed;
            }

            var g = _root.Game;
            double minute = g.PlaySeconds / 60.0;
            if (g.PlaySeconds >= _nextSample)
            {
                _nextSample += 30.0;
                Sample(minute);
            }

            if (_tankFull == "-" && g.Tank.IsFull)
            {
                _tankFull = minute.ToString("0.0", CultureInfo.InvariantCulture) + "@" + (g.Ledger.BurnedOriginals / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "%";
            }

            if (minute >= _minutes)
            {
                Finish();
                return;
            }

            float dt = Time.deltaTime;
            _phaseTimer += dt;
            _phaseSeconds[(int)_phase] += dt;
            _toolSeconds[(int)_root.SelectedTool] += _phase == Phase.Work ? dt : 0f;
            _input.Held = default;
            if (g.Endgame.State == V2EndState.Ready && _phase != Phase.Launch)
            {
                SetPhase(Phase.Launch);
            }

            // Watchdog (a bot can get stuck where a human would simply turn around): no change of holds, progress or wallet
            // for 45 game seconds outside the ship -> give up the current target and go unload.
            // only the PLAYER's own progress counts (drone income must not hide a stuck bot: the first full run lost ~5 h that way)
            long signature = _root.CargoLiters + 7L * _root.GravityLiters + 13L * _root.ContainerLiters + 31L * _root.ManualOriginalsBurned
                             + 101L * (_root.Buoys != null ? _root.Buoys.Unplaced : 0) + 1009L * g.Shop.TotalPurchases;
            if (signature != _lastSignature)
            {
                _lastSignature = signature;
                _stuckSeconds = 0f;
            }
            else if (!_root.PlayerInAir && _phase != Phase.Launch)
            {
                _stuckSeconds += dt;
                if (_stuckSeconds > 45f)
                {
                    _stuckSeconds = 0f;
                    _watchdogTrips++;
                    _trace.Enqueue("watchdog phase=" + _phase + " target=" + _target + " tool=" + _root.SelectedTool + " pulls=" + _root.PullCount
                                   + " aimPiece=" + _root.AimPiece + " free=" + _root.FreeForOnePiece + " grav=" + _root.GravityLiters + "/" + _root.GravityCapacityLiters);
                    if (_target >= 0)
                    {
                        _skip.Add(_target);
                    }

                    _root.SelectTool(V2Tool.Hands);
                    SetPhase(Phase.ToFurnace);
                }
            }

            switch (_phase)
            {
                case Phase.Choose: Choose(); break;
                case Phase.Fly: Fly(dt); break;
                case Phase.Work: Work(dt); break;
                case Phase.ToFurnace: ToFurnace(dt); break;
                case Phase.Unload: Unload(); break;
                case Phase.ToShop: ToShop(dt); break;
                case Phase.Refill: Refill(dt); break;
                case Phase.ToBuoy: ToBuoy(dt); break;
                case Phase.Launch: Launch(dt); break;
            }
        }

        // ------------------------------------------------------------------ decisions

        private float OxygenLeft => (float)_root.Oxygen.Current / (float)Math.Max(0.01, _root.Balance.OxygenDrainPerSecond);

        private bool MustReturn()
        {
            var furnaceStand = FurnaceStand();
            float back = Vector3.Distance(Head, furnaceStand) / FlySpeed;
            if (OxygenLeft < back * 1.3f + 10f)
            {
                return true;
            }

            bool gravityFull = !_root.Owns(V2Tool.Gravity) || _root.GravityLiters + 60 > _root.GravityCapacityLiters;
            return _root.FreeForOnePiece < 60 && gravityFull;
        }

        private Vector3 Head => _root.Player.Head.position;

        private void SetPhase(Phase p)
        {
            if (_root != null && _root.Game != null)
            {
                _trace.Enqueue((_root.Game.PlaySeconds / 60.0).ToString("0.00", CultureInfo.InvariantCulture) + " " + _phase + "->" + p + " target=" + _target
                               + " tool=" + _root.SelectedTool + " cargo=" + _root.CargoLiters + "/" + _root.CarryCapacityLiters + " grav=" + _root.GravityLiters
                               + " free=" + _root.FreeForOnePiece + " o2=" + _root.Oxygen.Current.ToString("0", CultureInfo.InvariantCulture));
                while (_trace.Count > 600)
                {
                    _trace.Dequeue();
                }
            }

            _phase = p;
            _phaseTimer = 0f;
        }

        private readonly Queue<string> _trace = new Queue<string>();

        private float Score(int id)
        {
            var g = _root.Game;
            int liters = g.Ledger.VolumeLitersOf(id);
            int take = Math.Min(liters, Math.Max(1, _root.FreeForOnePiece));
            float travel = Vector3.Distance(Head, _root.PositionOf(id)) / FlySpeed;
            float work = _root.Owns(V2Tool.Magnet) && liters <= g.Stats[V2Stat.MagnetMaxLiters] ? 1.5f + liters / 250f : _root.HandSeconds(id, take);
            float value = g.Ledger.BaseCreditsOf(id) * (take / (float)Math.Max(1, liters)) + (g.Ledger.RareOf(id) != V2Rare.None ? 400f : 0f);
            return value / (travel + work + 0.5f);
        }

        private void Choose()
        {
            if (MustReturn())
            {
                SetPhase(Phase.ToFurnace);
                return;
            }

            if (TryPlaceBuoy() || TryGoToBuoy())
            {
                return;
            }

            var g = _root.Game;
            V2Space.ToField(Head, out float fx, out float fy, out float fz);
            int best = -1;
            float bestScore = 0f;
            float radius = 25f;
            for (int attempt = 0; attempt < 3 && best < 0; attempt++, radius *= 2f)
            {
                _root.Field.QuerySphere(fx, fy, fz, radius, id =>
                {
                    if (g.Ledger.StateOf(id) != V2PieceState.InWorld || _skip.Contains(id))
                    {
                        return;
                    }

                    float score = Score(id);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = id;
                    }
                });
            }

            // parts cut from bigger pieces live outside the spatial index
            foreach (int loose in _root.LooseVisible)
            {
                if (g.Ledger.StateOf(loose) != V2PieceState.InWorld || _skip.Contains(loose) || (_root.PositionOf(loose) - Head).sqrMagnitude > 100f * 100f)
                {
                    continue;
                }

                float score = Score(loose);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = loose;
                }
            }

            if (best < 0)
            {
                best = GlobalNearest();
            }

            if (best < 0)
            {
                SetPhase(Phase.ToFurnace);
                return;
            }

            _target = best;
            SetPhase(Phase.Fly);
        }

        /// <summary>The last percent: the nearest free piece anywhere in the field (originals and cut parts).</summary>
        private int GlobalNearest()
        {
            _globalSearches++;
            var g = _root.Game;
            var l = g.Ledger;
            int best = -1;
            float bestD = float.MaxValue;
            var head = Head;
            for (int p = 0; p < l.PieceCount; p++)
            {
                if (l.StateOf(p) != V2PieceState.InWorld)
                {
                    continue;
                }

                if (_skip.Contains(p))
                {
                    continue;
                }

                float d = (_root.PositionOf(p) - head).sqrMagnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = p;
                }
            }

            if (best < 0 && _skip.Count > 0)
            {
                _skip.Clear(); // everything left was once skipped: try those again
            }

            return best;
        }

        /// <summary>Places an unplaced buoy where the player works (away from the ship), so it gathers while the player is elsewhere.</summary>
        private bool TryPlaceBuoy()
        {
            if (_root.Buoys == null || _root.Buoys.Owned <= 0 || _root.PlayerInAir)
            {
                return false;
            }

            V2Space.ToField(Head, out float fx, out _, out _);
            if (fx < 15f)
            {
                return false;
            }

            if (_root.Buoys.Unplaced <= 0)
            {
                // every buoy is out: move the emptiest one here once its patch is used up (the tool moves the emptiest buoy)
                double now = _root.Game.PlaySeconds;
                V2Buoy emptiest = null;
                foreach (var b in _root.Buoys.Buoys)
                {
                    if (emptiest == null || b.HoldLiters < emptiest.HoldLiters)
                    {
                        emptiest = b;
                    }
                }

                if (emptiest == null || now - _lastRelocate < 90.0 || emptiest.HoldLiters > _root.Buoys.CapacityLiters * 0.1
                    || (V2Space.ToWorld(emptiest.X, emptiest.Y, emptiest.Z) - Head).sqrMagnitude < 25f * 25f)
                {
                    return false;
                }

                _lastRelocate = now;
            }

            _root.SelectTool(V2Tool.Buoy);
            if (_root.SelectedTool != V2Tool.Buoy)
            {
                return false;
            }

            _input.Press(new PlayerInputFrame { PrimaryPressed = true });
            _buoysPlaced++;
            return true;
        }

        private bool TryGoToBuoy()
        {
            if (_root.Buoys == null || _root.FreeForOnePiece < 200)
            {
                return false;
            }

            V2Buoy best = null;
            double now = _root.Game.PlaySeconds;
            foreach (var b in _root.Buoys.Buoys)
            {
                if (_buoyRetry.TryGetValue(b.Index, out double until) && now < until)
                {
                    continue; // nothing in its hold fitted last time: come back later
                }

                if (b.Placed && b.HoldLiters >= Math.Min(_root.Buoys.CapacityLiters * 0.35f, _root.FreeForOnePiece) && (best == null || b.HoldLiters > best.HoldLiters))
                {
                    best = b;
                }
            }

            if (best == null)
            {
                return false;
            }

            _buoyTarget = best;
            SetPhase(Phase.ToBuoy);
            return true;
        }

        private void ToBuoy(float dt)
        {
            if (_buoyTarget == null || !_buoyTarget.Placed || MustReturn())
            {
                SetPhase(Phase.Choose);
                return;
            }

            var p = V2Space.ToWorld(_buoyTarget.X, _buoyTarget.Y, _buoyTarget.Z);
            if (!MoveTowards(p, 2.2f, dt))
            {
                return;
            }

            Look(p);
            if (_phaseTimer > 0.3f)
            {
                // the same action as [E] at the buoy (the aim ray may hit a piece floating in front of it)
                int took = _root.EmptyBuoy(_buoyTarget);
                _buoyEmpties += took > 0 ? 1 : 0;
                if (took == 0)
                {
                    _buoyRetry[_buoyTarget.Index] = _root.Game.PlaySeconds + 90.0;
                }

                _buoyTarget = null;
                SetPhase(took > 0 && _root.FreeForOnePiece < 60 ? Phase.ToFurnace : Phase.Choose);
            }
        }

        /// <summary>Nearest piece the current sweeping tool can take within its own reach; becomes the new target.</summary>
        private bool RetargetNearby()
        {
            var g = _root.Game;
            float reach = _root.SelectedTool == V2Tool.Gravity ? (float)g.Stats[V2Stat.GravityRadiusM] : (float)g.Stats[V2Stat.MagnetRadiusM];
            float maxL = _root.SelectedTool == V2Tool.Gravity
                ? Mathf.Min((float)g.Stats[V2Stat.GravityMaxLiters], _root.GravityCapacityLiters - _root.GravityLiters)
                : Mathf.Min((float)g.Stats[V2Stat.MagnetMaxLiters], _root.FreeForOnePiece);
            if (maxL < 1f)
            {
                return false; // the tool's hold is full: stop sweeping
            }
            V2Space.ToField(Head, out float fx, out float fy, out float fz);
            int n = _root.Field.Nearest(fx, fy, fz, reach, id => g.Ledger.StateOf(id) == V2PieceState.InWorld && g.Ledger.VolumeLitersOf(id) <= maxL && !_skip.Contains(id));
            if (n < 0)
            {
                return false;
            }

            _target = n;
            _workTimer = 0f;
            Look(_root.PositionOf(n));
            return true;
        }

        private void PickTool()
        {
            var g = _root.Game;
            int liters = g.Ledger.VolumeLitersOf(_target);
            bool magnetFits = _root.Owns(V2Tool.Magnet) && liters <= g.Stats[V2Stat.MagnetMaxLiters];
            bool gravityFits = _root.Owns(V2Tool.Gravity) && liters <= g.Stats[V2Stat.GravityMaxLiters];
            if (gravityFits && _root.GravityLiters + liters <= _root.GravityCapacityLiters)
            {
                _root.SelectTool(V2Tool.Gravity);
            }
            else if (magnetFits && liters <= _root.FreeForOnePiece)
            {
                _root.SelectTool(V2Tool.Magnet);
            }
            else if (!magnetFits && _root.Owns(V2Tool.Cutter) && liters <= g.Stats[V2Stat.CutterMaxLiters] && g.Ledger.MaxParts(_target) >= 2)
            {
                _root.SelectTool(V2Tool.Cutter); // one click turns a big piece into pieces the magnet / hand can take
            }
            else
            {
                _root.SelectTool(V2Tool.Hands);
            }
        }

        private float StandOff()
        {
            switch (_root.SelectedTool)
            {
                case V2Tool.Magnet: return Mathf.Min(5f, (float)_root.Game.Stats[V2Stat.MagnetRadiusM] * 0.6f);
                case V2Tool.Gravity: return 2f;
                case V2Tool.Cutter: return Mathf.Min(V2Balance.CutterRange * 0.6f, 4f) + _root.RadiusOf(_target);
                default: return Mathf.Max(0.6f, _root.HandReach(_target) - 0.4f);
            }
        }

        private void Fly(float dt)
        {
            if (!_root.Game.Ledger.IsInField(_target))
            {
                SetPhase(Phase.Choose);
                return;
            }

            PickTool();
            var p = _root.PositionOf(_target);
            if (MoveTowards(p, StandOff(), dt))
            {
                _workTimer = 0f;
                SetPhase(Phase.Work);
            }
        }

        private void Work(float dt)
        {
            var g = _root.Game;
            bool sweeping = _root.SelectedTool == V2Tool.Magnet || _root.SelectedTool == V2Tool.Gravity;
            if (!g.Ledger.IsInField(_target) || g.Ledger.StateOf(_target) == V2PieceState.Split)
            {
                // a player sweeping with the magnet / gravity keeps the trigger down while pieces are still flying in,
                // then turns to the nearest eligible piece instead of re-planning a flight
                if (sweeping && !MustReturn() && (_root.PullCount > 0 || RetargetNearby()))
                {
                    _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                    return;
                }

                SetPhase(Phase.Choose);
                return;
            }

            var p = _root.PositionOf(_target);
            Look(p);
            _workTimer += dt;
            if (_root.SelectedTool == V2Tool.Cutter)
            {
                if (_root.CutterCooldown <= 0f && _root.AimPiece == _target)
                {
                    _input.Press(new PlayerInputFrame { PrimaryPressed = true });
                    _cuts++;
                }

                if (_workTimer > 8f)
                {
                    _skip.Add(_target);
                    SetPhase(Phase.Choose);
                }

                return;
            }

            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            int liters = g.Ledger.VolumeLitersOf(_target);
            float expect = _root.HandSeconds(_target, Math.Min(liters, Math.Max(1, _root.FreeForOnePiece))) * 2f + 6f;
            if (_workTimer > expect)
            {
                _skip.Add(_target); // unreachable or blocked: try another one
                SetPhase(Phase.Choose);
            }
            else if (MustReturn())
            {
                SetPhase(Phase.ToFurnace);
            }
        }

        private Vector3 FurnaceStand() => _root.Furnace.transform.position + new Vector3(0f, 0f, -3.2f);

        private void ToFurnace(float dt)
        {
            _root.SelectTool(V2Tool.Hands);
            if (MoveTowards(FurnaceStand(), 0.2f, dt))
            {
                _trips++;
                SetPhase(Phase.Unload);
            }
        }

        private void Unload()
        {
            Look(_root.Furnace.transform.position);
            if (_phaseTimer < 0.2f)
            {
                return;
            }

            if (_root.CargoCount + _root.GravityCount + _root.ContainerCount > 0 && _phaseTimer < 0.6f)
            {
                _input.Press(new PlayerInputFrame { InteractPressed = true }); // instant: one press empties everything held
                return;
            }

            if (_root.CargoCount + _root.GravityCount > 0)
            {
                // [E] did not reach the intake (a floating piece in front of it took the aim): a player steps closer
                _unloadMisses++;
                _trace.Enqueue("unload miss aimPiece=" + _root.AimPiece + " aimInteract=" + (_root.AimInteractable != null) + " dist=" + _root.AimDistance.ToString("0.0", CultureInfo.InvariantCulture));
                if ((Head - _root.Furnace.transform.position).magnitude <= V2Balance.InteractRange + 3f)
                {
                    _root.UnloadToFurnace();
                }
            }

            if (NextAffordable() != null)
            {
                SetPhase(Phase.ToShop);
            }
            else if (_root.Oxygen.Fraction < 0.6)
            {
                SetPhase(Phase.Refill);
            }
            else
            {
                SetPhase(Phase.Choose);
            }
        }

        private string NextAffordable()
        {
            var g = _root.Game;
            while (_plan != null && _buyIndex < _plan.Count)
            {
                var item = g.Catalog.Find(_plan[_buyIndex]);
                if (item == null || g.Catalog.NextPriceCents(item, g.Shop) < 0)
                {
                    _buyIndex++;
                    continue;
                }

                return g.Wallet.CreditsCents >= g.Catalog.NextPriceCents(item, g.Shop) && g.Catalog.PrerequisiteMet(item, g.Shop) ? item.Id : null;
            }

            return null;
        }

        private void ToShop(float dt)
        {
            // through the airlock mouth and the corridor (oxygen refills on the way) to the terminal in the hall
            if (!Route(dt, new Vector3(0f, 1.6f, PrototypeWorldBuilder.HallLength - 2.2f)))
            {
                return;
            }

            string id;
            while ((id = NextAffordable()) != null)
            {
                int level = _root.Game.Shop.LevelOf(id);
                long price = _root.Game.Catalog.NextPriceCents(_root.Game.Catalog.Find(id), _root.Game.Shop);
                if (!_root.TryBuy(id))
                {
                    break;
                }

                double minute = _root.Game.PlaySeconds / 60.0;
                _buys.Append(minute.ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append(id).Append(',').Append(level + 1).Append(',').Append(price / 100).Append(',').Append(_buyIndex).Append('\n');
                if (_firstPurchase == "-")
                {
                    _firstPurchase = minute.ToString("0.0", CultureInfo.InvariantCulture);
                }

                if (id == "collector_count" && _firstDrone == "-")
                {
                    _firstDrone = minute.ToString("0.0", CultureInfo.InvariantCulture);
                }

                _buyIndex++;
            }

            SetPhase(Phase.Refill);
        }

        private void Refill(float dt)
        {
            if (Route(dt, new Vector3(0f, 1.6f, -3f)) && _root.Oxygen.Fraction >= 0.999)
            {
                SetPhase(Phase.Choose);
            }
        }

        /// <summary>Both victory conditions hold: unload, walk to the terminal and press "Return home" exactly like a player.</summary>
        private void Launch(float dt)
        {
            if (!Route(dt, new Vector3(0f, 1.6f, PrototypeWorldBuilder.HallLength - 2.2f)))
            {
                return;
            }

            if (!_root.ShopOpen)
            {
                _root.SetShopOpen(true);
                return;
            }

            _root.TryLaunchHome();
        }

        /// <summary>Moves into the ship along the real entrance: airlock mouth, corridor, then the destination inside.</summary>
        private bool Route(float dt, Vector3 inside)
        {
            var head = Head;
            bool outside = head.z < -8f || Mathf.Abs(head.x) > PrototypeWorldBuilder.CorridorHalfWidth || head.y > PrototypeWorldBuilder.CorridorHeight + 0.5f || head.y < 0f;
            bool inHall = head.z > 0.2f;
            if (outside && head.z > -9.5f + 0.01f && !inHall)
            {
                MoveTowards(new Vector3(0f, 1.6f, -10f), 0.2f, dt); // first back out in front of the airlock mouth
                return false;
            }

            if (outside && !inHall)
            {
                MoveTowards(new Vector3(0f, 1.6f, -7.5f), 0.2f, dt);
                return false;
            }

            return MoveTowards(inside, 0.3f, dt);
        }

        // ------------------------------------------------------------------ movement (kinematic, at flight speed)

        private bool MoveTowards(Vector3 target, float stopAt, float dt)
        {
            var head = Head;
            var to = target - head;
            float d = to.magnitude;
            if (d <= stopAt + 0.05f)
            {
                return true;
            }

            float step = Mathf.Min(d - stopAt, FlySpeed * dt);
            var eye = head + to / d * step;
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(to.y / d, -1f, 1f)) * Mathf.Rad2Deg;
            _root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), yaw, pitch);
            return d - step <= stopAt + 0.05f;
        }

        private void Look(Vector3 point)
        {
            var head = Head;
            var to = point - head;
            float d = Mathf.Max(0.001f, to.magnitude);
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(to.y / d, -1f, 1f)) * Mathf.Rad2Deg;
            _root.Player.Teleport(head - new Vector3(0f, PlayerController.EyeOffset, 0f), yaw, pitch);
        }

        // ------------------------------------------------------------------ output

        private void Sample(double minute)
        {
            var g = _root.Game;
            double t = g.PlaySeconds;
            _timeline.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1},{2},{3},{4},{5},{6:0},{7:0.0},{8:0.0},{9},{10},{11},{12},{13},{14},{15},{16}\n",
                minute, g.Ledger.BurnedOriginals, _root.ManualOriginalsBurned, _root.AutomatedOriginalsBurned, g.Wallet.TotalEarnedCents / 100, g.Wallet.WholeCredits,
                g.Meter.CreditsPerMinute(t), g.Meter.IdsPerMinute(t), g.Tank.Fraction * 100, g.Shop.TotalPurchases,
                _root.Fleet.CollectorCount, _root.Fleet.TransporterCount, _root.Fleet.DismantlerCount, _root.Buoys.Owned, _root.CargoLiters,
                g.RareBonusPaidCents / 100, g.OverflowCreditsCents / 100));
        }

        private string Seconds(double[] arr, Func<int, string> name)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < arr.Length; i++)
            {
                sb.Append(name(i)).Append(':').Append((arr[i] / 60.0).ToString("0.0", CultureInfo.InvariantCulture)).Append(' ');
            }

            return sb.ToString();
        }

        /// <summary>State and owner of every piece that still needs the furnace (at most 20), for the end-of-run diagnosis.</summary>
        private string UnburnedDetail()
        {
            var l = _root.Game.Ledger;
            var sb = new StringBuilder();
            int n = 0;
            for (int p = 0; p < l.PieceCount && n < 20; p++)
            {
                var s = l.StateOf(p);
                if (s == V2PieceState.Burned || s == V2PieceState.Split)
                {
                    continue;
                }

                n++;
                sb.Append(p).Append(':').Append(s).Append("/owner").Append(l.OwnerOf(p)).Append("/").Append(l.VolumeLitersOf(p)).Append("L ");
            }

            return sb.ToString();
        }

        private bool _written;

        private void Finish()
        {
            if (_written)
            {
                return;
            }

            _written = true;
            var g = _root.Game;
            File.WriteAllText(Path.Combine(_dir, "autoplay_timeline.csv"), _timeline.ToString());
            File.WriteAllText(Path.Combine(_dir, "autoplay_purchases.csv"), _buys.ToString());
            var plan = new StringBuilder("index,item\n");
            for (int i = 0; _plan != null && i < _plan.Count; i++)
            {
                plan.Append(i).Append(',').Append(_plan[i]).Append('\n');
            }

            File.WriteAllText(Path.Combine(_dir, "autoplay_plan.csv"), plan.ToString());
            File.WriteAllText(Path.Combine(_dir, "autoplay_trace.txt"), string.Join("\n", _trace));
            var res = _root.Result;
            File.WriteAllText(Path.Combine(_dir, "autoplay_summary.txt"),
                "seed=" + g.World.Seed + "\nstrategy=" + _strategy + "\nfull_run=" + _full + "\nminutes=" + (g.PlaySeconds / 60.0).ToString("0.0", CultureInfo.InvariantCulture)
                + "\nspeed=" + _speed.ToString(CultureInfo.InvariantCulture)
                + "\nfirst_purchase_min=" + _firstPurchase + "\nfirst_drone_min=" + _firstDrone + "\ntank_full_min=" + _tankFull + "\nfinished_min=" + _finished
                + "\nids_burned=" + g.Ledger.BurnedOriginals + "\nunburned_pieces=" + g.Ledger.UnburnedPieces()
                + "\nmanual_ids=" + _root.ManualOriginalsBurned + "\nauto_ids=" + _root.AutomatedOriginalsBurned
                + "\nearned=" + g.Wallet.TotalEarnedCents / 100 + "\nspent=" + g.Wallet.TotalSpentCents / 100 + "\nwallet=" + g.Wallet.WholeCredits
                + "\nrare_bonus=" + g.RareBonusPaidCents / 100 + "\noverflow_credits=" + g.OverflowCreditsCents / 100
                + "\nfuel_pct=" + (g.Tank.Fraction * 100).ToString("0.0", CultureInfo.InvariantCulture)
                + "\npurchases=" + g.Shop.TotalPurchases + "\nplan_index=" + _buyIndex + "/" + (_plan?.Count ?? 0)
                + "\nresult_screen=" + (res != null) + (res != null ? "\nresult_ids=" + res.IdsBurned + "\nresult_rare=" + res.RareBurned + "/" + res.RareCount : "")
                + "\nskipped_targets=" + _skip.Count + "\ntrips=" + _trips + "\ncuts=" + _cuts + "\nbuoys_placed=" + _buoysPlaced + "\nbuoy_empties=" + _buoyEmpties
                + "\ndrone_pieces_delivered=" + _root.Fleet.PiecesDelivered + "\ndrone_pieces_cut=" + _root.Fleet.PiecesCut + "\ndrone_from_buoys=" + _root.Fleet.PiecesFromBuoys
                + "\ndrone_searches=" + _root.Fleet.Searches + "\ndrone_empty_searches=" + _root.Fleet.EmptySearches + "\nbuoy_captures=" + _root.Buoys.PiecesCaptured
                + "\nglobal_searches=" + _globalSearches + "\nwatchdog_trips=" + _watchdogTrips + "\nunload_misses=" + _unloadMisses
                + "\nunburned_detail=" + UnburnedDetail()
                + "\nphase_minutes=" + Seconds(_phaseSeconds, i => ((Phase)i).ToString()) + "\ntool_work_minutes=" + Seconds(_toolSeconds, i => ((V2Tool)i).ToString())
                + "\nnote=automated integration run in the real runtime (no granted credits, fuel or progress), not a human playtest\n");
            Time.timeScale = 1f;
            Application.Quit(0);
            enabled = false;
        }
    }
}
