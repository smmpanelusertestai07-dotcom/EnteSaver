// The emotes in a match between two phones, and the bots' after a round (Scripts/Game/Arena/Arena.Emotes.cs).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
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

        [Test]
        public void AfterARoundABotThatIsUpMakesOneAndAnswers()
        {
            Use(host);
            Arena a = Arena.Create(host.Root.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), host.Camera, host.Hud, false);
            host.Arena = a;
            a.PrepLeft = 0.5 * Dt;
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(a.Bot, Is.Not.InstanceOf<RemoteFighter>());
            a.Player.ResetForRound(Vector3.Lerp(a.Map.SpawnA, a.Map.SpawnB, 0.8f), a.Map.SpawnAYaw);   // (where the bot sees him)
            void Go(int ticks)
            {
                for (int i = 0; i < ticks; i++)
                {
                    a.Tick(Dt);
                    if (a.Phase == ArenaPhase.Fight)
                        continue;                   // (his brain is not what is asked here)
                    a.Player.Tick();
                    a.Bot.Tick();
                }
            }

            a.BotEmotes = Dice(true);
            Go(90);
            Assert.That(a.Bot.Model.Emote, Is.EqualTo(Emotes.None), "in the fight he has other things to do");
            a.EndRound(a.Bot);
            var made = new HashSet<int>();
            for (int i = 0; i < 140; i++)
            {
                Go(1);
                made.Add(a.Bot.Model.Emote);
            }
            made.Remove(Emotes.None);
            Assert.That(made.Count, Is.EqualTo(1), "one, once the round is over");

            a.Bot.Model.EndEmote();
            a.BotEmotes = Dice(false);
            Assert.That(a.Player.PlayEmote(Emotes.Dhol), Is.True);
            Go(130);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(a.Bot.Model.Emote, Is.EqualTo(Emotes.Dhol).Or.EqualTo(Emotes.Clap), "he answers the player's");
            Go(60 * (int)(Arena.BREAK_TIME - 2.0));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(a.Bot.Model.Emote, Is.EqualTo(Emotes.None), "none into the next round");
        }

        // dice whose first throw makes one: after a round, or to the player's DHOL
        static BotEmotes Dice(bool afterRound)
        {
            for (uint seed = 1; seed < 1000; seed++)
            {
                var d = new BotEmotes(seed);
                if ((afterRound ? d.AfterRound(out _) : d.Answer(Emotes.Dhol, out _)) != Emotes.None)
                    return new BotEmotes(seed);
            }
            return null;
        }
    }
}
