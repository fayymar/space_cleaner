using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Authoritative lifecycle of a piece of debris (master plan 3.2). A piece is either an original ID or a part cut from one.
    /// <c>Burned</c> and <c>Split</c> are absorbing states: nothing can leave them, which is what makes rewards exactly-once.
    /// </summary>
    public enum V2PieceState : byte
    {
        InWorld = 0,
        Reserved = 1,
        Carried = 2,
        InContainer = 3,
        // 4 was InFurnaceQueue until V2.1. Processing is instant now; the number stays unused so stored states keep their meaning.
        Burned = 5,
        /// <summary>The piece was cut; its value now lives in its parts.</summary>
        Split = 6,
    }

    /// <summary>The furnace multiplier applied at the moment of delivery (processing is instant, so nothing is ever "in flight").</summary>
    public readonly struct V2FurnaceSnapshot
    {
        public readonly int CreditYieldBp;
        /// <summary>V2.4: fuel multiplier. The same upgrade line raises both; the base x1 always fills the tank from the whole field.</summary>
        public readonly int FuelYieldBp;

        public V2FurnaceSnapshot(int creditYieldBp, int fuelYieldBp = V2Units.BasisPoints)
        {
            CreditYieldBp = creditYieldBp;
            FuelYieldBp = fuelYieldBp;
        }

        public static V2FurnaceSnapshot Base => new V2FurnaceSnapshot(V2Units.BasisPoints);
    }

    /// <summary>Result of burning one piece. All amounts are the amounts actually applied.</summary>
    public readonly struct V2BurnReceipt
    {
        public readonly int Piece;
        public readonly int OriginalId;
        public readonly long CreditsCents;
        public readonly long RareBonusCents;
        public readonly long FuelProducedMilli;
        public readonly long FuelAddedToTankMilli;
        public readonly bool CompletedOriginal;
        public readonly V2Rare Rare;

        /// <summary>Credits paid for the fuel that did not fit into the full tank (fixed rate, the furnace yield is NOT applied).</summary>
        public readonly long OverflowCreditsCents;

        /// <summary>V2.2: who took the original out of the field first (sequential attribution, one owner per original).</summary>
        public readonly V2Collector CollectedBy;

        public V2BurnReceipt(int piece, int originalId, long creditsCents, long rareBonusCents, long fuelProducedMilli,
            long fuelAddedToTankMilli, bool completedOriginal, V2Rare rare, long overflowCreditsCents = 0, V2Collector collectedBy = V2Collector.None)
        {
            CollectedBy = collectedBy;
            Piece = piece;
            OriginalId = originalId;
            CreditsCents = creditsCents;
            RareBonusCents = rareBonusCents;
            FuelProducedMilli = fuelProducedMilli;
            FuelAddedToTankMilli = fuelAddedToTankMilli;
            CompletedOriginal = completedOriginal;
            Rare = rare;
            OverflowCreditsCents = overflowCreditsCents;
        }

        public long FuelOverflowMilli => FuelProducedMilli - FuelAddedToTankMilli;
        public long TotalCreditsCents => CreditsCents + RareBonusCents + OverflowCreditsCents;
    }

    /// <summary>
    /// V2.2 attribution of the work: the first holder that took an original out of the field (the player or the automation:
    /// drones and buoys). A transporter hauling the player's container does not change it, so nothing is counted twice.
    /// </summary>
    public enum V2Collector : byte
    {
        None = 0,
        Player = 1,
        Automation = 2,
    }

    /// <summary>Fuel tank for the trip home. Never spent; capacity is fixed at game start and is not purchasable.</summary>
    public sealed class V2FuelTank
    {
        public V2FuelTank(long capacityMilli)
        {
            if (capacityMilli <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacityMilli));
            }

            CapacityMilli = capacityMilli;
        }

        public long CapacityMilli { get; }
        public long ContentMilli { get; private set; }
        /// <summary>Everything the furnace ever produced, including what did not fit.</summary>
        public long TotalProducedMilli { get; private set; }
        /// <summary>Produced fuel that exceeded the capacity. Never credited, never carried over.</summary>
        public long OverflowMilli { get; private set; }
        public bool IsFull => ContentMilli >= CapacityMilli;
        public long RoomMilli => CapacityMilli - ContentMilli;
        public double Fraction => (double)ContentMilli / CapacityMilli;

        /// <summary>Adds produced fuel, clamped to the capacity. Returns the amount that fit.</summary>
        public long Add(long producedMilli)
        {
            if (producedMilli < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(producedMilli));
            }

            long room = CapacityMilli - ContentMilli;
            long fit = Math.Min(room, producedMilli);
            ContentMilli += fit;
            TotalProducedMilli += producedMilli;
            OverflowMilli += producedMilli - fit;
            return fit;
        }

        internal void Restore(long content, long produced, long overflow)
        {
            if (content < 0 || content > CapacityMilli || produced < content || overflow < 0)
            {
                throw new ArgumentException("Inconsistent saved tank.");
            }

            ContentMilli = content;
            TotalProducedMilli = produced;
            OverflowMilli = overflow;
        }
    }

    /// <summary>Credits balance in cents. A failed operation changes nothing.</summary>
    public sealed class V2Wallet
    {
        public long CreditsCents { get; private set; }
        public long TotalEarnedCents { get; private set; }
        public long TotalSpentCents { get; private set; }
        public long WholeCredits => V2Units.CentsToCredits(CreditsCents);

        public bool CanAdd(long cents) => cents >= 0 && SafeMath.TryAdd(CreditsCents, cents, out _) && SafeMath.TryAdd(TotalEarnedCents, cents, out _);

        public bool TryAdd(long cents)
        {
            if (cents < 0 || !SafeMath.TryAdd(CreditsCents, cents, out long balance) || !SafeMath.TryAdd(TotalEarnedCents, cents, out long earned))
            {
                return false;
            }

            CreditsCents = balance;
            TotalEarnedCents = earned;
            return true;
        }

        public bool TrySpend(long cents)
        {
            if (cents <= 0 || CreditsCents < cents)
            {
                return false;
            }

            CreditsCents -= cents;
            TotalSpentCents += cents;
            return true;
        }

        internal void Restore(long balance, long earned, long spent)
        {
            if (balance < 0 || earned < 0 || spent < 0 || balance != earned - spent)
            {
                throw new ArgumentException("Inconsistent saved wallet.");
            }

            CreditsCents = balance;
            TotalEarnedCents = earned;
            TotalSpentCents = spent;
        }
    }

    /// <summary>
    /// Per-piece authoritative state for the 100,000 original IDs plus the parts cut from them.
    /// Pieces 0..N-1 are the original IDs; cutting appends parts at N, N+1, ... Memory is O(N + parts): a few arrays, no per-object GameObjects.
    /// Base credits, fuel and volume are conserved by cutting (largest-remainder apportionment), and the rare bonus
    /// is paid exactly once, when the last outstanding part of the original ID is burned.
    /// </summary>
    public sealed class V2Ledger
    {
        private readonly V2WorldConfig _config;
        private readonly int _originalCount;
        private readonly List<byte> _state = new List<byte>();
        private readonly List<int> _owner = new List<int>();
        private readonly List<int> _root = new List<int>();
        private readonly List<long> _credits = new List<long>();
        private readonly List<long> _fuel = new List<long>();
        private readonly List<int> _volume = new List<int>();
        private readonly List<V2Rare> _rare = new List<V2Rare>();
        private readonly int[] _outstanding;
        private readonly V2DebrisSpec[] _specs;
        private readonly byte[] _collectedBy;

        /// <summary>Owners below this value are the player (hands, tools, the player's containers); drones and buoys are above it.</summary>
        public const int AutomationOwnerBase = 1000;

        public static V2Collector CollectorOf(int owner) => owner <= 0 ? V2Collector.None : owner < AutomationOwnerBase ? V2Collector.Player : V2Collector.Automation;

        public V2Ledger(V2DebrisSpec[] world, V2WorldConfig config)
        {
            _config = config;
            _originalCount = world.Length;
            _outstanding = new int[world.Length];
            _specs = world;
            _collectedBy = new byte[world.Length];
            for (int i = 0; i < world.Length; i++)
            {
                if (world[i].Id != i)
                {
                    throw new ArgumentException("World IDs must be 0..N-1 in order.");
                }

                _state.Add((byte)V2PieceState.InWorld);
                _owner.Add(0);
                _root.Add(i);
                _credits.Add(world[i].BaseCreditsCents);
                _fuel.Add(world[i].BaseFuelMilli);
                _volume.Add(world[i].VolumeLiters);
                _rare.Add(world[i].Rare);
                _outstanding[i] = 1;
            }
        }

        public int OriginalCount => _originalCount;
        public int PieceCount => _state.Count;

        /// <summary>Presentation hook: a piece entered or left the visible world states (InWorld/Reserved), or was created by a cut. Never affects rules.</summary>
        public Action<int> VisibilityChanged;

        /// <summary>
        /// Index hook: an ORIGINAL piece became free in the field (true) or stopped being free (false: reserved, taken, cut).
        /// The field's spatial index keeps per-chunk counts with it so searches skip empty chunks. Not raised by snapshot loads
        /// (consumers rebuild after a load).
        /// </summary>
        public Action<int, bool> FieldPresenceChanged;

        private void Presence(int piece, bool free)
        {
            if (piece < _originalCount)
            {
                FieldPresenceChanged?.Invoke(piece, free);
            }
        }

        /// <summary>True while the piece floats in the field (free or reserved by a drone that has not reached it yet).</summary>
        public bool IsInField(int piece) => IsValidPiece(piece) && (StateOf(piece) == V2PieceState.InWorld || StateOf(piece) == V2PieceState.Reserved);
        public int BurnedOriginals { get; private set; }
        public int PartsBurned { get; private set; }
        public long BaseCreditsBurnedCents { get; private set; }
        public long BaseFuelBurnedMilli { get; private set; }

        public V2PieceState StateOf(int piece) => (V2PieceState)_state[piece];
        public int OwnerOf(int piece) => _owner[piece];
        public int RootOf(int piece) => _root[piece];
        public long BaseCreditsOf(int piece) => _credits[piece];
        public long BaseFuelOf(int piece) => _fuel[piece];
        public int VolumeLitersOf(int piece) => _volume[piece];
        public V2Rare RareOf(int piece) => _rare[piece];

        /// <summary>V2.2: size class of the piece (parts of an old cut original keep the original's class).</summary>
        public V2SizeClass SizeOf(int piece) => _specs[_root[piece]].Size;

        public bool IsMetal(int piece) => _specs[_root[piece]].IsMetal;

        public V2Collector CollectedBy(int originalId) => (V2Collector)_collectedBy[originalId];
        public int OutstandingParts(int originalId) => _outstanding[originalId];
        public bool IsOriginalComplete(int originalId) => _outstanding[originalId] == 0;
        public int RemainingOriginals => _originalCount - BurnedOriginals;

        public bool IsValidPiece(int piece) => piece >= 0 && piece < _state.Count;

        /// <summary>Pieces that still need burning: the exact quantity the endgame must see at zero.</summary>
        public int UnburnedPieces()
        {
            int n = 0;
            for (int i = 0; i < _state.Count; i++)
            {
                var s = (V2PieceState)_state[i];
                if (s != V2PieceState.Burned && s != V2PieceState.Split)
                {
                    n++;
                }
            }

            return n;
        }

        public bool TryReserve(int piece, int owner)
        {
            if (!IsValidPiece(piece) || owner <= 0 || StateOf(piece) != V2PieceState.InWorld)
            {
                return false;
            }

            _state[piece] = (byte)V2PieceState.Reserved;
            _owner[piece] = owner;
            Presence(piece, false);
            return true;
        }

        public bool TryRelease(int piece, int owner)
        {
            if (!IsValidPiece(piece) || StateOf(piece) != V2PieceState.Reserved || _owner[piece] != owner)
            {
                return false;
            }

            _state[piece] = (byte)V2PieceState.InWorld;
            _owner[piece] = 0;
            Presence(piece, true);
            return true;
        }

        /// <summary>Takes a free piece, or one the same owner reserved. Anyone else's reservation blocks it (no double capture).</summary>
        public bool TryPickUp(int piece, int owner)
        {
            if (!IsValidPiece(piece) || owner <= 0)
            {
                return false;
            }

            var s = StateOf(piece);
            bool free = s == V2PieceState.InWorld;
            bool mine = s == V2PieceState.Reserved && _owner[piece] == owner;
            if (!free && !mine)
            {
                return false;
            }

            _state[piece] = (byte)V2PieceState.Carried;
            _owner[piece] = owner;
            if (free)
            {
                Presence(piece, false);
            }

            int root = _root[piece];
            if (_collectedBy[root] == (byte)V2Collector.None)
            {
                _collectedBy[root] = (byte)CollectorOf(owner); // first take out of the field decides the attribution
            }

            VisibilityChanged?.Invoke(piece);
            return true;
        }

        /// <summary>
        /// Puts a carried piece back into the world (the player let go of it, or ran out of oxygen). Only the carrier can drop it;
        /// nothing is paid and the piece can be picked up again by anyone.
        /// </summary>
        public bool TryDrop(int piece, int owner)
        {
            if (!IsValidPiece(piece) || owner <= 0 || StateOf(piece) != V2PieceState.Carried || _owner[piece] != owner)
            {
                return false;
            }

            _state[piece] = (byte)V2PieceState.InWorld;
            _owner[piece] = 0;
            Presence(piece, true);
            if (_root[piece] == piece)
            {
                _collectedBy[piece] = (byte)V2Collector.None; // back in the field: whoever takes it next did the work
            }

            VisibilityChanged?.Invoke(piece);
            return true;
        }

        public bool TryStoreInContainer(int piece, int owner, int containerId)
        {
            if (!IsValidPiece(piece) || StateOf(piece) != V2PieceState.Carried || _owner[piece] != owner || containerId <= 0)
            {
                return false;
            }

            _state[piece] = (byte)V2PieceState.InContainer;
            _owner[piece] = -containerId;
            return true;
        }

        public bool TryTakeFromContainer(int piece, int containerId, int newOwner)
        {
            if (!IsValidPiece(piece) || StateOf(piece) != V2PieceState.InContainer || _owner[piece] != -containerId || newOwner <= 0)
            {
                return false;
            }

            _state[piece] = (byte)V2PieceState.Carried;
            _owner[piece] = newOwner;
            return true;
        }

        /// <summary>The largest number of parts a piece can be cut into: every part must keep at least 1 cent, 1 milli-fuel and 1 liter.</summary>
        public int MaxParts(int piece)
        {
            long m = Math.Min(_credits[piece], Math.Min(_fuel[piece], _volume[piece]));
            return (int)Math.Min(m, 64);
        }

        /// <summary>
        /// Cuts an unqueued piece into <c>weights.Length</c> parts. Credits, fuel and volume are apportioned so the sum of the parts
        /// equals the parent exactly; the parent becomes <c>Split</c>. The original ID stays uncompleted until every part is burned.
        /// The parts inherit the parent's state and owner. Fails (changing nothing) for burned, already split or too small pieces.
        /// </summary>
        public bool TryCut(int piece, long[] weights, out int[] parts)
        {
            parts = null;
            if (!IsValidPiece(piece) || weights == null || weights.Length < 2)
            {
                return false;
            }

            var s = StateOf(piece);
            if (s == V2PieceState.Burned || s == V2PieceState.Split)
            {
                return false;
            }

            if (weights.Length > MaxParts(piece))
            {
                return false;
            }

            long[] credits = V2Units.Apportion(_credits[piece], weights, true);
            long[] fuel = V2Units.Apportion(_fuel[piece], weights, true);
            long[] volume = V2Units.Apportion(_volume[piece], weights, true);
            int root = _root[piece];
            var created = new int[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                created[i] = _state.Count;
                _state.Add(_state[piece]);
                _owner.Add(_owner[piece]);
                _root.Add(root);
                _credits.Add(credits[i]);
                _fuel.Add(fuel[i]);
                _volume.Add((int)volume[i]);
                _rare.Add(_rare[piece]);
            }

            if (s == V2PieceState.InWorld)
            {
                Presence(piece, false);
            }

            _state[piece] = (byte)V2PieceState.Split;
            _outstanding[root] += weights.Length - 1;
            parts = created;
            if (VisibilityChanged != null)
            {
                VisibilityChanged(piece);
                foreach (int p in created)
                {
                    VisibilityChanged(p);
                }
            }

            return true;
        }

        /// <summary>
        /// Instantly burns a piece the owner holds (state Carried), exactly once, as ONE atomic transaction:
        /// credits = floor(base * credit yield); fuel = floor(base fuel * fuel yield); the rare bonus is
        /// floor(bonus * yield) and is paid only with the last outstanding part of the original ID; fuel that does not fit into the
        /// tank is converted to credits at <paramref name="overflowCentsPerFuelMilli"/> (yield NOT applied).
        /// Every amount is computed and checked before anything changes; on any failure nothing changes and false is returned.
        /// </summary>
        internal bool TryBurnHeld(int piece, int owner, V2FurnaceSnapshot snapshot, V2FuelTank tank, V2Wallet wallet,
            long overflowCentsPerFuelMilli, out V2BurnReceipt receipt)
        {
            receipt = default;
            if (!IsValidPiece(piece) || owner <= 0 || StateOf(piece) != V2PieceState.Carried || _owner[piece] != owner)
            {
                return false;
            }

            if (!V2Units.TryApplyBasisPoints(_credits[piece], snapshot.CreditYieldBp, out long credits))
            {
                return false;
            }

            if (!V2Units.TryApplyBasisPoints(_fuel[piece], snapshot.FuelYieldBp, out long fuelProduced))
            {
                return false;
            }

            int root = _root[piece];
            bool last = _outstanding[root] == 1;
            long rareBonus = 0;
            if (last && _rare[piece] != V2Rare.None
                && !V2Units.TryApplyBasisPoints(_config.RareDef(_rare[piece]).BonusCents, snapshot.CreditYieldBp, out rareBonus))
            {
                return false;
            }

            long fit = Math.Min(tank.RoomMilli, fuelProduced);
            long overflow = fuelProduced - fit;
            if (!SafeMath.TryMultiply(overflow, overflowCentsPerFuelMilli, out long overflowCredits)
                || !SafeMath.TryAdd(credits, rareBonus, out long sum) || !SafeMath.TryAdd(sum, overflowCredits, out long total)
                || !wallet.CanAdd(total))
            {
                return false;
            }

            // commit (nothing below can fail)
            tank.Add(fuelProduced);
            wallet.TryAdd(total);
            _state[piece] = (byte)V2PieceState.Burned;
            _owner[piece] = 0;
            _outstanding[root] -= 1;
            PartsBurned++;
            BaseCreditsBurnedCents += _credits[piece];
            BaseFuelBurnedMilli += _fuel[piece];
            if (last)
            {
                BurnedOriginals++;
            }

            receipt = new V2BurnReceipt(piece, root, credits, rareBonus, fuelProduced, fit, last, _rare[piece], overflowCredits, (V2Collector)_collectedBy[root]);
            return true;
        }

        // ---- save/restore support (compact: only non-trivial pieces are stored) ----

        /// <summary>
        /// Captures a compact snapshot: a burned bitset for the original IDs plus full records for every original that was cut
        /// and is still unfinished. Pieces in flight (reserved / carried / in a container or buoy) are stored as
        /// <c>InWorld</c>: nothing is lost or paid twice, the player simply has to pick them up again.
        /// </summary>
        public V2LedgerSnapshot ExportSnapshot()
        {
            var snap = new V2LedgerSnapshot
            {
                OriginalCount = _originalCount,
                BurnedBits = new byte[(_originalCount + 7) / 8],
                BurnedOriginals = BurnedOriginals,
                PartsBurned = PartsBurned,
                BaseCreditsBurnedCents = BaseCreditsBurnedCents,
                BaseFuelBurnedMilli = BaseFuelBurnedMilli,
            };
            for (int i = 0; i < _originalCount; i++)
            {
                if (_outstanding[i] == 0)
                {
                    snap.BurnedBits[i >> 3] |= (byte)(1 << (i & 7));
                }
            }

            // Originals that were cut and are unfinished: store every piece that belongs to them.
            var cutRoots = new HashSet<int>();
            for (int p = _originalCount; p < _state.Count; p++)
            {
                if (_outstanding[_root[p]] > 0)
                {
                    cutRoots.Add(_root[p]);
                }
            }

            for (int p = 0; p < _state.Count; p++)
            {
                int root = _root[p];
                if (!cutRoots.Contains(root))
                {
                    continue;
                }

                var st = (V2PieceState)_state[p];
                if (st != V2PieceState.Burned && st != V2PieceState.Split)
                {
                    st = V2PieceState.InWorld;
                }

                snap.Pieces.Add(new V2PieceRecord
                {
                    Index = p,
                    Root = root,
                    State = (byte)st,
                    CreditsCents = _credits[p],
                    FuelMilli = _fuel[p],
                    VolumeLiters = _volume[p],
                    Rare = (byte)_rare[p],
                });
            }

            // V2.2: originals held by the player, a tool, a container, a buoy or a drone are stored WITH their holder, so a load
            // puts them back where they were (no piece returns to its field cell, none is lost or duplicated). Reservations are
            // not stored: a reserved piece is still in the field and is simply searched again.
            for (int i = 0; i < _originalCount; i++)
            {
                var st = (V2PieceState)_state[i];
                if ((st == V2PieceState.Carried || st == V2PieceState.InContainer) && _outstanding[i] == 1 && !cutRoots.Contains(i))
                {
                    snap.Holders.Add(new V2HolderRecord { Index = i, State = (byte)st, Owner = _owner[i], CollectedBy = _collectedBy[i] });
                }
            }

            snap.TotalPieces = _state.Count;
            return snap;
        }

        /// <summary>Calls <paramref name="visit"/>(piece, state, owner) for every piece that is held (Carried or InContainer).</summary>
        public void ForEachHeld(Action<int, V2PieceState, int> visit)
        {
            for (int p = 0; p < _state.Count; p++)
            {
                var st = (V2PieceState)_state[p];
                if (st == V2PieceState.Carried || st == V2PieceState.InContainer)
                {
                    visit(p, st, _owner[p]);
                }
            }
        }

        /// <summary>Rebuilds the ledger of a freshly generated world from a snapshot. Returns false (leaving the ledger untouched) if inconsistent.</summary>
        public bool TryApplySnapshot(V2LedgerSnapshot snap)
        {
            if (snap == null || snap.OriginalCount != _originalCount || snap.BurnedBits == null || snap.BurnedBits.Length != (_originalCount + 7) / 8
                || _state.Count != _originalCount)
            {
                return false;
            }

            // validate before touching anything
            var recordsByRoot = new Dictionary<int, List<V2PieceRecord>>();
            foreach (var r in snap.Pieces)
            {
                // Export only ever writes InWorld, Burned or Split (pieces in flight are stored as InWorld).
                bool knownState = r.State == (byte)V2PieceState.InWorld || r.State == (byte)V2PieceState.Burned || r.State == (byte)V2PieceState.Split;
                if (r.Root < 0 || r.Root >= _originalCount || r.CreditsCents < 1 || r.FuelMilli < 1 || r.VolumeLiters < 1 || !knownState)
                {
                    return false;
                }

                if (!recordsByRoot.TryGetValue(r.Root, out var list))
                {
                    list = new List<V2PieceRecord>();
                    recordsByRoot[r.Root] = list;
                }

                list.Add(r);
            }

            int burned = 0;
            for (int i = 0; i < _originalCount; i++)
            {
                bool done = (snap.BurnedBits[i >> 3] & (1 << (i & 7))) != 0;
                if (done)
                {
                    burned++;
                    if (recordsByRoot.ContainsKey(i))
                    {
                        return false;
                    }
                }
            }

            if (burned != snap.BurnedOriginals)
            {
                return false;
            }

            var held = new HashSet<int>();
            foreach (var h in snap.Holders)
            {
                bool carried = h.State == (byte)V2PieceState.Carried && h.Owner > 0;
                bool stored = h.State == (byte)V2PieceState.InContainer && h.Owner < 0;
                if (h.Index < 0 || h.Index >= _originalCount || (!carried && !stored) || h.CollectedBy > (byte)V2Collector.Automation
                    || (snap.BurnedBits[h.Index >> 3] & (1 << (h.Index & 7))) != 0 || recordsByRoot.ContainsKey(h.Index) || !held.Add(h.Index))
                {
                    return false; // a burned, cut or duplicated holder record would pay or show an object twice
                }
            }

            foreach (var kv in recordsByRoot)
            {
                long credits = 0, fuel = 0, volume = 0;
                int live = 0;
                foreach (var r in kv.Value)
                {
                    if (r.State == (byte)V2PieceState.Split)
                    {
                        continue;
                    }

                    if (r.State == (byte)V2PieceState.Burned)
                    {
                        continue;
                    }

                    live++;
                    credits += r.CreditsCents;
                    fuel += r.FuelMilli;
                    volume += r.VolumeLiters;
                }

                if (live == 0 || credits > _credits[kv.Key] || fuel > _fuel[kv.Key] || volume > _volume[kv.Key])
                {
                    return false;
                }
            }

            // apply
            for (int i = 0; i < _originalCount; i++)
            {
                if ((snap.BurnedBits[i >> 3] & (1 << (i & 7))) != 0)
                {
                    _state[i] = (byte)V2PieceState.Burned;
                    _outstanding[i] = 0;
                }
            }

            // cut originals: records keep their relative order; the original piece index (== root) stays at its slot
            var indexMap = new Dictionary<int, int>();
            var ordered = new List<V2PieceRecord>(snap.Pieces);
            ordered.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach (var r in ordered)
            {
                if (r.Index == r.Root)
                {
                    indexMap[r.Index] = r.Index;
                    _state[r.Index] = r.State;
                    _credits[r.Index] = r.CreditsCents;
                    _fuel[r.Index] = r.FuelMilli;
                    _volume[r.Index] = r.VolumeLiters;
                }
            }

            foreach (var r in ordered)
            {
                if (r.Index == r.Root)
                {
                    continue;
                }

                indexMap[r.Index] = _state.Count;
                _state.Add(r.State);
                _owner.Add(0);
                _root.Add(r.Root);
                _credits.Add(r.CreditsCents);
                _fuel.Add(r.FuelMilli);
                _volume.Add(r.VolumeLiters);
                _rare.Add((V2Rare)r.Rare);
            }

            foreach (var kv in recordsByRoot)
            {
                int outstanding = 0;
                foreach (var r in kv.Value)
                {
                    if (r.State != (byte)V2PieceState.Burned && r.State != (byte)V2PieceState.Split)
                    {
                        outstanding++;
                    }
                }

                _outstanding[kv.Key] = outstanding;
            }

            foreach (var h in snap.Holders)
            {
                _state[h.Index] = h.State;
                _owner[h.Index] = h.Owner;
                _collectedBy[h.Index] = h.CollectedBy;
            }

            BurnedOriginals = snap.BurnedOriginals;
            PartsBurned = snap.PartsBurned;
            BaseCreditsBurnedCents = snap.BaseCreditsBurnedCents;
            BaseFuelBurnedMilli = snap.BaseFuelBurnedMilli;
            return true;
        }


        public IEnumerable<int> BurnedOriginalIds()
        {
            for (int i = 0; i < _originalCount; i++)
            {
                if (_outstanding[i] == 0)
                {
                    yield return i;
                }
            }
        }
    }

    /// <summary>One stored piece (an original that was cut, or one of its parts).</summary>
    public sealed class V2PieceRecord
    {
        public int Index;
        public int Root;
        public byte State;
        public long CreditsCents;
        public long FuelMilli;
        public int VolumeLiters;
        public byte Rare;
    }

    /// <summary>V2.2: an original that is held (by the player, a tool, a container, a buoy or a drone) when the game is saved.</summary>
    public sealed class V2HolderRecord
    {
        public int Index;
        public byte State;
        public int Owner;
        public byte CollectedBy;
    }

    /// <summary>Compact ledger snapshot: ~12.5 KB bitset plus records of unfinished cut originals (old saves) and of held originals.</summary>
    public sealed class V2LedgerSnapshot
    {
        public int OriginalCount;
        public int TotalPieces;
        public byte[] BurnedBits;
        public int BurnedOriginals;
        public int PartsBurned;
        public long BaseCreditsBurnedCents;
        public long BaseFuelBurnedMilli;
        public readonly List<V2PieceRecord> Pieces = new List<V2PieceRecord>();
        public readonly List<V2HolderRecord> Holders = new List<V2HolderRecord>();
    }
}
