using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Converts <see cref="SaveData"/> to a small human-readable text format and back.
    ///
    /// Format: a header line, then <c>key=value</c> lines, then a checksum line over everything
    /// before it. Numbers use the invariant culture so a save written on a Russian Windows reads
    /// back correctly on any other locale. Unknown keys are ignored (forward compatibility);
    /// a wrong checksum, a newer schema or missing required keys are reported as errors.
    /// </summary>
    public static class SaveSerializer
    {
        public const string Header = "SPACE_CLEANER_SAVE";
        private const string SectorPrefix = "sector.";
        private const string EquipmentPrefix = "eq.";
        private const string ChecksumKey = "checksum";

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Serialize(SaveData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var sb = new StringBuilder();
            sb.Append(Header).Append('\n');
            Line(sb, "schema", data.SchemaVersion.ToString(Inv));
            Line(sb, "gameVersion", Escape(data.GameVersion ?? string.Empty));
            Line(sb, "seed", data.WorldSeed.ToString(Inv));
            Line(sb, "debrisCount", data.DebrisCount.ToString(Inv));
            Line(sb, "credits", data.Credits.ToString(Inv));
            Line(sb, "fuel", data.Fuel.ToString(Inv));
            Line(sb, "components", data.Components.ToString(Inv));
            Line(sb, "oxygen", data.OxygenSeconds.ToString("R", Inv));
            Line(sb, "deaths", data.Deaths.ToString(Inv));
            Line(sb, "playTime", data.PlayTimeSeconds.ToString("R", Inv));
            Line(sb, "upgrades", string.Join(",", data.OwnedUpgrades ?? new List<string>()));
            Line(sb, "recycled", JoinRanges(data.RecycledRanges));
            Line(sb, "carried", JoinInts(data.CarriedIds));
            Line(sb, "player", string.Join(";",
                data.PlayerPosition.X.ToString("R", Inv),
                data.PlayerPosition.Y.ToString("R", Inv),
                data.PlayerPosition.Z.ToString("R", Inv),
                data.PlayerYaw.ToString("R", Inv),
                data.PlayerPitch.ToString("R", Inv)));
            Line(sb, "capsule", data.CapsuleLocation.ToString(Inv));
            Line(sb, "wrecks", JoinInts(data.WreckCutMasks));
            Line(sb, "wreckParts", data.WreckChunkCount.ToString(Inv));
            Line(sb, "tool", data.SelectedTool.ToString(Inv));
            Line(sb, "capsuleSector", data.CapsuleSectorId ?? string.Empty);
            Line(sb, "story.delivered", JoinIds(data.StoryDelivered));
            Line(sb, "story.read", JoinIds(data.StoryRead));
            Line(sb, "story.choices", JoinIds(data.StoryChoices));
            Line(sb, "story.secrets", JoinIds(data.StorySecrets));
            Line(sb, "story.endings", JoinIds(data.StoryEndings));
            Line(sb, "story.times", JoinIds(data.StoryTimes));
            Line(sb, "story.archived", JoinIds(data.StoryArchived));
            Line(sb, "destination", data.HasDestination ? "1;" + (IsSafeId(data.DestinationSectorId) ? data.DestinationSectorId : string.Empty) : "0;");
            Line(sb, "research.components", JoinPairs(data.ResearchComponents));
            Line(sb, "research.done", JoinPairs(data.ResearchDone));
            Line(sb, "research.active", JoinPairs(data.ResearchActive));
            Line(sb, "research.sources", data.SourcesFingerprint.ToString(Inv) + ";" + JoinRanges(data.SourcesTaken));
            Line(sb, "scanner", data.ScannerCooldown.ToString("R", Inv) + ";" + data.ScannerTracked.ToString(Inv));
            Line(sb, "loadout", string.Join(",", data.Loadout ?? new List<string>()));
            Line(sb, "pda.favorites", JoinIds(data.PdaFavorites)); // M16, additive: older builds ignore the key
            foreach (string record in data.EquipmentRecords ?? new List<string>())
            {
                if (!string.IsNullOrEmpty(record) && record.IndexOf('\n') < 0 && record.IndexOf('\r') < 0 && record.IndexOf('=') > 0)
                {
                    sb.Append(EquipmentPrefix).Append(record).Append('\n');
                }
            }
            foreach (var sector in data.Sectors ?? new List<SectorSaveData>())
            {
                if (sector == null || !IsSafeId(sector.Id))
                {
                    continue;
                }

                Line(sb, SectorPrefix + sector.Id, string.Join(";",
                    sector.Fingerprint.ToString(Inv),
                    JoinRanges(sector.RecycledRanges),
                    JoinInts(sector.CarriedIds),
                    JoinInts(sector.WreckCutMasks)));
            }

            string body = sb.ToString();
            return body + ChecksumKey + "=" + Checksum(body) + "\n";
        }

        public static bool TryDeserialize(string text, out SaveData data, out string error)
        {
            data = null;
            error = null;
            if (string.IsNullOrEmpty(text))
            {
                error = "Save is empty.";
                return false;
            }

            text = text.Replace("\r\n", "\n");
            int checksumIndex = text.LastIndexOf("\n" + ChecksumKey + "=", StringComparison.Ordinal);
            if (checksumIndex < 0)
            {
                error = "Checksum line is missing.";
                return false;
            }

            string body = text.Substring(0, checksumIndex + 1);
            string checksumLine = text.Substring(checksumIndex + 1).Trim();
            string storedChecksum = checksumLine.Substring(ChecksumKey.Length + 1);
            if (!string.Equals(storedChecksum, Checksum(body), StringComparison.OrdinalIgnoreCase))
            {
                error = "Checksum mismatch: the save file is damaged.";
                return false;
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var reader = new StringReader(body))
            {
                string first = reader.ReadLine();
                if (first != Header)
                {
                    error = "Not a SPACE CLEANER save.";
                    return false;
                }

                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        error = $"Malformed line: '{line}'.";
                        return false;
                    }

                    values[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
            }

            try
            {
                var d = new SaveData();
                d.SchemaVersion = int.Parse(Require(values, "schema"), NumberStyles.Integer, Inv);
                if (d.SchemaVersion > SaveData.CurrentSchemaVersion)
                {
                    error = $"Save schema {d.SchemaVersion} is newer than supported {SaveData.CurrentSchemaVersion}.";
                    return false;
                }

                if (d.SchemaVersion < 1)
                {
                    error = $"Invalid schema {d.SchemaVersion}.";
                    return false;
                }

                d.GameVersion = values.TryGetValue("gameVersion", out var gv) ? Unescape(gv) : string.Empty;
                d.WorldSeed = ulong.Parse(Require(values, "seed"), NumberStyles.Integer, Inv);
                d.DebrisCount = int.Parse(Require(values, "debrisCount"), NumberStyles.Integer, Inv);
                d.Credits = long.Parse(Require(values, "credits"), NumberStyles.Integer, Inv);
                d.Fuel = long.Parse(Require(values, "fuel"), NumberStyles.Integer, Inv);
                d.Components = values.TryGetValue("components", out var comp) ? long.Parse(comp, NumberStyles.Integer, Inv) : 0;
                d.OxygenSeconds = double.Parse(Require(values, "oxygen"), NumberStyles.Float, Inv);
                d.Deaths = values.TryGetValue("deaths", out var deaths) ? long.Parse(deaths, NumberStyles.Integer, Inv) : 0;
                d.PlayTimeSeconds = values.TryGetValue("playTime", out var pt) ? double.Parse(pt, NumberStyles.Float, Inv) : 0;
                d.OwnedUpgrades = SplitStrings(Require(values, "upgrades"));
                d.RecycledRanges = ParseRanges(Require(values, "recycled"));
                d.CarriedIds = ParseInts(Require(values, "carried"));

                string[] player = Require(values, "player").Split(';');
                if (player.Length != 5)
                {
                    error = "Player line must have 5 values.";
                    return false;
                }

                d.PlayerPosition = new Float3(
                    float.Parse(player[0], NumberStyles.Float, Inv),
                    float.Parse(player[1], NumberStyles.Float, Inv),
                    float.Parse(player[2], NumberStyles.Float, Inv));
                d.PlayerYaw = float.Parse(player[3], NumberStyles.Float, Inv);
                d.PlayerPitch = float.Parse(player[4], NumberStyles.Float, Inv);
                d.CapsuleLocation = values.TryGetValue("capsule", out var capsule) ? int.Parse(capsule, NumberStyles.Integer, Inv) : 0;
                d.WreckCutMasks = values.TryGetValue("wrecks", out var wrecks) ? ParseInts(wrecks) : new List<int>();
                d.WreckChunkCount = values.TryGetValue("wreckParts", out var parts) ? int.Parse(parts, NumberStyles.Integer, Inv) : 0;
                d.SelectedTool = values.TryGetValue("tool", out var tool) ? int.Parse(tool, NumberStyles.Integer, Inv) : 0;
                d.CapsuleSectorId = values.TryGetValue("capsuleSector", out var capsuleSector) ? capsuleSector : string.Empty;
                if (d.CapsuleSectorId.Length > 0 && !IsSafeId(d.CapsuleSectorId))
                {
                    error = "Save has an invalid capsule sector.";
                    return false;
                }

                d.StoryDelivered = StoryIds(values, "story.delivered");
                d.StoryRead = StoryIds(values, "story.read");
                d.StoryChoices = StoryIds(values, "story.choices");
                d.StorySecrets = StoryIds(values, "story.secrets");
                d.StoryEndings = StoryIds(values, "story.endings");
                d.StoryTimes = StoryIds(values, "story.times"); // optional: absent in saves made before the mailbox times
                d.StoryArchived = StoryIds(values, "story.archived");
                d.PdaFavorites = StoryIds(values, "pda.favorites"); // M16; missing = none

                // M12 (schema 6). Missing keys = a save from before M12 (migrated by the session).
                if (values.TryGetValue("destination", out var destination))
                {
                    string[] dp = destination.Split(';');
                    if (dp.Length != 2 || (dp[0] != "0" && dp[0] != "1") || (dp[1].Length > 0 && !IsSafeId(dp[1])))
                    {
                        error = "Save has an invalid destination.";
                        return false;
                    }

                    d.HasDestination = dp[0] == "1";
                    d.DestinationSectorId = dp[1];
                }

                d.ResearchComponents = Pairs(values, "research.components");
                d.ResearchDone = Pairs(values, "research.done");
                d.ResearchActive = Pairs(values, "research.active");
                if (values.TryGetValue("research.sources", out var sources))
                {
                    int semi = sources.IndexOf(';');
                    if (semi <= 0)
                    {
                        error = "Save has an invalid component source line.";
                        return false;
                    }

                    d.SourcesFingerprint = ulong.Parse(sources.Substring(0, semi), NumberStyles.Integer, Inv);
                    d.SourcesTaken = ParseRanges(sources.Substring(semi + 1));
                }

                if (values.TryGetValue("scanner", out var scanner))
                {
                    string[] sp = scanner.Split(';');
                    if (sp.Length != 2)
                    {
                        error = "Save has an invalid scanner line.";
                        return false;
                    }

                    d.ScannerCooldown = double.Parse(sp[0], NumberStyles.Float, Inv);
                    d.ScannerTracked = int.Parse(sp[1], NumberStyles.Integer, Inv);
                }

                // M13 (schema 7). Missing = a save from before M13.
                if (values.TryGetValue("loadout", out var loadout))
                {
                    d.Loadout = SplitStrings(loadout);
                    foreach (string id in d.Loadout)
                    {
                        if (!IsSafeId(id))
                        {
                            error = "Save has an invalid loadout.";
                            return false;
                        }
                    }
                }

                var equipment = new List<string>();
                foreach (var pair in values)
                {
                    if (pair.Key.StartsWith(EquipmentPrefix, StringComparison.Ordinal))
                    {
                        equipment.Add(pair.Key.Substring(EquipmentPrefix.Length) + "=" + pair.Value);
                    }
                }

                equipment.Sort(string.CompareOrdinal);
                d.EquipmentRecords = equipment;

                foreach (var pair in values)
                {
                    if (!pair.Key.StartsWith(SectorPrefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string sectorId = pair.Key.Substring(SectorPrefix.Length);
                    if (!IsSafeId(sectorId))
                    {
                        error = $"Sector line '{pair.Key}' has an invalid id.";
                        return false;
                    }

                    string[] fields = pair.Value.Split(';');
                    if (fields.Length != 4)
                    {
                        error = $"Sector line '{pair.Key}' must have 4 fields.";
                        return false;
                    }

                    d.Sectors.Add(new SectorSaveData
                    {
                        Id = sectorId,
                        Fingerprint = ulong.Parse(fields[0], NumberStyles.Integer, Inv),
                        RecycledRanges = ParseRanges(fields[1]),
                        CarriedIds = ParseInts(fields[2]),
                        WreckCutMasks = ParseInts(fields[3]),
                    });
                }

                d.Sectors.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                data = d;
                return true;
            }
            catch (Exception e) when (e is FormatException || e is OverflowException || e is KeyNotFoundException || e is ArgumentException)
            {
                // ArgumentException (M11): "1,,2" in a range list made IndexOf throw past this handler.
                error = "Malformed save: " + e.Message;
                return false;
            }
        }

        /// <summary>FNV-1a 64-bit hash of the UTF-8 text, as 16 hex digits.</summary>
        public static string Checksum(string text)
        {
            const ulong offset = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            ulong hash = offset;
            foreach (byte b in Encoding.UTF8.GetBytes(text))
            {
                unchecked
                {
                    hash ^= b;
                    hash *= prime;
                }
            }

            return hash.ToString("x16", Inv);
        }

        /// <summary>Story ids are latin letters, digits and '_'; a choice is "message:option".</summary>
        private static string JoinIds(List<string> ids)
        {
            var safe = new List<string>();
            foreach (var id in ids ?? new List<string>())
            {
                if (IsStoryToken(id))
                {
                    safe.Add(id);
                }
            }

            return string.Join(",", safe);
        }

        private static List<string> StoryIds(Dictionary<string, string> values, string key)
        {
            var result = new List<string>();
            if (!values.TryGetValue(key, out var text) || text.Length == 0)
            {
                return result;
            }

            foreach (var id in text.Split(','))
            {
                if (!IsStoryToken(id))
                {
                    throw new FormatException($"Invalid story id in '{key}'.");
                }

                result.Add(id);
            }

            return result;
        }

        /// <summary>M12 lists: "id" or "id:number" tokens, ids are safe ids, numbers invariant.</summary>
        private static string JoinPairs(List<string> items)
        {
            var safe = new List<string>();
            foreach (var item in items ?? new List<string>())
            {
                if (IsPairToken(item))
                {
                    safe.Add(item);
                }
            }

            return string.Join(",", safe);
        }

        private static List<string> Pairs(Dictionary<string, string> values, string key)
        {
            var result = new List<string>();
            if (!values.TryGetValue(key, out var text) || text.Length == 0)
            {
                return result;
            }

            foreach (var item in text.Split(','))
            {
                if (!IsPairToken(item))
                {
                    throw new FormatException($"Invalid entry in '{key}'.");
                }

                result.Add(item);
            }

            return result;
        }

        private static bool IsPairToken(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            int colon = token.IndexOf(':');
            if (colon < 0)
            {
                return IsSafeId(token);
            }

            string number = token.Substring(colon + 1);
            return IsSafeId(token.Substring(0, colon)) && number.Length > 0
                   && double.TryParse(number, NumberStyles.Float, Inv, out double v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static bool IsStoryToken(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            int colon = token.IndexOf(':');
            return colon < 0 ? StoryDatabase.IsId(token) : StoryDatabase.IsId(token.Substring(0, colon)) && StoryDatabase.IsId(token.Substring(colon + 1));
        }

        private static void Line(StringBuilder sb, string key, string value)
        {
            sb.Append(key).Append('=').Append(value).Append('\n');
        }

        private static string Require(Dictionary<string, string> values, string key)
        {
            if (!values.TryGetValue(key, out var v))
            {
                throw new KeyNotFoundException($"Missing key '{key}'.");
            }

            return v;
        }

        private static string JoinRanges(List<IdRange> ranges)
        {
            var parts = new List<string>();
            foreach (var r in ranges ?? new List<IdRange>())
            {
                parts.Add(r.Start == r.End
                    ? r.Start.ToString(Inv)
                    : r.Start.ToString(Inv) + "-" + r.End.ToString(Inv));
            }

            return string.Join(",", parts);
        }

        private static string JoinInts(List<int> ints)
        {
            var parts = new List<string>();
            foreach (int i in ints ?? new List<int>())
            {
                parts.Add(i.ToString(Inv));
            }

            return string.Join(",", parts);
        }

        private static List<IdRange> ParseRanges(string s)
        {
            var result = new List<IdRange>();
            if (string.IsNullOrWhiteSpace(s))
            {
                return result;
            }

            foreach (string part in s.Split(','))
            {
                int dash = part.IndexOf('-', 1);
                if (dash < 0)
                {
                    int v = int.Parse(part, NumberStyles.Integer, Inv);
                    result.Add(new IdRange(v, v));
                }
                else
                {
                    result.Add(new IdRange(
                        int.Parse(part.Substring(0, dash), NumberStyles.Integer, Inv),
                        int.Parse(part.Substring(dash + 1), NumberStyles.Integer, Inv)));
                }
            }

            return result;
        }

        private static List<int> ParseInts(string s)
        {
            var result = new List<int>();
            if (string.IsNullOrWhiteSpace(s))
            {
                return result;
            }

            foreach (string part in s.Split(','))
            {
                result.Add(int.Parse(part, NumberStyles.Integer, Inv));
            }

            return result;
        }

        private static List<string> SplitStrings(string s)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(s))
            {
                return result;
            }

            foreach (string part in s.Split(','))
            {
                if (part.Length > 0)
                {
                    result.Add(part);
                }
            }

            return result;
        }

        /// <summary>Sector ids are written into keys: only lowercase latin letters, digits and '_'.</summary>
        public static bool IsSafeId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64)
            {
                return false;
            }

            foreach (char c in id)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                {
                    return false;
                }
            }

            return true;
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", string.Empty);

        private static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\\\", "\\");
    }
}
