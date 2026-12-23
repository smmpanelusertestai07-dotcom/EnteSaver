// The small tools' lane, tests only: Assets/WolfArena/Tests/Server/NoDoublesTests.cs (WolfArena.Server.Tests, dotnet and EditMode).
// WHAT ONE PLACE OF THE APP READS OR DECIDES IS NOT READ OR DECIDED AGAIN IN ANOTHER, held to the game's own sources
// (ScriptSources): a second reader goes its own way the next time one of the two changes. Each of these was there twice.
using System.Linq;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    public class NoDoublesTests
    {
        static string[] FilesWith(string code) =>
            ScriptSources.All.Where(f => f.Value.Contains(code)).Select(f => f.Key).ToArray();

        /// The phone is asked for the installed versionCode by FileStore.InstalledVersionCode alone; App hands it to the rooms.
        [Test]
        public void OnePlaceAsksThePhoneForTheInstalledVersion()
        {
            Assert.That(FilesWith("\"getPackageInfo\""), Is.EqualTo(new[] { "App/Platform/FileStore.cs" }));
        }

        /// Why no match without internet may start while a paid challenge holds this phone: the server's client says it
        /// (ServerApi.LocalMatchWhy), and the page PLAY WITHOUT INTERNET asks it.
        [Test]
        public void TheServersClientAloneSaysWhyNoLocalMatchMayStart()
        {
            string page = ScriptSources.All["App/LanHooks.cs"];
            Assert.That(page, Does.Contain("server.LocalMatchWhy()"), "asked");
            Assert.That(page, Does.Not.Contain("\"started\"").And.Not.Contain("PAID_WAIT").And.Not.Contain("PaidGuard"), "no rule of its own");
        }

        /// What the server settled of a paid challenge is read in one way (PhoneVotes.ReadSettled), from the results page and in
        /// the lobby's notice.
        [Test]
        public void APaidResultIsReadInOneWay()
        {
            string referee = ScriptSources.All["Server/RefereeResult.cs"];
            Assert.That(referee, Does.Contain("PhoneVotes.ReadSettled("));
            Assert.That(referee, Does.Not.Contain("\"GET\"").And.Not.Contain("PageLine("), "no read of its own");
        }

        /// The rooms' link has the Cloud's own clock: nobody hands it another.
        [Test]
        public void TheRoomsLinkIsGivenNoClock()
        {
            Assert.That(ScriptSources.All["UI/Screens/Social/SocialRooms.cs"], Does.Not.Contain("ticks"));
        }
    }
}
