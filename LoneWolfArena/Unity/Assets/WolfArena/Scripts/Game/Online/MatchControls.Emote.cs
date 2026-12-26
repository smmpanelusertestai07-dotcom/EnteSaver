// The player's own emotes in a match on the match server (not in the Godot game): what Player.Emote.cs is offline, on the
// figure the phone draws of him (OnlineFighters). The room is told nothing of it and needs nothing: to it he stands where he
// stands. The other phones of the match get the emote's number over the match's talk room (Tell: OnlineTalk.SendEmote).
using System;
using UnityEngine;
using WolfArena.Core.Rules.Character;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    public sealed partial class MatchControls
    {
        /// The match's figures (NetarenaHooks): his own makes the emote.
        public OnlineFighters Bodies;

        /// Tells the others: the emote he began, or Emotes.None once one that goes on has ended. "" when it went, "WAIT": again
        /// in a moment, anything else: it cannot go (OnlineTalk.SendEmote's answers).
        public Func<int, string> Tell;

        EmoteLook emoteLook;
        int emoteNext = Emotes.None;                // asked for, not begun yet
        EmoteTeller emoteTeller;
        double emoteClock, emoteAsked, emoteBegan = -Emotes.GAP;

        ICharacterModel Body
        {
            get
            {
                MatchView v = View;
                return Bodies != null && v != null && v.HasWelcome ? Bodies.ModelOf(v.Slot) : null;
            }
        }

        /// He has any: his figure and the keys of the moves are there.
        public bool EmotesOn => Body != null && CharacterModel.EmoteKeys() != null;

        /// The emote he makes, Emotes.None without one.
        public int Emote
        {
            get
            {
                ICharacterModel body = Body;
                return body != null ? body.Emote : Emotes.None;
            }
        }

        /// 0: the camera behind his shoulder as ever, 1: round at his front (OnlineCamera, PlayerCamera.Middle).
        public float EmoteMiddle => EmoteLook.Share(emoteLook, free);

        /// He makes emote `e`: at once, or as soon as he stands still (Player.PlayEmote). False: not now.
        public bool PlayEmote(int e)
        {
            if (!On || !Emotes.Known(e) || Body == null || !HandsFree() || (MatchStance)Session.Wish.Stance == MatchStance.Prone)
                return false;
            if ((MatchStance)Session.Wish.Stance == MatchStance.Crouch)
                ToggleCrouch();
            stay.Drop();
            emoteNext = e;
            emoteAsked = emoteClock;
            EmoteTick(0f);
            return true;
        }

        /// His emote is over, and none is waited for.
        public void EndEmote()
        {
            emoteNext = Emotes.None;
            Body?.EndEmote();
        }

        // ---------------------------------------------------------------- the match is won (Player.Emote.cs has the same for the one here)

        WinnersEmote win;
        bool winRoom;

        /// He has an emote for the match he won: OnlineCamera's view goes round to his front with it.
        public bool WinsWithEmote => win.On;

        /// The match is won and his figure would cheer (OnlineFighters). True: he makes emote `e` instead, a moment later.
        public bool Win(int e)
        {
            if (Body == null || !Alive || Knocked || CharacterModel.EmoteKeys() == null)
                return false;
            win.Won(e);
            if (!win.On)
                return false;
            EndEmote();
            ads = scopeHold = adsUntilTap = false;
            if ((MatchStance)Session.Wish.Stance == MatchStance.Crouch)
                ToggleCrouch();
            else if ((MatchStance)Session.Wish.Stance == MatchStance.Prone)
                ToggleProne();
            return true;
        }

        void WinTick(ICharacterModel body, float delta)
        {
            if (body == null || !win.Due(delta / Math.Max(Time.timeScale, 0.01f)))
                return;
            if (win.TooLate)
            {
                win.Drop();
                body.PlayVictory();
            }
            else if (body.PlayEmote(win.Emote))
            {
                win.Begin();
                winRoom = Eye == null || Eye.HasRoom(Session.Wish.Yaw + EmoteLook.ROUND, -EmoteLook.DOWN, (float)WinnersEmote.ROOM);
                emoteTeller.Began(win.Emote);
            }
        }

        bool ShownFromTheFront() => win.On ? win.Begun && winRoom : !freeLook && Emote != Emotes.None;

        // no thumb and no hand of his does anything else
        bool HandsFree() => Alive && !Knocked && !Reviving && !ReviveHeld && OnFloor() && MoveDir.magnitude <= Player.MOVE_FACE_MIN
            && !(firing || ads || scopeHold || adsUntilTap || readyItem.Length > 0 || itemHeld || Me.ThrowS > 0.0) && !Healing && !Reloading
            && !(Arena != null && Arena.VictoryCam);

        // each frame: the one asked for begins, the one he makes ends with what he does, the others are told
        void EmoteTick(float delta)
        {
            emoteClock += delta;
            ICharacterModel body = Body;
            if (win.On)
                WinTick(body, delta);
            int now = body != null ? body.Emote : Emotes.None;
            if (!win.On && (emoteNext != Emotes.None || now != Emotes.None))
            {
                if (body == null || !HandsFree() || (MatchStance)Session.Wish.Stance != MatchStance.Stand)
                {
                    EndEmote();
                    now = Emotes.None;
                }
                else if (emoteNext != Emotes.None)
                {
                    if (emoteClock - emoteBegan >= Emotes.GAP && body.PlayEmote(emoteNext))
                    {
                        emoteBegan = emoteClock;
                        now = emoteNext;
                        emoteNext = Emotes.None;
                        emoteTeller.Began(now);
                    }
                    else if (emoteClock - Math.Max(emoteAsked, emoteBegan + Emotes.GAP) > Emotes.WAIT)
                        emoteNext = Emotes.None;
                }
            }
            if (emoteTeller.Due(now, out int tell) && (Tell == null || Tell(tell) != "WAIT"))
                emoteTeller.Told();
        }
    }
}
