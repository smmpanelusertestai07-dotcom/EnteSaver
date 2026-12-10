// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudLobbyGoldenTests.cs (NUnit; dotnet and Unity).
// STEP 2a, Cloud.Lobby.cs held to Godot's own answers (make_social.gd, Godot 4.7.2 at the pin 19eeff1): cloud_social.txt's
// lobby cases: what an announce and a bye sign (hello_text 5, bye_text 3: an empty id, name and outfit, a "|" and a
// letter past U+FFFF inside the name, a negative time and one past 2^53) and when the regular announce is needed
// (presence_needed 7: at PEER_TIMEOUT_MS and on either side of it, nobody listed or a count below zero). CloudLobbyTests.cs
// holds the same functions to values typed by hand; these read Godot's. And which of cloud_social.txt's functions a
// golden suite checks, and which wait for the step that ports them (EveryFunctionOfCloudSocialIsCheckedOrWaits), so a
// ported section whose goldens nobody reads shows.
// [Category("Golden")]: plain .NET and files under Goldens/ only.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudLobbyGoldenTests
    {
        const string FILE = "cloud_social.txt";

        static string S(GoldenCase c, int i) => (string)c.Args[i];

        static long L(GoldenCase c, int i) => (long)c.Args[i];

        static bool B(GoldenCase c, int i) => (bool)c.Args[i];

        /// hello_text and bye_text: the texts a lobby announce ("hi") and a "bye" sign, as Godot writes them.
        [Test]
        public void TheAnnounceAndTheByeSignWhatGodotSigns()
        {
            Assert.That(SocialGolden.Check(FILE, "hello_text", c => Cloud.HelloText(S(c, 0), S(c, 1), S(c, 2), B(c, 3), L(c, 4))), Is.EqualTo(5));
            Assert.That(SocialGolden.Check(FILE, "bye_text", c => Cloud.ByeText(S(c, 0), L(c, 1))), Is.EqualTo(3));
        }

        /// presence_needed: whether the regular announce goes out (anyone listed, or anyone heard within PEER_TIMEOUT_MS).
        [Test]
        public void TheRegularAnnounceIsNeededWhenGodotSaysSo()
        {
            Assert.That(SocialGolden.Check(FILE, "presence_needed", c => Cloud.PresenceNeeded(L(c, 0), L(c, 1))), Is.EqualTo(7));
        }

        /// The functions of cloud_social.txt a golden suite checks: each with its suite (where Check reads its cases).
        static readonly Dictionary<string, string> CHECKED = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "hello_text", nameof(CloudLobbyGoldenTests) }, { "bye_text", nameof(CloudLobbyGoldenTests) },
            { "presence_needed", nameof(CloudLobbyGoldenTests) },
            { "team_byte", nameof(CloudTeamsGoldenTests) }, { "team_from_byte", nameof(CloudTeamsGoldenTests) },
            { "team_invite_text", nameof(CloudTeamsGoldenTests) }, { "invite_text", nameof(CloudTeamsGoldenTests) },
            { "card_text", nameof(CloudCardsGoldenTests) }, { "card2_text", nameof(CloudCardsGoldenTests) },
            { "card3_text", nameof(CloudCardsGoldenTests) }, { "waiting_text", nameof(CloudCardsGoldenTests) },
            { "career_summary", nameof(CloudCardsGoldenTests) }, { "career_text", nameof(CloudCardsGoldenTests) },
            { "career_from", nameof(CloudCardsGoldenTests) }, { "card_key", nameof(CloudCardsGoldenTests) },
            { "card_json", nameof(CloudCardsGoldenTests) },
            { "rules_from", nameof(CloudRoomsGoldenTests) },
        };

        /// The functions of cloud_social.txt not ported yet: what each waits for. The step that ports one moves it to
        /// CHECKED with the suite that reads its cases.
        static readonly Dictionary<string, string> WAITING = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "seek_text", "the QUICK MATCH search (cloud.gd 2198), which the match server's matchmaker replaces: not ported (OWNER CHANGE)" },
            { "room_answer_text", "STEP 3, Cloud.Rooms.cs (cloud.gd 3885)" },
            { "answer_counter", "STEP 3, Cloud.Rooms.cs (cloud.gd 3892)" },
            { "room_ctl_text", "STEP 3, Cloud.Rooms.cs (cloud.gd 3900)" },
            { "group_invite_text", "STEP 3, Cloud.Groups.cs (cloud.gd 5448)" },
            { "group_invite_signs", "STEP 3, Cloud.Groups.cs (cloud.gd 5453)" },
            { "code_topic", "STEP 3, Cloud.GroupCode.cs (cloud.gd 5744)" },
            { "is_group_code", "STEP 3, Cloud.GroupCode.cs (cloud.gd 5749)" },
            { "code_display", "STEP 3, Cloud.GroupCode.cs (cloud.gd 5759)" },
            { "gseek_text", "STEP 3, Cloud.Seek.cs (cloud.gd 6122: gseek, the matchmaking the match server may replace)" },
            { "gmatch_text", "STEP 3, Cloud.Seek.cs (cloud.gd 6349: gmatch, the matchmaking the match server may replace)" },
            { "group_msg_text", "STEP 3, Cloud.Seek.cs (cloud.gd 6475: the group room's messages)" },
            { "my_look", "STEP 3, Cloud.Seek.cs (cloud.gd 6508: a group room seat's look, from ProfileToShare)" },
            { "look_from", "STEP 3, Cloud.Seek.cs (cloud.gd 6517)" },
            { "mk_text", "STEP 3, Cloud.Multi.cs (cloud.gd 7084: the all-human match, which the match server may replace)" },
            { "mk_body", "STEP 3, Cloud.Multi.cs (cloud.gd 7090)" },
        };

        /// Every function cloud_social.txt has cases of is checked by a golden suite or waits for something named in
        /// WAITING, never both: a golden made again with a new function, or a section ported without its golden
        /// suite, fails here.
        [Test]
        public void EveryFunctionOfCloudSocialIsCheckedOrWaits()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            var placed = new SortedSet<string>(CHECKED.Keys, StringComparer.Ordinal);
            placed.UnionWith(WAITING.Keys);
            Assert.That(fns, Is.EquivalentTo(placed), "every function of " + FILE + " is checked by a golden suite or waits for something named here");
            foreach (string fn in CHECKED.Keys)
                Assert.That(WAITING.ContainsKey(fn), Is.False, fn + " is checked (" + CHECKED[fn] + "): it waits no more");
        }
    }
}
