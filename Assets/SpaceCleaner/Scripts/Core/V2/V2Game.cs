using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>Rolling per-minute meter (HUD: credits per minute, IDs per minute) over a fixed window using 1-second buckets.</summary>
    public sealed class V2RateMeter
    {
        private readonly int _window;
        private readonly long[] _credits;
        private readonly long[] _ids;
        private readonly long[] _stamp;

        public V2RateMeter(int windowSeconds = 60)
        {
            if (windowSeconds < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(windowSeconds));
            }

            _window = windowSeconds;
            _credits = new long[windowSeconds];
            _ids = new long[windowSeconds];
            _stamp = new long[windowSeconds];
            for (int i = 0; i < windowSeconds; i++)
            {
                _stamp[i] = -1;
            }
        }

        /// <summary>Forgets everything recorded so far.</summary>
        public void Clear()
        {
            for (int i = 0; i < _window; i++)
            {
                _stamp[i] = -1;
            }
        }

        public void Record(double timeSec, long creditsCents, int completedIds)
        {
            long sec = (long)Math.Floor(timeSec);
            int b = (int)(sec % _window);
            if (_stamp[b] != sec)
            {
                _stamp[b] = sec;
                _credits[b] = 0;
                _ids[b] = 0;
            }

            _credits[b] += creditsCents;
            _ids[b] += completedIds;
        }

        private void Sum(double nowSec, out long credits, out long ids, out double span)
        {
            long now = (long)Math.Floor(nowSec);
            credits = 0;
            ids = 0;
            for (int i = 0; i < _window; i++)
            {
                if (_stamp[i] >= 0 && now - _stamp[i] < _window && _stamp[i] <= now)
                {
                    credits += _credits[i];
                    ids += _ids[i];
                }
            }

            // before the window has filled, divide by the elapsed time so the first minute is not under-reported
            span = Math.Max(1.0, Math.Min(_window, nowSec));
        }

        public double CreditsPerMinute(double nowSec)
        {
            Sum(nowSec, out long c, out _, out double span);
            return c / 100.0 * 60.0 / span;
        }

        public double IdsPerMinute(double nowSec)
        {
            Sum(nowSec, out _, out long ids, out double span);
            return ids * 60.0 / span;
        }
    }

    public enum V2EndState
    {
        NotReady = 0,
        Ready = 1,
        Launching = 2,
        Result = 3,
    }

    public sealed class V2RunResult
    {
        public double PlaySeconds;
        public long CreditsEarnedCents;
        public int IdsBurned;
        public int RareBurned;
        public long FuelProducedMilli;
        public long FuelOverflowMilli;
        /// <summary>Credits from converted overflow fuel (fixed rate).</summary>
        public long OverflowCreditsCents;
        public long RareBonusCents;
        public int ManualOriginals;
        public int AutomatedOriginals;
        public int Purchases;
        public long CreditsSpentCents;
        /// <summary>Originals finished per hour of play: player and automation (sequential attribution).</summary>
        public int[] ManualByHour;
        public int[] AutomatedByHour;
        public ulong Seed;
        public int RareCount;
        public ulong NextSeed;
    }

    /// <summary>
    /// Win condition: every original ID destroyed AND the fuel tank full. Ready is evaluated from the ledger (not from counters in the UI),
    /// launching and finishing are idempotent, and the next run always uses a new seed with nothing carried over (no prestige).
    /// </summary>
    public sealed class V2Endgame
    {
        public V2EndState State { get; private set; }
        public V2RunResult Result { get; private set; }

        // The cheap counters are checked first: UnburnedPieces() walks every piece and must not run each frame while the field is not cleared.
        public static bool IsWon(V2Ledger ledger, V2FuelTank tank) => ledger.BurnedOriginals == ledger.OriginalCount && tank.IsFull && ledger.UnburnedPieces() == 0;

        public void Update(V2Game game)
        {
            if (State == V2EndState.Launching || State == V2EndState.Result)
            {
                return;
            }

            State = IsWon(game.Ledger, game.Tank) ? V2EndState.Ready : V2EndState.NotReady;
        }

        /// <summary>Starts the return-to-Earth sequence. Returns true only for the first successful call.</summary>
        public bool TryLaunch(V2Game game)
        {
            Update(game);
            if (State != V2EndState.Ready)
            {
                return false;
            }

            State = V2EndState.Launching;
            return true;
        }

        /// <summary>Called when the cutscene ends. Produces the result once; later calls return the same object.</summary>
        public V2RunResult Complete(V2Game game)
        {
            if (State == V2EndState.Result)
            {
                return Result;
            }

            if (State != V2EndState.Launching)
            {
                return null;
            }

            int rare = 0;
            foreach (int id in game.Ledger.BurnedOriginalIds())
            {
                if (game.Specs[id].Rare != V2Rare.None)
                {
                    rare++;
                }
            }

            Result = new V2RunResult
            {
                PlaySeconds = game.PlaySeconds,
                CreditsEarnedCents = game.Wallet.TotalEarnedCents,
                IdsBurned = game.Ledger.BurnedOriginals,
                RareBurned = rare,
                FuelProducedMilli = game.Tank.TotalProducedMilli,
                FuelOverflowMilli = game.Tank.OverflowMilli,
                OverflowCreditsCents = game.OverflowCreditsCents,
                RareBonusCents = game.RareBonusPaidCents,
                ManualOriginals = game.ManualOriginalsBurned,
                AutomatedOriginals = game.AutomatedOriginalsBurned,
                Purchases = game.Shop.TotalPurchases,
                CreditsSpentCents = game.Wallet.TotalSpentCents,
                ManualByHour = (int[])game.ManualByHour.Clone(),
                AutomatedByHour = (int[])game.AutomatedByHour.Clone(),
                Seed = game.World.Seed,
                RareCount = game.World.RareCount,
                NextSeed = NextSeedFor(game.World.Seed, game.RunIndex),
            };
            State = V2EndState.Result;
            return Result;
        }

        public static ulong NextSeedFor(ulong seed, int runIndex)
        {
            var rng = DeterministicRandom.Derive(seed, 0x4E57A5EEDUL + (ulong)runIndex);
            ulong next = rng.NextULong();
            return next == seed ? next ^ 0x9E3779B97F4A7C15UL : next;
        }

        internal void Restore(V2EndState state)
        {
            State = state == V2EndState.Result ? V2EndState.Ready : state; // a result is never persisted; the run resumes at the Ready screen
            if (State == V2EndState.Launching)
            {
                State = V2EndState.Ready;
            }
        }
    }

    /// <summary>
    /// Composition root for a V2 run: world, ledger, wallet, fuel tank, shop, furnace, rate meter and endgame.
    /// Pure logic (no engine types); the Unity layer only presents it and feeds it events.
    /// </summary>
    public sealed class V2Game
    {
        public V2WorldConfig World { get; }
        public V2DebrisSpec[] Specs { get; }
        public V2Ledger Ledger { get; }
        public V2FuelTank Tank { get; }
        public V2Wallet Wallet { get; }
        public V2ShopCatalog Catalog { get; }
        public V2ShopState Shop { get; }
        public V2FurnaceStats FurnaceStats { get; }
        public V2Furnace Furnace { get; }
        public V2RateMeter Meter { get; } = new V2RateMeter(60);
        public V2Endgame Endgame { get; } = new V2Endgame();
        public V2StatBlock Stats { get; private set; }
        public double PlaySeconds { get; private set; }
        public int RunIndex { get; }
        public ulong WorldFingerprint { get; }

        private readonly List<V2BurnReceipt> _receipts = new List<V2BurnReceipt>();

        /// <summary>
        /// Burns since the presentation last called <see cref="ClearReceipts"/> (furnace flash, aggregated reward ticker).
        /// Purely informational: rewards were already applied when each delivery happened.
        /// </summary>
        public IReadOnlyList<V2BurnReceipt> LastReceipts => _receipts;

        public void ClearReceipts() => _receipts.Clear();

        /// <summary>
        /// Originals finished by the player vs by automation (result screen, telemetry). V2.2: sequential attribution by the
        /// ledger: whoever first took the original out of the field gets it, exactly once, whoever delivers it to the furnace.
        /// </summary>
        public int ManualOriginalsBurned { get; private set; }
        public int AutomatedOriginalsBurned { get; private set; }

        /// <summary>Hours of play the per-hour curve covers (the last bucket collects everything later).</summary>
        public const int HourBuckets = 12;
        public readonly int[] ManualByHour = new int[HourBuckets];
        public readonly int[] AutomatedByHour = new int[HourBuckets];

        private void RecordContribution(V2Collector who)
        {
            int h = Math.Min(HourBuckets - 1, (int)(PlaySeconds / 3600.0));
            if (who == V2Collector.Automation)
            {
                AutomatedOriginalsBurned++;
                AutomatedByHour[h]++;
            }
            else
            {
                // None cannot reach the furnace through the public API; it is counted as the player's work
                ManualOriginalsBurned++;
                ManualByHour[h]++;
            }
        }

        /// <summary>V2.2: storage containers (index, mode, x, y, z) and drones (owner, x, y, z) to persist.</summary>
        public readonly List<float[]> ContainerPlacements = new List<float[]>();
        public readonly List<float[]> DronePositions = new List<float[]>();
        /// <summary>V2.2: player pose (x, y, z world, yaw, pitch), oxygen seconds, selected tool and tutorial flags (presentation state).</summary>
        public float[] PlayerPose = new float[0];
        public double OxygenSec = -1;
        /// <summary>(int)<see cref="V2Tool"/>.</summary>
        public int SelectedTool;
        public long TutorialFlags;

        /// <summary>V2.4: play time at which the quantum relay is charged again (saved, so a load never refills it).</summary>
        public double RelayReadyAt;

        /// <summary>
        /// V2.4.5: field objects the drones may still fetch. Only the player's tools fill it (<see cref="AddDroneCharge"/>), so the
        /// fleet stops soon after the player does. Emptying the player's containers costs nothing: that work is already done.
        /// </summary>
        public double DroneCharge { get; private set; }

        /// <summary>Room for charge; grows with the fleet and its holds. 0 without drones.</summary>
        public double DroneChargeCapacity => Stats[V2Stat.CollectorCount] <= 0 ? 0
            : V2CatalogData.DroneChargeBase + V2CatalogData.DroneChargeLoads * Stats[V2Stat.CollectorCount] * Stats[V2Stat.CollectorCapacity];

        /// <summary>Tests, benchmarks and captures only: the drones work without charge. Never saved.</summary>
        public bool FreeDroneCharge;

        public bool DronesCharged => FreeDroneCharge || DroneCharge >= 1;

        /// <summary>The player took <paramref name="pieces"/> objects with <paramref name="tool"/>; what does not fit is lost.</summary>
        public void AddDroneCharge(V2Tool tool, int pieces)
        {
            if (pieces > 0)
            {
                DroneCharge = Math.Min(DroneChargeCapacity, DroneCharge + pieces * V2CatalogData.DroneChargePerPiece[(int)tool]);
            }
        }

        public void FillDroneCharge() => DroneCharge = DroneChargeCapacity;

        /// <summary>A drone sets off for one field object.</summary>
        internal void UseDroneCharge()
        {
            if (!FreeDroneCharge)
            {
                DroneCharge = Math.Max(0, DroneCharge - 1);
            }
        }

        /// <summary>V2.4: credits (cents) returned for retired purchases when this run was converted from V2.2 / V2.3; 0 otherwise.</summary>
        public long LegacyRefundCents { get; private set; }

        /// <summary>True right after an old save was converted (this session only): the presentation explains it once.</summary>
        public bool JustMigrated { get; private set; }

        /// <summary>
        /// V2.3: field layout version of this run. New runs use the current one (size layers); a run restored from a V2.2 save
        /// keeps layout 1, so its remaining debris never moves. The presentation builds the field with
        /// <see cref="V2FieldConfig.For"/>(LayoutVersion).
        /// </summary>
        public int LayoutVersion = V2FieldConfig.CurrentLayoutVersion;
        private long _restoredRareBonusCents;

        private V2SectorMap _sectors;
        private int[] _sectorBurned;

        /// <summary>The sectors of this run; null for a run started as one field (layout 1 and 2).</summary>
        public V2SectorMap Sectors => LayoutVersion < V2SectorMap.FirstLayoutVersion ? null : _sectors ?? (_sectors = V2SectorMap.Build(World, Specs));

        /// <summary>Where the ship is. Change it with <see cref="V2SectorTravel.TryGo"/>.</summary>
        public int CurrentSector { get; internal set; }

        /// <summary>Originals of a sector that are already processed.</summary>
        public int SectorBurned(int sector)
        {
            if (_sectorBurned == null)
            {
                _sectorBurned = new int[V2SectorMap.Count];
                foreach (int id in Ledger.BurnedOriginalIds())
                {
                    _sectorBurned[Sectors.SectorOf[id]]++;
                }
            }

            return _sectorBurned[sector];
        }

        /// <summary>Processed share of a sector, 0 to 1.</summary>
        public double SectorShare(int sector) => Sectors.Size[sector] == 0 ? 1 : (double)SectorBurned(sector) / Sectors.Size[sector];

        /// <summary>The first sector is always open, each next one at 60 % of the one before it. Never closes again.</summary>
        public bool IsSectorOpen(int sector)
        {
            if (Sectors == null || sector < 0 || sector >= V2SectorMap.Count)
            {
                return false;
            }

            return sector == 0 || (IsSectorOpen(sector - 1) && SectorShare(sector - 1) >= V2SectorMap.UnlockShare);
        }

        /// <summary>Letters that have arrived, what is read and what was answered (<see cref="V2Mail"/> runs on it).</summary>
        public StoryState Mail { get; } = new StoryState();

        /// <summary>All rare bonus credits of this run (survives saves).</summary>
        public long RareBonusPaidCents => _restoredRareBonusCents + Furnace.TotalRareBonusPaidCents;

        /// <summary>Credits paid for fuel that no longer fit into the full tank (derived from the tank, so it survives saves).</summary>
        public long OverflowCreditsCents => Tank.OverflowMilli * World.OverflowCentsPerFuelMilli;

        /// <summary>
        /// Instant furnace delivery of one held piece: rewards, fuel, overflow conversion and progress are applied atomically now.
        /// Returns false (nothing changed) when the owner does not hold the piece.
        /// </summary>
        public bool Deliver(int piece, int owner)
        {
            if (!Furnace.TryDeliver(piece, owner, out var r))
            {
                return false;
            }

            _receipts.Add(r);
            if (r.CompletedOriginal)
            {
                RecordContribution(r.CollectedBy);
                if (_sectorBurned != null)
                {
                    _sectorBurned[Sectors.SectorOf[r.OriginalId]]++;
                }
            }

            Meter.Record(PlaySeconds, r.TotalCreditsCents, r.CompletedOriginal ? 1 : 0);
            return true;
        }

        /// <summary>Delivers a whole hold in one call; pieces the owner does not hold are left untouched and listed in <paramref name="rejected"/>.</summary>
        public int DeliverAll(IList<int> pieces, int owner, List<int> rejected = null)
        {
            int done = 0;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (Deliver(pieces[i], owner))
                {
                    done++;
                }
                else
                {
                    rejected?.Add(pieces[i]);
                }
            }

            if (done > 0)
            {
                Endgame.Update(this);
            }

            return done;
        }

        public V2Game(V2WorldConfig world, int runIndex = 0, V2ShopCatalog catalog = null)
        {
            World = world;
            RunIndex = runIndex;
            Specs = V2WorldGenerator.Generate(world);
            WorldFingerprint = V2WorldGenerator.Summarize(Specs, world).Fingerprint;
            if (world.IsLegacy)
            {
                for (int i = 0; i < Specs.Length; i++)
                {
                    Specs[i] = Specs[i].WithoutHuge(); // after the fingerprint: the IDs are the old ones, only their tool class changes
                }
            }

            Ledger = new V2Ledger(Specs, world);
            Tank = new V2FuelTank(world.ResolveFuelTankCapacityMilli());
            Wallet = new V2Wallet();
            Catalog = catalog ?? V2ShopCatalog.CreateDefault();
            Shop = new V2ShopState();
            FurnaceStats = new V2FurnaceStats();
            Furnace = new V2Furnace(Ledger, Tank, Wallet, FurnaceStats, world.OverflowCentsPerFuelMilli);
            RefreshStats();
        }

        /// <summary>A brand new run with a new seed: no wallet, shop levels, or fuel carried over.</summary>
        public static V2Game StartNewRun(V2RunResult previous)
        {
            return new V2Game(V2WorldConfig.Default(previous.NextSeed, previous.RareCount), 1);
        }

        public V2PurchaseResult TryBuy(string itemId)
        {
            bool hadDrones = Stats[V2Stat.CollectorCount] > 0;
            var r = Catalog.TryPurchase(itemId, Shop, Wallet);
            if (r == V2PurchaseResult.Ok)
            {
                RefreshStats();
                if (!hadDrones)
                {
                    FillDroneCharge(); // the first drone arrives charged, so the player sees it work at once
                }
            }

            return r;
        }

        private void RefreshStats()
        {
            Stats = Catalog.BuildStats(Shop);
            FurnaceStats.CreditYieldBp = (int)Stats[V2Stat.FurnaceCreditBp];
            FurnaceStats.FuelYieldBp = (int)Stats[V2Stat.FurnaceFuelBp];
        }

        /// <summary>Advances the play clock and re-evaluates the win state. The furnace has nothing to advance: delivery is instant.</summary>
        public void Advance(double dtSeconds)
        {
            if (!(dtSeconds > 0))
            {
                return;
            }

            PlaySeconds += dtSeconds;
            Endgame.Update(this);
        }

        // ---- persistence ----

        public V2SaveData CaptureSave()
        {
            var d = new V2SaveData
            {
                SchemaVersion = V2SaveData.CurrentSchema,
                Seed = World.Seed,
                RareCount = World.RareCount,
                TotalCount = World.TotalCount,
                RunIndex = RunIndex,
                PlaySeconds = PlaySeconds,
                WorldFingerprint = WorldFingerprint,
                WalletBalance = Wallet.CreditsCents,
                WalletEarned = Wallet.TotalEarnedCents,
                WalletSpent = Wallet.TotalSpentCents,
                TankContent = Tank.ContentMilli,
                TankProduced = Tank.TotalProducedMilli,
                TankOverflow = Tank.OverflowMilli,
                EndState = (int)Endgame.State,
                Ledger = Ledger.ExportSnapshot(),
                RareBonusPaidCents = RareBonusPaidCents,
                ManualOriginals = ManualOriginalsBurned,
                AutomatedOriginals = AutomatedOriginalsBurned,
                PlayerPose = (float[])PlayerPose.Clone(),
                OxygenSec = OxygenSec,
                SelectedTool = SelectedTool,
                TutorialFlags = TutorialFlags,
                BalanceVersion = Catalog.BalanceVersion,
                LayoutVersion = LayoutVersion,
                WorldVersion = World.Version,
                RelayReadyAt = RelayReadyAt,
                LegacyRefundCents = LegacyRefundCents,
                DroneCharge = DroneCharge,
                CurrentSector = CurrentSector,
            };
            foreach (string id in Mail.Delivered)
            {
                d.Letters.Add(new V2LetterRecord
                {
                    Id = id,
                    At = Mail.DeliveredAt.TryGetValue(id, out double at) ? at : 0,
                    Read = Mail.Read.Contains(id),
                    Answer = Mail.Choices.TryGetValue(id, out string answer) ? answer : "",
                });
            }

            Array.Copy(ManualByHour, d.ManualByHour, HourBuckets);
            Array.Copy(AutomatedByHour, d.AutomatedByHour, HourBuckets);
            foreach (var c in ContainerPlacements)
            {
                d.ContainerPlacements.Add((float[])c.Clone());
            }

            foreach (var p in DronePositions)
            {
                d.DronePositions.Add((float[])p.Clone());
            }

            foreach (var kv in Shop.All)
            {
                if (kv.Value > 0)
                {
                    d.ShopLevels[kv.Key] = kv.Value;
                }
            }

            return d;
        }

        /// <summary>
        /// Holders of an old run in V2.4 terms: the hold of the old gravity collector (container 1) belongs to the Graviton now;
        /// whatever the grabber (container 3), the buoys (101–164, or carried by one), the heavy drones and the transporter drones held
        /// floats in the field again at its own place. Everything else keeps its holder. In a run of the v2.4.0 draft
        /// (<paramref name="old"/> false) only the transporters' cargo is released. The save data itself is not changed.
        /// </summary>
        private static V2LedgerSnapshot MigrateHolders(V2LedgerSnapshot saved, bool old)
        {
            if (saved == null)
            {
                return null;
            }

            var s = new V2LedgerSnapshot
            {
                OriginalCount = saved.OriginalCount,
                TotalPieces = saved.TotalPieces,
                BurnedBits = saved.BurnedBits,
                BurnedOriginals = saved.BurnedOriginals,
                PartsBurned = saved.PartsBurned,
                BaseCreditsBurnedCents = saved.BaseCreditsBurnedCents,
                BaseFuelBurnedMilli = saved.BaseFuelBurnedMilli,
            };
            s.Pieces.AddRange(saved.Pieces);
            foreach (var h in saved.Holders)
            {
                bool released = h.Owner >= RetiredDroneOwnerBase
                                || (old && (h.Owner == -3 || (h.Owner <= -100 && h.Owner > -V2ContainerField.ContainerBase)));
                if (!released)
                {
                    s.Holders.Add(new V2HolderRecord
                    {
                        Index = h.Index,
                        State = h.State,
                        Owner = old && h.Owner == -1 ? -GravitonContainerId : h.Owner,
                        CollectedBy = h.CollectedBy,
                    });
                }
            }

            return s;
        }

        /// <summary>Owners from here on were drone types that no longer exist (20 000 transporters, 30 000 heavy drones).</summary>
        private const int RetiredDroneOwnerBase = 20_000;

        /// <summary>Ledger container ids of the tools' own holds.</summary>
        public const int GravityContainerId = 1;
        public const int GravitonContainerId = 4;

        /// <summary>Restores a run from a save. Returns null (and a reason) on any inconsistency; never throws for bad data.</summary>
        public static V2Game TryRestore(V2SaveData d, out string error, V2ShopCatalog catalog = null)
        {
            error = null;
            if (d == null || !V2SaveData.IsReadable(d.SchemaVersion))
            {
                error = "schema";
                return null;
            }

            try
            {
                bool old = d.SchemaVersion < V2SaveData.Schema2005;
                var world = V2WorldConfig.For(old ? V2WorldConfig.LegacyVersion : d.WorldVersion, d.Seed, d.RareCount);
                if (world == null)
                {
                    error = "unknown world version " + d.WorldVersion;
                    return null;
                }

                if (world.TotalCount != d.TotalCount)
                {
                    error = "world size";
                    return null;
                }

                var g = new V2Game(world, d.RunIndex, catalog);
                if (g.WorldFingerprint != d.WorldFingerprint)
                {
                    error = "world generator changed (fingerprint mismatch)";
                    return null;
                }

                var levels = new SortedDictionary<string, int>(StringComparer.Ordinal);
                long refund = 0;
                if (old)
                {
                    if (!V2LegacyShop.TryMigrate(d.ShopLevels, d.BalanceVersion, g.Catalog, levels, out refund, out error))
                    {
                        return null;
                    }

                }
                else if (!V2LegacyShop.TryRetireTransporters(d.ShopLevels, d.BalanceVersion, levels, out refund, out error))
                {
                    return null;
                }

                refund = Math.Min(refund, Math.Max(0, d.WalletSpent)); // never more than was really spent

                foreach (var kv in levels)
                {
                    var item = g.Catalog.Find(kv.Key);
                    if (item == null || kv.Value < 0 || kv.Value > item.MaxLevel)
                    {
                        error = "shop item " + kv.Key;
                        return null;
                    }

                    g.Shop.Set(kv.Key, kv.Value);
                }

                g.Wallet.Restore(checked(d.WalletBalance + refund), d.WalletEarned, d.WalletSpent - refund);
                g.Tank.Restore(d.TankContent, d.TankProduced, d.TankOverflow);
                if (!g.Ledger.TryApplySnapshot(MigrateHolders(d.Ledger, old)))
                {
                    error = "ledger snapshot";
                    return null;
                }

                if (d.RareBonusPaidCents < 0 || d.ManualOriginals < 0 || d.AutomatedOriginals < 0
                    || (long)d.ManualOriginals + d.AutomatedOriginals > g.Ledger.BurnedOriginals)
                {
                    error = "contribution totals";
                    return null;
                }

                g._restoredRareBonusCents = d.RareBonusPaidCents;
                g.ManualOriginalsBurned = d.ManualOriginals;
                g.AutomatedOriginalsBurned = d.AutomatedOriginals;
                Array.Copy(d.ManualByHour, g.ManualByHour, HourBuckets);
                Array.Copy(d.AutomatedByHour, g.AutomatedByHour, HourBuckets);
                foreach (var c in d.ContainerPlacements)
                {
                    g.ContainerPlacements.Add((float[])c.Clone());
                }

                foreach (var p in d.DronePositions)
                {
                    g.DronePositions.Add((float[])p.Clone());
                }

                g.PlayerPose = d.PlayerPose != null ? (float[])d.PlayerPose.Clone() : new float[0];
                g.OxygenSec = d.OxygenSec;
                g.SelectedTool = old ? (int)V2ToolRules.FromLegacy(d.SelectedTool) : d.SelectedTool;
                g.LegacyRefundCents = old ? refund : checked(Math.Max(0, d.LegacyRefundCents) + refund);
                g.JustMigrated = old || refund > 0;
                g.RelayReadyAt = old || !(d.RelayReadyAt > 0) || double.IsInfinity(d.RelayReadyAt) ? 0
                    : Math.Min(d.RelayReadyAt, d.PlaySeconds + V2StatBlock.Start()[V2Stat.RelayCooldownSec]);
                g.TutorialFlags = d.TutorialFlags;
                g.LayoutVersion = d.LayoutVersion;

                g.PlaySeconds = d.PlaySeconds;
                g.RefreshStats();
                // a run saved before the charge existed continues with a full store; NaN and negative values read as empty
                g.DroneCharge = d.SchemaVersion < V2SaveData.Schema2006 ? g.DroneChargeCapacity
                    : d.DroneCharge > 0 ? Math.Min(d.DroneCharge, g.DroneChargeCapacity) : 0;
                if (d.CurrentSector != 0 && !g.IsSectorOpen(d.CurrentSector))
                {
                    error = "sector " + d.CurrentSector;
                    return null;
                }

                g.CurrentSector = d.CurrentSector;
                foreach (var m in d.Letters)
                {
                    if (string.IsNullOrEmpty(m.Id) || g.Mail.IsDelivered(m.Id))
                    {
                        continue;
                    }

                    g.Mail.Delivered.Add(m.Id);
                    g.Mail.DeliveredAt[m.Id] = m.At > 0 ? Math.Min(m.At, d.PlaySeconds) : 0; // never in the future, or no letter would come again
                    if (m.Read)
                    {
                        g.Mail.Read.Add(m.Id);
                    }

                    if (!string.IsNullOrEmpty(m.Answer))
                    {
                        g.Mail.Choices[m.Id] = m.Answer;
                    }
                }

                g.Endgame.Restore((V2EndState)d.EndState);
                g.Endgame.Update(g);
                return g;
            }
            catch (ArgumentException ex)
            {
                error = ex.Message;
                return null;
            }
            catch (OverflowException ex)
            {
                error = ex.Message;
                return null;
            }
        }
    }
}
