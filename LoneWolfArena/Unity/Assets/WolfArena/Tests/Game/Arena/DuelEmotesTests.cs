// The emotes in a match between two phones (Scripts/Game/Arena/Arena.Emotes.cs).
using NUnit.Framework;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.Tests
{
    public class DuelEmotesTests : DuelFixture
    {
        [Test]
        public void TheOtherPhoneSeesIt()
        {
            TickPlayers = true;
            Load(host, 2);
            Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(1.0);
            Assert.That(guest.Remote.Model, Is.Not.Null);
            Use(host);
            Assert.That(host.Player.PlayEmote(Emotes.Dhol), Is.True);
            Run(0.5);
            Assert.That(guest.Remote.Model.Emote, Is.EqualTo(Emotes.Dhol), "his figure makes it on the other phone");
            Assert.That(guest.Player.Emote, Is.EqualTo(Emotes.None));
            Assert.That(host.Session.EmotesSaid, Is.EqualTo(new long[] { Emotes.Dhol }), "told once");
            Run(1.2);
            Use(host);
            host.Player.EndEmote();
            Run(0.4);
            Assert.That(guest.Remote.Model.Emote, Is.EqualTo(Emotes.None), "and its end");
            Assert.That(host.Session.EmotesSaid, Is.EqualTo(new long[] { Emotes.Dhol, Emotes.None }));
        }
    }
}
