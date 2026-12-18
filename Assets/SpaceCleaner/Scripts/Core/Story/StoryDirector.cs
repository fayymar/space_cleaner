using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// What the player has seen and decided in the story (M7). Pure data, saved with the game:
    /// delivered message ids in order, read ids, chosen options, found secrets, seen endings.
    /// Flags and relationships are derived from the chosen options, so they never disagree.
    /// </summary>
    public sealed class StoryState
    {
        public readonly List<string> Delivered = new List<string>();
        public readonly HashSet<string> Read = new HashSet<string>();
        public readonly Dictionary<string, string> Choices = new Dictionary<string, string>();
        public readonly List<string> SecretsFound = new List<string>();
        public readonly List<string> EndingsSeen = new List<string>();

        /// <summary>Owner requirement 8: play time (seconds) at which each message arrived; missing for saves made before it.</summary>
        public readonly Dictionary<string, double> DeliveredAt = new Dictionary<string, double>();

        /// <summary>Owner requirement 8: read messages the player moved to the archive (still delivered, still read).</summary>
        public readonly HashSet<string> Archived = new HashSet<string>();

        public bool IsDelivered(string id) => Delivered.Contains(id);

        public void Clear()
        {
            DeliveredAt.Clear();
            Archived.Clear();
            Delivered.Clear();
            Read.Clear();
            Choices.Clear();
            SecretsFound.Clear();
            EndingsSeen.Clear();
        }
    }

    /// <summary>
    /// Runs the story on top of a <see cref="GameSession"/>: delivers messages whose conditions hold,
    /// applies choices (flags, relationships, credits), handles black boxes and picks the ending.
    /// All content comes from a <see cref="StoryDatabase"/>; the state lives in <see cref="GameSession.Story"/>.
    /// </summary>
    public sealed class StoryDirector
    {
        private readonly GameSession _session;
        private readonly Dictionary<string, int> _relations = new Dictionary<string, int>();
        private readonly HashSet<string> _flags = new HashSet<string>();

        public StoryDirector(GameSession session, StoryDatabase database)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Database = database ?? throw new ArgumentNullException(nameof(database));
            Rebuild();
        }

        /// <summary>Raised for every newly delivered message.</summary>
        public event Action<StoryMessage> MessageDelivered;

        public StoryDatabase Database { get; }

        public StoryState State => _session.Story;

        public int SecretsFound => State.SecretsFound.Count;

        public int SecretsTotal => Database.Secrets.Count;

        public int UnreadCount
        {
            get
            {
                int n = 0;
                foreach (var id in State.Delivered)
                {
                    n += State.Read.Contains(id) ? 0 : 1;
                }

                return n;
            }
        }

        /// <summary>Delivered messages with a choice not made yet.</summary>
        public StoryMessage PendingChoice
        {
            get
            {
                foreach (var id in State.Delivered)
                {
                    var m = Database.FindMessage(id);
                    if (m != null && m.HasChoice && !State.Choices.ContainsKey(id))
                    {
                        return m;
                    }
                }

                return null;
            }
        }

        public int GetRelation(string name) => _relations.TryGetValue(name, out int v) ? v : 0;

        public bool HasFlag(string flag) => _flags.Contains(flag);

        /// <summary>True when the return fuel is collected: the player may go home (and see an ending).</summary>
        public bool CanReturnHome => _session.Wallet.Fuel >= _session.Balance.FuelReturnTarget;

        /// <summary>Checks every not-yet-delivered message and delivers those whose conditions hold (file order).</summary>
        public int Update()
        {
            int delivered = 0;
            foreach (var m in Database.Messages)
            {
                if (m.OnlyFromSecret || State.IsDelivered(m.Id) || !AllHold(m.When))
                {
                    continue;
                }

                Deliver(m);
                delivered++;
            }

            return delivered;
        }

        public void MarkRead(string id)
        {
            if (State.IsDelivered(id))
            {
                State.Read.Add(id);
            }
        }

        /// <summary>Chooses an answer. Fails for unknown ids, undelivered messages and repeated answers.</summary>
        public bool Choose(string messageId, string optionId)
        {
            var m = Database.FindMessage(messageId);
            if (m == null || !State.IsDelivered(messageId) || State.Choices.ContainsKey(messageId))
            {
                return false;
            }

            var option = m.Options.Find(o => o.Id == optionId);
            if (option == null)
            {
                return false;
            }

            State.Choices[messageId] = optionId;
            State.Read.Add(messageId);
            Apply(option);
            if (option.Credits > 0)
            {
                _session.Wallet.TryAdd(ResourceKind.Credits, option.Credits);
            }
            else if (option.Credits < 0)
            {
                _session.Wallet.TrySpend(ResourceKind.Credits, Math.Min(-option.Credits, _session.Wallet.Credits));
            }

            Update();
            return true;
        }

        /// <summary>
        /// Picks up a black box. Returns its message (delivered now), or null when unknown, already found,
        /// or lying in a sector that is still closed.
        /// </summary>
        public StoryMessage FindSecret(string secretId)
        {
            var secret = Database.FindSecret(secretId);
            if (secret == null || State.SecretsFound.Contains(secretId) || !IsSecretAvailable(secret))
            {
                return null;
            }

            State.SecretsFound.Add(secretId);
            var m = Database.FindMessage(secret.MessageId);
            if (m != null && !State.IsDelivered(m.Id))
            {
                Deliver(m);
            }

            Update();
            return m;
        }

        public bool IsSecretFound(string secretId) => State.SecretsFound.Contains(secretId);

        /// <summary>Index of the secret's sector, or -1 when the config has no such sector.</summary>
        public int SecretSector(StorySecret secret)
            => secret.SectorId == StoryDatabase.LandingSectorId ? 0 : _session.FindSector(secret.SectorId);

        public bool IsSecretAvailable(StorySecret secret)
        {
            int sector = SecretSector(secret);
            return sector >= 0 && _session.IsSectorUnlocked(sector);
        }

        /// <summary>World position of a secret (sector centre + offset).</summary>
        public Float3 SecretPosition(StorySecret secret)
        {
            int sector = SecretSector(secret);
            return (sector >= 0 ? _session.GetSectorCenter(sector) : Float3.Zero) + secret.Offset;
        }

        /// <summary>The ending the player would get now: the highest-priority one whose conditions hold.</summary>
        public StoryEnding EvaluateEnding()
        {
            StoryEnding best = null;
            foreach (var e in Database.Endings)
            {
                if (AllHold(e.When) && (best == null || e.Priority > best.Priority))
                {
                    best = e;
                }
            }

            return best;
        }

        public void MarkEndingSeen(string endingId)
        {
            if (Database.FindEnding(endingId) != null && !State.EndingsSeen.Contains(endingId))
            {
                State.EndingsSeen.Add(endingId);
            }
        }

        /// <summary>Recomputes flags and relationships from the saved choices (after loading).</summary>
        public void Rebuild()
        {
            _relations.Clear();
            _flags.Clear();
            foreach (var pair in State.Choices)
            {
                var m = Database.FindMessage(pair.Key);
                var option = m?.Options.Find(o => o.Id == pair.Value);
                if (option != null)
                {
                    Apply(option);
                }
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

        private bool Holds(StoryCondition c)
        {
            switch (c.Kind)
            {
                case "never": return false;
                case "minutes": return _session.PlayTimeSeconds >= c.Value * 60.0;
                case "clean": return _session.CleanedFraction >= c.Value;
                case "secrets": return State.SecretsFound.Count >= c.Value;
                case "fuel": return _session.FuelProgress >= c.Value;
                case "deaths": return _session.Deaths >= c.Value;
                case "relation": return GetRelation(c.Arg) >= c.Value;
                case "flag": return _flags.Contains(c.Arg);
                case "read": return State.Read.Contains(c.Arg);
                case "found": return State.SecretsFound.Contains(c.Arg);
                case "upgrade": return _session.Upgrades.IsOwned(c.Arg);
                case "choice": return State.Choices.TryGetValue(c.Arg, out var chosen) && chosen == c.Arg2;
                case "unlocked":
                {
                    int sector = c.Arg == StoryDatabase.LandingSectorId ? 0 : _session.FindSector(c.Arg);
                    return sector >= 0 && _session.IsSectorUnlocked(sector);
                }

                case "sector":
                {
                    int sector = c.Arg == StoryDatabase.LandingSectorId ? 0 : _session.FindSector(c.Arg);
                    return sector >= 0 && _session.GetSectorCleanedFraction(sector) >= c.Value;
                }

                default: return false;
            }
        }

        /// <summary>
        /// Moves a read message to the archive. Refused while it is unread or still waits for an answer, so archiving can never
        /// hide a story decision. Archived mail stays delivered and read (conditions on "read" are unaffected).
        /// </summary>
        public bool Archive(string id)
        {
            var m = Database.FindMessage(id);
            if (m == null || !State.IsDelivered(id) || !State.Read.Contains(id) || (m.HasChoice && !State.Choices.ContainsKey(id)))
            {
                return false;
            }

            return State.Archived.Add(id);
        }

        public bool Unarchive(string id) => State.Archived.Remove(id);

        /// <summary>Unread messages that are not archived (the HUD badge and counter).</summary>
        public int UnreadImportantCount
        {
            get
            {
                int n = 0;
                foreach (var id in State.Delivered)
                {
                    var m = Database.FindMessage(id);
                    if (m != null && !State.Read.Contains(id) && MailCategories.IsImportant(m))
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        private void Deliver(StoryMessage m)
        {
            State.DeliveredAt[m.Id] = _session.PlayTimeSeconds;
            State.Delivered.Add(m.Id);
            MessageDelivered?.Invoke(m);
        }

        private void Apply(StoryOption option)
        {
            foreach (var pair in option.Relations)
            {
                _relations[pair.Key] = GetRelation(pair.Key) + pair.Value;
            }

            foreach (var flag in option.SetFlags)
            {
                _flags.Add(flag);
            }
        }
    }
}
