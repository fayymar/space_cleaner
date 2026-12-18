using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceCleaner.Core
{
    /// <summary>How a story message reaches the player.</summary>
    public enum StoryChannel
    {
        /// <summary>Spoken on the radio: shown as a subtitle at once, then kept in the journal.</summary>
        Radio = 0,

        /// <summary>Text on the capsule/ship terminal (mail, corporate notices).</summary>
        Terminal = 1,

        /// <summary>A personal letter.</summary>
        Letter = 2,

        /// <summary>A recording from a black box found in space (a secret).</summary>
        BlackBox = 3,

        /// <summary>A document (contracts, reports).</summary>
        Document = 4,
    }

    /// <summary>One condition of a trigger. All conditions of a trigger must hold.</summary>
    public sealed class StoryCondition
    {
        public string Kind = string.Empty;
        public string Arg = string.Empty;
        public string Arg2 = string.Empty;
        public double Value;
        public bool Negate;

        public override string ToString() => (Negate ? "!" : string.Empty) + Kind + " " + Arg + " " + Arg2 + " " + Value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>One answer of a choice and what it changes.</summary>
    public sealed class StoryOption
    {
        public string Id = string.Empty;
        public string Text = string.Empty;

        /// <summary>Relationship changes, e.g. family +1, corp -1.</summary>
        public readonly Dictionary<string, int> Relations = new Dictionary<string, int>();

        public readonly List<string> SetFlags = new List<string>();
        public long Credits;
    }

    public sealed class StoryMessage
    {
        public string Id = string.Empty;
        public StoryChannel Channel = StoryChannel.Radio;
        public string From = string.Empty;
        public string Title = string.Empty;
        public string Text = string.Empty;
        public readonly List<StoryCondition> When = new List<StoryCondition>();
        public readonly List<StoryOption> Options = new List<StoryOption>();

        /// <summary>Set when found (black boxes): the message comes from a secret, not from a trigger.</summary>
        public bool OnlyFromSecret;

        public bool HasChoice => Options.Count > 0;

        /// <summary>Owner requirement 8: mailbox category from the file ("category:"); null = derived from channel and sender.</summary>
        public MailCategory? Category;

        /// <summary>Owner requirement 7: marked important in the file ("important: yes"); messages with a choice are always important.</summary>
        public bool Important;
    }

    /// <summary>A hidden object in space (black box). Picking it up delivers its message.</summary>
    public sealed class StorySecret
    {
        public string Id = string.Empty;

        /// <summary>Sector id ("landing" = the landing zone).</summary>
        public string SectorId = "landing";

        /// <summary>Offset from the sector centre, metres.</summary>
        public Float3 Offset;

        public string MessageId = string.Empty;
    }

    public sealed class StoryEnding
    {
        public string Id = string.Empty;
        public string Title = string.Empty;
        public string Text = string.Empty;

        /// <summary>Higher is checked first. The ending with no conditions is the fallback.</summary>
        public int Priority;

        public readonly List<StoryCondition> When = new List<StoryCondition>();
    }

    /// <summary>
    /// M7 story content: messages with triggers and choices, secrets and endings. Loaded from a
    /// plain text file that a designer can edit (Assets/SpaceCleaner/Resources/Story/story_ru.txt).
    /// The format is described at the top of that file; <see cref="Parse"/> reports every problem
    /// with its line number instead of guessing.
    /// </summary>
    public sealed class StoryDatabase
    {
        public const string LandingSectorId = "landing";

        public readonly List<StoryMessage> Messages = new List<StoryMessage>();
        public readonly List<StorySecret> Secrets = new List<StorySecret>();
        public readonly List<StoryEnding> Endings = new List<StoryEnding>();

        public StoryMessage FindMessage(string id)
        {
            foreach (var m in Messages)
            {
                if (m.Id == id)
                {
                    return m;
                }
            }

            return null;
        }

        public StorySecret FindSecret(string id)
        {
            foreach (var s in Secrets)
            {
                if (s.Id == id)
                {
                    return s;
                }
            }

            return null;
        }

        public StoryEnding FindEnding(string id)
        {
            foreach (var e in Endings)
            {
                if (e.Id == id)
                {
                    return e;
                }
            }

            return null;
        }

        // ------------------------------------------------------------------ parsing

        /// <summary>Parses the story file. <paramref name="errors"/> gets "line N: problem" entries.</summary>
        public static StoryDatabase Parse(string text, List<string> errors)
        {
            var db = new StoryDatabase();
            errors = errors ?? new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                errors.Add("Story file is empty.");
                return db;
            }

            var lines = text.Replace("\r\n", "\n").Split('\n');
            object current = null;
            StringBuilder body = null;
            for (int n = 0; n < lines.Length; n++)
            {
                string raw = lines[n];
                string line = raw.Trim();
                int lineNo = n + 1;

                if (body != null && !line.StartsWith("@", StringComparison.Ordinal) && !line.StartsWith("choice ", StringComparison.Ordinal))
                {
                    if (!line.StartsWith("#", StringComparison.Ordinal) || raw.StartsWith(" ", StringComparison.Ordinal))
                    {
                        body.Append(line).Append('\n');
                    }

                    continue;
                }

                if (body != null)
                {
                    SetBody(current, body);
                    body = null;
                }

                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.StartsWith("@", StringComparison.Ordinal))
                {
                    current = StartBlock(db, line, lineNo, errors);
                    continue;
                }

                if (current == null)
                {
                    errors.Add($"line {lineNo}: text outside a block (start one with @message, @secret or @ending).");
                    continue;
                }

                if (line == "text:")
                {
                    body = new StringBuilder();
                    continue;
                }

                if (line.StartsWith("choice ", StringComparison.Ordinal))
                {
                    if (current is StoryMessage msg)
                    {
                        ParseChoice(msg, line.Substring(7), lineNo, errors);
                    }
                    else
                    {
                        errors.Add($"line {lineNo}: only messages can have choices.");
                    }

                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    errors.Add($"line {lineNo}: expected 'key = value'.");
                    continue;
                }

                SetField(current, line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim(), lineNo, errors);
            }

            if (body != null)
            {
                SetBody(current, body);
            }

            Check(db, errors);
            return db;
        }

        private static object StartBlock(StoryDatabase db, string line, int lineNo, List<string> errors)
        {
            var parts = line.Substring(1).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !IsId(parts[1]))
            {
                errors.Add($"line {lineNo}: expected '@message id', '@secret id' or '@ending id' (id: latin letters, digits, _).");
                return null;
            }

            switch (parts[0])
            {
                case "message":
                    var m = new StoryMessage { Id = parts[1] };
                    db.Messages.Add(m);
                    return m;
                case "secret":
                    var s = new StorySecret { Id = parts[1] };
                    db.Secrets.Add(s);
                    return s;
                case "ending":
                    var e = new StoryEnding { Id = parts[1] };
                    db.Endings.Add(e);
                    return e;
                default:
                    errors.Add($"line {lineNo}: unknown block '@{parts[0]}'.");
                    return null;
            }
        }

        private static void SetBody(object block, StringBuilder body)
        {
            string text = body.ToString().Trim('\n', ' ');
            if (block is StoryMessage m)
            {
                m.Text = text;
            }
            else if (block is StoryEnding e)
            {
                e.Text = text;
            }
        }

        private static void SetField(object block, string key, string value, int lineNo, List<string> errors)
        {
            switch (block)
            {
                case StoryMessage m:
                    switch (key)
                    {
                        case "channel":
                            if (!TryChannel(value, out m.Channel))
                            {
                                errors.Add($"line {lineNo}: unknown channel '{value}' (radio, terminal, letter, blackbox, document).");
                            }

                            return;
                        case "from": m.From = value; return;
                        case "title": m.Title = value; return;
                        case "category":
                            if (!MailCategories.TryParse(value, out var cat))
                            {
                                errors.Add($"line {lineNo}: unknown category '{value}' (vega, story, technical, system, personal, intercepted).");
                            }
                            else
                            {
                                m.Category = cat;
                            }

                            return;
                        case "important": m.Important = value == "yes" || value == "true" || value == "1"; return;
                        case "when": ParseConditions(value, m.When, lineNo, errors); return;
                    }

                    break;
                case StorySecret s:
                    switch (key)
                    {
                        case "sector": s.SectorId = value; return;
                        case "message": s.MessageId = value; return;
                        case "position":
                            var xyz = value.Split(',');
                            if (xyz.Length == 3 && TryNumber(xyz[0], out double x) && TryNumber(xyz[1], out double y) && TryNumber(xyz[2], out double z))
                            {
                                s.Offset = new Float3((float)x, (float)y, (float)z);
                            }
                            else
                            {
                                errors.Add($"line {lineNo}: position must be 'x, y, z' in metres.");
                            }

                            return;
                    }

                    break;
                case StoryEnding e:
                    switch (key)
                    {
                        case "title": e.Title = value; return;
                        case "when": ParseConditions(value, e.When, lineNo, errors); return;
                        case "priority":
                            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out e.Priority))
                            {
                                errors.Add($"line {lineNo}: priority must be a whole number.");
                            }

                            return;
                    }

                    break;
                case null:
                    return; // the block header was wrong; already reported
            }

            errors.Add($"line {lineNo}: unknown key '{key}'.");
        }

        /// <summary>"id = Text | family+1 corp-1 credits+500 flag:name"</summary>
        private static void ParseChoice(StoryMessage msg, string rest, int lineNo, List<string> errors)
        {
            int eq = rest.IndexOf('=');
            if (eq <= 0)
            {
                errors.Add($"line {lineNo}: expected 'choice id = text | effects'.");
                return;
            }

            var option = new StoryOption { Id = rest.Substring(0, eq).Trim() };
            string after = rest.Substring(eq + 1);
            int bar = after.IndexOf('|');
            option.Text = (bar >= 0 ? after.Substring(0, bar) : after).Trim();
            if (!IsId(option.Id) || option.Text.Length == 0)
            {
                errors.Add($"line {lineNo}: a choice needs an id (latin letters, digits, _) and a text.");
                return;
            }

            if (bar >= 0)
            {
                foreach (var effect in after.Substring(bar + 1).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (effect.StartsWith("flag:", StringComparison.Ordinal) && IsId(effect.Substring(5)))
                    {
                        option.SetFlags.Add(effect.Substring(5));
                        continue;
                    }

                    int sign = effect.IndexOfAny(new[] { '+', '-' });
                    if (sign > 0 && int.TryParse(effect.Substring(sign), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int amount))
                    {
                        string name = effect.Substring(0, sign);
                        if (name == "credits")
                        {
                            option.Credits += amount;
                            continue;
                        }

                        if (IsId(name))
                        {
                            option.Relations[name] = (option.Relations.TryGetValue(name, out int had) ? had : 0) + amount;
                            continue;
                        }
                    }

                    errors.Add($"line {lineNo}: unknown effect '{effect}' (examples: family+1, corp-1, credits+500, flag:name).");
                }
            }

            msg.Options.Add(option);
        }

        /// <summary>
        /// "minutes >= 2; clean >= 30%; sector rocket_graveyard >= 60%; unlocked satellite_belt; flag x; !flag y;
        /// secrets >= 2; fuel >= 100%; read intro; upgrade drones_1; deaths >= 1; family >= 2; choice msg = option; never"
        /// </summary>
        private static void ParseConditions(string value, List<StoryCondition> into, int lineNo, List<string> errors)
        {
            foreach (var part in value.Split(';'))
            {
                string c = part.Trim();
                if (c.Length == 0)
                {
                    continue;
                }

                var cond = new StoryCondition();
                if (c.StartsWith("!", StringComparison.Ordinal))
                {
                    cond.Negate = true;
                    c = c.Substring(1).Trim();
                }

                var t = c.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                bool ok = false;
                if (t.Length == 1 && t[0] == "never")
                {
                    cond.Kind = "never";
                    ok = true;
                }
                else if (t.Length == 3 && t[1] == ">=" && TryNumber(t[2], out double v))
                {
                    cond.Kind = t[0];
                    cond.Value = v;
                    ok = cond.Kind == "minutes" || cond.Kind == "clean" || cond.Kind == "secrets" || cond.Kind == "fuel"
                         || cond.Kind == "deaths" || IsId(cond.Kind);
                    if (cond.Kind != "minutes" && cond.Kind != "clean" && cond.Kind != "secrets" && cond.Kind != "fuel" && cond.Kind != "deaths")
                    {
                        cond.Arg = cond.Kind; // relationship: family >= 2
                        cond.Kind = "relation";
                    }
                }
                else if (t.Length == 4 && t[0] == "sector" && t[2] == ">=" && TryNumber(t[3], out double f))
                {
                    cond.Kind = "sector";
                    cond.Arg = t[1];
                    cond.Value = f;
                    ok = IsId(t[1]);
                }
                else if (t.Length == 2 && (t[0] == "unlocked" || t[0] == "flag" || t[0] == "read" || t[0] == "upgrade" || t[0] == "found"))
                {
                    cond.Kind = t[0];
                    cond.Arg = t[1];
                    ok = IsId(t[1]);
                }
                else if (t.Length == 4 && t[0] == "choice" && t[2] == "=")
                {
                    cond.Kind = "choice";
                    cond.Arg = t[1];
                    cond.Arg2 = t[3];
                    ok = IsId(t[1]) && IsId(t[3]);
                }

                if (ok)
                {
                    into.Add(cond);
                }
                else
                {
                    errors.Add($"line {lineNo}: cannot read condition '{part.Trim()}'.");
                }
            }
        }

        /// <summary>Numbers like 2, 0.5 or 30% (= 0.3).</summary>
        private static bool TryNumber(string text, out double value)
        {
            text = text.Trim();
            bool percent = text.EndsWith("%", StringComparison.Ordinal);
            if (percent)
            {
                text = text.Substring(0, text.Length - 1);
            }

            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
            {
                return false;
            }

            if (percent)
            {
                value /= 100.0;
            }

            return true;
        }

        private static bool TryChannel(string value, out StoryChannel channel)
        {
            switch (value)
            {
                case "radio": channel = StoryChannel.Radio; return true;
                case "terminal": channel = StoryChannel.Terminal; return true;
                case "letter": channel = StoryChannel.Letter; return true;
                case "blackbox": channel = StoryChannel.BlackBox; return true;
                case "document": channel = StoryChannel.Document; return true;
                default: channel = StoryChannel.Radio; return false;
            }
        }

        public static bool IsId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64)
            {
                return false;
            }

            foreach (char ch in id)
            {
                if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_'))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Cross-checks: unique ids, references that exist, exactly one fallback ending.</summary>
        private static void Check(StoryDatabase db, List<string> errors)
        {
            var ids = new HashSet<string>();
            foreach (var m in db.Messages)
            {
                if (!ids.Add("m:" + m.Id))
                {
                    errors.Add($"Duplicate message id '{m.Id}'.");
                }

                if (string.IsNullOrEmpty(m.Text))
                {
                    errors.Add($"Message '{m.Id}' has no text.");
                }

                var optionIds = new HashSet<string>();
                foreach (var o in m.Options)
                {
                    if (!optionIds.Add(o.Id))
                    {
                        errors.Add($"Message '{m.Id}' has the choice '{o.Id}' twice.");
                    }
                }

                CheckRefs(db, m.When, "Message '" + m.Id + "'", errors);
            }

            foreach (var s in db.Secrets)
            {
                if (!ids.Add("s:" + s.Id))
                {
                    errors.Add($"Duplicate secret id '{s.Id}'.");
                }

                var m = db.FindMessage(s.MessageId);
                if (m == null)
                {
                    errors.Add($"Secret '{s.Id}' points to unknown message '{s.MessageId}'.");
                }
                else
                {
                    m.OnlyFromSecret = true;
                }

                if (!IsId(s.SectorId))
                {
                    errors.Add($"Secret '{s.Id}' has an invalid sector id.");
                }
            }

            int fallbacks = 0;
            foreach (var e in db.Endings)
            {
                if (!ids.Add("e:" + e.Id))
                {
                    errors.Add($"Duplicate ending id '{e.Id}'.");
                }

                if (string.IsNullOrEmpty(e.Title) || string.IsNullOrEmpty(e.Text))
                {
                    errors.Add($"Ending '{e.Id}' needs a title and a text.");
                }

                fallbacks += e.When.Count == 0 ? 1 : 0;
                CheckRefs(db, e.When, "Ending '" + e.Id + "'", errors);
            }

            if (db.Endings.Count > 0 && fallbacks == 0)
            {
                errors.Add("No fallback ending: one ending must have no conditions, so the game can always end.");
            }
        }

        private static void CheckRefs(StoryDatabase db, List<StoryCondition> conditions, string owner, List<string> errors)
        {
            foreach (var c in conditions)
            {
                if ((c.Kind == "read" || c.Kind == "choice") && db.FindMessage(c.Arg) == null)
                {
                    errors.Add($"{owner}: condition refers to unknown message '{c.Arg}'.");
                }

                if (c.Kind == "choice" && db.FindMessage(c.Arg) is StoryMessage m && m.Options.Find(o => o.Id == c.Arg2) == null)
                {
                    errors.Add($"{owner}: message '{c.Arg}' has no choice '{c.Arg2}'.");
                }

                if (c.Kind == "found" && db.FindSecret(c.Arg) == null)
                {
                    errors.Add($"{owner}: condition refers to unknown secret '{c.Arg}'.");
                }

                // M11: a typo in a flag or relationship name parsed fine and was silently never true.
                if (c.Kind == "flag" && !db.Messages.Exists(msg => msg.Options.Exists(o => o.SetFlags.Contains(c.Arg))))
                {
                    errors.Add($"{owner}: no answer sets flag '{c.Arg}'.");
                }

                if (c.Kind == "relation" && !db.Messages.Exists(msg => msg.Options.Exists(o => o.Relations.ContainsKey(c.Arg))))
                {
                    errors.Add($"{owner}: no answer changes relationship '{c.Arg}'.");
                }
            }
        }

        /// <summary>
        /// M11: sector and upgrade ids used by conditions and black boxes that the config does not have (the parser
        /// cannot know the config). Such a message or ending would silently never come. Empty when all is fine.
        /// </summary>
        public List<string> FindUnknownConfigIds(ICollection<string> sectorIds, ICollection<string> upgradeIds)
        {
            var problems = new List<string>();
            void Check(List<StoryCondition> when, string owner)
            {
                foreach (var c in when)
                {
                    bool sector = c.Kind == "unlocked" || c.Kind == "sector";
                    if (sector && c.Arg != LandingSectorId && !sectorIds.Contains(c.Arg))
                    {
                        problems.Add($"{owner}: unknown sector '{c.Arg}'.");
                    }

                    if (c.Kind == "upgrade" && !upgradeIds.Contains(c.Arg))
                    {
                        problems.Add($"{owner}: unknown upgrade '{c.Arg}'.");
                    }
                }
            }

            foreach (var m in Messages)
            {
                Check(m.When, "Message '" + m.Id + "'");
            }

            foreach (var e in Endings)
            {
                Check(e.When, "Ending '" + e.Id + "'");
            }

            foreach (var x in Secrets)
            {
                if (x.SectorId != LandingSectorId && !sectorIds.Contains(x.SectorId))
                {
                    problems.Add($"Secret '{x.Id}': unknown sector '{x.SectorId}'.");
                }
            }

            return problems;
        }
    }
}
