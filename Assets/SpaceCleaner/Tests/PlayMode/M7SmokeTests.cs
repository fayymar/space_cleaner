using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M7 in a running world: radio messages, the journal, black boxes and the ending screen.</summary>
    public class M7SmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator StoryFile_Loads_AndTheFirstRadioMessageArrives()
        {
            yield return BuildWorld();
            Assert.That(Root.Story, Is.Not.Null, "Resources/Story/story_ru.txt is loaded and has no errors.");
            Time.timeScale = 10f;
            yield return WaitUntil(() => Root.Session.Story.IsDelivered("intro"), 10f, "the intro message"); // 3 s of play + checks once per second
            Time.timeScale = 1f;
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("ВЕГА")));
        }

        [UnityTest]
        public IEnumerator Journal_OpensWithJ_PausesTheWorld_AndRecordsAnswers()
        {
            yield return BuildWorld();
            Root.Session.Story.Delivered.Add("corp_survey");
            Press(new PlayerInputFrame { JournalPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.JournalOpen, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0f), "The world stands still while reading.");
            Assert.That(Root.Story.PendingChoice.Id, Is.EqualTo("corp_survey"));

            Assert.That(Root.ChooseStoryOption("corp_survey", "five_stars"), Is.True);
            Assert.That(Root.ChooseStoryOption("corp_survey", "honest"), Is.False, "A choice is final.");
            Assert.That(Root.Story.GetRelation("corp"), Is.EqualTo(1));

            Press(new PlayerInputFrame { JournalPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.JournalOpen, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator BlackBox_InTheLandingZone_CanBeTakenWithE()
        {
            yield return BuildWorld();
            yield return null;
            var box = Root.StoryView.FindBox("bb_landing");
            Assert.That(box, Is.Not.Null, "The landing black box is placed at start.");
            Assert.That(Root.StoryView.FindBox("bb_belt"), Is.Null, "Boxes in closed sectors are not placed.");

            Vector3 target = box.transform.position;
            PlaceAndLookAt(target + new Vector3(0f, -PlayerController.EyeOffset, -2.5f), target);
            Root.Session.Oxygen.FillToMax();
            yield return WaitUntil(() => ReferenceEquals(Root.Interactor.Target, box), 2f, "aiming at the black box");
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return WaitUntil(() => Root.Story.IsSecretFound("bb_landing"), 2f, "the black box taken");
            yield return null;
            Assert.That(Root.StoryView.FindBox("bb_landing"), Is.Null, "A found box disappears.");
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("Чёрный ящик")));
        }

        [UnityTest]
        public IEnumerator ReturnHome_ShowsAnEnding_ThenTheGameGoesOn()
        {
            yield return BuildWorld();
            Assert.That(Root.ReturnHome(), Is.False, "Not enough fuel yet.");
            Root.Session.Wallet.TryAdd(ResourceKind.Fuel, Root.Session.Balance.FuelReturnTarget);
            Assert.That(Root.ReturnHome(), Is.True);
            Assert.That(Root.EndingOpen, Is.True);
            Assert.That(Root.ShownEnding.Id, Is.EqualTo("just_home"), "A fresh game earns the plain ending.");
            Assert.That(Time.timeScale, Is.EqualTo(0f));

            // M11: the ending is already in the save file while its screen is open (quitting there must not lose it).
            var store = new SaveFileStore(System.IO.Path.Combine(SaveDir, GameRoot.SaveFileName));
            Assert.That(store.TryLoad(out var onDisk, out _), Is.EqualTo(SaveLoadSource.Main));
            Assert.That(onDisk.StoryEndings, Does.Contain("just_home"));
            yield return null;

            Root.CloseEnding();
            Assert.That(Root.EndingOpen, Is.False);
            Assert.That(Root.Session.Story.EndingsSeen, Does.Contain("just_home"));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }
    }
}
