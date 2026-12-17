using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// M15.1 UX (owner feedback + master plan): the crosshair prompt has no shared frame and is smaller, the
    /// compass is smaller by default, notifications use separate lanes (top right / centre critical / subtitle),
    /// and unread mail is a persistent indicator.
    /// </summary>
    public class M15SmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator Prompt_UnderTheCrosshair_HasNoSharedFrame_AndSmallerType()
        {
            yield return BuildWorld();
            var hud = Object.FindAnyObjectByType<HudView>().Canvas;
            Assert.That(hud, Is.Not.Null);
            foreach (var t in hud.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(t.name, Is.Not.EqualTo("PromptBack"), "the shared prompt frame is gone");
            }

            Assert.That(hud.PromptTitle.fontSize, Is.LessThan(20));
            Assert.That(hud.PromptAction.fontSize, Is.LessThan(19));
            Assert.That(hud.PromptReason.fontSize, Is.LessThan(18));
            Assert.That(hud.PromptAction.color.b, Is.GreaterThan(hud.PromptAction.color.r), "actions are cyan");

            // aim at a debris piece in reach: name on the title line, the volume on the muted detail line
            var s = Root.Session;
            DebrisPiece piece = null;
            foreach (var p in Root.Field.Pieces)
            {
                if (p != null && p.gameObject.activeSelf && s.Ledger.GetLocation(p.DebrisId) == DebrisLocation.World)
                {
                    piece = p;
                    break;
                }
            }

            Assert.That(piece, Is.Not.Null);
            Vector3 aim = piece.transform.position;
            PlaceAndLookAt(aim + new Vector3(0f, 0f, -2.2f) - Vector3.up * PlayerController.EyeOffset, aim);
            s.Oxygen.FillToMax();
            yield return null;
            yield return null;
            var info = AimAdvisor.Evaluate(Root);
            if (info.Target == AimTarget.Debris)
            {
                Assert.That(info.Title, Does.Not.Contain("·"), "the volume moved to the detail line");
                int aimedId = Root.Interactor.Target is DebrisPiece aimed ? aimed.DebrisId : piece.DebrisId;
                // owner requirement 10: the detail line starts with the volume, then mass and the estimated payout
                long units = s.Ledger.GetUnits(aimedId);
                var pay = s.QuotePayout(units, SpaceCleaner.Core.RecycleChannel.Capsule);
                Assert.That(info.Detail, Is.EqualTo(UiText.DebrisDetail(units, s.PieceMassKg(aimedId), pay.Credits)));
                Assert.That(info.Detail, Does.StartWith(UiText.Units(units)));
                Assert.That(hud.PromptDetail.enabled, Is.True);
                Assert.That(hud.PromptDetail.rectTransform.anchoredPosition.y, Is.LessThan(hud.PromptTitle.rectTransform.anchoredPosition.y), "detail under the title");
            }
        }

        [UnityTest]
        public IEnumerator Compass_IsSmallerByDefault()
        {
            yield return BuildWorld();
            FloatAt(Root.FieldDock.position + new Vector3(0f, 0f, -30f));
            yield return null;
            yield return null;
            var compass = Object.FindAnyObjectByType<OrbitalCompass>();
            Assert.That(compass, Is.Not.Null);
            Assert.That(OrbitalCompass.DefaultSize, Is.InRange(0.85f, 0.9f), "owner: 85–90 % of the M14.1 size");
            var strip = compass.transform.Find("Hud/Safe/OrbitalCompass") ?? FindDeep(compass.transform, "OrbitalCompass");
            Assert.That(strip, Is.Not.Null);
            float expected = GameSettings.HudScale * GameSettings.CompassScale * OrbitalCompass.DefaultSize;
            Assert.That(strip.localScale.x, Is.EqualTo(expected).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator Notifications_UseLanes_TwoOrdinaryTopRight_CriticalInTheCentre()
        {
            yield return BuildWorld();
            FloatAt(Root.FieldDock.position + new Vector3(0f, 0f, -30f));
            var hud = Object.FindAnyObjectByType<HudView>().Canvas;
            Root.Notifications.Clear();
            Root.PostMessage("first ordinary", false, 8f);
            Root.PostMessage("second ordinary", false, 8f);
            Root.PostMessage("third ordinary waits", false, 8f);
            yield return null;
            yield return null;

            int column = 0;
            foreach (var t in hud.NotesColumn.GetComponentsInChildren<Text>())
            {
                if (t.enabled)
                {
                    column++;
                    Assert.That(t.alignment, Is.EqualTo(TextAnchor.UpperRight));
                }
            }

            Assert.That(column, Is.EqualTo(2), "at most two ordinary messages at once");
            Assert.That(hud.NotesColumn.anchorMin, Is.EqualTo(new Vector2(1f, 1f)), "the column is anchored top right");
            Assert.That(hud.NoteLinesShown, Has.No.Member("third ordinary waits"), "the third one waits in the queue");

            Root.PostMessage("critical!", true, 6f, critical: true);
            yield return null;
            yield return null;
            Assert.That(hud.CriticalNote.enabled, Is.True, "a critical message takes the centre lane");
            Assert.That(hud.CriticalNote.text, Does.Contain("critical!"));
            foreach (var t in hud.NotesColumn.GetComponentsInChildren<Text>())
            {
                Assert.That(t.enabled && t.text.Contains("critical!"), Is.False, "and is not duplicated in the column");
            }
        }

        [UnityTest]
        public IEnumerator ShopBadge_ShowsWhenSomethingIsAffordable()
        {
            yield return BuildWorld();
            FloatAt(Root.FieldDock.position + new Vector3(0f, 0f, -30f));
            var hud = Object.FindAnyObjectByType<HudView>().Canvas;
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(hud.ShopBadge.enabled, Is.EqualTo(Root.Session.CountPurchasableUpgrades() > 0));
            Root.Session.Wallet.TryAdd(ResourceKind.Credits, 100_000);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(hud.ShopBadge.enabled, Is.True);
            StringAssert.Contains(Root.Session.CountPurchasableUpgrades().ToString(), hud.ShopBadge.text);
        }

        [UnityTest]
        public IEnumerator SettingsCheckBoxes_ThemeDrawsAFixedSquare_NotTheStretchedStrip()
        {
            yield return BuildWorld();
            var style = UiTheme.Toggle(new GUIStyle(), 22);
            Assert.That(style.normal.background, Is.Null, "the box is drawn separately, not as a 9-sliced background");
            Assert.That(style.onNormal.background, Is.Null);
            Assert.That(style.focused.background, Is.Null, "no fallback to Unity's default checkbox art");
            Assert.That(style.onFocused.background, Is.Null);
            Assert.That(UiTheme.ToggleOn.width, Is.EqualTo(UiTheme.ToggleOn.height), "square box texture");
            Assert.That(style.padding.left, Is.GreaterThanOrEqualTo(UiTheme.CheckBoxSize), "the text starts right of the box");
        }

        private void FloatAt(Vector3 position)
        {
            Root.Player.Teleport(position, 0f, 0f);
            Root.Session.Oxygen.FillToMax();
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }
    }
}
