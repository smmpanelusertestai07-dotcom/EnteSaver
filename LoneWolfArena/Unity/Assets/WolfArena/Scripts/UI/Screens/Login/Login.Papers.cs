// The PRIVACY POLICY and the TERMS OF USE as the game shows them: on the first page (Login) and in SETTINGS, ACCOUNT
// (SettingsAccount). The words are LegalTexts', which LoneWolfArena/server/tools/legal.mjs makes from their one source,
// LoneWolfArena/legal/ (its README.txt has the rules): they replace Godot's Privacy Notice and Terms of Use
// (Tools/ported_from/unity_only.txt). What this file adds is the name of the grievance officer and what a release needs.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class Login
    {
        /// The name of the grievance officer, a text that only a release build carries (Editor's ReleaseMode writes it for that one
        /// build): it is the name of a person, and the repository is public.
        public const string OFFICER_RESOURCE = "LegalOfficer";
        /// .. and what every other build says in its place, as the website does while it is not known.
        public const string OFFICER_LATER = "(the name follows with the launch)";
        const string OFFICER_MARK = "{OFFICER}";
        /// The policy's sentence about the report a release's asks carry (IntegrityReport.NOTICE: the same words).
        const string SIGNALS_WORDS = "Against cheating, the game tells us whether it or your phone was changed.";

        /// Who answers complaints (the two texts, SUPPORT's first page). Read when a page is made: never in a frame.
        public static string Officer()
        {
            var carried = Resources.Load<TextAsset>(OFFICER_RESOURCE);
            string name = carried != null ? carried.text.Trim() : "";
            return name != "" ? name : OFFICER_LATER;
        }

        /// The PRIVACY POLICY as [title, text] sections: an untitled one with its date line, then its parts, a line a paragraph.
        public static List<(string title, string text)> PrivacySections() => Paper(LegalTexts.PRIVACY, Officer());

        /// The TERMS OF USE, alike.
        public static List<(string title, string text)> TermsSections() => Paper(LegalTexts.TERMS, Officer());

        public static List<(string title, string text)> Paper((string title, string text)[] made, string officer)
        {
            var shown = new List<(string title, string text)>(made.Length);
            foreach (var part in made)
                shown.Add((part.title, part.text.Replace(OFFICER_MARK, officer)));
            return shown;
        }

        /// What still stops a release because of the two texts, in plain words; "" when nothing does. Never the officer's name in it.
        public static string ReleaseFault(string officer) => ReleaseFault(officer, LegalTexts.FINAL, LegalTexts.NAME, LegalTexts.DOMAIN,
            CoinsTexts.CONTACT, string.Concat(PrivacySections().ConvertAll(s => s.text)), IntegrityReport.SEND_SIGNALS);

        public static string ReleaseFault(string officer, string final, string name, string domain, string contact, string policy, bool signals)
        {
            const string where = " (LoneWolfArena/legal/README.txt)";
            if (final == "")
                return "the PRIVACY POLICY and the TERMS OF USE are still a draft: they need their maker's yes first" + where;
            if (name == "" || domain == "" || contact == "")
                return "the PRIVACY POLICY and the TERMS OF USE do not know the game's name, its website or its mail address yet: fill in "
                    + "server/site/brand.json, then run server/tools/legal.mjs" + where;
            if (string.IsNullOrWhiteSpace(officer) || officer.Trim().IndexOf(' ') < 0)
                return "the PRIVACY POLICY needs the name of the grievance officer, first name and family name (server/SITE.txt, section 3)";
            if (policy.Contains(SIGNALS_WORDS) != signals)
                return signals
                    ? "the game tells the server whether it or the phone was changed (IntegrityReport.SEND_SIGNALS), and the PRIVACY POLICY does not say so" + where
                    : "the PRIVACY POLICY says that the game tells us whether it or the phone was changed, and this build does not "
                        + "(IntegrityReport.SEND_SIGNALS): switch it on, or take the sentence out" + where;
            return "";
        }
    }
}
