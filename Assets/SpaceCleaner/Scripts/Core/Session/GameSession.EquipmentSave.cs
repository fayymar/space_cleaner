using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M13 save/restore of the equipment (schema 7). Debris ids are written per sector ("sectorId@fingerprint:ranges"), so
    /// a sector whose layout changed in the config drops its stored pieces (they are World again: never duplicated,
    /// never lost) and the rest of the save is kept. Things in flight are not saved: captured pieces and pieces drifting
    /// into a beacon float free again; hauler cargo goes into the station buffer (or back into space when it cannot).
    /// </summary>
    public sealed partial class GameSession
    {
        private const string LandingKey = "_";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private void WriteEquipment(SaveData d)
        {
            d.Loadout = LoadoutForSave();
            var r = d.EquipmentRecords;
            r.Clear();
            r.Add("cargo.volumes=" + EncodeVolumes(Inventory));
            if (Container != null)
            {
                r.Add("container=" + string.Join(";",
                    ((int)Container.Place).ToString(Inv), SectorKey(Container.Sector), F(Container.Position.X), F(Container.Position.Y), F(Container.Position.Z),
                    EncodeIds(Container.Hold.Items), EncodeVolumes(Container.Hold)));
            }

            for (int i = 0; i < _beacons.Count; i++)
            {
                var b = _beacons[i];
                r.Add("beacon." + i.ToString(Inv) + "=" + string.Join(";",
                    SectorKey(b.Sector), F(b.Position.X), F(b.Position.Y), F(b.Position.Z), EncodeIds(b.Store.Items), b.GatheredUnits.ToString(Inv)));
            }

            if (Station != null)
            {
                r.Add("station=" + string.Join(";", Station.Placed ? "1" : "0", SectorKey(Station.Placed ? Station.Sector : 0),
                    EncodeIds(Station.Buffer.Items), Station.ProcessedUnits.ToString(Inv)));
            }

            if (Vessel != null)
            {
                r.Add("vessel=" + string.Join(";", ((int)Vessel.Status).ToString(Inv), Vessel.Sector >= 0 ? SectorKey(Vessel.Sector) : "-",
                    F(Vessel.WorkCenter.X), F(Vessel.WorkCenter.Y), F(Vessel.WorkCenter.Z), EncodeIds(Vessel.Hold.Items), Vessel.CollectedUnits.ToString(Inv)));
            }

            var hauled = new List<int>();
            foreach (var h in _haulers)
            {
                if (h.Cargo != null)
                {
                    hauled.AddRange(h.Cargo);
                }
            }

            r.Add("drones=" + string.Join(";", HaulerSector >= 0 ? SectorKey(HaulerSector) : "-", HaulersFullestFirst ? "1" : "0",
                DismantlerSector >= 0 ? SectorKey(DismantlerSector) : "-", EncodeIds(hauled)));

            WriteModules(r); // M18
            WriteQuests(r); // M21
            WriteExploration(r); // M21 signals, M22 sites

            // M15 experiment: the endgame aggregates (only in a world with the experimental sector)
            if (Endgame != null)
            {
                r.Add("endgame=" + Endgame.Serialize());
            }
        }

        /// <summary>Restores the equipment after the ledger, upgrades and research. Returns an error only for a malformed record.</summary>
        private string RestoreEquipment(SaveData save)
        {
            RestoreLoadout(save.Loadout);
            if (!IsInLoadout(SelectedTool))
            {
                SelectedTool = ToolKind.Hands;
            }

            var records = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in save.EquipmentRecords ?? new List<string>())
            {
                int eq = line?.IndexOf('=') ?? -1;
                if (eq <= 0)
                {
                    return "Save has a malformed equipment record.";
                }

                records[line.Substring(0, eq)] = line.Substring(eq + 1);
            }

            RestoreModules(records); // M18: before the station (the chamber changes its rate)
            RestoreQuests(records); // M21
            RestoreExploration(records); // M21 signals, M22 sites
            try
            {
                if (Endgame != null && records.TryGetValue("endgame", out var eg) && !Endgame.TryRestore(eg))
                {
                    _restoreNotes.Add("The endgame aggregates did not match this world; they start fresh.");
                }

                if (Container != null && records.TryGetValue("container", out var c))
                {
                    var f = c.Split(';');
                    if (f.Length != 7)
                    {
                        return "Save has a malformed container record.";
                    }

                    int sector = SectorFromKey(f[1]);
                    var pos = new Float3(P(f[2]), P(f[3]), P(f[4]));
                    if ((ContainerPlace)int.Parse(f[0], Inv) == ContainerPlace.InSpace && sector >= 0 && pos.IsFinite)
                    {
                        Container.Place = ContainerPlace.InSpace;
                        Container.Sector = sector;
                        Container.Position = pos;
                    }

                    FillStore(Container.Hold, DecodeIds(f[5]), DebrisLocation.Stored);
                    ApplyVolumes(Container.Hold, f[6]);
                }

                foreach (var pair in records)
                {
                    if (!pair.Key.StartsWith("beacon.", StringComparison.Ordinal) || BeaconCount <= _beacons.Count)
                    {
                        continue;
                    }

                    var f = pair.Value.Split(';');
                    if (f.Length != 6)
                    {
                        return "Save has a malformed beacon record.";
                    }

                    int sector = SectorFromKey(f[0]);
                    var pos = new Float3(P(f[1]), P(f[2]), P(f[3]));
                    if (sector < 0 || TryDeployBeacon(sector, pos) != EquipmentOutcome.Ok)
                    {
                        _restoreNotes.Add("A magnetic beacon could not be restored (its sector is gone or closed); its contents float free again.");
                        continue;
                    }

                    var b = _beacons[_beacons.Count - 1];
                    FillStore(b.Store, DecodeIds(f[4]), DebrisLocation.Stored);
                    b.GatheredUnits = Math.Max(0, long.Parse(f[5], Inv));
                }

                if (Station != null && records.TryGetValue("station", out var s))
                {
                    var f = s.Split(';');
                    if (f.Length != 4)
                    {
                        return "Save has a malformed station record.";
                    }

                    int sector = SectorFromKey(f[1]);
                    if (f[0] == "1" && sector >= 0 && TryPlaceStation(sector) == EquipmentOutcome.Ok)
                    {
                        FillStore(Station.Buffer, DecodeIds(f[2]), DebrisLocation.Buffered);
                    }

                    Station.ProcessedUnits = Math.Max(0, long.Parse(f[3], Inv));
                }

                if (Vessel != null && records.TryGetValue("vessel", out var v))
                {
                    var f = v.Split(';');
                    if (f.Length != 7)
                    {
                        return "Save has a malformed vessel record.";
                    }

                    var status = (VesselStatus)int.Parse(f[0], Inv);
                    int sector = f[1] == "-" ? -1 : SectorFromKey(f[1]);
                    var center = new Float3(P(f[2]), P(f[3]), P(f[4]));
                    if (status != VesselStatus.Docked && sector >= 0 && TryAssignVessel(sector, center) == EquipmentOutcome.Ok)
                    {
                        Vessel.Status = VesselStatus.Working; // the transit is not replayed
                        Vessel.TransitLeft = 0;
                    }

                    FillStore(Vessel.Hold, DecodeIds(f[5]), DebrisLocation.Stored);
                    Vessel.CollectedUnits = Math.Max(0, long.Parse(f[6], Inv));
                }

                if (records.TryGetValue("drones", out var dr))
                {
                    var f = dr.Split(';');
                    if (f.Length != 4)
                    {
                        return "Save has a malformed drone record.";
                    }

                    int hs = f[0] == "-" ? -1 : SectorFromKey(f[0]);
                    if (HaulerCount > 0)
                    {
                        TryAssignHaulers(hs, f[1] == "1");
                    }

                    int ds = f[2] == "-" ? -1 : SectorFromKey(f[2]);
                    if (DismantlerCount > 0)
                    {
                        TryAssignDismantlers(ds);
                    }

                    // cargo that was on its way: into the station buffer when it fits, else it floats free again
                    foreach (int id in DecodeIds(f[3]))
                    {
                        long u = Ledger.GetUnits(id);
                        if (Station != null && Station.Placed && Station.Buffer.CanFit(u)
                            && Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Carried))
                        {
                            Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Buffered);
                            Station.Buffer.TryAdd(id, u);
                        }
                    }
                }
            }
            catch (Exception e) when (e is FormatException || e is OverflowException || e is ArgumentException)
            {
                return "Save has a malformed equipment record: " + e.Message;
            }

            return null;
        }

        /// <summary>Pressed volumes of the suit's cargo, read before the cargo itself is restored (so pressed pieces still fit).</summary>
        private Dictionary<int, long> PreloadCargoVolumes(SaveData save)
        {
            var result = new Dictionary<int, long>();
            foreach (string line in save.EquipmentRecords ?? new List<string>())
            {
                if (line == null || !line.StartsWith("cargo.volumes=", StringComparison.Ordinal))
                {
                    continue;
                }

                string s = line.Substring("cargo.volumes=".Length);
                if (s.Length == 0)
                {
                    break;
                }

                try
                {
                    foreach (string entry in s.Split('/'))
                    {
                        int tilde = entry.LastIndexOf('~');
                        if (tilde <= 0)
                        {
                            continue;
                        }

                        long volume = long.Parse(entry.Substring(tilde + 1), Inv);
                        foreach (int id in DecodeIds(entry.Substring(0, tilde)))
                        {
                            result[id] = volume;
                        }
                    }
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is ArgumentException)
                {
                    result.Clear(); // unpressed then; pieces that no longer fit go back to space as before
                }
            }

            return result;
        }

        /// <summary>Stores agree with the ledger: every stored / buffered / hauled / captured unit is in exactly one place.</summary>
        private bool CheckEquipmentInvariants(out string problem)
        {
            problem = null;
            long stored = 0;
            var seen = new HashSet<int>();
            bool Check(Inventory hold, DebrisLocation loc, string name, out string p)
            {
                p = null;
                foreach (int id in hold.Items)
                {
                    if (!seen.Add(id))
                    {
                        p = $"Debris {id} is in two stores.";
                        return false;
                    }

                    if (Ledger.GetLocation(id) != loc)
                    {
                        p = $"{name} holds {id}, which the ledger has as {Ledger.GetLocation(id)}.";
                        return false;
                    }
                }

                if (hold.UsedUnits > hold.CapacityUnits)
                {
                    p = $"{name} exceeds its capacity.";
                    return false;
                }

                return true;
            }

            if (Container != null)
            {
                if (!Check(Container.Hold, DebrisLocation.Stored, "The container", out problem))
                {
                    return false;
                }

                stored += Container.Hold.ContentUnits;
            }

            foreach (var b in _beacons)
            {
                if (!Check(b.Store, DebrisLocation.Stored, "A beacon", out problem))
                {
                    return false;
                }

                stored += b.Store.ContentUnits;
            }

            if (Vessel != null)
            {
                if (!Check(Vessel.Hold, DebrisLocation.Stored, "The vessel", out problem))
                {
                    return false;
                }

                stored += Vessel.Hold.ContentUnits;
            }

            if (stored != Ledger.StoredUnits)
            {
                problem = $"Stores hold {stored} units but the ledger has {Ledger.StoredUnits} stored.";
                return false;
            }

            if (Station != null)
            {
                if (!Check(Station.Buffer, DebrisLocation.Buffered, "The station", out problem))
                {
                    return false;
                }
            }

            if ((Station?.Buffer.ContentUnits ?? 0) != Ledger.BufferedUnits)
            {
                problem = "Station buffer and ledger disagree.";
                return false;
            }

            long captured = 0;
            foreach (int id in _captured)
            {
                if (Ledger.GetLocation(id) != DebrisLocation.Captured)
                {
                    problem = $"Captured {id} is not captured in the ledger.";
                    return false;
                }

                captured += Ledger.GetUnits(id);
            }

            if (captured != Ledger.CapturedUnits)
            {
                problem = "Captured pieces and ledger disagree.";
                return false;
            }

            long hauled = 0;
            foreach (var h in _haulers)
            {
                foreach (int id in h.Cargo ?? new List<int>())
                {
                    if (!seen.Add(id) || Ledger.GetLocation(id) != DebrisLocation.Hauled)
                    {
                        problem = $"Hauler cargo {id} is not hauled.";
                        return false;
                    }

                    hauled += Ledger.GetUnits(id);
                }
            }

            for (int i = 0; i < _drones.Length; i++)
            {
                hauled += DroneCarriedUnits(i);
            }

            if (hauled != Ledger.HauledUnits)
            {
                problem = $"Drones carry {hauled} units but the ledger has {Ledger.HauledUnits} hauled.";
                return false;
            }

            return true;
        }

        /// <summary>Puts restored ids into a store (World → its location). What no longer fits stays in the world.</summary>
        private void FillStore(Inventory store, List<int> ids, DebrisLocation location)
        {
            int dropped = 0;
            foreach (int id in ids)
            {
                long u = Ledger.GetUnits(id);
                if (!store.CanFit(u) || Ledger.GetLocation(id) != DebrisLocation.World)
                {
                    dropped++;
                    continue;
                }

                bool moved = location == DebrisLocation.Stored
                    ? Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Stored)
                    : Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Carried) && Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Buffered);
                if (moved)
                {
                    store.TryAdd(id, u);
                }
            }

            if (dropped > 0)
            {
                _restoreNotes.Add(dropped.ToString(Inv) + " stored pieces did not fit their store any more; they float free again.");
            }
        }

        // ---------------------------------------------------------------- codec

        private string SectorKey(int sector) => sector <= 0 ? LandingKey : _layouts[sector].Definition.Id;

        private int SectorFromKey(string key)
        {
            if (key == LandingKey || string.IsNullOrEmpty(key))
            {
                return 0;
            }

            int k = FindSector(key);
            return k > 0 ? k : -1;
        }

        private static string F(float v) => v.ToString("R", Inv);

        private static float P(string s) => float.Parse(s, NumberStyles.Float, Inv);

        /// <summary>"sector@fingerprint:ranges|…" with ids local to each sector.</summary>
        private string EncodeIds(IEnumerable<int> ids)
        {
            var bySector = new SortedDictionary<int, List<int>>();
            foreach (int id in ids)
            {
                int g = Ledger.GroupOf(id);
                if (!bySector.TryGetValue(g, out var list))
                {
                    bySector[g] = list = new List<int>();
                }

                list.Add(g == 0 ? id : id - _layouts[g].FirstId);
            }

            var sb = new StringBuilder();
            foreach (var pair in bySector)
            {
                if (sb.Length > 0)
                {
                    sb.Append('|');
                }

                ulong fp = pair.Key == 0 ? 0UL : _layouts[pair.Key].Fingerprint();
                sb.Append(SectorKey(pair.Key)).Append('@').Append(fp.ToString(Inv)).Append(':');
                bool first = true;
                foreach (var r in IdRangeCodec.Encode(pair.Value))
                {
                    if (!first)
                    {
                        sb.Append(',');
                    }

                    sb.Append(r.ToString());
                    first = false;
                }
            }

            return sb.ToString();
        }

        private List<int> DecodeIds(string s)
        {
            var result = new List<int>();
            if (string.IsNullOrEmpty(s))
            {
                return result;
            }

            foreach (string group in s.Split('|'))
            {
                int at = group.IndexOf('@');
                int colon = group.IndexOf(':');
                if (at <= 0 || colon <= at)
                {
                    throw new FormatException("bad id group");
                }

                int sector = SectorFromKey(group.Substring(0, at));
                ulong fp = ulong.Parse(group.Substring(at + 1, colon - at - 1), Inv);
                bool legacy = sector > 0 && _layouts[sector].Fingerprint() != fp;
                if (sector < 0 || (legacy && !_legacyMaps.ContainsKey(sector)))
                {
                    _restoreNotes.Add("Stored pieces of a changed sector were dropped from their store (they float free again).");
                    continue;
                }

                int first = sector == 0 ? 0 : _layouts[sector].FirstId;
                int count = sector == 0 ? _landingIdCount : legacy ? int.MaxValue : _layouts[sector].IdCount;
                var ranges = new List<IdRange>();
                foreach (string token in group.Substring(colon + 1).Split(','))
                {
                    if (token.Length == 0)
                    {
                        continue;
                    }

                    int dash = token.IndexOf('-');
                    int a = int.Parse(dash < 0 ? token : token.Substring(0, dash), Inv);
                    int b = dash < 0 ? a : int.Parse(token.Substring(dash + 1), Inv);
                    ranges.Add(new IdRange(a, b));
                }

                if (!IdRangeCodec.TryDecode(ranges, count, out var local))
                {
                    throw new FormatException("bad id ranges");
                }

                // M14.1: ids written for the even grid of a now clustered sector go through the shared id table
                if (legacy)
                {
                    if (!TryMapLegacyGroup(sector, fp, local, result))
                    {
                        _restoreNotes.Add("Stored pieces of a changed sector were dropped from their store (they float free again).");
                    }

                    continue;
                }

                foreach (int l in local)
                {
                    result.Add(first + l);
                }
            }

            return result;
        }

        /// <summary>Pressed volumes of a hold: "idgroup~volume" entries joined by '/', only for compressed pieces.</summary>
        private string EncodeVolumes(Inventory hold)
        {
            var sb = new StringBuilder();
            foreach (int id in hold.Items)
            {
                if (!hold.IsCompressed(id))
                {
                    continue;
                }

                if (sb.Length > 0)
                {
                    sb.Append('/');
                }

                sb.Append(EncodeIds(new[] { id })).Append('~').Append(hold.VolumeOf(id).ToString(Inv));
            }

            return sb.ToString();
        }

        private void ApplyVolumes(Inventory hold, string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return;
            }

            foreach (string entry in s.Split('/'))
            {
                int tilde = entry.LastIndexOf('~');
                if (tilde <= 0)
                {
                    throw new FormatException("bad volume entry");
                }

                long volume = long.Parse(entry.Substring(tilde + 1), Inv);
                foreach (int id in DecodeIds(entry.Substring(0, tilde)))
                {
                    if (hold.Contains(id))
                    {
                        hold.TryCompress(id, Math.Max(1, volume));
                    }
                }
            }
        }
    }
}
