using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>A12: what the crosshair shows about the thing under it.</summary>
    public enum AimState
    {
        /// <summary>Nothing interesting under the crosshair: the centre of the screen stays free.</summary>
        None = 0,

        /// <summary>Can be used now (key + action shown).</summary>
        Available = 1,

        /// <summary>Recognised but cannot be used now; <see cref="AimInfo.Reason"/> says why.</summary>
        Blocked = 2,

        /// <summary>Out of reach or needs another step; an explanation only.</summary>
        Info = 3,
    }

    public enum AimTarget
    {
        None = 0,
        Debris = 1,
        WreckMount = 2,
        Wreck = 3,
        Device = 4,
    }

    /// <summary>M15.1: colour meaning of the title line (white normal, gold valuable, red hazard).</summary>
    public enum AimTone
    {
        Normal = 0,
        Valuable = 1,
        Hazard = 2,
    }

    public struct AimInfo
    {
        public AimState State;
        public AimTarget Target;
        public AimTone Tone;
        public string Title;

        /// <summary>M15.1: short characteristics under the title (debris: its volume), muted and smaller.</summary>
        public string Detail;
        public string Key;
        public string Action;
        public string Reason;
    }

    /// <summary>
    /// A12: turns the current aim (grab target, cutter mount, far look ray) into one crosshair explanation using
    /// only the EXISTING rules (ledger location, open sector, cargo fit, cutter owned/selected). No new collection
    /// requirements: the advisor never forbids anything the session would allow.
    /// </summary>
    public static class AimAdvisor
    {
        public static AimInfo Evaluate(GameRoot root)
        {
            var info = new AimInfo();
            var s = root != null ? root.Session : null;
            if (s == null)
            {
                return info;
            }

            var interactor = root.Interactor;
            var target = interactor != null ? interactor.Target : null;
            if (target is DebrisPiece piece)
            {
                return ForDebris(root, s, piece, inReach: true);
            }

            if (target != null)
            {
                info.Target = AimTarget.Device;
                info.State = AimState.Available;
                SplitPrompt(target.GetPrompt(root), out info.Key, out info.Action);
                if (target is IInteractableTitle titled)
                {
                    info.Title = titled.GetTitle(root); // M12: containers, strategic table, lab terminal
                }
                else
                {
                    info.Title = UiText.InteractableTitle(target.GetType().Name); // owner requirement 5: every object names itself
                }

                if (target is ComponentContainer || target is BlackBox)
                {
                    info.Tone = AimTone.Valuable; // M15.1: component caches and black boxes are the valuable finds (gold title)
                }

                if (target is IInteractableTitle && string.IsNullOrEmpty(info.Key))
                {
                    info.State = AimState.Blocked; // a prompt without a key is a reason ("the sector is closed")
                    info.Reason = info.Action;
                    info.Action = null;
                }

                return info;
            }

            var tools = root.Tools;
            var mount = tools != null ? tools.AimedPoint : null;
            if (mount != null && !s.IsPointCut(mount.WreckId, mount.PointIndex))
            {
                return ForMount(s, mount.WreckId);
            }

            if (interactor == null)
            {
                return info;
            }

            if (interactor.LookWreck != null)
            {
                var w = interactor.LookWreck;
                info.Target = AimTarget.Wreck;
                info.State = AimState.Info;
                var type = s.GetWreckType(w.WreckId);
                info.Title = type != null && !string.IsNullOrEmpty(type.DisplayName) ? type.DisplayName : UiText.WreckGeneric;
                if (!s.IsSectorUnlocked(s.Wrecks[w.WreckId].SectorIndex))
                {
                    info.State = AimState.Blocked;
                    info.Reason = UiText.AimSectorClosed;
                }
                else if (!s.OwnsTool(ToolKind.Cutter))
                {
                    info.State = AimState.Blocked;
                    info.Reason = UiText.AimNeedCutter;
                }
                else
                {
                    info.Reason = w.Point >= 0 ? UiText.AimCutPartHint : UiText.AimWreckHint;
                }

                return info;
            }

            if (interactor.FarDebris != null)
            {
                return ForDebris(root, s, interactor.FarDebris, inReach: false);
            }

            return info;
        }

        private static AimInfo ForDebris(GameRoot root, GameSession s, DebrisPiece piece, bool inReach)
        {
            var info = new AimInfo { Target = AimTarget.Debris };
            int id = piece.DebrisId;
            long units = s.Ledger.IsValidId(id) ? s.Ledger.GetUnits(id) : 0;
            info.Title = Shorten(root.GetDebrisDisplayName(id), MaxTitleChars);
            // owner requirement 10: one compact line: volume, mass and the estimated payout at the capsule (real formula)
            var pay = s.QuotePayout(units, RecycleChannel.Capsule);
            info.Detail = UiText.DebrisDetail(units, s.Ledger.IsValidId(id) ? s.PieceMassKg(id) : 0f, pay.Ok ? pay.Credits : -1);
            if (!s.IsSectorUnlocked(s.SectorOf(id)))
            {
                info.State = AimState.Blocked;
                info.Reason = UiText.AimSectorClosed;
            }
            else if (!inReach)
            {
                info.State = AimState.Info;
                info.Reason = UiText.AimFlyCloser;
            }
            else if (units > s.Inventory.CapacityUnits)
            {
                info.State = AimState.Blocked;
                info.Reason = UiText.AimTooHeavy;
            }
            else if (!s.Inventory.CanFit(units))
            {
                info.State = AimState.Blocked;
                info.Reason = UiText.AimNoRoom;
            }
            else
            {
                info.State = AimState.Available;
                info.Key = UiText.K("E");
                info.Action = UiText.AimPickUp;
            }

            return info;
        }

        private static AimInfo ForMount(GameSession s, int wreckId)
        {
            var info = new AimInfo { Target = AimTarget.WreckMount, Title = UiText.AimMountTitle };
            if (s.IsValidWreck(wreckId) && !s.IsSectorUnlocked(s.Wrecks[wreckId].SectorIndex))
            {
                info.State = AimState.Blocked;
                info.Reason = UiText.AimSectorClosed;
            }
            else if (!s.OwnsTool(ToolKind.Cutter))
            {
                info.State = AimState.Blocked;
                info.Reason = UiText.AimNeedCutter;
            }
            else if (s.SelectedTool != ToolKind.Cutter)
            {
                info.State = AimState.Blocked;
                info.Reason = UiText.AimTakeCutter;
            }
            else
            {
                info.State = AimState.Available;
                info.Key = UiText.KeyLmb;
                info.Action = UiText.AimHoldToCut;
            }

            return info;
        }

        /// <summary>Owner requirement 10: long names never run across the view.</summary>
        public const int MaxTitleChars = 42;

        public static string Shorten(string text, int max)
            => string.IsNullOrEmpty(text) || text.Length <= max ? text : text.Substring(0, max - 1).TrimEnd() + "…";

        /// <summary>"[E] Burn the cargo (3 u.)" → key "E", action "Burn the cargo (3 u.)".</summary>
        public static void SplitPrompt(string prompt, out string key, out string action)
        {
            key = null;
            action = prompt ?? string.Empty;
            if (action.Length > 2 && action[0] == '[')
            {
                int close = action.IndexOf(']');
                if (close > 1 && close < 12)
                {
                    key = InputBindings.Display(action.Substring(1, close - 1)); // M16: the current key, not the default
                    action = action.Substring(close + 1).TrimStart(' ', ':', '—', '-');
                }
            }
        }
    }
}
