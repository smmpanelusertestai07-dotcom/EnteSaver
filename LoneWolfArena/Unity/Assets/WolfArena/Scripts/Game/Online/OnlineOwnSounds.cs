// setup lane: Assets/WolfArena/Scripts/Game/Online/OnlineOwnSounds.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// What the player hears of his own hands in an online match, from YOUR STATE as it arrives (fighter.gd's own sounds; the
// room plays the reload and the med kit, the phone only hears of them):
// - a reload begins (start_reload): the gun's own reload (Unity only: OnlineGun.ReloadSound), from the first click to the bolt or
//   the pump, as long as the reload takes, at -4 dB where the player is as they run; one given up (a switch, a med kit, knocked,
//   out, a new round) stops at once;
// - a med kit begins (start_heal): the "heal" loop at -6 dB where it began, until the heal ends, however it does
//   (_stop_heal_sound: "The heal sound loops, so it never finishes on its own"); it ends by itself, its time over or the
//   HP full (_update_heal): "heal_done" at -4 dB, none for one given up.
// Each once, on the YOUR STATE that says it: the state is kept as it was last heard, so a frame, another snapshot of the
// same reload or a ROUND of the same round plays nothing. The first YOUR STATE of a match and of a connection (the way
// back after a lost line is a new socket of the same MatchClient: OnlineMatch.Reconnect.cs) is only taken in: a reload
// already under way then makes no second start, a med kit's loop goes on. While
// nothing is heard from the room (the line lost, or its words late) the loop ends with the time the med kit had left. A
// new round starts from nothing (reset_for_round: the magazine full, the heal over, neither heard). Another fighter's
// reload and med kit are not heard online (OnlineFighters: remote_fighter.gd plays the model only). Allocates nothing.
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// The player's own reload and med kit as heard (see the file's head).
    internal sealed class OnlineOwnSounds
    {
        /// fighter.gd: start_reload for the player, start_heal and _update_heal, dB.
        public const double RELOAD_DB = -4.0, HEAL_DB = -6.0, HEAL_DONE_DB = -4.0;
        /// A heal whose time left in the YOUR STATE before is over by the next one's tick, but for this (s: a tick and a
        /// little), has run out, not been given up; the room's words often come two or more in one frame.
        const double RUN_OUT_S = 0.025;
        /// The med kit's loop goes on this long past the time it had left while no word comes (s: the line's jitter).
        const double LATE_S = 0.25;
        /// _update_heal ends at the full HP; YOUR STATE's comes in tenths.
        const double FULL_HP = 0.051;

        MatchClient of;                 // whose YOUR STATE is kept (null: none kept),
        int socket;                     // and on which of its sockets it came (MatchSocket.Connects)
        int round;
        uint roundFrom;                 // the tick the new round began on: a YOUR STATE before it is the old round's
        uint tick;
        double sinceState;              // s since the kept state came
        bool reloading;
        MatchKit hand;
        int mag;
        bool healing;
        double healLeft;
        Sound3D healSound;              // _heal_sound: the loop's player (the app's Audio; it never ends by itself)
        Sound3D reloadSound;            // the gun's own reload (Unity only: it ends by itself, or as the reload is given up)

        bool reloadCut;                 // (rounds left in the magazine: the sound ends before its bolt)

        /// Whether the heal's loop plays (fighter.gd: is_instance_valid(_heal_sound)).
        public bool HealSoundPlaying => healSound.Valid;
        /// Whether the reload's sound plays.
        public bool ReloadSoundPlaying => reloadSound.Valid;

        /// One frame of `delta` s of the match on `client` in round `round`: its newest YOUR STATE heard.
        public void Step(MatchClient client, int round, float delta)
        {
            MatchOwnFighter own = client.Own;
            if (!own.Has)
            {
                Quiet();
                return;
            }
            ref readonly MatchSelf me = ref own.Me;
            if (reloadSound.Valid)
                reloadSound.MoveTo(Feet(own));
            bool same = ReferenceEquals(client, of);
            if (same && round != this.round)
            {
                StopHealSound();
                StopReloadSound();
                reloading = false;
                healing = false;
                roundFrom = client.View.HasRound ? client.View.Round.PhaseStart : 0;
            }
            this.round = round;
            sinceState += delta;
            if (same && (me.Tick == tick || me.Tick < roundFrom))
            {
                if (healSound.Valid && sinceState > healLeft + LATE_S)
                    StopHealSound();
                return;
            }
            bool heard = same && client.Socket.Connects == socket;      // (else the first of a match or of a way back)
            bool reset = me.MovedByRoom;                    // (a round's spawn, reset_for_round: nothing ended by itself)
            bool up = me.Alive && !me.Knocked;
            bool reload = up && me.Reloading, heal = up && me.Healing;
            int inMag = me.Hand == MatchKit.Side ? me.SideMag : me.GunMag;
            if (heard)
            {
                if (reload && !reloading)
                {
                    OnlineGun gun = InHand(in me);
                    if (gun != null && !gun.Infinite)
                    {
                        StartReloadSound(own, gun.ReloadSound);
                        reloadCut = gun.ReloadOver(inMag > 0) < 1f;
                    }
                }
                double passed = me.Tick > tick ? (me.Tick - tick) / (double)MatchProtocol.TickHz : 0.0;
                if (healing && !heal && up && !reset
                    && (healLeft - passed <= RUN_OUT_S || me.Hp >= HpMax(client.View) - FULL_HP))
                    PlayAt("heal_done", own, HEAL_DONE_DB);
            }
            if (reloading && !reload && (!up || reset || me.Hand != hand || inMag <= mag || reloadCut))
                StopReloadSound();                      // (given up, or done with rounds left, its bolt as it was; another has been heard to its end)
            if (!heal)
                StopHealSound();
            else if (!healing || (!heard && !healSound.Valid))
                StartHealSound(own);
            of = client;
            socket = client.Socket.Connects;
            sinceState = 0.0;
            tick = me.Tick;
            reloading = reload;
            hand = me.Hand;
            mag = inMag;
            healing = heal;
            healLeft = me.HealS;
        }

        /// No YOUR STATE (before the first, the connection lost, the match left): the loop off, nothing kept.
        public void Quiet()
        {
            StopHealSound();
            StopReloadSound();
            of = null;
            roundFrom = 0;
            healing = false;
            reloading = false;
        }

        static double HpMax(MatchView view) => view.HasWelcome && view.MaxHp > 0 ? view.MaxHp : 200.0;

        static OnlineGun InHand(in MatchSelf me)
        {
            switch (me.Hand)
            {
                case MatchKit.Fists:
                    return null;
                case MatchKit.Side:
                    return OnlineGuns.Of(OnlineGuns.SidearmIndex);
                default:
                    return me.Gun == MatchProtocol.None ? null : OnlineGuns.Of(me.Gun);
            }
        }

        // _heal_sound = Audio.play_at("heal", global_position, -6.0): the app's Audio gives the loop's player to stop
        // later; another IAudio (a test's) only hears it played (as FighterBase.StartHealSound)
        void StartHealSound(MatchOwnFighter own)
        {
            StopHealSound();
            if (!Services.TryGet(out IAudio audio))
                return;
            if (audio is Audio app)
                healSound = app.PlayAt("heal", Feet(own), HEAL_DB);
            else
                audio.PlayAt("heal", Feet(own), HEAL_DB);
        }

        void StopHealSound()
        {
            if (healSound.Valid)
                healSound.QueueFree();
            healSound = default;
        }

        // (as StartHealSound)
        void StartReloadSound(MatchOwnFighter own, string sound)
        {
            StopReloadSound();
            if (!Services.TryGet(out IAudio audio))
                return;
            if (audio is Audio app)
                reloadSound = app.PlayAt(sound, Feet(own), RELOAD_DB);
            else
                audio.PlayAt(sound, Feet(own), RELOAD_DB);
        }

        void StopReloadSound()
        {
            if (reloadSound.Valid)
                reloadSound.FadeOut(FighterBase.RELOAD_FADE_S);
            reloadSound = default;
            reloadCut = false;
        }

        static GVec3 Feet(MatchOwnFighter own) => new GVec3((float)own.X, (float)own.Y, (float)own.Z);

        static void PlayAt(string sound, MatchOwnFighter own, double db)
        {
            if (Services.TryGet(out IAudio audio))
                audio.PlayAt(sound, Feet(own), db);
        }
    }
}
