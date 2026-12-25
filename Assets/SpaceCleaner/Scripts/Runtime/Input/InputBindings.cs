using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M16: key rebinding. The actions stay built in code (<see cref="InputSystemPlayerInput"/>); the player's changes are
    /// Input System binding OVERRIDES, saved as JSON in PlayerPrefs next to the other settings (never in the game save).
    /// Esc (pause), F1 (debug) and the mouse (look, LMB, RMB, wheel) stay fixed so the menus can always be reached.
    ///
    /// Every key shown to the player goes through <see cref="Display(string)"/>: hints are written with the DEFAULT key
    /// ("[E] Pick up"), and the current key is substituted when they are drawn, so a rebound key never shows a stale hint.
    /// </summary>
    public static class InputBindings
    {
        /// <summary>One rebindable command: one or more bindings that always move together (Space = up AND jump).</summary>
        public sealed class Entry
        {
            public readonly string Id;
            public readonly string DefaultKey;
            public readonly (string action, string part)[] Targets;

            public Entry(string id, string defaultKey, params (string action, string part)[] targets)
            {
                Id = id;
                DefaultKey = defaultKey;
                Targets = targets;
            }
        }

        public static readonly Entry[] Rebindable =
        {
            new Entry("forward", "W", ("Move", "up")),
            new Entry("back", "S", ("Move", "down")),
            new Entry("left", "A", ("Move", "left")),
            new Entry("right", "D", ("Move", "right")),
            new Entry("up", "Space", ("Vertical", "positive"), ("Jump", null)),
            new Entry("down", "Ctrl", ("Vertical", "negative")),
            new Entry("boost", "Shift", ("Boost", null)),
            new Entry("interact", "E", ("Interact", null)),
            new Entry("scanner", "F", ("Flashlight", null)),
            new Entry("track", "T", ("Track", null)),
            new Entry("inventory", "Tab", ("Inventory", null)),
            new Entry("deploy", "B", ("Deploy", null)),
            new Entry("tool1", "1", ("Tool1", null)),
            new Entry("tool2", "2", ("Tool2", null)),
            new Entry("tool3", "3", ("Tool3", null)),
            new Entry("tool4", "4", ("Tool4", null)),
            new Entry("tool5", "5", ("Tool5", null)),
            new Entry("tool6", "6", ("Tool6", null)),
            new Entry("pda", "Q", ("Pda", null)),
            new Entry("mail", "J", ("Journal", null)),
            new Entry("hidehud", "F2", ("HideHud", null)),
        };

        private const string PrefsKey = "space_cleaner.bindings.v1";

        private static InputSystemPlayerInput _live;
        private static InputActionRebindingExtensions.RebindingOperation _operation;
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Entry id → the key path the player chose (what hints show; also applied to the actions).</summary>
        private static readonly Dictionary<string, string> Chosen = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Raised after a key changed (hints that cache text redraw).</summary>
        public static event Action Changed;

        /// <summary>True while waiting for the new key: the game reads no input meanwhile.</summary>
        public static bool IsRebinding => _operation != null;

        /// <summary>Frame on which the last rebind ended: the key that finished it is not also a game command.</summary>
        public static int LastRebindFrame { get; private set; } = -10;

        /// <summary>The live input (built by the input hub): loads the saved overrides.</summary>
        internal static void Attach(InputSystemPlayerInput input)
        {
            _live = input;
            Refresh();
            if (input == null)
            {
                return;
            }

            string json = GameSettings.InMemory ? null : PlayerPrefs.GetString(PrefsKey, null);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    input.LoadOverrides(json);
                    ReadChosen(); // V2.4: hints and the settings show the stored keys right after a restart
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[SpaceCleaner] Saved key bindings were unreadable and are ignored: " + e.Message);
                    input.ClearOverrides();
                }
            }

            Refresh();
        }

        /// <summary>Rebuilds the list of keys the player chose from the overrides loaded into the live input.</summary>
        private static void ReadChosen()
        {
            Chosen.Clear();
            foreach (var e in Rebindable)
            {
                var (action, index) = Resolve(e.Targets[0]);
                string path = action != null && index >= 0 ? action.bindings[index].overridePath : null;
                if (!string.IsNullOrEmpty(path))
                {
                    Chosen[e.Id] = path;
                }
            }
        }

        internal static void Detach(InputSystemPlayerInput input)
        {
            if (ReferenceEquals(_live, input))
            {
                CancelRebind();
                _live = null;
                Refresh();
            }
        }

        public static Entry Find(string id)
        {
            foreach (var e in Rebindable)
            {
                if (e.Id == id)
                {
                    return e;
                }
            }

            return null;
        }

        /// <summary>The key currently bound for a hint written with its default key ("E" → "R" after a rebind).</summary>
        public static string Display(string defaultKey)
        {
            if (string.IsNullOrEmpty(defaultKey) || _live == null)
            {
                return defaultKey;
            }

            if (Cache.TryGetValue(defaultKey, out string shown))
            {
                return shown;
            }

            shown = defaultKey;
            foreach (var e in Rebindable)
            {
                if (e.DefaultKey == defaultKey)
                {
                    shown = Display(e);
                    break;
                }
            }

            Cache[defaultKey] = shown;
            return shown;
        }

        /// <summary>True when at least one key differs from the default (hint text is rewritten only then).</summary>
        public static bool AnyOverride { get; private set; }

        private static readonly Dictionary<string, string> Rewritten = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// "[E] Pick up" → "[R] Pick up" after E was rebound to R. Only bracketed default keys are touched; cached per
        /// source string, so the per-frame HUD text costs one dictionary lookup.
        /// </summary>
        public static string RewriteHints(string s)
        {
            if (!AnyOverride || string.IsNullOrEmpty(s) || s.IndexOf('[') < 0)
            {
                return s;
            }

            if (Rewritten.TryGetValue(s, out string done))
            {
                return done;
            }

            var sb = new System.Text.StringBuilder(s.Length + 8);
            int i = 0;
            while (i < s.Length)
            {
                int open = s.IndexOf('[', i);
                int close = open >= 0 ? s.IndexOf(']', open + 1) : -1;
                if (open < 0 || close < 0 || close - open > 8)
                {
                    sb.Append(s, i, (open < 0 ? s.Length : open + 1) - i);
                    i = open < 0 ? s.Length : open + 1;
                    continue;
                }

                sb.Append(s, i, open - i).Append('[').Append(Display(s.Substring(open + 1, close - open - 1))).Append(']');
                i = close + 1;
            }

            if (Rewritten.Count > 4096)
            {
                Rewritten.Clear();
            }

            done = sb.ToString();
            Rewritten[s] = done;
            return done;
        }

        /// <summary>"W / S" or "F (hold)": every default key in a key column, replaced by its current key.</summary>
        public static string RewriteKeyColumn(string s)
        {
            if (!AnyOverride || string.IsNullOrEmpty(s))
            {
                return s;
            }

            var parts = s.Split(' ');
            for (int p = 0; p < parts.Length; p++)
            {
                parts[p] = Display(parts[p]);
            }

            return string.Join(" ", parts);
        }

        private static void Refresh()
        {
            Cache.Clear();
            Rewritten.Clear();
            bool any = false;
            if (_live != null)
            {
                foreach (var e in Rebindable)
                {
                    any |= IsCustomized(e);
                }
            }

            AnyOverride = any;
        }

        /// <summary>The current key of an entry, as the player reads it.</summary>
        public static string Display(Entry e)
        {
            if (_live == null)
            {
                return e.DefaultKey;
            }

            if (!Chosen.TryGetValue(e.Id, out string path) || string.IsNullOrEmpty(path))
            {
                return e.DefaultKey; // the game's own short names (Ctrl, Space), same in both languages
            }

            // from the path itself: works without a connected device (tests, batch mode)
            string s = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            if (string.IsNullOrEmpty(s))
            {
                int slash = path.LastIndexOf('/');
                s = slash >= 0 ? path.Substring(slash + 1) : path;
            }
            return s.Length == 1 ? s.ToUpperInvariant() : s;
        }

        /// <summary>Tests: a one-line description of the state (live input, chosen keys).</summary>
        public static string DebugState()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("live=").Append(_live != null).Append(" any=").Append(AnyOverride).Append(" chosen=");
            foreach (var p in Chosen)
            {
                sb.Append(p.Key).Append(":").Append(p.Value).Append(" -> ").Append(InputControlPath.ToHumanReadableString(p.Value, InputControlPath.HumanReadableStringOptions.OmitDevice)).Append("; ");
            }

            return sb.ToString();
        }

        public static bool IsCustomized(Entry e)
        {
            return Chosen.ContainsKey(e.Id);
        }

        /// <summary>
        /// Waits for the next key and binds it to the entry. Esc cancels. A key already used by another command is refused
        /// (nothing changes) and its owner is reported through <paramref name="done"/>.
        /// </summary>
        public static bool StartRebind(Entry e, Action<RebindResult, Entry> done)
        {
            if (_live == null || _operation != null || e == null)
            {
                return false;
            }

            var (action, index) = Resolve(e.Targets[0]);
            if (action == null || index < 0)
            {
                return false;
            }

            string previous = action.bindings[index].overridePath; // restored when the new key is refused
            _live.SetAllEnabled(false); // an action cannot be rebound while enabled
            _operation = action.PerformInteractiveRebinding(index)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnCancel(op => Finish(RebindResult.Cancelled, null, done))
                .OnComplete(op =>
                {
                    string path = action.bindings[index].effectivePath;
                    var owner = Owner(path, e);
                    if (owner != null)
                    {
                        if (string.IsNullOrEmpty(previous))
                        {
                            action.RemoveBindingOverride(index); // refused: the old key stays
                        }
                        else
                        {
                            action.ApplyBindingOverride(index, previous);
                        }

                        Finish(RebindResult.Conflict, owner, done);
                        return;
                    }

                    // the other bindings of this command follow (Space: up + jump)
                    for (int t = 1; t < e.Targets.Length; t++)
                    {
                        var (a2, i2) = Resolve(e.Targets[t]);
                        if (a2 != null && i2 >= 0)
                        {
                            a2.ApplyBindingOverride(i2, path);
                        }
                    }

                    Chosen[e.Id] = path;
                    Save();
                    Finish(RebindResult.Changed, null, done);
                });
            _operation.Start();
            return true;
        }

        public static void CancelRebind()
        {
            _operation?.Cancel();
        }

        /// <summary>Back to the default keys (also from "Reset settings").</summary>
        public static void ResetAll()
        {
            CancelRebind();
            _live?.ClearOverrides();
            Chosen.Clear();
            if (!GameSettings.InMemory)
            {
                PlayerPrefs.DeleteKey(PrefsKey);
                PlayerPrefs.Save();
            }

            Refresh();
            Changed?.Invoke();
        }

        /// <summary>Tests: bind a key directly (the same conflict rule as the interactive rebind).</summary>
        public static RebindResult Apply(Entry e, string keyboardPath)
        {
            if (_live == null || e == null)
            {
                return RebindResult.Cancelled;
            }

            if (Owner(keyboardPath, e) != null)
            {
                return RebindResult.Conflict;
            }

            foreach (var target in e.Targets)
            {
                var (a, i) = Resolve(target);
                if (a != null && i >= 0)
                {
                    a.ApplyBindingOverride(i, keyboardPath);
                }
            }

            Chosen[e.Id] = keyboardPath;
            Save();
            Refresh();
            Changed?.Invoke();
            return RebindResult.Changed;
        }

        private static void Finish(RebindResult result, Entry owner, Action<RebindResult, Entry> done)
        {
            _operation?.Dispose();
            _operation = null;
            LastRebindFrame = Time.frameCount;
            _live?.SetAllEnabled(true);
            Refresh();
            Changed?.Invoke();
            done?.Invoke(result, owner);
        }

        private static void Save()
        {
            if (_live == null || GameSettings.InMemory)
            {
                return;
            }

            PlayerPrefs.SetString(PrefsKey, _live.SaveOverrides());
            PlayerPrefs.Save();
        }

        /// <summary>The other command already using a key path, or null (fixed keys count: Esc, F1).</summary>
        private static Entry Owner(string path, Entry self)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            if (Same(path, "<Keyboard>/escape") || Same(path, "<Keyboard>/f1"))
            {
                return self; // reported as a conflict with a fixed key
            }

            foreach (var e in Rebindable)
            {
                if (e == self)
                {
                    continue;
                }

                foreach (var t in e.Targets)
                {
                    var (a, i) = Resolve(t);
                    if (a != null && i >= 0 && Same(a.bindings[i].effectivePath, path))
                    {
                        return e;
                    }
                }
            }

            return null;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static (InputAction action, int index) Resolve((string action, string part) target)
        {
            var action = _live?.FindAction(target.action);
            if (action == null)
            {
                return (null, -1);
            }

            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (target.part == null ? !b.isComposite && !b.isPartOfComposite : b.isPartOfComposite && string.Equals(b.name, target.part, StringComparison.OrdinalIgnoreCase))
                {
                    return (action, i);
                }
            }

            return (action, -1);
        }
    }

    public enum RebindResult
    {
        Changed,
        Cancelled,
        Conflict,
    }
}
