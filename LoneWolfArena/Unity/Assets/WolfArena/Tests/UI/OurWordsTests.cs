// lane growth: Assets/WolfArena/Tests/UI/OurWordsTests.cs, assembly WolfArena.UI.Tests: one word for one thing on every page
// (Tools/ported_from/growth.txt): friends who play together are a TEAM, not a group; a line that says what is wrong says what to do next, and
// is short enough to be read in passing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    public class OurWordsTests
    {
        /// The words that are out.
        static readonly Regex Old = new Regex(
            @"\bGROUPS?\b|\b(?:[Yy]our|[Tt]heir|the|a) groups?\b|\bELIMINATIONS?\b|\bSCOPE MANUAL\b|\bPICK YOUR WEAPON\b|\bSELECTED WEAPON\b");

        /// Where one still stands: the answers of the relay, which are said in our words (SocialTexts.InTeamWords, SocialChat), and the invitation
        /// of an older app, which is read.
        static readonly HashSet<string> Read = new HashSet<string>(StringComparer.Ordinal)
        {
            "SocialTexts.cs: EXIT YOUR GROUP", "SocialTexts.cs: GROUP", "SocialTexts.cs: Your group's leader", "SocialTexts.cs: you left the group.",
            "SocialChat.cs: NO GROUP", "SocialContracts.cs: NO GROUP", "RoomTexts.cs: GROUP CODE",
        };

        [Test]
        public void TheOldWordsAreOutOfThePagesTexts()
        {
            var found = new List<string>();
            foreach (string part in new[] { "UI", "UI.Hud", "Server", "Game", "App" })
            {
                string[] files = Directory.GetFiles(Path.Combine(Application.dataPath, "WolfArena", "Scripts", part), "*.cs", SearchOption.AllDirectories);
                Assert.That(files, Is.Not.Empty, part);
                foreach (string file in files)
                {
                    string name = Path.GetFileName(file);
                    if (name == "LegalTexts.cs")
                        continue;                       // the policy speaks for itself
                    found.AddRange(Strings(File.ReadAllText(file)).Where(s => Old.IsMatch(s)).Select(s => name + ": " + s).Where(s => !Read.Contains(s)));
                }
            }
            Assert.That(found, Is.Empty);
        }

        /// The texts in quotes of a C# file, without its comments.
        static IEnumerable<string> Strings(string code)
        {
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (c == '/' && code[i + 1] == '/')
                {
                    i = code.IndexOf('\n', i);
                    if (i < 0)
                        yield break;
                }
                else if (c == '/' && code[i + 1] == '*')
                    i = code.IndexOf("*/", i + 2, StringComparison.Ordinal) + 1;
                else if (c == '\'')
                    i = code.IndexOf('\'', i + (code[i + 1] == '\\' ? 3 : 2));
                else if (c == '"')
                {
                    bool plain = i == 0 || code[i - 1] != '@' && !(code[i - 1] == '$' && code[i - 2] == '@');
                    int from = ++i;
                    while (code[i] != '"' || !plain && code[i + 1] == '"')
                        i += code[i] == '"' || plain && code[i] == '\\' ? 2 : 1;
                    yield return code.Substring(from, i - from);
                }
            }
        }

        [Test]
        public void TheRelaysAnswersAreSaidInTheSameWords()
        {
            Assert.That(SocialTexts.InTeamWords("EXIT YOUR GROUP FIRST"), Is.EqualTo("LEAVE YOUR TEAM FIRST"));
            Assert.That(SocialTexts.InTeamWords("THIS IS YOUR OWN GROUP CODE"), Is.EqualTo("THIS IS YOUR OWN TEAM CODE"));
            Assert.That(SocialTexts.InTeamWords("A GROUP CODE HAS 10 DIGITS"), Is.EqualTo("A TEAM CODE HAS 10 DIGITS"));
            Assert.That(SocialTexts.InTeamWords(GStr.Format(GroupApps.OTHER_APP_LEADER, "GROUPIE")),
                Is.EqualTo(GStr.Format("Your team's leader %s plays another version of the game, so you left the team. Ask them to install the latest update.", "GROUPIE")));
            Assert.That(NetVoice.MODE_NAMES.Select(SocialTexts.InTeamWords), Is.EqualTo(new[] { "OFF", "ALL", "TEAM" }));
            Assert.That(SocialTexts.InTeamWords(null), Is.EqualTo(""));
        }

        [Test]
        public void ANoticeOfTheLobbyHasAtMostNinetyLettersAndNoBrackets()
        {
            var notices = typeof(LobbyRules).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()).ToList();
            notices.AddRange(LobbyRules.GATE_REASONS.Values);
            notices.Add(LobbyRules.DuelGroupText(4));
            notices.Add(LobbyRules.FillOffNotice(4).text);
            Assert.That(notices.Count, Is.GreaterThan(12));
            foreach (string s in notices)
            {
                Assert.That(s.Length, Is.LessThanOrEqualTo(90), s);
                Assert.That(s, Does.Not.Contain("("), s);
            }
        }

        [Test]
        public void ALineAboutWhatIsWrongIsASentenceOfAtMostSeventyLetters()
        {
            foreach (string s in new[]
            {
                SocialTexts.SEVERAL_IDS, SocialTexts.START_ONLY, SocialTexts.OWN_ID, SocialTexts.BLOCKED_ID, SocialTexts.ID_OFFLINE, SocialTexts.PASTE_ID,
                SocialTexts.NOT_SENT, SocialProfile.ADD_FAILED, SocialTeam.CODE_NOTE, QuickSearch.NOBODY_TEXT, ResultsScreen.FRIEND_DUELS_OFF,
                LobbyOnline.GROUP_NO_1V1, LobbyOnline.OFFLINE, LobbyOnline.ONLY_LEADER,
            })
            {
                Assert.That(s.Length, Is.LessThanOrEqualTo(70), s);
                Assert.That(s, Does.EndWith("."), s);
                Assert.That(s, Is.Not.EqualTo(GStr.ToUpper(s)), "a sentence is no sign");
            }
            Assert.That(SocialTexts.IdSearchHint("A1B2C3D4", 2), Is.EqualTo(SocialTexts.SEVERAL_IDS), "two IDs that begin alike are told apart by the full ID");
        }
    }
}
