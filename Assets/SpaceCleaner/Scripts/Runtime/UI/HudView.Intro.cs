using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Owner requirement 4: the intro cards over the frozen world (Space / Enter / click = next, Esc = skip).</summary>
    public sealed partial class HudView
    {
        private GUIStyle _introBody;

        private void DrawIntro(float width)
        {
            int page = root.IntroPage;
            if (page < 0)
            {
                return;
            }

            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                e.Use();
                root.NextIntroPage();
                return;
            }

            if (_introBody == null)
            {
                _introBody = UiTheme.Label(GUI.skin.label, 26);
                _introBody.wordWrap = true;
                _introBody.alignment = TextAnchor.UpperLeft;
            }

            // nearly opaque: the HUD canvas below must not read through the story text
            GUI.color = new Color(0.005f, 0.01f, 0.025f, 0.97f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            const float panelWidth = 1040f;
            float x = width * 0.5f - panelWidth * 0.5f;
            GUI.color = UiTheme.Orange;
            GUI.DrawTexture(new Rect(x, 236, 6, 470), _white);
            GUI.color = new Color(0.6f, 0.7f, 0.8f);
            GUI.Label(new Rect(x + 30, 190, 300, 36), UiText.IntroCounter(page, GameRoot.IntroPageCount), _label);
            GUI.color = UiTheme.Text;
            GUI.Label(new Rect(x + 30, 236, panelWidth - 30, 60), UiText.IntroTitle(page), _dialogTitle);
            GUI.color = new Color(0.86f, 0.89f, 0.93f);
            GUI.Label(new Rect(x + 30, 316, panelWidth - 30, 390), UiText.IntroBody(page), _introBody);
            GUI.color = Color.white;

            bool last = page + 1 >= GameRoot.IntroPageCount;
            if (GUI.Button(new Rect(x + panelWidth - 380, 760, 380, 60), last ? UiText.IntroStart : UiText.IntroNext, _button))
            {
                root.NextIntroPage();
            }

            if (!last && GUI.Button(new Rect(x + 30, 760, 420, 60), UiText.IntroSkip, _button))
            {
                root.SkipIntro();
            }
        }
    }
}
