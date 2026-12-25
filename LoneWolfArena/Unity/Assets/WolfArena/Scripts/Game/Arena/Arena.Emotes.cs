// The arena's part in the emotes (this game's own). After a round, bots that are still up sometimes make one of theirs, or
// answer the player's (Core.Rules/Character/BotEmotes.cs says which and when). In a match between two phones the player's goes
// to the other phone and the other's onto his figure here (ISession). Nothing of it counts for anything.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        // one somebody is about to make: tried from `at` on until he stands for it, at most TRIES_S
        struct EmoteDue
        {
            public FighterBase Who;
            public int Emote;
            public double At;
        }

        const double EMOTE_TRIES_S = 0.8;
        const float ANSWERS_WITHIN = 25f;           // the bots near enough to see him (m)

        readonly List<EmoteDue> emotesDue = new List<EmoteDue>(8);
        BotEmotes botEmotes;
        Player emotesOf;                            // whose emotes are followed
        ISession emotesFrom;                        // the match's other phone is heard
        EmoteTeller emoteTeller;
        double emoteClock;
        bool emotesOver;                            // the round is decided: the bots may

        /// <summary>The bots' dice for their emotes (a test sets its own).</summary>
        public BotEmotes BotEmotes
        {
            get => botEmotes ??= new BotEmotes((uint)Environment.TickCount);
            set => botEmotes = value;
        }

        // each physics tick, before the match's own part
        void EmotesTick(double delta)
        {
            emoteClock += delta;
            if (!ReferenceEquals(emotesOf, Player))
                FollowEmotes();
            bool over = Phase == ArenaPhase.Break || Phase == ArenaPhase.End;
            if (over != emotesOver)
            {
                emotesOver = over;
                emotesDue.Clear();
                for (int i = 0; i < Fighters.Count; i++)
                {
                    if (!(Fighters[i] is Bot bot) || bot is RemoteFighter)
                        continue;
                    if (!over)
                        bot.Model?.EndEmote();      // (the next round begins)
                    else if (bot.Alive && !bot.Knocked)
                        Soon(bot, BotEmotes.AfterRound(out double s), s);
                }
            }
            for (int i = emotesDue.Count - 1; i >= 0; i--)
            {
                EmoteDue d = emotesDue[i];
                if (emoteClock < d.At)
                    continue;
                if (d.Who == null || !((IFighterView)d.Who).Alive || d.Who.Model == null || d.Who.Model.PlayEmote(d.Emote) || emoteClock > d.At + EMOTE_TRIES_S)
                    emotesDue.RemoveAt(i);
            }
            if (emotesFrom != null && emoteTeller.Due(Player.Emote, out int tell) && emotesFrom.SendEmote(tell) != "WAIT")
                emoteTeller.Told();
        }

        void Soon(FighterBase who, int emote, double s)
        {
            if (emote == Emotes.None)
                return;
            for (int i = emotesDue.Count - 1; i >= 0; i--)
            {
                if (emotesDue[i].Who == who)
                    emotesDue.RemoveAt(i);          // (one at a time from each)
            }
            emotesDue.Add(new EmoteDue { Who = who, Emote = emote, At = emoteClock + s });
        }

        void FollowEmotes()
        {
            if (emotesOf != null)
                emotesOf.EmoteBegan -= OnPlayerEmote;
            emotesOf = Player;
            if (emotesOf != null)
                emotesOf.EmoteBegan += OnPlayerEmote;
            if (emotesFrom == null && Session != null)
            {
                emotesFrom = Session;
                emotesFrom.EmoteFrom += OnTheirEmote;
            }
        }

        void ForgetEmotes()
        {
            if (emotesOf != null)
                emotesOf.EmoteBegan -= OnPlayerEmote;
            emotesOf = null;
            if (emotesFrom != null)
                emotesFrom.EmoteFrom -= OnTheirEmote;
            emotesFrom = null;
        }

        void OnPlayerEmote(int emote)
        {
            emoteTeller.Began(emote);
            if (!emotesOver)
                return;
            for (int i = 0; i < Fighters.Count; i++)
            {
                if (Fighters[i] is Bot bot && !(bot is RemoteFighter) && bot.Alive && !bot.Knocked
                    && (bot.transform.position - Player.transform.position).sqrMagnitude < ANSWERS_WITHIN * ANSWERS_WITHIN)
                    Soon(bot, BotEmotes.Answer(emote, out double s), s);
            }
        }

        // the other phone's player makes one (Emotes.None: he stops the one that goes on)
        void OnTheirEmote(int emote, string id)
        {
            if (!(Bot is RemoteFighter))
                return;
            if (Emotes.Known(emote))
                Soon(Bot, emote, 0.0);
            else
                Bot.Model?.EndEmote();
        }
    }
}
