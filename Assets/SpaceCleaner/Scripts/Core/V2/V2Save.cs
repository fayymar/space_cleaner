using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SpaceCleaner.Core.V2
{
    /// <summary>All persisted V2 state. Legacy saves (schema 7, <c>space_cleaner_slot0.sav</c>) are never read or written by V2.</summary>
    public sealed class V2SaveData
    {
        /// <summary>V2 schema numbers start above the legacy range so the two can never be confused.</summary>
        public const int CurrentSchema = 2001;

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
    }

    /// <summary>Binary codec: magic "SCV2", schema, payload, FNV-1a 64 checksum. Decoding never throws on corrupt input.</summary>
    public static class V2SaveCodec
    {
        private static readonly byte[] Magic = { (byte)'S', (byte)'C', (byte)'V', (byte)'2' };
        private const int MaxPieces = 5_000_000;
        private const int MaxShopEntries = 1000;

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
                    if (d.SchemaVersion != V2SaveData.CurrentSchema)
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
        public const string DefaultFileName = "space_cleaner_v2_slot0.sav";

        public static bool IsV2FileName(string fileName) => fileName != null && fileName.StartsWith(FilePrefix, StringComparison.Ordinal) && fileName.EndsWith(".sav", StringComparison.Ordinal);

        public static bool TrySave(string directory, V2SaveData data, out string error, string fileName = DefaultFileName)
        {
            error = null;
            if (!IsV2FileName(fileName))
            {
                error = "refusing to write a non-V2 file name (legacy saves are never touched)";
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
