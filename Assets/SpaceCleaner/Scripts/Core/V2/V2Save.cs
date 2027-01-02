using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SpaceCleaner.Core.V2
{
    /// <summary>All persisted V2 state. Legacy saves (schema 7, <c>space_cleaner_slot0.sav</c>) are never read or written by V2.</summary>
    public sealed class V2SaveData
    {
        /// <summary>
        /// V2 schema numbers start above the legacy range so the two can never be confused.
        /// 2002 (V2.1): instant furnace (no queue, yield-only branch), 750 rares, buoys, contribution and rare-bonus totals.
        /// 2003 (V2.2): pieces instead of litres, no cutter, ship in the centre (new layout), five tools, containers, heavy drones;
        /// holders are saved (backpack, tools, containers, buoys, drones keep their cargo), plus the player pose and oxygen.
        /// V2.2 writes its own file (<see cref="V2SaveStore.DefaultFileName"/>), so a V2.1 save (2002) is never overwritten:
        /// its shop lines, world fingerprint and field layout no longer exist, so it is not migrated (docs/V22_FINAL_REPORT.md).
        /// </summary>
        /// 2004 (V2.3): + the field layout version (2 = size layers). A 2003 save is still read: it keeps layout 1, so its
        /// remaining debris stays exactly where it was (no silent redistribution); it is written back as 2004 with layout 1.
        /// 2005 (V2.4): + the world version (V2.2 / V2.3 runs keep their generator), the relay recharge and the refund of retired
        /// purchases. 2003 and 2004 are read once from their own files, converted (<see cref="V2Game.TryRestore"/>) and continue in the V2.4 file.
        /// 2006 (v2.4.5): + the drone charge. A 2005 save continues in the same file with a full charge.
        /// 2007: + the sector the ship is in (layout 3). Older runs continue as one field.
        /// 2008: + the letters (arrived, read, answered). Older runs start with an empty mailbox.
        public const int CurrentSchema = 2008;
        public const int Schema2007 = 2007;
        public const int Schema2006 = 2006;
        public const int Schema2005 = 2005;
        public const int Schema2004 = 2004;
        public const int Schema2003 = 2003;
        public const int PreviousSchema = 2002;

        /// <summary>True for every schema this build can read.</summary>
        public static bool IsReadable(int schema) => schema == CurrentSchema || schema == Schema2007 || schema == Schema2006 || schema == Schema2005 || schema == Schema2004 || schema == Schema2003;

        public int SchemaVersion;
        public ulong Seed;
        public int RareCount;
        public int TotalCount;
        public int RunIndex;
        public double PlaySeconds;
        public ulong WorldFingerprint;
        public long WalletBalance, WalletEarned, WalletSpent;
        public long TankContent, TankProduced, TankOverflow;
        public int EndState;
        public readonly SortedDictionary<string, int> ShopLevels = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public V2LedgerSnapshot Ledger;
        // ---- 2002 ----
        public long RareBonusPaidCents;
        public int ManualOriginals;
        public int AutomatedOriginals;
        /// <summary>Legacy (V2.1–V2.3): placed buoys (index, x, y, z). Read from old saves, always empty in new ones.</summary>
        public readonly List<float[]> BuoyPlacements = new List<float[]>();
        // ---- 2003 ----
        public string BalanceVersion = "";
        public readonly int[] ManualByHour = new int[V2Game.HourBuckets];
        public readonly int[] AutomatedByHour = new int[V2Game.HourBuckets];
        /// <summary>Storage containers: (index, mode, x, y, z) in field coordinates.</summary>
        public readonly List<float[]> ContainerPlacements = new List<float[]>();
        /// <summary>Drones: (owner, x, y, z) in field coordinates; their cargo is in the ledger holders.</summary>
        public readonly List<float[]> DronePositions = new List<float[]>();
        /// <summary>Player pose (world x, y, z, yaw, pitch) or empty (start in the ship).</summary>
        public float[] PlayerPose = new float[0];
        public double OxygenSec = -1;
        public int SelectedTool;
        public long TutorialFlags;
        // ---- 2004 ----
        /// <summary>Field layout version of the run (<see cref="V2FieldConfig.LayoutVersion"/>); 1 for every 2003 save.</summary>
        public int LayoutVersion = 1;
        // ---- 2005 ----
        /// <summary>Generator version of the world; every 2003 and 2004 save is a <see cref="V2WorldConfig.LegacyVersion"/> world.</summary>
        public string WorldVersion = V2WorldConfig.LegacyVersion;
        /// <summary>Play time (seconds) at which the quantum relay is charged again.</summary>
        public double RelayReadyAt;
        /// <summary>Credits (cents) returned for purchases that left the shop, when an old run was converted.</summary>
        public long LegacyRefundCents;
        // ---- 2006 ----
        /// <summary>Field objects the drones may still fetch.</summary>
        public double DroneCharge;
        // ---- 2007 ----
        public int CurrentSector;
        // ---- 2008 ----
        /// <summary>Letters in the order of arrival.</summary>
        public readonly List<V2LetterRecord> Letters = new List<V2LetterRecord>();
    }

    /// <summary>One letter that has arrived.</summary>
    public struct V2LetterRecord
    {
        public string Id;
        /// <summary>Play time of arrival, seconds.</summary>
        public double At;
        public bool Read;
        /// <summary>Id of the answer given, or empty.</summary>
        public string Answer;
    }

    /// <summary>Binary codec: magic "SCV2", schema, payload, FNV-1a 64 checksum. Decoding never throws on corrupt input.</summary>
    public static class V2SaveCodec
    {
        private static readonly byte[] Magic = { (byte)'S', (byte)'C', (byte)'V', (byte)'2' };
        private const int MaxPieces = 5_000_000;
        private const int MaxShopEntries = 1000;
        private const int MaxLetters = 1000;

        public static byte[] Encode(V2SaveData d)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(Magic);
                w.Write(d.SchemaVersion);
                w.Write(d.Seed);
                w.Write(d.RareCount);
                w.Write(d.TotalCount);
                w.Write(d.RunIndex);
                w.Write(d.PlaySeconds);
                w.Write(d.WorldFingerprint);
                w.Write(d.WalletBalance);
                w.Write(d.WalletEarned);
                w.Write(d.WalletSpent);
                w.Write(d.TankContent);
                w.Write(d.TankProduced);
                w.Write(d.TankOverflow);
                w.Write(d.EndState);
                w.Write(d.ShopLevels.Count);
                foreach (var kv in d.ShopLevels)
                {
                    w.Write(kv.Key);
                    w.Write(kv.Value);
                }

                var l = d.Ledger;
                w.Write(l.OriginalCount);
                w.Write(l.TotalPieces);
                w.Write(l.BurnedOriginals);
                w.Write(l.PartsBurned);
                w.Write(l.BaseCreditsBurnedCents);
                w.Write(l.BaseFuelBurnedMilli);
                w.Write(l.BurnedBits.Length);
                w.Write(l.BurnedBits);
                w.Write(l.Pieces.Count);
                foreach (var p in l.Pieces)
                {
                    w.Write(p.Index);
                    w.Write(p.Root);
                    w.Write(p.State);
                    w.Write(p.CreditsCents);
                    w.Write(p.FuelMilli);
                    w.Write(p.VolumeLiters);
                    w.Write(p.Rare);
                }

                w.Write(d.RareBonusPaidCents);
                w.Write(d.ManualOriginals);
                w.Write(d.AutomatedOriginals);
                w.Write(d.BuoyPlacements.Count);
                foreach (var b in d.BuoyPlacements)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        w.Write(b[i]);
                    }
                }

                // ---- 2003 ----
                w.Write(d.BalanceVersion ?? "");
                w.Write(l.Holders.Count);
                foreach (var h in l.Holders)
                {
                    w.Write(h.Index);
                    w.Write(h.State);
                    w.Write(h.Owner);
                    w.Write(h.CollectedBy);
                }

                for (int i = 0; i < V2Game.HourBuckets; i++)
                {
                    w.Write(d.ManualByHour[i]);
                    w.Write(d.AutomatedByHour[i]);
                }

                WriteRows(w, d.ContainerPlacements, 5);
                WriteRows(w, d.DronePositions, 4);
                w.Write(d.PlayerPose.Length);
                foreach (float v in d.PlayerPose)
                {
                    w.Write(v);
                }

                w.Write(d.OxygenSec);
                w.Write(d.SelectedTool);
                w.Write(d.TutorialFlags);
                if (d.SchemaVersion >= V2SaveData.Schema2004)
                {
                    w.Write(d.LayoutVersion); // ---- 2004 ----
                }

                if (d.SchemaVersion >= V2SaveData.Schema2005)
                {
                    w.Write(d.WorldVersion ?? ""); // ---- 2005 ----
                    w.Write(d.RelayReadyAt);
                    w.Write(d.LegacyRefundCents);
                }

                if (d.SchemaVersion >= V2SaveData.Schema2006)
                {
                    w.Write(d.DroneCharge); // ---- 2006 ----
                }

                if (d.SchemaVersion >= V2SaveData.Schema2007)
                {
                    w.Write(d.CurrentSector); // ---- 2007 ----
                }

                if (d.SchemaVersion >= V2SaveData.CurrentSchema)
                {
                    w.Write(d.Letters.Count); // ---- 2008 ----
                    foreach (var m in d.Letters)
                    {
                        w.Write(m.Id ?? "");
                        w.Write(m.At);
                        w.Write(m.Read);
                        w.Write(m.Answer ?? "");
                    }
                }

                w.Flush();
                byte[] body = ms.ToArray();
                ulong hash = Fnv(body, body.Length);
                var all = new byte[body.Length + 8];
                Buffer.BlockCopy(body, 0, all, 0, body.Length);
                for (int i = 0; i < 8; i++)
                {
                    all[body.Length + i] = (byte)(hash >> (8 * i));
                }

                return all;
            }
        }

        public static bool TryDecode(byte[] bytes, out V2SaveData data, out string error)
        {
            data = null;
            error = null;
            if (bytes == null || bytes.Length < 4 + 4 + 8)
            {
                error = "too short";
                return false;
            }

            for (int i = 0; i < 4; i++)
            {
                if (bytes[i] != Magic[i])
                {
                    error = "not a V2 save (wrong magic)";
                    return false;
                }
            }

            int bodyLen = bytes.Length - 8;
            ulong stored = 0;
            for (int i = 0; i < 8; i++)
            {
                stored |= (ulong)bytes[bodyLen + i] << (8 * i);
            }

            if (stored != Fnv(bytes, bodyLen))
            {
                error = "checksum mismatch";
                return false;
            }

            try
            {
                using (var ms = new MemoryStream(bytes, 0, bodyLen))
                using (var r = new BinaryReader(ms, Encoding.UTF8))
                {
                    r.ReadBytes(4);
                    var d = new V2SaveData
                    {
                        SchemaVersion = r.ReadInt32(),
                    };
                    if (!V2SaveData.IsReadable(d.SchemaVersion))
                    {
                        error = "unsupported schema " + d.SchemaVersion;
                        return false;
                    }

                    d.Seed = r.ReadUInt64();
                    d.RareCount = r.ReadInt32();
                    d.TotalCount = r.ReadInt32();
                    d.RunIndex = r.ReadInt32();
                    d.PlaySeconds = r.ReadDouble();
                    d.WorldFingerprint = r.ReadUInt64();
                    d.WalletBalance = r.ReadInt64();
                    d.WalletEarned = r.ReadInt64();
                    d.WalletSpent = r.ReadInt64();
                    d.TankContent = r.ReadInt64();
                    d.TankProduced = r.ReadInt64();
                    d.TankOverflow = r.ReadInt64();
                    d.EndState = r.ReadInt32();
                    int shop = r.ReadInt32();
                    if (shop < 0 || shop > MaxShopEntries)
                    {
                        error = "bad shop count";
                        return false;
                    }

                    for (int i = 0; i < shop; i++)
                    {
                        string key = r.ReadString();
                        d.ShopLevels[key] = r.ReadInt32();
                    }

                    var l = new V2LedgerSnapshot
                    {
                        OriginalCount = r.ReadInt32(),
                        TotalPieces = r.ReadInt32(),
                        BurnedOriginals = r.ReadInt32(),
                        PartsBurned = r.ReadInt32(),
                        BaseCreditsBurnedCents = r.ReadInt64(),
                        BaseFuelBurnedMilli = r.ReadInt64(),
                    };
                    int bits = r.ReadInt32();
                    if (bits < 0 || bits > 1_000_000)
                    {
                        error = "bad bitset size";
                        return false;
                    }

                    l.BurnedBits = r.ReadBytes(bits);
                    int pieces = r.ReadInt32();
                    if (pieces < 0 || pieces > MaxPieces)
                    {
                        error = "bad piece count";
                        return false;
                    }

                    for (int i = 0; i < pieces; i++)
                    {
                        l.Pieces.Add(new V2PieceRecord
                        {
                            Index = r.ReadInt32(),
                            Root = r.ReadInt32(),
                            State = r.ReadByte(),
                            CreditsCents = r.ReadInt64(),
                            FuelMilli = r.ReadInt64(),
                            VolumeLiters = r.ReadInt32(),
                            Rare = r.ReadByte(),
                        });
                    }

                    d.Ledger = l;
                    d.RareBonusPaidCents = r.ReadInt64();
                    d.ManualOriginals = r.ReadInt32();
                    d.AutomatedOriginals = r.ReadInt32();
                    int buoys = r.ReadInt32();
                    if (buoys < 0 || buoys > 64)
                    {
                        error = "bad buoy count";
                        return false;
                    }

                    for (int i = 0; i < buoys; i++)
                    {
                        d.BuoyPlacements.Add(new[] { r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle() });
                    }

                    // ---- 2003 ----
                    d.BalanceVersion = r.ReadString();
                    int holders = r.ReadInt32();
                    if (holders < 0 || holders > l.OriginalCount)
                    {
                        error = "bad holder count";
                        return false;
                    }

                    for (int i = 0; i < holders; i++)
                    {
                        l.Holders.Add(new V2HolderRecord { Index = r.ReadInt32(), State = r.ReadByte(), Owner = r.ReadInt32(), CollectedBy = r.ReadByte() });
                    }

                    for (int i = 0; i < V2Game.HourBuckets; i++)
                    {
                        d.ManualByHour[i] = r.ReadInt32();
                        d.AutomatedByHour[i] = r.ReadInt32();
                    }

                    if (!ReadRows(r, d.ContainerPlacements, 5, 64) || !ReadRows(r, d.DronePositions, 4, 256))
                    {
                        error = "bad equipment rows";
                        return false;
                    }

                    int pose = r.ReadInt32();
                    if (pose < 0 || pose > 16)
                    {
                        error = "bad player pose";
                        return false;
                    }

                    d.PlayerPose = new float[pose];
                    for (int i = 0; i < pose; i++)
                    {
                        d.PlayerPose[i] = r.ReadSingle();
                    }

                    d.OxygenSec = r.ReadDouble();
                    d.SelectedTool = r.ReadInt32();
                    d.TutorialFlags = r.ReadInt64();
                    d.LayoutVersion = 1; // a 2003 save was generated by the V2.2 layout
                    if (d.SchemaVersion >= V2SaveData.Schema2004)
                    {
                        d.LayoutVersion = r.ReadInt32();
                        if (d.LayoutVersion < 1 || d.LayoutVersion > V2FieldConfig.CurrentLayoutVersion)
                        {
                            error = "unknown layout version " + d.LayoutVersion;
                            return false;
                        }
                    }

                    if (d.SchemaVersion >= V2SaveData.Schema2005)
                    {
                        d.WorldVersion = r.ReadString();
                        d.RelayReadyAt = r.ReadDouble();
                        d.LegacyRefundCents = r.ReadInt64();
                    }

                    if (d.SchemaVersion >= V2SaveData.Schema2006)
                    {
                        d.DroneCharge = r.ReadDouble();
                    }

                    if (d.SchemaVersion >= V2SaveData.Schema2007)
                    {
                        d.CurrentSector = r.ReadInt32();
                    }

                    if (d.SchemaVersion >= V2SaveData.CurrentSchema)
                    {
                        int letters = r.ReadInt32();
                        if (letters < 0 || letters > MaxLetters)
                        {
                            error = "bad letter count";
                            return false;
                        }

                        for (int i = 0; i < letters; i++)
                        {
                            d.Letters.Add(new V2LetterRecord { Id = r.ReadString(), At = r.ReadDouble(), Read = r.ReadBoolean(), Answer = r.ReadString() });
                        }
                    }

                    if (ms.Position != bodyLen)
                    {
                        error = "trailing data";
                        return false;
                    }

                    data = d;
                    return true;
                }
            }
            catch (EndOfStreamException)
            {
                error = "truncated";
                return false;
            }
            catch (IOException ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void WriteRows(BinaryWriter w, List<float[]> rows, int width)
        {
            w.Write(rows.Count);
            foreach (var row in rows)
            {
                for (int i = 0; i < width; i++)
                {
                    w.Write(i < row.Length ? row[i] : 0f);
                }
            }
        }

        private static bool ReadRows(BinaryReader r, List<float[]> into, int width, int max)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > max)
            {
                return false;
            }

            for (int i = 0; i < n; i++)
            {
                var row = new float[width];
                for (int k = 0; k < width; k++)
                {
                    row[k] = r.ReadSingle();
                }

                into.Add(row);
            }

            return true;
        }

        private static ulong Fnv(byte[] b, int len)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < len; i++)
            {
                h ^= b[i];
                h *= 1099511628211UL;
            }

            return h;
        }
    }

    /// <summary>File access for V2 saves: its own file name, atomic replace, and a hard refusal to touch legacy save files.</summary>
    public static class V2SaveStore
    {
        public const string FilePrefix = "space_cleaner_v2_";
        /// <summary>
        /// V2.4 profile (schema 2005 and 2006). This build writes only its own file: the V2.3 or V2.2 file is read once to continue that run
        /// (it keeps its world and layout), never written; the V2.1 file is never touched at all.
        /// </summary>
        public const string DefaultFileName = "space_cleaner_v2_4_slot0.sav";
        public const string V23FileName = "space_cleaner_v2_3_slot0.sav";
        public const string V22FileName = "space_cleaner_v2_2_slot0.sav";
        public const string V21FileName = "space_cleaner_v2_slot0.sav";

        public static bool IsV2FileName(string fileName) => fileName != null && fileName.StartsWith(FilePrefix, StringComparison.Ordinal) && fileName.EndsWith(".sav", StringComparison.Ordinal);

        /// <summary>Profiles of earlier versions (the owner's saves): never written by this build.</summary>
        public static bool IsEarlierProfile(string fileName) => fileName == V21FileName || fileName == V22FileName || fileName == V23FileName;

        public static bool TrySave(string directory, V2SaveData data, out string error, string fileName = DefaultFileName)
        {
            error = null;
            if (!IsV2FileName(fileName))
            {
                error = "refusing to write a non-V2 file name (legacy saves are never touched)";
                return false;
            }

            if (IsEarlierProfile(fileName))
            {
                error = "refusing to write the profile of an earlier version (" + fileName + ")";
                return false;
            }

            try
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, fileName);
                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, V2SaveCodec.Encode(data));
                if (File.Exists(path))
                {
                    File.Replace(tmp, path, path + ".bak");
                }
                else
                {
                    File.Move(tmp, path);
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Keeps an exact copy of a V2 save the game cannot use (older test schema, other world generator) before a new run may
        /// overwrite the slot. Never touches non-V2 files and never overwrites an existing copy. Returns the copy name or null.
        /// </summary>
        public static string TryKeepRefusedCopy(string directory, string tag, string fileName = DefaultFileName)
        {
            if (!IsV2FileName(fileName))
            {
                return null;
            }

            try
            {
                string path = Path.Combine(directory, fileName);
                if (!File.Exists(path))
                {
                    return null;
                }

                string safeTag = string.IsNullOrEmpty(tag) ? "refused" : tag;
                foreach (char c in Path.GetInvalidFileNameChars())
                {
                    safeTag = safeTag.Replace(c, '_');
                }

                string copy = FilePrefix + "refused_" + safeTag + "_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".sav";
                string copyPath = Path.Combine(directory, copy);
                if (File.Exists(copyPath))
                {
                    return copy;
                }

                File.Copy(path, copyPath, false);
                return copy;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public static bool TryLoad(string directory, out V2SaveData data, out string error, string fileName = DefaultFileName)
        {
            data = null;
            error = null;
            if (!IsV2FileName(fileName))
            {
                error = "refusing to read a non-V2 file name";
                return false;
            }

            string path = Path.Combine(directory, fileName);
            if (!File.Exists(path))
            {
                error = "no save";
                return false;
            }

            try
            {
                return V2SaveCodec.TryDecode(File.ReadAllBytes(path), out data, out error);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
