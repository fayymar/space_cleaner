using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    public enum V2IntroStyle
    {
        /// <summary>The Orbitex wordmark of the advert.</summary>
        Brand,
        Slogan,
        SmallPrint,
        Narration,
        /// <summary>A spoken line with the speaker's name (there is no voice-over: the text is the line).</summary>
        Speech
    }

    /// <summary>One line on the screen of the opening cutscene.</summary>
    public sealed class V2IntroCue
    {
        public readonly string Id;
        public readonly V2IntroStyle Style;
        public readonly float Start, End;
        public readonly string SpeakerRu, SpeakerEn, Ru, En;

        public V2IntroCue(string id, V2IntroStyle style, float start, float end, string ru, string en, string speakerRu = null, string speakerEn = null)
        {
            Id = id;
            Style = style;
            Start = start;
            End = end;
            Ru = ru;
            En = en;
            SpeakerRu = speakerRu;
            SpeakerEn = speakerEn;
        }
    }

    /// <summary>
    /// The opening cutscene as data: when each shot starts and what is written on the screen. The story is the earlier story of
    /// the game (Resources/Story/story_ru.txt): the Orbitex contract, VEGA the dispatcher, the daughter Mira and amendment no. 4
    /// that cancels the flight home. What Orbitex hides is not told here; only the small print of the advert hints at it.
    /// </summary>
    public static class V2IntroScript
    {
        /// <summary>Start of each shot: advert, flight, arrival, silence, VEGA, the whole field, waking up.</summary>
        public static readonly float[] ShotStarts = { 0f, 13f, 21f, 30f, 36f, 47f, 57.5f };

        public const float Duration = 60f;
        public static int ShotCount => ShotStarts.Length;

        /// <summary>From here on the player's own eyes: the camera is back in the hall.</summary>
        public static float WakeAt => ShotStarts[ShotStarts.Length - 1];

        public static readonly IReadOnlyList<V2IntroCue> Cues = new[]
        {
            new V2IntroCue("brand", V2IntroStyle.Brand, 1f, 12.7f, "ОРБИТЕКС", "ORBITEX"),
            new V2IntroCue("advert", V2IntroStyle.Narration, 1.2f, 7.2f,
                "Над Землёй кружат миллионы тонн мусора. Корпорация «Орбитекс» наводит порядок.",
                "Millions of tons of junk circle the Earth. Orbitex Corporation is tidying up."),
            new V2IntroCue("slogan", V2IntroStyle.Slogan, 7.6f, 12.7f,
                "Чистая орбита. Чистая совесть. Чистая зарплата.*",
                "Clean orbit. Clean conscience. Clean pay.*"),
            new V2IntroCue("small_print", V2IntroStyle.SmallPrint, 7.6f, 12.7f,
                "* Условия могут быть изменены в интересах сотрудника.",
                "* Terms may change in the employee's interest."),
            new V2IntroCue("contract", V2IntroStyle.Narration, 13.4f, 20.7f,
                "Контракт оператора очистки. Корабль, оборудование и обратный рейс на Землю — за счёт корпорации.",
                "Cleaning operator contract. The ship, the equipment and the flight back to Earth are on the corporation."),
            new V2IntroCue("mira", V2IntroStyle.Speech, 21.8f, 29.4f,
                "Пап, ты надолго? Я буду зачёркивать дни на календаре.",
                "Dad, will you be gone long? I'll cross off the days on the calendar.",
                "Мира, дочь", "Mira, your daughter"),
            new V2IntroCue("first_day", V2IntroStyle.Narration, 31.2f, 35.6f,
                "Зона высадки. Первый день смены.",
                "Landing zone. First day of the shift."),
            new V2IntroCue("vega_amendment", V2IntroStyle.Speech, 36.6f, 46.7f,
                "Доброе утро, оператор! Пока вы летели, в контракт внесли дополнение № 4. Обратный рейс отменён.",
                "Good morning, operator! While you were on your way, amendment no. 4 was added to the contract. The flight home is cancelled.",
                "ВЕГА, диспетчер «Орбитекса»", "VEGA, Orbitex dispatcher"),
            new V2IntroCue("vega_goal", V2IntroStyle.Speech, 47.5f, 57.2f,
                "Топливо домой вы получите сами, из мусора. Уберёте всё — и свободны. Пожалуйста, не умирайте: это портит статистику отдела.",
                "You will make the fuel for the way home yourself, from junk. Clear it all and you are free. Please do not die: it spoils the department's statistics.",
                "ВЕГА, диспетчер «Орбитекса»", "VEGA, Orbitex dispatcher")
        };

        /// <summary>Shot at a time of the scene, 0-based.</summary>
        public static int ShotAt(float time)
        {
            int shot = 0;
            while (shot + 1 < ShotStarts.Length && time >= ShotStarts[shot + 1])
            {
                shot++;
            }

            return shot;
        }

        public static float ShotEnd(int shot) => shot + 1 < ShotStarts.Length ? ShotStarts[shot + 1] : Duration;

        /// <summary>0 at the start of the shot, 1 at its end.</summary>
        public static float ShotProgress(float time)
        {
            int s = ShotAt(time);
            float k = (time - ShotStarts[s]) / (ShotEnd(s) - ShotStarts[s]);
            return k < 0f ? 0f : k > 1f ? 1f : k;
        }
    }
}
