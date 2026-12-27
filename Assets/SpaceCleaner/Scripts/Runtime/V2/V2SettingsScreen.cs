using System;
using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.4: the player's settings, opened from the title and the pause menu. Values live in the shared GameSettings,
    /// DisplayManager and InputBindings (per computer, PlayerPrefs; nothing goes into the game save). Four tabs: screen
    /// (mode, resolution, refresh rate, VSync, frame limit, quality, field of view), sound, controls (mouse and key rebinding with
    /// conflict checks) and interface (HUD size and opacity, language). A new screen mode has to be confirmed within 15 seconds,
    /// otherwise the previous one comes back.
    /// </summary>
    public sealed class V2SettingsScreen
    {
        public enum Tab
        {
            Screen = 0,
            Sound = 1,
            Controls = 2,
            Interface = 3,
        }

        /// <summary>V1 commands without a function in V2: not offered for rebinding.</summary>
        private static readonly HashSet<string> Unused = new HashSet<string>(StringComparer.Ordinal) { "deploy", "mail", "track" };

        private readonly V2Root _root;
        private GUIStyle _label, _small, _title, _button, _tab, _center, _box;
        private DisplayChoice _staged;
        private bool _stagedDirty;
        private Vector2 _keyScroll;
        private string _waiting, _message;
        private bool _messageBad;

        public V2SettingsScreen(V2Root root) => _root = root;

        /// <summary>The open tab (captures and tests set it).</summary>
        public Tab Open { get; set; }

        private static string T(string ru, string en) => UiText.En ? en : ru;

        private void Styles()
        {
            if (_label != null)
            {
                return;
            }

            var skin = GUI.skin;
            _label = UiTheme.Label(skin.label, 21);
            _small = UiTheme.Label(skin.label, 17);
            _small.normal.textColor = UiTheme.TextMuted;
            _small.wordWrap = true;
            _title = UiTheme.Label(skin.label, 34, true);
            _center = UiTheme.Label(skin.label, 21);
            _center.alignment = TextAnchor.MiddleCenter;
            _button = UiTheme.Button(skin.button, 21);
            _tab = UiTheme.Button(skin.button, 21);
            _box = UiTheme.Box(skin.box);
        }

        public void Draw(float w, float h)
        {
            Styles();
            var old = GUI.color;
            GUI.color = UiTheme.Dim;
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = old;

            var dm = DisplayManager.Instance;
            bool confirming = dm != null && dm.Pending;
            var r = new Rect(w * 0.5f - 520, 90, 1040, h - 180);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x + 30, r.y + 18, 600, 46), UiText.SettingsTitle, _title);
            GUI.enabled = !confirming && !InputBindings.IsRebinding;
            string[] names = { T("Экран", "Screen"), T("Звук", "Sound"), UiText.SettingsTabControls, UiText.SettingsTabInterface };
            for (int i = 0; i < names.Length; i++)
            {
                if (GUI.Toggle(new Rect(r.x + 30 + i * 246, r.y + 76, 238, 46), (int)Open == i, names[i], _tab) && (int)Open != i)
                {
                    Open = (Tab)i;
                    _message = null;
                }
            }

            var body = new Rect(r.x + 30, r.y + 144, r.width - 60, r.height - 250);
            float y = body.y;
            switch (Open)
            {
                case Tab.Screen: DrawScreen(body, ref y, dm); break;
                case Tab.Sound: DrawSound(body, ref y); break;
                case Tab.Controls: DrawControls(body, ref y); break;
                default: DrawInterface(body, ref y); break;
            }

            GUI.enabled = !confirming && !InputBindings.IsRebinding;
            if (GUI.Button(new Rect(r.x + 30, r.yMax - 84, 380, 56), Open == Tab.Controls ? UiText.RebindResetAll : Open == Tab.Screen ? UiText.DisplayResetGraphics : UiText.SettingsReset, _button))
            {
                Reset(dm);
            }

            if (GUI.Button(new Rect(r.xMax - 310, r.yMax - 84, 280, 56), UiText.SettingsBack, _button))
            {
                _root.SetSettingsOpen(false);
            }

            GUI.enabled = true;
            if (confirming)
            {
                DrawConfirm(w, h, dm);
            }
        }

        private void Reset(DisplayManager dm)
        {
            switch (Open)
            {
                case Tab.Screen:
                    _stagedDirty = false;
                    dm?.ResetToDefaults();
                    GameSettings.FieldOfView = GameSettings.DefaultFov;
                    break;
                case Tab.Controls:
                    InputBindings.ResetAll();
                    _message = UiText.RebindResetDone;
                    _messageBad = false;
                    break;
                default:
                    GameSettings.ResetAll();
                    break;
            }
        }

        // ------------------------------------------------------------------ tabs

        private void DrawScreen(Rect b, ref float y, DisplayManager dm)
        {
            if (dm != null)
            {
                if (!_stagedDirty || dm.Pending)
                {
                    _staged = dm.Pending ? dm.Confirmation.Candidate : dm.Confirmed;
                    _stagedDirty = false;
                }

                var modes = new[] { DisplayWindowMode.ExclusiveFullscreen, DisplayWindowMode.Borderless, DisplayWindowMode.Windowed };
                int m = Choice(b, ref y, UiText.DisplayModeLabel, Array.IndexOf(modes, _staged.Mode), modes.Length, i => UiText.DisplayModeName(modes[i]));
                if (m >= 0 && modes[m] != _staged.Mode)
                {
                    StageMode(dm, modes[m]);
                }

                var sizes = dm.SizesFor(_staged.Mode);
                int s = Choice(b, ref y, UiText.DisplayResolution, sizes.IndexOf((_staged.Width, _staged.Height)), sizes.Count,
                    i => DisplayRules.SizeLabel(sizes[i].Width, sizes[i].Height), DisplayRules.SizeLabel(_staged.Width, _staged.Height));
                if (s >= 0 && (sizes[s].Width != _staged.Width || sizes[s].Height != _staged.Height))
                {
                    _staged.Width = sizes[s].Width;
                    _staged.Height = sizes[s].Height;
                    _stagedDirty = true;
                    StageRefresh(dm);
                }

                if (DisplayRules.RefreshSelectable(_staged.Mode))
                {
                    var rates = dm.RatesFor(_staged.Width, _staged.Height);
                    int cur = rates.FindIndex(x => Math.Abs(x.Hz - _staged.Hz) < 0.5);
                    int n = Choice(b, ref y, UiText.DisplayRefresh, cur, rates.Count, i => UiText.HzValue(rates[i].Hz), "—");
                    if (n >= 0 && n != cur)
                    {
                        _staged.RefreshNumerator = rates[n].RefreshNumerator;
                        _staged.RefreshDenominator = rates[n].RefreshDenominator;
                        _stagedDirty = true;
                    }
                }
                else
                {
                    Row(b, ref y, UiText.DisplayRefresh, UiText.HzValue(dm.DesktopHz));
                }

                bool enabled = GUI.enabled;
                GUI.enabled = enabled && _stagedDirty && !_staged.Equals(dm.Confirmed);
                if (GUI.Button(new Rect(b.x + 400, y, 260, 46), UiText.DisplayApply, _button))
                {
                    _stagedDirty = false;
                    dm.RequestApply(_staged);
                }

                GUI.enabled = enabled;
                y += 62;

                int[] caps = DisplayRules.FpsCaps;
                int cap = Choice(b, ref y, UiText.DisplayFpsCap, Array.IndexOf(caps, dm.FpsCap), caps.Length, i => UiText.FpsCapName(caps[i]));
                if (cap >= 0 && caps[cap] != dm.FpsCap)
                {
                    dm.SetFpsCap(caps[cap]);
                }

                bool vsync = Check(b, ref y, UiText.DisplayVSync, dm.VSync);
                if (vsync != dm.VSync)
                {
                    dm.SetVSync(vsync);
                }
            }

            int q = Choice(b, ref y, UiText.SettingsGraphics, (int)GameSettings.Graphics, 4, i => UiText.GraphicsName((GraphicsQuality)i));
            if (q >= 0)
            {
                GameSettings.Graphics = (GraphicsQuality)q;
            }

            GameSettings.FieldOfView = Mathf.Round(Slider(b, ref y, UiText.SettingsFov, GameSettings.FieldOfView, GameSettings.MinFov, GameSettings.MaxFov,
                UiText.SettingsValueDegrees(GameSettings.FieldOfView)));
        }

        private void DrawSound(Rect b, ref float y)
        {
            GameSettings.MasterVolume = Percent(b, ref y, UiText.SettingsMaster, GameSettings.MasterVolume);
            GameSettings.MusicVolume = Percent(b, ref y, UiText.SettingsMusic, GameSettings.MusicVolume);
            GameSettings.EffectsVolume = Percent(b, ref y, UiText.SettingsEffects, GameSettings.EffectsVolume);
            GameSettings.AmbienceVolume = Percent(b, ref y, UiText.SettingsAmbience, GameSettings.AmbienceVolume);
            GameSettings.UiVolume = Percent(b, ref y, UiText.SettingsUiVolume, GameSettings.UiVolume);
        }

        private void DrawControls(Rect b, ref float y)
        {
            GameSettings.MouseScale = Slider(b, ref y, UiText.SettingsMouse, GameSettings.MouseScale, GameSettings.MinMouseScale, GameSettings.MaxMouseScale,
                UiText.SettingsValueScale(GameSettings.MouseScale));
            GameSettings.InvertY = Check(b, ref y, UiText.SettingsInvertY, GameSettings.InvertY);
            var view = new Rect(b.x, y, b.width, b.yMax - y - 40);
            int rows = InputBindings.Rebindable.Length - Unused.Count;
            _keyScroll = GUI.BeginScrollView(view, _keyScroll, new Rect(0, 0, b.width - 24, rows * 44));
            float ry = 0;
            foreach (var e in InputBindings.Rebindable)
            {
                if (Unused.Contains(e.Id))
                {
                    continue;
                }

                bool waiting = _waiting == e.Id && InputBindings.IsRebinding;
                GUI.Label(new Rect(0, ry + 4, 460, 34), CommandName(e.Id), _label);
                var old = GUI.color;
                GUI.color = waiting ? UiTheme.Cyan : InputBindings.IsCustomized(e) ? UiTheme.Yellow : UiTheme.Orange;
                GUI.Label(new Rect(480, ry + 4, 220, 34), waiting ? UiText.RebindPressKey : InputBindings.Display(e), _label);
                GUI.color = old;
                if (GUI.Button(new Rect(b.width - 234, ry + 2, 200, 38), UiText.RebindChange, _button))
                {
                    _waiting = e.Id;
                    _message = null;
                    InputBindings.StartRebind(e, OnRebindDone);
                }

                ry += 44;
            }

            GUI.EndScrollView();
            if (!string.IsNullOrEmpty(_message))
            {
                var old = GUI.color;
                GUI.color = _messageBad ? UiTheme.Yellow : UiTheme.Green;
                GUI.Label(new Rect(b.x, b.yMax - 32, b.width, 32), _message, _label);
                GUI.color = old;
            }
        }

        private static string CommandName(string id) => id == "inventory" ? V2Text.PdaSecondKey : UiText.RebindCommand(id);

        private void OnRebindDone(RebindResult result, InputBindings.Entry owner)
        {
            var mine = InputBindings.Find(_waiting);
            _waiting = null;
            _messageBad = result == RebindResult.Conflict;
            switch (result)
            {
                case RebindResult.Changed:
                    _message = UiText.RebindChanged(mine != null ? CommandName(mine.Id) : string.Empty, mine != null ? InputBindings.Display(mine) : string.Empty);
                    break;
                case RebindResult.Conflict:
                    _message = owner == null || owner == mine ? UiText.RebindReserved : UiText.RebindConflict(CommandName(owner.Id));
                    break;
                default:
                    _message = UiText.RebindCancelled;
                    break;
            }
        }

        private void DrawInterface(Rect b, ref float y)
        {
            GameSettings.HudScale = Slider(b, ref y, UiText.SettingsHudScale, GameSettings.HudScale, GameSettings.MinHudScale, GameSettings.MaxHudScale, UiText.SettingsValuePercent(GameSettings.HudScale));
            GameSettings.HudOpacity = Slider(b, ref y, UiText.SettingsHudOpacity, GameSettings.HudOpacity, GameSettings.MinHudOpacity, 1f, UiText.SettingsValuePercent(GameSettings.HudOpacity));
            GameSettings.HudGlow = Percent(b, ref y, UiText.SettingsHudGlow, GameSettings.HudGlow);
            GameSettings.HudAnimations = Check(b, ref y, UiText.SettingsHudAnimations, GameSettings.HudAnimations);
            GameSettings.HudHints = Check(b, ref y, UiText.SettingsHudHints, GameSettings.HudHints);
            GameSettings.PickupNumbers = Check(b, ref y, V2Text.SettingsPickupNumbers, GameSettings.PickupNumbers);
            GameSettings.ReducedFlashes = Check(b, ref y, UiText.SettingsReducedFlashes, GameSettings.ReducedFlashes);
            int hand = Choice(b, ref y, UiText.SettingsHandMotion, GameSettings.HandMotion, 4, UiText.HandMotionName);
            if (hand >= 0)
            {
                GameSettings.HandMotion = hand;
            }

            var langs = new[] { GameLanguage.Russian, GameLanguage.English };
            int l = Choice(b, ref y, UiText.SettingsLanguage, Array.IndexOf(langs, GameSettings.Language), langs.Length, i => UiText.LanguageName(langs[i]));
            if (l >= 0)
            {
                GameSettings.Language = langs[l];
            }
        }

        // ------------------------------------------------------------------ screen mode

        private void StageMode(DisplayManager dm, DisplayWindowMode mode)
        {
            _staged.Mode = mode;
            _stagedDirty = true;
            var sizes = dm.SizesFor(mode);
            if (sizes.Count > 0 && !sizes.Contains((_staged.Width, _staged.Height)))
            {
                int i = Mathf.Max(0, sizes.IndexOf((dm.DesktopWidth, dm.DesktopHeight)));
                _staged.Width = sizes[i].Width;
                _staged.Height = sizes[i].Height;
            }

            StageRefresh(dm);
        }

        private void StageRefresh(DisplayManager dm)
        {
            if (DisplayRules.RefreshSelectable(_staged.Mode)
                && DisplayRules.TryPickRefresh(dm.Modes, _staged.Width, _staged.Height, _staged.Hz > 1 ? _staged.Hz : dm.DesktopHz, out var rate))
            {
                _staged.RefreshNumerator = rate.RefreshNumerator;
                _staged.RefreshDenominator = rate.RefreshDenominator;
            }
        }

        private void DrawConfirm(float w, float h, DisplayManager dm)
        {
            var c = dm.Confirmation;
            var r = new Rect(w * 0.5f - 380, h * 0.5f - 150, 760, 300);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Box(r, GUIContent.none, _box); // twice: the settings behind must not show through
            GUI.Label(new Rect(r.x + 30, r.y + 22, r.width - 60, 44), UiText.DisplayConfirmTitle, _title);
            GUI.Label(new Rect(r.x + 30, r.y + 80, r.width - 60, 110), UiText.DisplayConfirmBody(c.Candidate, c.ShownSeconds), _label);
            if (GUI.Button(new Rect(r.x + 30, r.yMax - 84, 330, 56), UiText.DisplayConfirmCancel, _button))
            {
                dm.Revert();
            }
            else if (GUI.Button(new Rect(r.xMax - 360, r.yMax - 84, 330, 56), UiText.DisplayConfirmKeep, _button))
            {
                dm.Keep();
            }
        }

        // ------------------------------------------------------------------ rows

        private void Row(Rect b, ref float y, string label, string value)
        {
            GUI.Label(new Rect(b.x, y + 6, 380, 34), label, _label);
            GUI.Label(new Rect(b.x + 452, y + 6, 420, 34), value, _center);
            y += 54;
        }

        /// <summary>"&lt; value &gt;" row. Returns the chosen index, or -1 when nothing can be chosen.</summary>
        private int Choice(Rect b, ref float y, string label, int current, int count, Func<int, string> name, string fallback = null)
        {
            string shown = current >= 0 && current < count ? name(current) : fallback ?? "—";
            Row(b, ref y, label, shown);
            float ry = y - 54;
            if (count == 0)
            {
                return -1;
            }

            if (GUI.Button(new Rect(b.x + 400, ry, 52, 44), "<", _button))
            {
                return current <= 0 ? count - 1 : current - 1;
            }

            if (GUI.Button(new Rect(b.x + 872, ry, 52, 44), ">", _button))
            {
                return (current + 1) % count;
            }

            return current;
        }

        private float Slider(Rect b, ref float y, string label, float value, float min, float max, string shown)
        {
            GUI.Label(new Rect(b.x, y + 6, 390, 34), label, _label);
            float v = GUI.HorizontalSlider(new Rect(b.x + 400, y + 18, 400, 20), value, min, max);
            GUI.Label(new Rect(b.x + 824, y + 6, 130, 34), shown, _label);
            y += 54;
            return v;
        }

        private float Percent(Rect b, ref float y, string label, float value) => Slider(b, ref y, label, value, 0f, 1f, UiText.SettingsValuePercent(value));

        private bool Check(Rect b, ref float y, string label, bool on)
        {
            GUI.Label(new Rect(b.x, y + 6, 390, 34), label, _label);
            bool pressed = GUI.Button(new Rect(b.x + 400, y, 160, 44), on ? T("Вкл.", "On") : T("Выкл.", "Off"), _button);
            y += 54;
            return pressed ? !on : on;
        }
    }
}
