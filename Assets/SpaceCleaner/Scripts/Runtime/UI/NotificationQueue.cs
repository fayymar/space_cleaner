using System.Collections.Generic;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Centre-screen notifications (presentation only, engine-free so tests can drive the clock):
    /// <list type="bullet">
    /// <item>at most <see cref="MaxVisible"/> at once — the rest wait in a queue instead of piling up;</item>
    /// <item>important messages (warnings, story radio) go before ordinary ones;</item>
    /// <item>a repeated text is merged into the visible / waiting one (counter «×2», timer restarted), never duplicated;</item>
    /// <item>the display time starts when a message is actually shown and grows with its length (long radio lines
    /// stay readable), then it fades out.</item>
    /// </list>
    /// </summary>
    public sealed class NotificationQueue
    {
        public const int MaxVisible = 2;
        public const int MaxQueued = 8;
        public const float FadeSeconds = 0.6f;

        /// <summary>Reading time: a base plus a share per character, capped.</summary>
        public static float ReadingSeconds(string text, float requested)
        {
            int n = text?.Length ?? 0;
            float byLength = 2.2f + n / 17f;
            return System.Math.Min(12f, System.Math.Max(requested, byLength));
        }

        public sealed class Note
        {
            public string Text;
            public bool Important;

            /// <summary>Death and similar: pushes any non-critical message off the screen at once.</summary>
            public bool Critical;
            public float Duration;
            public float PostedAt;
            public float ShownAt = -1f;
            public int Count = 1;

            public bool Shown => ShownAt >= 0f;
            public float EndsAt => ShownAt + Duration;
        }

        private readonly List<Note> _notes = new List<Note>();
        private readonly List<Note> _visible = new List<Note>();

        /// <summary>All notifications, shown and waiting (oldest first).</summary>
        public IReadOnlyList<Note> All => _notes;

        /// <summary>The ones on screen now (at most <see cref="MaxVisible"/>), in the order they appeared.</summary>
        public IReadOnlyList<Note> Visible => _visible;

        public void Post(string text, bool important, float seconds, float now, bool critical = false)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            foreach (var n in _notes)
            {
                if (n.Text == text)
                {
                    n.Count++;
                    n.Important |= important || critical;
                    n.Critical |= critical;
                    n.Duration = System.Math.Max(n.Duration, ReadingSeconds(text, seconds));
                    if (n.Shown)
                    {
                        n.ShownAt = now; // stays up for the repeat, no second line
                    }

                    return;
                }
            }

            _notes.Add(new Note { Text = text, Important = important || critical, Critical = critical, Duration = ReadingSeconds(text, seconds), PostedAt = now });
            while (_notes.Count > MaxQueued)
            {
                // too many at once: drop the oldest ordinary waiting one (warnings and the radio are kept)
                int drop = _notes.FindIndex(n => !n.Shown && !n.Important);
                if (drop < 0)
                {
                    drop = _notes.FindIndex(n => !n.Shown);
                }

                _notes.RemoveAt(drop >= 0 ? drop : 0);
            }
        }

        /// <summary>Removes finished ones and moves waiting ones onto the screen.</summary>
        public void Tick(float now)
        {
            // a waiting critical message (death, oxygen, cargo) pushes an ordinary one off the screen: it fades out now
            // (M15.1: critical ones no longer need a slot here, they have their own lane)
            bool importantWaiting = _notes.Exists(n => !n.Shown && n.Important && !n.Critical);
            if (importantWaiting && _notes.FindAll(n => n.Shown && !n.Critical).Count >= MaxVisible)
            {
                var ordinary = _notes.Find(n => n.Shown && !n.Important && n.EndsAt > now + FadeSeconds);
                if (ordinary != null)
                {
                    ordinary.ShownAt = now + FadeSeconds - ordinary.Duration;
                }
            }

            _notes.RemoveAll(n => n.Shown && now > n.EndsAt);
            _visible.Clear();
            int ordinaryShown = 0;
            bool criticalShown = false;
            foreach (var n in _notes)
            {
                if (n.Shown)
                {
                    _visible.Add(n);
                    if (n.Critical)
                    {
                        criticalShown = true;
                    }
                    else
                    {
                        ordinaryShown++;
                    }
                }
            }

            // M15.1: critical messages have their own lane in the centre of the HUD: one at a time, shown at once,
            // never waiting behind the two ordinary slots.
            if (!criticalShown)
            {
                var crit = _notes.Find(n => !n.Shown && n.Critical);
                if (crit != null)
                {
                    crit.ShownAt = now;
                    _visible.Add(crit);
                }
            }

            while (ordinaryShown < MaxVisible)
            {
                Note next = null;
                foreach (var n in _notes)
                {
                    if (!n.Shown && !n.Critical && (next == null || Rank(n) > Rank(next)))
                    {
                        next = n;
                    }
                }

                if (next == null)
                {
                    break;
                }

                next.ShownAt = now;
                _visible.Add(next);
                ordinaryShown++;
            }
        }

        private static int Rank(Note n) => n.Critical ? 2 : n.Important ? 1 : 0;

        /// <summary>Opacity: fades in quickly, out over the last <see cref="FadeSeconds"/>.</summary>
        public static float Alpha(Note n, float now)
        {
            if (!n.Shown)
            {
                return 0f;
            }

            float fadeIn = System.Math.Min(1f, (now - n.ShownAt) / 0.2f);
            float fadeOut = System.Math.Min(1f, (n.EndsAt - now) / FadeSeconds);
            return System.Math.Max(0f, System.Math.Min(fadeIn, fadeOut));
        }

        /// <summary>The title screen hid the game: what was already on screen gets its full time again.</summary>
        public void RestartShown(float now)
        {
            foreach (var n in _notes)
            {
                if (n.Shown)
                {
                    n.ShownAt = now;
                }
            }
        }

        public void Clear()
        {
            _notes.Clear();
            _visible.Clear();
        }

        /// <summary>The line as displayed: the text, plus «×N» when it was repeated.</summary>
        public static string Display(Note n) => n.Count > 1 ? n.Text + "  ×" + n.Count : n.Text;
    }
}
