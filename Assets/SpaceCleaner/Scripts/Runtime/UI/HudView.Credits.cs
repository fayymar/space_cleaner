using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    public sealed partial class HudView
    {
        private const string CcByLicenceLine = "CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/";
        private Vector2 _creditsScroll;
        private List<CreditsCatalog.Item> _creditsItems;
        private GUIStyle _creditsText, _creditsSmall, _creditsHead;

        /// <summary>Number of third-party entries the open Credits screen lists (tests and screenshots).</summary>
        public int CreditsEntryCount => _creditsItems?.Count ?? 0;

        /// <summary>Credits: the game, then every third-party work in this build with its author, licence and link.</summary>
        private void DrawCredits(float width, bool fromTitle)
        {
            if (_creditsItems == null)
            {
                _creditsItems = CreditsCatalog.Shipped(CreditsCatalog.ShippedOverlay());
                _creditsScroll = Vector2.zero;
            }

            _creditsText ??= new GUIStyle(_label) { wordWrap = true };
            _creditsSmall ??= new GUIStyle(_labelCenterSmall) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            _creditsHead ??= new GUIStyle(_labelBold) { wordWrap = true };

            GUI.color = new Color(0f, 0f, 0f, fromTitle ? 0.8f : 0.65f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            float w = Mathf.Min(1000f, width - 80f);
            var rect = new Rect((width - w) * 0.5f, 90, w, 900);
            GUI.DrawTexture(new Rect(rect.x + 10f, rect.y + 10f, rect.width - 20f, rect.height - 20f), _white, ScaleMode.StretchToFill, true, 0f,
                new Color(0.01f, 0.03f, 0.045f, 0.92f), 0f, 0f);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 34, rect.y + 24, rect.width - 68, rect.height - 48));
            GUILayout.Label(UiText.CreditsTitle, _labelBig);
            GUILayout.Space(8);
            _creditsScroll = GUILayout.BeginScrollView(_creditsScroll, false, false, GUILayout.ExpandHeight(true));

            GUI.color = UiTheme.Orange;
            GUILayout.Label(GameBrand.Name + " · v" + Application.version, _creditsHead);
            GUI.color = Color.white;
            GUILayout.Label(UiText.CreditsEngine, _creditsText);
            GUILayout.Space(6);
            GUILayout.Label(UiText.CreditsGame, _creditsText);

            bool anyModel = false, anyCcBy = false;
            DrawCreditsSection(UiText.CreditsFonts, it => it.Id == CreditsCatalog.AlwaysId);
            if (_creditsItems.Exists(CreditsCatalog.IsSound))
            {
                DrawCreditsSection(UiText.CreditsSounds, CreditsCatalog.IsSound);
            }

            foreach (var it in _creditsItems)
            {
                if (it.Id != CreditsCatalog.AlwaysId && !CreditsCatalog.IsSound(it))
                {
                    anyModel = true;
                    anyCcBy |= it.Licence.StartsWith("CC BY");
                }
            }

            if (anyModel)
            {
                DrawCreditsSection(UiText.CreditsModels, it => it.Id != CreditsCatalog.AlwaysId && !CreditsCatalog.IsSound(it));
                GUILayout.Space(10);
                GUILayout.Label(UiText.CreditsChanges, _creditsSmall);
                if (anyCcBy)
                {
                    GUILayout.Label(CcByLicenceLine, _creditsSmall); // licence name and link: data, the same in both languages
                }

                GUILayout.Label(UiText.CreditsNoEndorse, _creditsSmall);
            }

            GUILayout.EndScrollView();
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.SettingsBack, _button, GUILayout.Height(52), GUILayout.Width(320)))
            {
                root.SetCreditsOpen(false);
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawCreditsSection(string header, System.Predicate<CreditsCatalog.Item> filter)
        {
            GUILayout.Space(14);
            GUI.color = UiTheme.Cyan;
            GUILayout.Label(header, _creditsHead);
            GUI.color = Color.white;
            foreach (var it in _creditsItems)
            {
                if (!filter(it))
                {
                    continue;
                }

                GUILayout.Space(4);
                string title = UiText.En ? "\"" + it.Title + "\"" : "«" + it.Title + "»";
                GUILayout.Label(title + " — " + UiText.CreditsBy + " " + it.Author + " · " + it.Licence, _creditsText);
                GUI.color = new Color(1f, 1f, 1f, 0.6f);
                GUILayout.Label(it.Url, _creditsSmall);
                GUI.color = Color.white;
            }
        }
    }
}
