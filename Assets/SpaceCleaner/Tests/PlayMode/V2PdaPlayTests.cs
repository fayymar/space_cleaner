using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The PDA hologram above the left arm and the letters on it.</summary>
    public sealed partial class V2PlayTests
    {
        private IEnumerator OpenPda(ToolViewModel vm)
        {
            _root.SetStatsOpen(true);
            yield return Until(() => vm.PdaRaise >= 1f, 5f, "the arm with the PDA");
            yield return null;
            Canvas.ForceUpdateCanvases();
        }

        private static Vector2 OnScreen(ToolViewModel vm, RectTransform r)
            => RectTransformUtility.WorldToScreenPoint(vm.ViewCamera, r.TransformPoint(r.rect.center));

        [UnityTest]
        public IEnumerator Letter_RaisesTheArmByItself_AndShowsItsCard()
        {
            yield return Build();
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            var pda = Object.FindAnyObjectByType<V2PdaScreen>();
            Assert.IsFalse(pda.CardVisible);
            Assert.IsTrue(_root.DeliverLetter("letter_mira_1"));
            yield return Until(() => vm.LeftAction == ToolViewModel.HandAction.Letter, 2f, "the signal on the arm");
            Assert.IsTrue(pda.CardVisible);
            Assert.IsFalse(_root.IsModalOpen, "the signal takes nothing away from the player");
            yield return Until(() => vm.LeftAction != ToolViewModel.HandAction.Letter, 8f, "the arm going down");
            Assert.AreEqual(1, _root.Mail.UnreadCount, "it waits until it is read");
        }

        [UnityTest]
        public IEnumerator Pda_OpensTheUnreadLetter_AndTakesAnAnswerByClick()
        {
            yield return Build();
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            var pda = Object.FindAnyObjectByType<V2PdaScreen>();
            Assert.IsFalse(pda.Visible);
            _root.DeliverLetter("contract_update");
            _root.DeliverLetter("letter_mira_1");
            yield return OpenPda(vm);
            Assert.IsTrue(pda.Visible);
            Assert.AreEqual(V2PdaScreen.Page.Letters, pda.Current);
            Assert.AreEqual("letter_mira_1", pda.Selected.Id);
            Assert.AreEqual(1, _root.Mail.UnreadCount, "the older one is still new");
            Assert.IsTrue(pda.ClickAt(OnScreen(vm, pda.AnswerRect(0))), "the answer is under the pointer");
            Assert.AreEqual("stars", _root.Mail.AnswerTo(pda.Selected).Id);
            Assert.IsFalse(pda.Answer(1), "one answer only");
            Assert.IsTrue(pda.ClickAt(OnScreen(vm, pda.TabRect(V2PdaScreen.Page.Statistics))));
            Assert.AreEqual(V2PdaScreen.Page.Statistics, pda.Current);
        }

        [UnityTest]
        public IEnumerator Pda_StaysInsideTheView_AndEveryTabHasText()
        {
            yield return Build();
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            var pda = Object.FindAnyObjectByType<V2PdaScreen>();
            yield return OpenPda(vm);
            var corners = new Vector3[4];
            ((RectTransform)pda.Canvas.transform).GetWorldCorners(corners);
            foreach (var c in corners)
            {
                var v = vm.ViewCamera.WorldToViewportPoint(c);
                Assert.That(v.x, Is.InRange(0f, 1f));
                Assert.That(v.y, Is.InRange(0f, 1f));
                Assert.Greater(v.z, 0f);
            }

            for (int i = 0; i < V2PdaScreen.PageCount; i++)
            {
                pda.Show((V2PdaScreen.Page)i);
                int filled = 0;
                foreach (var t in pda.Canvas.GetComponentsInChildren<Text>())
                {
                    filled += string.IsNullOrEmpty(t.text) ? 0 : 1;
                }

                Assert.Greater(filled, 8, ((V2PdaScreen.Page)i).ToString());
            }
        }

        [UnityTest]
        public IEnumerator Pda_ShowsEveryLetterWhole_InBothLanguages()
        {
            foreach (var language in new[] { GameLanguage.Russian, GameLanguage.English })
            {
                GameSettings.Language = language;
                yield return Build();
                var vm = Object.FindAnyObjectByType<ToolViewModel>();
                var pda = Object.FindAnyObjectByType<V2PdaScreen>();
                Assert.Greater(_root.Mail.Letters.Messages.Count, 5);
                foreach (var m in _root.Mail.Letters.Messages)
                {
                    _root.DeliverLetter(m.Id);
                }

                yield return OpenPda(vm);
                foreach (var m in _root.Mail.Letters.Messages)
                {
                    pda.Select(m);
                    pda.Show(V2PdaScreen.Page.Letters);
                    Canvas.ForceUpdateCanvases();
                    Assert.AreEqual(m.Text, pda.BodyText.text);
                    Assert.GreaterOrEqual(pda.BodyText.cachedTextGenerator.characterCountVisible, m.Text.Length, language + ": " + m.Id);
                }

                Assert.AreEqual(0, _root.Mail.UnreadCount);
                Destroy();
            }
        }
    }
}
