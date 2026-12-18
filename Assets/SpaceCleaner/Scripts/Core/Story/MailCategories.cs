using System;

namespace SpaceCleaner.Core
{
    /// <summary>Owner requirement 8: the PDA mailbox categories.</summary>
    public enum MailCategory
    {
        /// <summary>VEGA dispatch and the company's official notices.</summary>
        Vega = 0,

        /// <summary>Story messages.</summary>
        Story = 1,

        /// <summary>Technical: equipment, research, ship systems.</summary>
        Technical = 2,

        /// <summary>System notices of the suit / PDA itself.</summary>
        System = 3,

        /// <summary>Personal letters.</summary>
        Personal = 4,

        /// <summary>Intercepted transmissions and recordings found in space.</summary>
        Intercepted = 5,
    }

    /// <summary>
    /// Category and importance of a delivered message. An explicit "category:" / "important:" in the story file wins; otherwise
    /// they follow the channel and the sender (no story text is changed to classify mail).
    /// </summary>
    public static class MailCategories
    {
        public static bool TryParse(string value, out MailCategory category)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "vega": category = MailCategory.Vega; return true;
                case "story": category = MailCategory.Story; return true;
                case "technical": category = MailCategory.Technical; return true;
                case "system": category = MailCategory.System; return true;
                case "personal": category = MailCategory.Personal; return true;
                case "intercepted": category = MailCategory.Intercepted; return true;
                default: category = MailCategory.Story; return false;
            }
        }

        public static MailCategory Of(StoryMessage m)
        {
            if (m.Category.HasValue)
            {
                return m.Category.Value;
            }

            switch (m.Channel)
            {
                case StoryChannel.BlackBox: return MailCategory.Intercepted;
                case StoryChannel.Letter: return MailCategory.Personal;
                case StoryChannel.Document: return MailCategory.Story;
                default: return FromCompany(m.From) ? MailCategory.Vega : m.Channel == StoryChannel.Terminal ? MailCategory.Technical : MailCategory.Story;
            }
        }

        /// <summary>Story mail and anything waiting for an answer stands out in the list.</summary>
        public static bool IsImportant(StoryMessage m) => m.Important || m.HasChoice || Of(m) == MailCategory.Story;

        private static bool FromCompany(string from)
        {
            if (string.IsNullOrEmpty(from))
            {
                return false;
            }

            return from.IndexOf("ВЕГА", StringComparison.OrdinalIgnoreCase) >= 0 || from.IndexOf("VEGA", StringComparison.OrdinalIgnoreCase) >= 0
                   || from.IndexOf("Орбитекс", StringComparison.OrdinalIgnoreCase) >= 0 || from.IndexOf("Orbitex", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
