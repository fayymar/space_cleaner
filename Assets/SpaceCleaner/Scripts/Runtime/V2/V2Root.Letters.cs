using System.Collections.Generic;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Letters in the scene: loads the texts of the chosen language, lets <see cref="V2Mail"/> decide what arrives and when, and
    /// counts the arrivals. The left arm (ToolViewModel) and the PDA screen (V2PdaScreen) show them.
    /// </summary>
    public sealed partial class V2Root
    {
        /// <summary>QA and tests: nothing arrives by itself (a lifted arm would spoil frames that show something else).</summary>
        public static bool HoldLetters;

        private GameLanguage _mailLanguage;

        public V2Mail Mail { get; private set; }

        /// <summary>Letters that arrived since the start of the program; every step is one signal on the arm.</summary>
        public int LettersArrived { get; private set; }

        /// <summary>The letter that arrived last in this session, and when (unscaled time).</summary>
        public StoryMessage LastLetter { get; private set; }
        public float LastLetterAt { get; private set; } = -99f;

        public static string MailResourcePath(GameLanguage language) => language == GameLanguage.English ? "Story/v2_mail_en" : "Story/v2_mail_ru";

        private void BindMail()
        {
            _mailLanguage = GameSettings.Language;
            Mail = new V2Mail(Game, LoadLetters(_mailLanguage) ?? LoadLetters(GameLanguage.Russian) ?? new StoryDatabase());
        }

        /// <summary>The texts, or null when the file is missing or broken (the game then runs without letters).</summary>
        private static StoryDatabase LoadLetters(GameLanguage language)
        {
            string path = MailResourcePath(language);
            var asset = Resources.Load<TextAsset>(path);
            if (asset == null)
            {
                Debug.LogWarning("[V2] letters not found: Resources/" + path);
                return null;
            }

            var errors = new List<string>();
            var db = StoryDatabase.Parse(asset.text, errors);
            foreach (string e in errors)
            {
                Debug.LogError("[V2] letters (" + path + "): " + e);
            }

            return errors.Count == 0 ? db : null;
        }

        private void TickMail(float dt)
        {
            if (Mail == null || HoldLetters)
            {
                return;
            }

            var letter = Mail.Tick(dt, !IsModalOpen);
            if (letter != null)
            {
                Announce(letter);
            }
        }

        private void Announce(StoryMessage letter)
        {
            LettersArrived++;
            LastLetter = letter;
            LastLetterAt = Time.unscaledTime;
            Play(SfxKind.Radio, 0.8f);
        }

        /// <summary>Captures and tests: this letter arrives now, whatever its conditions say.</summary>
        public bool DeliverLetter(string id)
        {
            var letter = Mail?.Letters.FindMessage(id);
            if (letter == null)
            {
                return false;
            }

            Mail.Deliver(letter);
            Announce(letter);
            return true;
        }

        public bool AnswerLetter(string letterId, string optionId)
        {
            if (Mail == null || !Mail.Answer(letterId, optionId))
            {
                Play(SfxKind.Denied);
                return false;
            }

            Play(SfxKind.Click);
            Save();
            return true;
        }
    }
}
