// Not in Godot: the PRIVACY POLICY and the TERMS OF USE as the game shows them (Login.Papers.cs, LegalTexts.cs, which
// LoneWolfArena/server/tools/legal.mjs makes). The words, their number and the numbers of the servers are held by
// server/test/legal.test.mjs, what the game itself does by LoginTests.TheTextsSayWhatLoginCheckChecks.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    public class LegalTextsTests
    {
        static string All(List<(string title, string text)> parts) => string.Join("\n", parts.Select(p => p.title + "\n" + p.text));

        static readonly string Policy = All(Login.PrivacySections()), Terms = All(Login.TermsSections());

        [Test]
        public void EveryPartHasItsHeadingAndNoLineAHole()
        {
            foreach (var paper in new[] { Login.PrivacySections(), Login.TermsSections() })
            {
                Assert.That(paper[0].title, Is.EqualTo(""), "first the line with the date");
                foreach (var part in paper.Skip(1))
                    Assert.That(part.title, Is.Not.Empty.And.EqualTo(part.title.ToUpperInvariant()));
                foreach (string line in paper.SelectMany(p => p.text.Split('\n')))
                    Assert.That(line, Is.Not.Empty.And.Not.Contain("{").And.Not.Contain("}").And.Not.Contain("  "), line);
            }
            Assert.That(Login.PrivacySections().Count, Is.EqualTo(1 + 8));
            Assert.That(Login.TermsSections().Count, Is.EqualTo(1 + 9));
        }

        /// No page names an address that is not there, and one that is there stands in all of them alike.
        [Test]
        public void TheMailAddressStandsInBothTextsOrInNone()
        {
            bool known = CoinsTexts.CONTACT != "";
            Assert.That(Policy.Contains("@"), Is.EqualTo(known));
            Assert.That(Terms.Contains("@"), Is.EqualTo(known));
            if (known)
                Assert.That(Policy.Contains(CoinsTexts.CONTACT) && Terms.Contains(CoinsTexts.CONTACT), Is.True);
            Assert.That(CoinsTexts.WRITE_TO, Is.EqualTo(known ? CoinsTexts.CONTACT : "THE ADDRESS ON OUR WEBSITE"), "and the pages of the coins");
        }

        /// The officer's name is a person's: this project carries none, a release alone does (Editor's ReleaseMode).
        [Test]
        public void EveryBuildButAReleaseSaysThatTheOfficersNameFollows()
        {
            Assert.That(Resources.Load<TextAsset>(Login.OFFICER_RESOURCE), Is.Null);
            Assert.That(Login.Officer(), Is.EqualTo("(the name follows with the launch)"));
            Assert.That(Policy, Does.Contain("Grievance (complaint) officer, for everybody: (the name follows with the launch), through SUPPORT"));
            Assert.That(All(Login.Paper(LegalTexts.PRIVACY, "Asha Example")), Does.Contain("officer, for everybody: Asha Example, through SUPPORT"));
        }

        const string SOME_POLICY = "We care. Against cheating, the game tells us whether it or your phone was changed. We keep none of this.";

        [Test]
        public void AReleaseNeedsTheYesTheNamesAndTheOfficer()
        {
            string Fault(string officer = "Asha Example", string final = "2026-12-27", string name = "Kelpvarn", string domain = "kelpvarn.example",
                string contact = "support@kelpvarn.example", string words = SOME_POLICY, bool signals = true)
                => Login.ReleaseFault(officer, final, name, domain, contact, words, signals);
            Assert.That(Fault(), Is.EqualTo(""), "nothing is missing");
            Assert.That(Fault(final: ""), Does.StartWith("the PRIVACY POLICY and the TERMS OF USE are still a draft"));
            foreach (string missing in new[] { Fault(name: ""), Fault(domain: ""), Fault(contact: "") })
                Assert.That(missing, Does.Contain("do not know the game's name, its website or its mail address yet"));
            foreach (string who in new[] { null, "", " ", "Asha" })
                Assert.That(Fault(who), Does.StartWith("the PRIVACY POLICY needs the name of the grievance officer"));
            // the policy and the report go out together, or neither does
            Assert.That(Fault(signals: false), Does.Contain("and this build does not"));
            Assert.That(Fault(words: "We care."), Does.Contain("and the PRIVACY POLICY does not say so"));
            Assert.That(Fault(words: "We care.", signals: false), Is.EqualTo(""));
            Assert.That(Login.ReleaseFault("Asha Example"), LegalTexts.FINAL == "" ? Does.Contain("still a draft") : Does.Not.Contain("Asha"));
        }

        /// The report's own words are the policy's (Server's IntegritySignalsTests hold them to the report).
        [Test]
        public void ThePolicySaysOfTheReportWhatTheReportsSwitchSays()
        {
            Assert.That(Policy, Does.Contain(IntegrityReport.NOTICE));
        }
    }
}
