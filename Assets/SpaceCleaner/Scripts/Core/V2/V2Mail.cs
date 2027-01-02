using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Letters on the wrist computer. The texts and the conditions come from Resources/Story/v2_mail_ru.txt (the same plain text
    /// format as the first version's story file, <see cref="StoryDatabase"/>); what has arrived, what is read and what was answered
    /// lives in <see cref="V2Game.Mail"/> and is saved with the run. Letters come one at a time, with a pause between them, and only
    /// while the player is free to notice them. Answers are remembered; they give no credits and change no ending.
    /// </summary>
    public sealed class V2Mail
    {
        /// <summary>Play seconds between two letters, so that one is read before the next one arrives.</summary>
        public const double GapSeconds = 75;

        /// <summary>A letter waits until the player has been out of menus and scenes for this long.</summary>
        public const double CalmSeconds = 6;

        private const double CheckEverySeconds = 0.5;

        private readonly V2Game _game;
        private readonly Dictionary<string, int> _relations = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _flags = new HashSet<string>(StringComparer.Ordinal);
        private double _calm, _check;

        public V2Mail(V2Game game, StoryDatabase letters)
        {
            _game = game ?? throw new ArgumentNullException(nameof(game));
            Letters = letters ?? throw new ArgumentNullException(nameof(letters));
            foreach (var pair in State.Choices)
            {
                Apply(Letters.FindMessage(pair.Key)?.Options.Find(o => o.Id == pair.Value));
            }
        }

        /// <summary>The texts of the current language (both languages have the same ids).</summary>
        public StoryDatabase Letters { get; }

        public StoryState State => _game.Mail;

        /// <summary>Arrived letters the file still has, in the order of arrival.</summary>
        public List<StoryMessage> Arrived()
        {
            var list = new List<StoryMessage>();
            foreach (string id in State.Delivered)
            {
                var m = Letters.FindMessage(id);
                if (m != null)
                {
                    list.Add(m);
                }
            }

            return list;
        }

        public int UnreadCount
        {
            get
            {
                int n = 0;
                foreach (string id in State.Delivered)
                {
                    n += !State.Read.Contains(id) && Letters.FindMessage(id) != null ? 1 : 0;
                }

                return n;
            }
        }

        /// <summary>The newest unread letter, or null.</summary>
        public StoryMessage NewestUnread
        {
            get
            {
                for (int i = State.Delivered.Count - 1; i >= 0; i--)
                {
                    if (!State.Read.Contains(State.Delivered[i]))
                    {
                        var m = Letters.FindMessage(State.Delivered[i]);
                        if (m != null)
                        {
                            return m;
                        }
                    }
                }

                return null;
            }
        }

        public int Relation(string name) => _relations.TryGetValue(name, out int v) ? v : 0;

        public bool HasFlag(string flag) => _flags.Contains(flag);

        public bool IsRead(string id) => State.Read.Contains(id);

        /// <summary>The answer that was given, or null.</summary>
        public StoryOption AnswerTo(StoryMessage m)
            => m != null && State.Choices.TryGetValue(m.Id, out string chosen) ? m.Options.Find(o => o.Id == chosen) : null;

        /// <summary>Call every frame. Returns the letter that arrives now, or null (almost always).</summary>
        /// <param name="free">The player sees the game: no menu, no cutscene, no flight.</param>
        public StoryMessage Tick(double dt, bool free)
        {
            if (!free)
            {
                _calm = 0;
                return null;
            }

            _calm += Math.Max(0, dt);
            _check -= dt;
            if (_calm < CalmSeconds || _check > 0)
            {
                return null;
            }

            _check = CheckEverySeconds;
            double last = double.NegativeInfinity;
            foreach (double at in State.DeliveredAt.Values)
            {
                last = Math.Max(last, at);
            }

            return _game.PlaySeconds - last < GapSeconds ? null : DeliverNext();
        }

        /// <summary>The first letter of the file whose conditions hold arrives now (the pause is the caller's business).</summary>
        public StoryMessage DeliverNext()
        {
            foreach (var m in Letters.Messages)
            {
                if (!State.IsDelivered(m.Id) && !m.OnlyFromSecret && AllHold(m.When))
                {
                    Deliver(m);
                    return m;
                }
            }

            return null;
        }

        /// <summary>Delivers one letter whatever its conditions say (captures and tests).</summary>
        public void Deliver(StoryMessage m)
        {
            if (!State.IsDelivered(m.Id))
            {
                State.Delivered.Add(m.Id);
                State.DeliveredAt[m.Id] = _game.PlaySeconds;
            }
        }

        public void MarkRead(string id)
        {
            if (State.IsDelivered(id))
            {
                State.Read.Add(id);
            }
        }

        /// <summary>Answers a letter. An answer is final; unknown ids and letters that have not arrived are refused.</summary>
        public bool Answer(string letterId, string optionId)
        {
            var option = Letters.FindMessage(letterId)?.Options.Find(o => o.Id == optionId);
            if (option == null || !State.IsDelivered(letterId) || State.Choices.ContainsKey(letterId))
            {
                return false;
            }

            State.Choices[letterId] = optionId;
            State.Read.Add(letterId);
            Apply(option);
            return true;
        }

        private void Apply(StoryOption option)
        {
            if (option == null)
            {
                return;
            }

            foreach (var pair in option.Relations)
            {
                _relations[pair.Key] = Relation(pair.Key) + pair.Value;
            }

            foreach (string flag in option.SetFlags)
            {
                _flags.Add(flag);
            }
        }

        public bool AllHold(List<StoryCondition> conditions)
        {
            foreach (var c in conditions)
            {
                if (Holds(c) == c.Negate)
                {
                    return false;
                }
            }

            return true;
        }

        private double Cleaned => (double)_game.Ledger.BurnedOriginals / Math.Max(1, _game.Ledger.OriginalCount);

        private bool Holds(StoryCondition c)
        {
            switch (c.Kind)
            {
                case "minutes": return _game.PlaySeconds >= c.Value * 60.0;
                case "clean": return Cleaned >= c.Value;
                case "fuel": return (double)_game.Tank.ContentMilli / Math.Max(1, _game.Tank.CapacityMilli) >= c.Value;
                case "relation": return Relation(c.Arg) >= c.Value;
                case "flag": return HasFlag(c.Arg);
                case "read": return State.Read.Contains(c.Arg);
                case "upgrade": return _game.Shop.LevelOf(c.Arg) > 0;
                case "choice": return State.Choices.TryGetValue(c.Arg, out string chosen) && chosen == c.Arg2;
                case "unlocked": return SectorIndex(c.Arg) is int s && s >= 0 && SectorOpen(s);
                case "sector": return SectorIndex(c.Arg) is int k && k >= 0 && SectorShare(k) >= c.Value;
                default: return false; // never, secrets, found, deaths: V2 has none of them
            }
        }

        public static int SectorIndex(string id) => Array.FindIndex(V2SectorMap.Defs, d => d.Id == id);

        // A run that began as one field has no sectors. Its letters come at the same total progress as in a run with them.
        private double SectorShare(int sector)
        {
            if (_game.Sectors != null)
            {
                return _game.SectorShare(sector);
            }

            double before = 0;
            for (int s = 0; s < sector; s++)
            {
                before += PlannedShare(s);
            }

            return Math.Min(1, Math.Max(0, (Cleaned - before) / PlannedShare(sector)));
        }

        private bool SectorOpen(int sector)
        {
            if (_game.Sectors != null)
            {
                return _game.IsSectorOpen(sector);
            }

            return sector == 0 || SectorShare(sector - 1) >= V2SectorMap.UnlockShare;
        }

        private static double PlannedShare(int sector)
        {
            double all = 0, own = 0;
            for (int s = 0; s < V2SectorMap.Count; s++)
            {
                foreach (int n in V2SectorMap.Defs[s].Counts)
                {
                    all += n;
                    own += s == sector ? n : 0;
                }
            }

            return own / all;
        }
    }
}
