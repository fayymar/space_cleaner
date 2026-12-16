using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M16: Settings → Controls is the rebinding screen. Each command shows its current key and a "Change" button; the
    /// next key pressed becomes the new one (Esc cancels). A key already used elsewhere is refused with the name of the
    /// command that has it. The mouse, Esc and F1 are fixed and listed underneath.
    /// </summary>
    public sealed partial class HudView
    {
        private Vector2 _rebindScroll;
        private string _rebindMessage;
        private bool _rebindMessageBad;
        private string _rebindWaiting;

        private void DrawRebindTable(float width)
        {
            GUILayout.Label(UiText.RebindNote, _label);
            GUILayout.Space(4);
            _rebindScroll = GUILayout.BeginScrollView(_rebindScroll, GUILayout.Height(470));
            foreach (var e in InputBindings.Rebindable)
            {
                GUILayout.BeginHorizontal(GUILayout.Height(40));
                GUILayout.Label(UiText.RebindCommand(e.Id), _label, GUILayout.Width(width - 430), GUILayout.Height(40));
                bool waiting = _rebindWaiting == e.Id && InputBindings.IsRebinding;
                GUI.color = waiting ? UiTheme.Cyan : InputBindings.IsCustomized(e) ? UiTheme.Yellow : UiTheme.Orange;
                GUILayout.Label(waiting ? UiText.RebindPressKey : InputBindings.Display(e), _labelBold, GUILayout.Width(190), GUILayout.Height(40));
                GUI.color = Color.white;
                GUI.enabled = !InputBindings.IsRebinding;
                if (GUILayout.Button(UiText.RebindChange, _button, GUILayout.Width(190), GUILayout.Height(36)))
                {
                    _rebindWaiting = e.Id;
                    _rebindMessage = null;
                    InputBindings.StartRebind(e, OnRebindDone);
                }

                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(8);
            GUI.color = new Color(0.75f, 0.8f, 0.85f);
            GUILayout.Label(UiText.RebindFixedKeys, _label);
            GUI.color = Color.white;
            GUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(_rebindMessage))
            {
                GUI.color = _rebindMessageBad ? UiTheme.Yellow : UiTheme.Green;
                GUILayout.Label(_rebindMessage, _label);
                GUI.color = Color.white;
            }

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUI.enabled = !InputBindings.IsRebinding;
            if (GUILayout.Button(UiText.RebindResetAll, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                InputBindings.ResetAll();
                _rebindMessage = UiText.RebindResetDone;
                _rebindMessageBad = false;
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.SettingsBack, _button, GUILayout.Height(52), GUILayout.Width(240)))
            {
                InputBindings.CancelRebind();
                root.SetSettingsOpen(false);
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void OnRebindDone(RebindResult result, InputBindings.Entry owner)
        {
            var mine = InputBindings.Find(_rebindWaiting);
            _rebindWaiting = null;
            switch (result)
            {
                case RebindResult.Changed:
                    _rebindMessage = UiText.RebindChanged(UiText.RebindCommand(mine != null ? mine.Id : string.Empty), mine != null ? InputBindings.Display(mine) : string.Empty);
                    _rebindMessageBad = false;
                    break;
                case RebindResult.Conflict:
                    _rebindMessage = owner == null || owner == mine ? UiText.RebindReserved : UiText.RebindConflict(UiText.RebindCommand(owner.Id));
                    _rebindMessageBad = true;
                    break;
                default:
                    _rebindMessage = UiText.RebindCancelled;
                    _rebindMessageBad = false;
                    break;
            }
        }
    }
}
