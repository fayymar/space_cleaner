using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// QA autoplayer for V2 builds: <c>-sc-v2-autoplay &lt;dir&gt; [-sc-v2-minutes 70] [-sc-v2-speed 10] [-sc-v2-seed N]</c>.
    /// A scripted player inside the REAL runtime (real tools, hand timings, furnace queue, oxygen, drones, shop and
    /// ledger): it flies at boost speed, picks the best credits-per-second piece nearby, works it with the hand / magnet /
    /// gravity collector, returns to unload before oxygen or space runs out, refills in the airlock and walks to the
    /// terminal to buy in the economy model's golden-path order. It measures purchase times, the first drone and the
    /// cleanup curve. It is an automated integration run, NOT a human playtest: no hesitation, perfect routes.
    /// Uses a temporary V2 profile, never the player's.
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
        }

        private static readonly string[] BuyOrder =
        {
            "magnet", "carry", "carry", "furnace_capacity", "furnace_yield", "magnet_power", "furnace_yield", "furnace_speed",
            "hand_speed", "hand_reach", "oxygen", "furnace_fuel", "furnace_speed", "hand_speed", "carry", "furnace_capacity",
            "carry", "furnace_speed", "furnace_capacity", "magnet_power", "carry", "furnace_yield", "furnace_capacity",
            "collector_count", "collector_capacity", "carry", "furnace_speed", "collector_count", "collector_speed",
            "magnet_power", "furnace_yield", "hand_reach", "magnet", "hand_speed", "furnace_fuel", "hand_reach", "magnet",
            "hand_speed", "oxygen", "collector_radius", "collector_count", "transporter_count", "collector_radius",
            "collector_capacity", "transporter_count", "collector_count", "furnace_speed", "furnace_capacity", "collector_count",
            "dismantler_count", "collector_radius", "collector_speed", "transporter_capacity", "collector_count",
        };

        private const float FlySpeed = 11f; // between cruise (6) and boost (13.2) of the existing flight model

        private static string _dir;
        private static float _minutes = 70f;
        private static float _speed = 10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-v2-autoplay")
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
                else if (args[i] == "-sc-v2-seed" && ulong.TryParse(args[i + 1], out ulong s))
                {
                    V2Root.SeedOverride = s;
                }
            }

            if (_dir == null)
            {
                return;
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
        private float _workTimer;
        private float _phaseTimer;
        private int _buyIndex;
        private double _nextSample;
        private readonly StringBuilder _timeline = new StringBuilder("minute,ids_burned,manual_ids,auto_ids,earned,wallet,credits_per_min,ids_per_min,fuel_pct,purchases,collectors,transporters,dismantlers,cargo_l\n");
        private readonly StringBuilder _buys = new StringBuilder("minute,item,level,price_credits\n");
        private readonly HashSet<int> _skip = new HashSet<int>();
        private string _firstPurchase = "-", _firstDrone = "-";
        private readonly double[] _phaseSeconds = new double[7];
        private int _trips;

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

            if (minute >= _minutes)
            {
                Finish();
                return;
            }

            float dt = Time.deltaTime;
            _phaseTimer += dt;
            _phaseSeconds[(int)_phase] += dt;
            _input.Held = default;
            switch (_phase)
            {
                case Phase.Choose: Choose(); break;
                case Phase.Fly: Fly(dt); break;
                case Phase.Work: Work(dt); break;
                case Phase.ToFurnace: ToFurnace(dt); break;
                case Phase.Unload: Unload(); break;
                case Phase.ToShop: ToShop(dt); break;
                case Phase.Refill: Refill(dt); break;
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

            return _root.FreeForOnePiece < 60 && _root.GravityLiters + 60 > _root.GravityCapacityLiters;
        }

        private Vector3 Head => _root.Player.Head.position;

        private void SetPhase(Phase p)
        {
            _phase = p;
            _phaseTimer = 0f;
        }

        private void Choose()
        {
            if (MustReturn())
            {
                SetPhase(Phase.ToFurnace);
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
                    if (!g.Ledger.IsInField(id) || g.Ledger.StateOf(id) != V2PieceState.InWorld || _skip.Contains(id))
                    {
                        return;
                    }

                    int liters = g.Ledger.VolumeLitersOf(id);
                    int take = Math.Min(liters, Math.Max(1, _root.FreeForOnePiece));
                    float travel = Vector3.Distance(Head, _root.PositionOf(id)) / FlySpeed;
                    float work = _root.HandSeconds(id, take);
                    float value = g.Ledger.BaseCreditsOf(id) * (take / (float)Math.Max(1, liters)) + (g.Ledger.RareOf(id) != V2Rare.None ? 400f : 0f);
                    float score = value / (travel + work + 0.5f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = id;
                    }
                });
            }

            if (best < 0)
            {
                SetPhase(Phase.ToFurnace);
                return;
            }

            _target = best;
            SetPhase(Phase.Fly);
        }

        /// <summary>Nearest piece the current sweeping tool can take within its own reach; becomes the new target.</summary>
        private bool RetargetNearby()
        {
            var g = _root.Game;
            float reach = _root.SelectedTool == V2Tool.Gravity ? (float)g.Stats[V2Stat.GravityRadiusM] : (float)g.Stats[V2Stat.MagnetRadiusM];
            float maxL = _root.SelectedTool == V2Tool.Gravity ? (float)g.Stats[V2Stat.GravityMaxLiters] : Mathf.Min((float)g.Stats[V2Stat.MagnetMaxLiters], _root.FreeForOnePiece);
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
            if (_root.Owns(V2Tool.Gravity) && liters <= g.Stats[V2Stat.GravityMaxLiters] && _root.GravityLiters + liters <= _root.GravityCapacityLiters)
            {
                _root.SelectTool(V2Tool.Gravity);
            }
            else if (_root.Owns(V2Tool.Magnet) && liters <= g.Stats[V2Stat.MagnetMaxLiters] && liters <= _root.FreeForOnePiece)
            {
                _root.SelectTool(V2Tool.Magnet);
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
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            _workTimer += dt;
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

            if (_root.CargoCount + _root.GravityCount + _root.ContainerCount > 0)
            {
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                if (_phaseTimer < 6f)
                {
                    return; // the furnace intake may be full: wait for the queue a little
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
            while (_buyIndex < BuyOrder.Length)
            {
                var item = g.Catalog.Find(BuyOrder[_buyIndex]);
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
                _buys.Append(minute.ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append(id).Append(',').Append(level + 1).Append(',').Append(price / 100).Append('\n');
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
            _timeline.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1},{2},{3},{4},{5},{6:0},{7:0.0},{8:0.0},{9},{10},{11},{12},{13}\n",
                minute, g.Ledger.BurnedOriginals, _root.ManualOriginalsBurned, _root.AutomatedOriginalsBurned, g.Wallet.TotalEarnedCents / 100, g.Wallet.WholeCredits,
                g.Meter.CreditsPerMinute(t), g.Meter.IdsPerMinute(t), g.Tank.Fraction * 100, g.Shop.TotalPurchases,
                _root.Fleet.CollectorCount, _root.Fleet.TransporterCount, _root.Fleet.DismantlerCount, _root.CargoLiters));
        }

        private string PhaseMinutes()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _phaseSeconds.Length; i++)
            {
                sb.Append((Phase)i).Append(':').Append((_phaseSeconds[i] / 60.0).ToString("0.0", CultureInfo.InvariantCulture)).Append(' ');
            }

            return sb.ToString();
        }

        private void Finish()
        {
            var g = _root.Game;
            File.WriteAllText(Path.Combine(_dir, "autoplay_timeline.csv"), _timeline.ToString());
            File.WriteAllText(Path.Combine(_dir, "autoplay_purchases.csv"), _buys.ToString());
            File.WriteAllText(Path.Combine(_dir, "autoplay_summary.txt"),
                "seed=" + g.World.Seed + "\nminutes=" + (g.PlaySeconds / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + "\nspeed=" + _speed.ToString(CultureInfo.InvariantCulture)
                + "\nfirst_purchase_min=" + _firstPurchase + "\nfirst_drone_min=" + _firstDrone + "\nids_burned=" + g.Ledger.BurnedOriginals
                + "\nmanual_ids=" + _root.ManualOriginalsBurned + "\nauto_ids=" + _root.AutomatedOriginalsBurned
                + "\nearned=" + g.Wallet.TotalEarnedCents / 100 + "\nfuel_pct=" + (g.Tank.Fraction * 100).ToString("0.0", CultureInfo.InvariantCulture)
                + "\nskipped_targets=" + _skip.Count + "\ntrips=" + _trips + "\nphase_minutes=" + PhaseMinutes() + "\nnote=automated integration run in the real runtime, not a human playtest\n");
            Time.timeScale = 1f;
            Application.Quit(0);
            enabled = false;
        }
    }
}
