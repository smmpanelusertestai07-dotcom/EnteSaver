// netarena lane: Assets/WolfArena/Scripts/Game/Online/MatchControls.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The player's controls in an online match on the match server: the HUD's IPlayerControls (player.gd's API that its touch
// controls call, and the state it shows), with IKitView and IHudPlayerView (the HUD looks them up on the controls), over
// MatchSession.Wish (what the INPUT carries: the stick, the look, the held buttons, the hand and the stance), its presses
// (MatchSession.Press) and YOUR STATE (MatchView.Me: the fighter as the room has it). It takes over from OnlineControls,
// the stand-in that reads the fingers until a HUD binds these (NetarenaHooks). The room moves, fires, reloads and heals
// the fighter, and these only ask as player.gd's input asks its own fighter.
// player.gd's input rules on main, as the room hears them (design/MATCH_SERVER.txt INPUT; rules.js _input):
//   - the stick (move_dir) and the look (add_look: LookTurn's stroke, the sight's sensitivity, FIRE's drag at
//     sens_fire, the run's free look of run modes TAP and DRAG) go into Wish every frame they move; the eye button's free
//     look (start/add/end_free_look) turns only the camera (FreeYaw, FreePitch);
//   - FIRE held is the FIRE bit, and a new press is also a FIRE tap (a press and its release between two ticks still
//     fire once, as player.gd's quick tap); with a wall or a grenade in hand FIRE holds it and its release uses it (WALL
//     or THROW); a press ends a revive and drops the run's free look into the aim; the empty magazine's dry click; the
//     sniper's hold to scope (setting hold_fire_scope): the press raises the scope, the release fires (a tap, the ADS
//     bit kept until it went) and lowers it; the bolt action lowers the scope after a shot through it;
//   - ADS (toggle_ads), SPRINT (set_sprint: standing, not aiming, healing or firing), JUMP (do_jump), RELOAD
//     (do_reload), HEAL (use_medkit: a start or a stop), WALL (use_shield: QUICK WALL, setting wall_quick, else the wall
//     in hand), THROW (use_grenade: the grenade in hand, then FIRE), the hand (select_weapon: can_draw) and the stance
//     (toggle_crouch, toggle_prone), each refused where player.gd refuses it;
//   - the room acts on the hand and the stance when the asked value CHANGES: an ask the room has had time to take
//     (ASK_TICKS past the tick it reached the room) leaves Wish following YOUR STATE again, so the next ask is a change
//     (a stand-up refused under a roof, a jump from a crouch that stood up); refused, StanceRefused tells it (the HUD's
//     NO ROOM: a stance button's, and a jump's from a crouch or prone), once the room surely had the ask (Answered);
//   - a new round's reset (MatchSession.RoundReset), a knock and the end of the fighter drop what player.gd drops then.
// The recoil the phone keeps (RECOIL_KEEP of each kick of its own shots, OnlineGuns) goes into Wish's pitch when the
// room tells the shot (OwnShot): the room counts that share as the phone's (the drag headshot's flick, AIM ASSIST).
// The aim assist (the red crosshair, the friction and the drag regions, the tracking and the pull, the first shot's wait,
// the drag headshot's ASSIST under the room's flick rule) is MatchControls.Assist.cs.
// The HUD's events: HitLanded (HIT, the player's own hits) and Damaged (HURT) are told by OnlineArenaView. Pressed (a
// press as it goes to the session) and the state reads are the tests' too. Off while its switch (OnlineControls's
// enabled: the tests' hand on Wish) is off, and deaf while the pause menu is open. Allocates nothing per frame.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;
using AimAssist = WolfArena.Core.Rules.Combat.AimAssist;
using Emotes = WolfArena.Core.Rules.Character.Emotes;
using EarlyJump = WolfArena.Core.Rules.Combat.EarlyJump;
using Feel = WolfArena.Core.Rules.Combat.Feel;
using LookStroke = WolfArena.Core.Rules.Combat.LookStroke;
using LookTurn = WolfArena.Core.Rules.Combat.LookTurn;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;
using ScopeStay = WolfArena.Core.Rules.ScopeStay;

namespace WolfArena.Game.Online
{
    /// The player's controls in an online match (see the file's head).
    [DefaultExecutionOrder(-100)]
    public sealed partial class MatchControls : MonoBehaviour, IPlayerControls, IKitView, IHudPlayerView
    {
        /// Ticks past the tick an ask of hand or stance reached the room after which the wish follows YOUR STATE again.
        public const long ASK_TICKS = 12;
        /// The same while nothing says the room had the ask's tick (a line that holds the phone's messages for a moment).
        public const long ASK_LATE_TICKS = 60;
        /// Seconds an ask waits when the room's clock is not known (no seqs to count).
        public const double ASK_WAIT_S = 1.0;
        /// A heal with less than this left (s) is let run out: HEAL would come after its end, and begin another.
        public const double HEAL_STOP_LEAST_S = 0.3;
        /// The kit's size (Weapons.GUN, FISTS, SIDE).
        public const int KIT_SIZE = 3;

        const double Deg = Math.PI / 180.0;
        const int ArcSteps = 90;
        static readonly Vector3[] NoArc = new Vector3[0];

        MatchSession session;

        /// The match these controls drive (its RoundReset is followed).
        public MatchSession Session
        {
            get => session;
            set
            {
                if (session != null)
                    session.RoundReset -= OnRoundReset;
                session = value;
                if (session != null && isActiveAndEnabled)
                    session.RoundReset += OnRoundReset;
            }
        }
        /// The controls' switch: off (enabled false) turns these off too (OnlineControls: the tests drive Wish by hand).
        public Behaviour Switch;
        /// The match's view (the fighters, the events): set by NetarenaHooks.
        public OnlineArenaView Arena;
        /// The camera the player looks through (IPlayerControls.Camera; the look's zoom, the arc, CanSee).
        public Camera ViewCamera;
        /// The online view (OnlineCamera sets it on its Controls; null: the camera as it stands): the crosshair's line of this
        /// moment for the assist, and the shake of the own shots.
        public OnlineCamera Eye;
        /// The pause menu is open: the controls take nothing (hud.release_all let go of everything first).
        public bool Deaf;
        /// YOUR STATE as a test gives it (null: the room's).
        public MatchSelf? StateOverride;

        MatchView view;

        // player.gd's own state
        bool ads, firing, scopeHold, itemHeld, adsUntilTap;
        ScopeStay stay;                // the scope after a shot through it
        bool scopeByFire, sprintAsked; // FIRE held it open (then it does not come back); SetSprint's last word
        string readyItem = "";
        readonly OnlineWallGhost wallGhost = new OnlineWallGhost();
        bool freeLook, lookHeld, airLook, freeAir, lookSprint;
        Vector2 free;
        readonly LookStroke[] strokes = new LookStroke[2];      // _stroke: a look stroke, FIRE's drag
        long stanceAsk = -1, handAsk = -1;          // the seq an ask went at (-1: none)
        double stanceAskS, handAskS;                // and the real time (no clock)
        long jumpAsk = -1;                          // a jump's from a crouch or prone: the room stands the fighter up
        double jumpAskS;
        bool stanceAskQuiet;                        // the jump's answer is the one told
        long healAsk = -1;                          // the HEAL that stops a heal for the held scope
        double healAskS;
        // what the controls saw last
        bool wasAlive = true, wasKnocked;
        int burst;
        EarlyJump earlyJump;            // JUMP pressed in the air, on its way to the floor
        double lastOwnShotS = -99.0;
        double lastShotTime = -99.0;
        double reloadFull;
        int lastWalls, lastFrags, lastMedkits;
        GDict kitAtDeath = new GDict();
        bool onTarget, scopeRed;
        // the grenade's arc: one array per length, made once
        readonly Vector3[][] arcs = new Vector3[ArcSteps + 2][];
        readonly Vector3[] arcWork = new Vector3[ArcSteps + 2];
        Vector3 arcNormal = Vector3.up;

        /// A press as it goes to the session (MatchButtons), for the tests.
        public event Action<ushort> Pressed;
        /// hit_landed(target, amount, headshot, pos, killed): the player's own hits (HIT), as OnlineArenaView tells them.
        public event Action<IFighterView, float, bool, Vector3, bool> HitLanded;
        /// damaged(amount, from_pos, headshot, attacker): HURT, as OnlineArenaView tells it.
        public event Action<float, Vector3, bool, IFighterView> Damaged;

        /// The view these read YOUR STATE from: the session's (a test may give its own).
        public MatchView View
        {
            get => view ?? (Session != null && Session.Client != null ? Session.Client.View : null);
            set => view = value;
        }

        /// The controls act: a session, their switch on, not deaf.
        public bool On => Session != null && (Switch == null || Switch.enabled) && !Deaf && isActiveAndEnabled;

        /// YOUR STATE is known.
        public bool HasMe => StateOverride.HasValue || (View != null && View.HasMe);

        /// YOUR STATE (default before the first).
        public MatchSelf Me
        {
            get
            {
                if (StateOverride.HasValue) return StateOverride.Value;
                MatchView v = View;
                return v != null && v.HasMe ? v.Me : default;
            }
        }

        /// The eye button's (or the run's) free look: the camera's turn off the aim, radians (player.gd _free).
        public float FreeYaw => free.x;
        public float FreePitch => free.y;

        /// A wall or grenade in hand is held down on FIRE (player.gd _item_held).
        public bool ItemHeld => itemHeld;

        /// The weapon in hand (OnlineGuns; the fists before YOUR STATE, and in the gun's place while the kit has none).
        public OnlineGun Gun
        {
            get
            {
                if (!HasMe)
                    return OnlineGuns.Of(OnlineGuns.FistsIndex);      // (a default YOUR STATE's gun 0 is no M4A1)
                return OnlineGuns.Of(OnlineGuns.IndexOfHand(CurrentHand(), Me.Gun, OnlineGuns.SideOf(View))) ?? OnlineGuns.Of(OnlineGuns.FistsIndex);
            }
        }

        // On the big map a hand may hold nothing (whatever the room says of its rounds then); in the halls none ever does.
        bool Empty(int index) => index != OnlineGuns.FISTS && HasMe && OnlineGuns.OnBigMap(View)
            && (index == OnlineGuns.SIDE ? OnlineGuns.SideOf(View) : Me.Gun) == MatchProtocol.None;

        void OnEnable()
        {
            if (session != null)
                session.RoundReset += OnRoundReset;
        }

        void OnDisable()
        {
            if (session != null)
                session.RoundReset -= OnRoundReset;
        }

        // ------------------------------------------------------------------ the frame

        void Update()
        {
            if (Session == null || (Switch != null && !Switch.enabled))
                return;
            Step(Time.deltaTime);
        }

        // _update_item_preview: the wall in hand shows where it would stand (the own fighter is where this frame draws it:
        // OnlineCamera's Update came before)
        void LateUpdate()
        {
            if (Session == null)
                return;
            wallGhost.Wait(Time.deltaTime);
            wallGhost.Show(readyItem == "wall", Session.Client, Session.Wish.Yaw, Session.Wish.Pitch, transform);
        }

        /// The see-through wall of a wall in hand.
        public OnlineWallGhost WallGhost => wallGhost;

        /// One frame of `delta` seconds (Update's; the tests may call it): what YOUR STATE changed, the asks of hand and
        /// stance, the free look's way back, the aim assist (MatchControls.Assist.cs), the held buttons into Wish.
        public void Step(float delta)
        {
            if (Session == null)
                return;
            ref MatchInputSample w = ref Session.Wish;
            if (HasMe)
            {
                MatchSelf me = Me;
                if (wasAlive && !me.Alive)
                {
                    kitAtDeath = new GDict { { "walls", (long)lastWalls }, { "frags", (long)lastFrags }, { "medkits", (long)lastMedkits } };
                    Drop();
                }
                else if (me.Knocked && !wasKnocked)
                    Drop();             // player.gd knock(): the item away, FIRE let go
                wasAlive = me.Alive;
                wasKnocked = me.Knocked;
                if (me.Alive)
                {
                    lastWalls = me.Walls;
                    lastFrags = me.Frags;
                    lastMedkits = me.Medkits;
                }
                if (!me.Reloading)
                    reloadFull = 0.0;
                else if (me.ReloadS > reloadFull)
                    reloadFull = me.ReloadS;
                // _update_item_preview: the item goes away once it cannot be used
                if (readyItem.Length > 0 && (!me.Alive || me.HoldFire || ItemCount(readyItem) <= 0))
                    PutAwayItem();
                if (!me.Healing)
                    healAsk = -1;
                else if (scopeHold)
                    StopHeal(me);       // (FIRE holds the scope: the heal goes, not the sight)
                else if (ads)
                    ads = false;        // start_heal: the sight comes down
                FollowAsks(ref w, me);
            }
            if (adsUntilTap && !TapWaiting())
            {
                adsUntilTap = false;
                if (!stay.Up)
                    ads = false;
            }
            StayTick(delta);
            // _process: a sprint's free look lasts while the sprint does
            if (airLook)
            {
                if (Sprinting)
                    lookSprint = true;
                else if (lookSprint)
                {
                    airLook = false;
                    lookSprint = false;
                }
            }
            if (earlyJump.Goes(OnFloor(), delta) && On && !Knocked)
                Jump();
            EmoteTick(delta);
            EaseFreeLook(delta);
            ThinkAssist(delta);
            SetHeld(ref w, MatchButtons.Fire, firing && shotWait < 0.0);
            SetHeld(ref w, MatchButtons.Ads, ads || adsUntilTap);
        }

        // The hand and the stance follow YOUR STATE once no ask waits (the room took it, refused it or changed it since). A YOUR
        // STATE from before the ask answers nothing, also where it has what was asked: of two asks shortly after one another
        // (a crouch and up again) the first one's word would come next, the wish follow it, and the room the wish, on and on
        void FollowAsks(ref MatchInputSample w, in MatchSelf me)
        {
            if (!me.Alive)
                return;
            bool took = me.Stance == (MatchStance)w.Stance;
            if (stanceAsk >= 0 && ((took && stanceAsk == 0) || Answered(stanceAsk) || AskDone(stanceAsk, stanceAskS, me)))
            {
                if (!took && !stanceAskQuiet && Answered(stanceAsk))
                    TellRefused((MatchStance)w.Stance, me);
                stanceAsk = -1;
            }
            if (jumpAsk >= 0 && (Answered(jumpAsk) || AskDone(jumpAsk, jumpAskS, me)))
            {
                // (a med kit or the air takes no jump, and fighter.gd says nothing of it: no room was asked for)
                if (me.Stance != MatchStance.Stand && me.OnFloor && !me.Healing && Answered(jumpAsk))
                    TellRefused(MatchStance.Stand, me);
                jumpAsk = -1;
            }
            if (stanceAsk < 0)
                w.Stance = (byte)me.Stance;
            if (handAsk >= 0 && ((me.Hand == (MatchKit)w.Hand && (handAsk == 0 || Answered(handAsk))) || AskDone(handAsk, handAskS, me)))
                handAsk = -1;
            if (handAsk < 0)
                w.Hand = (byte)me.Hand;
        }

        // no room there for the stance (the knocked and the held still take none anyway)
        void TellRefused(MatchStance s, in MatchSelf me)
        {
            if (!me.Knocked && !me.Frozen)
                StanceRefused?.Invoke((int)s);
        }

        // YOUR STATE has the ask's own tick in it, and the one after (each tick carries the stance). The ack alone does not say
        // so: it goes on while the line holds the phone's ticks (MatchClock.TookSeq)
        bool Answered(long seq)
        {
            MatchClient client = Session.Client;
            return seq > 0 && client != null && client.Own.Has && client.Clock.TookSeq > seq;
        }

        // An ask waits no longer: ASK_TICKS from its tick when the room had it, ASK_LATE_TICKS when nothing says it had (a line
        // that holds, a new run, a reconnect: the ticks that come through still carry it)
        bool AskDone(long seq, double atS, in MatchSelf me)
        {
            MatchClient client = Session.Client;
            if (seq > 0 && client != null && client.Clock.Welcomed)
                return me.Tick >= seq + client.Clock.D + (Answered(seq) ? ASK_TICKS : ASK_LATE_TICKS);
            return Time.realtimeSinceStartupAsDouble - atS > ASK_WAIT_S;
        }

        // HEAL stops the heal going on, asked once (it is a switch: a second one would begin the next heal)
        void StopHeal(in MatchSelf me)
        {
            if (me.HealS < HEAL_STOP_LEAST_S || (healAsk >= 0 && !Answered(healAsk) && !AskDone(healAsk, healAskS, me)))
                return;
            healAsk = NextSeq();
            healAskS = Time.realtimeSinceStartupAsDouble;
            Press(MatchButtons.Heal);
        }

        // the seq the next INPUT tick takes (0: no clock, so that nothing says what YOUR STATE has in it)
        long NextSeq()
        {
            MatchClient client = Session.Client;
            return client != null && client.Clock.Welcomed ? Math.Max(client.Clock.NextSeq, 1L) : 0L;
        }

        bool TapWaiting()
        {
            MatchClient client = Session.Client;
            return client != null && client.Packer.TapWaiting;
        }

        // A new round's reset (MatchSession.RoundReset: Wish's look, stance and hand already reset): player.gd
        // reset_for_round drops the rest.
        void OnRoundReset()
        {
            // Standing with the gun waits for the room's word as an ask of the player's does (and is told by none): the room put
            // the fighter so itself, but without the phone over the round's start it went on with the last input it had, a
            // crouch or the fists
            jumpAsk = -1;
            stanceAsk = NextSeq();
            handAsk = AwaitingPick ? -1 : stanceAsk;
            stanceAskS = handAskS = Time.realtimeSinceStartupAsDouble;
            stanceAskQuiet = true;
            ads = firing = scopeHold = itemHeld = adsUntilTap = false;
            stay.Drop();
            readyItem = "";
            freeLook = airLook = freeAir = lookSprint = false;
            free = Vector2.zero;
            EndEmote();
            emoteLook.Drop();
            win.Drop();
            burst = 0;
            wasAlive = true;
            wasKnocked = false;
            kitAtDeath = new GDict();
            earlyJump.Forget();
            ResetAssist();
        }

        // knocked or eliminated: the item away, FIRE let go, the sight down
        void Drop()
        {
            PutAwayItem();
            firing = false;
            scopeHold = false;
            adsUntilTap = false;
            ads = false;
            freeLook = false;
            earlyJump.Forget();
            ResetAssist();
        }

        static void SetHeld(ref MatchInputSample w, ushort button, bool on)
        {
            if (on)
                w.Held |= button;
            else
                w.Held = (ushort)(w.Held & ~button);
        }

        void Press(ushort button)
        {
            Session.Press(button);
            Pressed?.Invoke(button);
        }

        // ------------------------------------------------------------------ the room's shots and hits (OnlineArenaView)

        // player.gd _apply_recoil: the shots' shake adds up to this
        const double SHOT_SHAKE_MOST = 0.7;

        /// The room told a shot of the player's own (SHOT, Mine) with weapon index `weapon`: the time of it (the HUD's noise
        /// cue), player.gd _apply_recoil's share of the kick kept in the aim (not while the assist holds a target; the
        /// climb is the room's: OnlineCamera shows it), its shake and a shotgun's or a sniper's buzz, the
        /// flick it spends when it was asked as a drag headshot, and the bolt action's scope down.
        public void OwnShot(int weapon, double nowS)
        {
            lastShotTime = nowS;
            OnlineGun d = OnlineGuns.Of(weapon);
            if (d == null || d.Melee || Session == null)
                return;
            burst = nowS - lastOwnShotS > 0.3 ? 1 : burst + 1;     // weapon_state.gd: a pause over 0.3 s starts a new burst
            lastOwnShotS = nowS;
            double k = 1.0;
            if (ads)
                k *= 0.8;
            MatchStance st = (MatchStance)Session.Wish.Stance;
            if (st == MatchStance.Crouch)
                k *= 0.75;
            else if (st == MatchStance.Prone)
                k *= 0.6;
            double kick = d.RecoilV * (1.0 + d.RecoilRamp * Math.Min(burst, 14)) * k;
            FlickKick(kick * OnlineGuns.RECOIL_KEEP);   // (the room's flick rule takes the kept part out of a rise)
            if (!AssistEngaged())               // (the assist holding a target keeps it in the hold instead)
                Session.Wish.Pitch = GMath.Clampf(Session.Wish.Pitch + kick * OnlineGuns.RECOIL_KEEP * Deg,
                    PlayerCamera.PITCH_MIN * Deg, PlayerCamera.PITCH_MAX * Deg);
            if (Eye != null)
                Eye.AddShake(d.Pellets > 1 ? 0.35 : 0.1, SHOT_SHAKE_MOST);
            if (d.Pellets > 1 || d.Class == "SNIPER")
                Player.Vibrate(25, "shooting");
            ShotSpends();                       // a shot asked as a drag headshot spends the flick
            if (d.Scope == "sniper" && ads && !scopeHold)
                stay.Shot(d.Id, GunDef.Interval, !scopeByFire);     // (bolt action: up a moment more, then down)
        }

        /// HIT: hit_landed for the HUD (its marker, its numbers, the kill's confirmation).
        public void TellHit(IFighterView target, float amount, bool headshot, Vector3 pos, bool killed) =>
            HitLanded?.Invoke(target, amount, headshot, pos, killed);

        /// HURT: damaged for the HUD (the flash, the damage's direction; the zone's glow when `attacker` is null).
        public void TellDamaged(float amount, Vector3 fromPos, bool headshot, IFighterView attacker) =>
            Damaged?.Invoke(amount, fromPos, headshot, attacker);

        // ------------------------------------------------------------------ IPlayerControls: the input

        public IFighterView Fighter => Arena != null ? Arena.Player : null;

        public Vector2 MoveDir
        {
            get => Session != null ? new Vector2((float)Session.Wish.MoveX, (float)Session.Wish.MoveY) : Vector2.zero;
            set
            {
                if (!On)
                    return;
                Session.Wish.MoveX = value.x;
                Session.Wish.MoveY = value.y;
            }
        }

        /// set_sprint(on): asked every frame while the stick wants it; never crouched or prone, aiming, healing or firing.
        public void SetSprint(bool on)
        {
            if (!On)
                return;
            if (on && !sprintAsked)
                EndStay();
            sprintAsked = on;
            SetHeld(ref Session.Wish, MatchButtons.Sprint,
                on && (MatchStance)Session.Wish.Stance == MatchStance.Stand && !ads && !Healing && !firing);
        }

        /// add_look on the screen (the drag and Screen.height in the same pixels).
        public void AddLook(Vector2 relPx, bool fromFireButton = false) => AddLook(relPx, fromFireButton, Screen.height);

        /// player.gd add_look(): a drag of `rel` pixels (y down) on a view `viewHeight` high (on a target, the assist's turn).
        public void AddLook(Vector2 rel, bool fromFireButton, float viewHeight)
        {
            if (!On || !Alive || (win.On && !emoteLook.On))
                return;                         // (won: the view holds until it goes round to his front)
            float vh = Mathf.Max(viewHeight, 1f);
            double degPerPx = LookDegPerPx(vh);
            if (!fromFireButton && emoteLook.On)
            {
                // an emote: the camera goes round him where the thumb takes it, his aim stays (EmoteLook)
                emoteLook.Take();
                strokes[0].Move(rel.x / (double)vh, rel.y / (double)vh, out double about, out double over);
                free.x = (float)(free.x - about * vh * degPerPx * Deg);
                free.y = ClampFreePitch(free.y - over * vh * degPerPx * Deg);
                return;
            }
            if (!fromFireButton && lookHeld && (airLook || AirLookAllowed()))
            {
                // the run's free look: the camera goes round, the aim (the run) stays
                airLook = true;
                freeAir = true;
                lookSprint = lookSprint || Sprinting;
                strokes[0].Move(rel.x / (double)vh, rel.y / (double)vh, out double round, out double low);
                free.x = (float)(free.x - round * vh * degPerPx * Deg);
                free.y = ClampFreePitch(free.y - low * vh * degPerPx * Deg);
                return;
            }
            if (fromFireButton)
                degPerPx *= Math.Max(Player.Setting("sens_fire", Player.SENS_FIRE_DEFAULT), 1.0) / 100.0;
            int k = fromFireButton ? 1 : 0;
            strokes[k].Move(rel.x / (double)vh, rel.y / (double)vh, out double side, out double down);
            AssistedLook(rel, degPerPx, side, down, strokes[k].UpRate, vh);
        }

        /// look_deg_per_px(): the hip's or the sight's sensitivity, and through a sight the zoom and the sight's own share.
        public double LookDegPerPx(float viewHeight)
        {
            double rate = Player.LookDegPerPx(viewHeight, Player.Setting(Player.SensKey(Gun.Sight, ads), Player.SENS_GENERAL_DEFAULT));
            if (ads && ViewCamera != null)
                rate *= Math.Tan(ViewCamera.fieldOfView * Deg * 0.5) / Math.Tan(PlayerCamera.HipFov * Deg * 0.5) * LookTurn.SightShare(Gun.Sight);
            return rate;
        }

        /// look_begin(): the look area's finger went down.
        public void LookBegin() => LookBegin(false, false);

        /// look_begin(from_fire_button, plain): a stroke starts (FIRE's drag is stroke 1); `plain`: the full rate all along.
        public void LookBegin(bool fromFireButton, bool plain)
        {
            int k = fromFireButton ? 1 : 0;
            strokes[k].Begin(plain);
            if (k == 0)
            {
                lookHeld = true;
                airLook = false;
                lookSprint = false;
            }
        }

        /// look_end(): the look area's finger is up (the run's free look ends).
        public void LookEnd()
        {
            lookHeld = false;
            airLook = false;
            lookSprint = false;
        }

        /// set_firing(on): see the file's head.
        public void SetFiring(bool on)
        {
            if (!On)
                return;
            if (on)
            {
                LookBegin(true, false);
                EndEmote();
                emoteLook.Drop();
            }
            if (readyItem.Length > 0 || itemHeld)
            {
                if (on && Alive)
                    itemHeld = true;
                else if (!on && itemHeld)
                {
                    itemHeld = false;
                    UseReadyItem();
                }
                return;
            }
            if (on && Reviving)
                SetHeld(ref Session.Wish, MatchButtons.Revive, false);     // firing cancels a revive
            bool was = firing;
            firing = on && Alive && !Knocked;
            bool tap = false;
            if (firing && !was)
                PressWaits();                   // the hold afresh; the first shot may wait for the drag (Assist)
            else if (!firing && was)
                tap = ReleaseWaiting();         // released while it waited
            OnlineGun d = Gun;
            if (firing && !was && !d.Melee && !d.Infinite && Ammo <= 0)
                Play("dry_click", -6.0);        // an empty magazine: the click (the room reloads)
            if (firing)
            {
                SetHeld(ref Session.Wish, MatchButtons.Sprint, false);
                if (freeAir)
                {
                    // the run's free look: the aim turns to where the camera's crosshair is
                    Session.Wish.Yaw += free.x;
                    Session.Wish.Pitch = GMath.Clampf(Session.Wish.Pitch + free.y, PlayerCamera.PITCH_MIN * Deg, PlayerCamera.PITCH_MAX * Deg);
                    airLook = false;
                    freeAir = false;
                    lookSprint = false;
                }
                freeLook = false;               // shots go where you aim: the camera snaps back first
                free = Vector2.zero;
            }
            bool sniper = d.Scope == "sniper";
            if (sniper && Player.Setting("hold_fire_scope", 1.0) != 0.0)
            {
                // holding FIRE scopes in, releasing shoots
                if (firing && !was && (!ads || (stay.Up && scopeByFire)))
                {
                    scopeByFire = !stay.Returns;    // (SCOPE had it open and it was to come back: it still does)
                    stay.Drop();
                    ads = true;
                    scopeHold = true;
                    firing = false;
                    if (Healing)
                        StopHeal(Me);           // (no FIRE goes yet, which would stop it in the room)
                }
                else if (!on && scopeHold)
                {
                    scopeHold = false;
                    FireOnce();
                    adsUntilTap = true;         // (the scope is up at least until the tap went)
                    if (Ammo > 0)
                        stay.Shot(d.Id, GunDef.Interval, !scopeByFire);
                }
            }
            if (firing && !was && shotWait < 0.0)
                Press(MatchButtons.Fire);       // a quick tap still fires
            else if (tap)
                FireOnce();                     // (the first shot waited: the tap fires it)
            SetHeld(ref Session.Wish, MatchButtons.Fire, firing && shotWait < 0.0);
            SetHeld(ref Session.Wish, MatchButtons.Ads, ads || adsUntilTap);
        }

        void FireOnce()
        {
            if (Alive && !Knocked)
                Press(MatchButtons.Fire);
        }

        /// toggle_ads(): refused when out, healing, knocked, with an item in hand or the fists.
        public void ToggleAds()
        {
            if (!On || !Alive || Healing || Knocked || readyItem.Length > 0 || Gun.Melee)
                return;
            EndEmote();
            if (emoteLook.On || EmoteLook.Share(emoteLook, free) > 0f)
            {
                emoteLook.Drop();       // (round him, or on its way back: a sight looks where he aims)
                free = Vector2.zero;
            }
            ads = !ads;
            stay.Drop();
            scopeByFire = false;
            if (ads)
                help.OpenSight();       // (somebody near the crosshair: the view turns onto him once)
            SetHeld(ref Session.Wish, MatchButtons.Sprint, false);
            scopeHold = false;
            adsUntilTap = false;
            SetHeld(ref Session.Wish, MatchButtons.Ads, ads);
            Play("ui_select", -10.0);
        }

        /// do_jump(): want_jump unless knocked (from a crouch or prone the room stands the fighter up). Pressed in the air it
        /// waits a moment for the floor (EarlyJump; player.gd's is lost, Feel.OldJump).
        public void DoJump()
        {
            if (!On || Knocked)
                return;
            EndStay();
            if (!Feel.OldJump && Alive && !OnFloor())
                earlyJump.Press();
            else
                Jump();
        }

        // The floor under the own fighter as the phone steps it ahead: the room's last word of it is some ticks old
        bool OnFloor()
        {
            MatchClient client = Session.Client;
            return client != null && client.Own.Has && !StateOverride.HasValue ? client.Own.OnFloor : !HasMe || Me.OnFloor;
        }

        void Jump()
        {
            MatchSelf me = Me;
            if (me.Alive && (Feel.OldJump ? me.OnFloor : OnFloor()) && !me.Healing
                && (me.Stance != MatchStance.Stand || (MatchStance)Session.Wish.Stance != MatchStance.Stand))
            {
                jumpAsk = NextSeq();
                jumpAskS = Time.realtimeSinceStartupAsDouble;
                stanceAskQuiet = true;
            }
            Press(MatchButtons.Jump);
        }

        /// toggle_crouch(): stand from a crouch, else crouch (from prone too). Always true here: the match server's
        /// body rules take or refuse the stance (StanceRefused tells a refusal).
        public bool ToggleCrouch()
        {
            if (!On)
                return true;
            AskStance((MatchStance)Session.Wish.Stance == MatchStance.Crouch ? MatchStance.Stand : MatchStance.Crouch);
            return true;
        }

        /// toggle_prone(): stand from prone, else go prone (true: the match server decides, as toggle_crouch).
        public bool ToggleProne()
        {
            if (!On)
                return true;
            AskStance((MatchStance)Session.Wish.Stance == MatchStance.Prone ? MatchStance.Stand : MatchStance.Prone);
            return true;
        }

        /// stance_refused (the HUD's NO ROOM): the room took this fighter's stance button, or its jump from a crouch or
        /// prone, and YOUR STATE still has it in another stance: no room there (a ceiling, a wall, a fighter in the way).
        public event Action<int> StanceRefused;

        // set_stance(s): refused out and knocked; a stance other than standing ends the sprint
        void AskStance(MatchStance s)
        {
            if (!Alive || Knocked || (MatchStance)Session.Wish.Stance == s)
                return;
            Session.Wish.Stance = (byte)s;
            stanceAsk = NextSeq();
            stanceAskS = Time.realtimeSinceStartupAsDouble;
            stanceAskQuiet = false;
            jumpAsk = -1;
            if (s != MatchStance.Stand)
                SetHeld(ref Session.Wish, MatchButtons.Sprint, false);
        }

        /// do_reload(): the item away, then RELOAD.
        public void DoReload()
        {
            if (!On)
                return;
            PutAwayItem();
            Press(MatchButtons.Reload);
        }

        /// select_weapon(i): the item away, the hand asked (switch_weapon: not the one in hand, can_draw: only the fists
        /// while the pick is awaited, alive and up), the sight down.
        public void SelectWeapon(int index)
        {
            if (!On)
                return;
            PutAwayItem();
            if (index != CurrentHand() && index >= 0 && index < KIT_SIZE && (!AwaitingPick || index == OnlineGuns.FISTS)
                && Alive && !Knocked)
            {
                Session.Wish.Hand = (byte)index;
                handAsk = NextSeq();
                handAskS = Time.realtimeSinceStartupAsDouble;
            }
            ads = false;
            scopeHold = false;
            adsUntilTap = false;
            SetHeld(ref Session.Wish, MatchButtons.Ads, false);
        }

        /// use_medkit(): the item away; HEAL stops a heal going on, or starts one (start_heal: a med kit, HP to heal, up,
        /// not reviving, on dry ground: the sight comes down and the sprint ends).
        public void UseMedkit()
        {
            if (!On)
                return;
            PutAwayItem();
            if (Healing)
            {
                Press(MatchButtons.Heal);
                return;
            }
            MatchSelf me = Me;
            if (Medkits <= 0 || me.Hp >= HpMax() || !Alive || Knocked || Reviving)
                return;
            if (View != null && !OnlineGuns.OnBigMap(View) && !View.InZone(me.X, me.Z, me.Tick))
                return;                     // (in the water outside the zone the room gives none: combat.js useMedkit; the big map has no zone)
            ads = false;
            scopeHold = false;
            SetHeld(ref Session.Wish, MatchButtons.Sprint, false);
            SetHeld(ref Session.Wish, MatchButtons.Ads, false);
            Press(MatchButtons.Heal);
        }

        /// use_shield(): QUICK WALL (setting wall_quick) puts one down now (quick_wall: up, not holding fire, not
        /// reviving, a wall left); else the wall in hand.
        public void UseShield()
        {
            if (!On)
                return;
            if (Player.Setting("wall_quick", 1.0) != 0.0 && readyItem != "wall")
            {
                if (!Alive || HoldFire || Knocked || Reviving || Shields <= 0)
                    return;
                PutAwayItem();
                AskForWall();
                return;
            }
            TakeItem("wall");
        }

        // A wall goes down now: its ghost stands at its place in the next picture, and the room's own wall takes that place. Where
        // the room has no place for one nothing is sent, and the HUD says why. A tap before the answer asks for no second one.
        void AskForWall()
        {
            if (wallGhost.Waits)
                return;
            if (wallGhost.Ask(Session.Client, Session.Wish.Yaw, Session.Wish.Pitch, transform))
                Press(MatchButtons.Wall);
            else
                WallRefused?.Invoke();
        }

        /// There is no room for the shield wall that was asked for (the HUD's NO ROOM).
        public event Action WallRefused;

        /// use_grenade(): the grenade in hand (FIRE throws it).
        public void UseGrenade()
        {
            if (On)
                TakeItem("grenade");
        }

        // _take_item(item): the same again puts it away; refused out, holding fire, knocked, reviving, none left, a throw
        // on its way; a heal stops; the item in hand, FIRE let go, the sight down, no sprint.
        void TakeItem(string item)
        {
            if (readyItem == item)
            {
                PutAwayItem();
                return;
            }
            MatchSelf me = Me;
            if (!Alive || HoldFire || Knocked || Reviving || ItemCount(item) <= 0 || (item == "grenade" && me.ThrowS > 0.0))
                return;
            if (Healing)
                Press(MatchButtons.Heal);       // cancel_heal
            readyItem = item;
            itemHeld = false;
            firing = false;
            scopeHold = false;
            adsUntilTap = false;
            ads = false;
            stay.Drop();
            SetHeld(ref Session.Wish, MatchButtons.Fire, false);
            SetHeld(ref Session.Wish, MatchButtons.Ads, false);
            SetHeld(ref Session.Wish, MatchButtons.Sprint, false);
            Play("ui_select", -10.0);
        }

        // _use_ready_item: FIRE let go with the item in hand: the wall goes down (the room puts it where QUICK WALL does),
        // the grenade is thrown.
        void UseReadyItem()
        {
            string item = readyItem;
            PutAwayItem();
            if (!Alive)
                return;
            if (item == "wall")
                AskForWall();
            else if (item == "grenade")
                Press(MatchButtons.Throw);
        }

        /// The item in hand goes back into the bag; letting go of a FIRE that is held then throws nothing.
        public void PutAwayItem()
        {
            readyItem = "";
            itemHeld = false;
            EndStay();
        }

        // RUN, a jump, the reload, another gun, a medkit and what else the thumb begins while the scope stays up after a shot: it comes
        // down at once, and it does not come back.
        void EndStay()
        {
            if (stay.Up)
                ads = false;
            stay.Drop();
        }

        // The scope after a shot through it (ScopeStay): up a moment, down, and up again where SCOPE had opened it.
        void StayTick(double delta)
        {
            if (stay.Up && !ads && !adsUntilTap)
                stay.Drop();                    // (something else took it down)
            int step = stay.Step(delta);
            if (step < 0)
                ads = false;
            else if (step > 0 && !sprintAsked && On && Alive && !Knocked && !Healing && !Reviving && readyItem.Length == 0 && !itemHeld
                && !(HasMe && Me.Reloading) && Gun.Scope == "sniper")
                ads = true;
        }

        int ItemCount(string item) => item == "wall" ? Shields : Grenades;

        /// start_free_look(): the eye button down (not while firing).
        public void StartFreeLook()
        {
            if (!On)
                return;
            freeLook = Alive && !firing;
            if (freeLook)
            {
                airLook = false;
                freeAir = false;
                lookSprint = false;
            }
        }

        public void AddFreeLook(Vector2 relPx) => AddFreeLook(relPx, Screen.height);

        /// add_free_look(): the eye button's drag at the Free Look sensitivity.
        public void AddFreeLook(Vector2 rel, float viewHeight)
        {
            if (!freeLook)
                return;
            double degPerPx = Player.LookDegPerPx(viewHeight, Player.Setting("sens_freelook", Player.SENS_GENERAL_DEFAULT));
            free.x = (float)(free.x - rel.x * degPerPx * Deg);
            free.y = ClampFreePitch(free.y - rel.y * degPerPx * Player.LOOK_PITCH * Deg);
        }

        public void EndFreeLook() => freeLook = false;

        public bool IsFreeLooking() => freeLook || free.magnitude > 0.02f;

        /// cancel_input(): FIRE let go without the release firing (a held scope closes).
        public void CancelInput()
        {
            if (scopeHold)
            {
                scopeHold = false;
                ads = false;
            }
            firing = false;
            itemHeld = false;
            if (Session != null && On)
            {
                SetHeld(ref Session.Wish, MatchButtons.Fire, false);
                SetHeld(ref Session.Wish, MatchButtons.Ads, ads || adsUntilTap);
            }
        }

        /// The team modes' revive (OnlineTeamView's start_revive and cancel_revive for the player): REVIVE held while it
        /// lasts, let go by FIRE. Its start puts the item away, lets FIRE go and ends the sight and the sprint, as
        /// team_arena.gd start_revive does to the player (the room stops a heal itself).
        public void SetReviving(bool on)
        {
            if (!On)
                return;
            on = on && Alive && !Knocked;
            if (on)
            {
                PutAwayItem();
                firing = false;
                scopeHold = false;
                adsUntilTap = false;
                ads = false;
                SetHeld(ref Session.Wish, MatchButtons.Fire, false);
                SetHeld(ref Session.Wish, MatchButtons.Ads, false);
                SetHeld(ref Session.Wish, MatchButtons.Sprint, false);
            }
            SetHeld(ref Session.Wish, MatchButtons.Revive, on);
        }

        /// REVIVE is held (a revive asked of the room).
        public bool ReviveHeld => Session != null && (Session.Wish.Held & MatchButtons.Revive) != 0;

        static float ClampFreePitch(double p) =>
            (float)GMath.Clampf(p, Player.FREE_PITCH_MIN * Deg, Player.FREE_PITCH_MAX * Deg);

        // air_look_allowed(): run modes TAP and DRAG, up, the stick moving, sprinting or in the air, nothing that acts
        // along the aim, not the eye button's free look
        bool AirLookAllowed()
        {
            if ((long)Player.Setting("run_mode", 2.0) == 2 || !Alive || Knocked || freeLook)
                return false;
            if (MoveDir.magnitude <= Player.MOVE_FACE_MIN)
                return false;
            bool onFloor = !HasMe || Me.OnFloor;
            return (Sprinting || !onFloor) && !(firing || ads || scopeHold || readyItem.Length > 0 || itemHeld || Me.ThrowS > 0.0);
        }

        // _process: the free look's offset eases back once nothing holds it (AIR_LOOK_RETURN after the run's)
        void EaseFreeLook(float delta)
        {
            if (emoteLook.Frame(ref free, Session.Wish.Pitch, ShownFromTheFront(), MoveDir.magnitude > Player.MOVE_FACE_MIN, delta))
                return;
            if (freeLook || airLook)
                return;
            var wrapped = new Vector2((float)GMath.Wrapf(free.x, -Math.PI, Math.PI), free.y);
            free = Vector2.LerpUnclamped(wrapped, Vector2.zero, (float)(1.0 - Math.Exp(-(freeAir ? Player.AIR_LOOK_RETURN : 12.0) * delta)));
            if (freeAir && free.magnitude < 0.005f)
            {
                free = Vector2.zero;
                freeAir = false;
            }
        }

        static void Play(string sound, double db)
        {
            if (Services.TryGet(out IAudio audio))
                audio.Play(sound, db);
        }

        // ------------------------------------------------------------------ IPlayerControls: the state

        public bool Alive => !HasMe || Me.Alive;
        public bool Knocked => HasMe && Me.Knocked;
        bool Reviving => HasMe && Me.ReviveS > 0.0 && Me.Partner != MatchProtocol.None && !Me.Knocked;
        public float Hp => HasMe ? (float)Me.Hp : HpMax();

        float HpMax()
        {
            MatchView v = View;
            return v != null && v.HasWelcome && v.MaxHp > 0 ? v.MaxHp : 200f;
        }

        int CurrentHand() => Session != null ? Session.Wish.Hand : 0;

        public int Ammo => AmmoOf(CurrentHand());

        /// The magazine's size: the gun's (OnlineGuns), or more when the room's magazine holds more.
        public int Mag
        {
            get
            {
                OnlineGun d = Gun;
                return d.Infinite ? -1 : Math.Max(d.Mag, Ammo);
            }
        }

        public int Reserve => ReserveOf(CurrentHand());
        public bool Infinite => Gun.Infinite;
        public bool Reloading => HasMe && Me.Reloading;

        /// The reload's ring: 1 - left / its length (the room's: the most left seen in this reload; the gun's before).
        public float ReloadProgress()
        {
            if (!Reloading)
                return 0f;
            double full = reloadFull > 0.0 ? reloadFull : Gun.Reload;
            return full > 0.0 ? (float)GMath.Clampf(1.0 - Me.ReloadS / full, 0.0, 1.0) : 0f;
        }

        public int Current => CurrentHand();

        /// weapons[i].def id: the round's gun ("" before it is given), the fists, the sidearm; on the big map what each hand holds,
        /// "fists" for an empty one.
        public string WeaponId(int index)
        {
            if (Empty(index))
                return "fists";
            switch (index)
            {
                case OnlineGuns.GUN:
                    OnlineGun g = OnlineGuns.Of(Me.Gun);
                    return HasMe && g != null ? g.Id : "";
                case OnlineGuns.FISTS:
                    return "fists";
                case OnlineGuns.SIDE:
                    return OnlineGuns.Of(OnlineGuns.SideOf(View)).Id;
            }
            return "";
        }

        public int Stance => Session != null ? Session.Wish.Stance : 0;
        public bool Sprinting => Session != null && (Session.Wish.Held & MatchButtons.Sprint) != 0;
        public bool Ads => ads;
        public bool IsScoped() => ads && Gun.Scope == "sniper";
        public string ScopeType() => Gun.Scope;
        /// Player.LooksThrough: the picture is taken at the gun, through a scope or a 2x sight.
        public bool LooksThrough => ads && (Gun.Scope2x || Gun.Scope == "sniper");
        public bool Healing => HasMe && Me.Healing;

        /// heal_progress(): the med kit's way (HEAL_TIME) while healing.
        public float HealProgress() =>
            Healing ? (float)GMath.Clampf((OnlineGuns.HEAL_TIME - Me.HealS) / OnlineGuns.HEAL_TIME, 0.0, 1.0) : 0f;

        public int Medkits => HasMe ? Me.Medkits : 0;
        public int Shields => HasMe ? Me.Walls : 0;
        public int Grenades => HasMe ? Me.Frags : 0;
        public string ReadyItem => readyItem;
        /// The HUD's red crosshair: on an enemy, or FIRE would catch one now (the help: MatchControls.Assist.cs). In a sniper's
        /// scope: the bullet hits (AimHelp.ScopeRed; the room gives a scoped shot no help).
        public bool CrosshairOnTarget => IsScoped() ? scopeRed : onTarget || (!Feel.OldHelp && help.PullReady);
        public bool CrosshairBlocked => cover.Blocked && Alive;
        public Vector3 CrosshairBlockedAt => cover.At;

        /// current_spread(): the sight's or the hip's, the run's share of the move's, the air's, the stance's, the
        /// bloom (the room's), on the target a quarter of it and a narrower cone, and half for a first bullet after a pause.
        public float CurrentSpread()
        {
            OnlineGun d = Gun;
            MatchSelf me = Me;
            double s = ads ? d.SpreadAds : d.SpreadHip;
            double hs = Math.Sqrt(me.Vx * me.Vx + me.Vz * me.Vz);
            s += d.SpreadMove * GMath.Clampf(hs / OnlineGuns.RUN_SPEED, 0.0, 1.0);
            if (HasMe && !me.OnFloor)
                s += d.SpreadAir;
            if (me.Stance == MatchStance.Crouch)
                s *= 0.75;
            else if (me.Stance == MatchStance.Prone)
                s *= 0.6;
            s += me.BloomDeg;
            if (onTarget && RoomAssist)     // (the room's red crosshair: combat.js currentSpread)
                s = (s - me.BloomDeg * 0.75) * GMath.Lerp(1.0, AimAssist.ON_TARGET_SPREAD, AssistStrength());
            if (d.Pellets == 1 && (double.IsNaN(me.SinceShotS) || me.SinceShotS > 0.35))
                s *= 0.5;
            return (float)s;
        }

        public bool Firing => firing;

        /// player.gd acts_along_aim(): what makes the body face the crosshair: firing, aiming down a sight (or the held
        /// sniper scope), an item in hand or a throw on its way (YOUR STATE's).
        public bool ActsAlongAim => firing || ads || scopeHold || readyItem.Length > 0 || itemHeld || (HasMe && Me.ThrowS > 0);
        public bool HoldFire => HasMe && Me.HoldFire;
        public Camera Camera => ViewCamera;

        // ------------------------------------------------------------------ IKitView

        public int KitSize => KIT_SIZE;

        /// weapons[i].ammo: the magazine (-1: the fists).
        public int AmmoOf(int index)
        {
            if (Empty(index))
                return 0;
            MatchSelf me = Me;
            switch (index)
            {
                case OnlineGuns.FISTS: return -1;
                case OnlineGuns.SIDE: return me.SideMag;
                default: return me.GunMag;
            }
        }

        /// weapons[i].reserve: -1 the fists; the room's endless reserve (the ammo rule) shows as the arena's 999.
        public int ReserveOf(int index)
        {
            if (Empty(index))
                return 0;
            MatchSelf me = Me;
            switch (index)
            {
                case OnlineGuns.FISTS: return -1;
                case OnlineGuns.SIDE: return me.SideReserve < 0 ? 999 : me.SideReserve;
                default: return me.GunReserve < 0 ? 999 : me.GunReserve;
            }
        }

        public bool AwaitingPick => HasMe && Me.AwaitingPick;

        // ------------------------------------------------------------------ IHudPlayerView

        /// spectating_now(): whom the camera follows while the player is out (OnlineTeamView; null: the own view).
        public IFighterView SpectatingNow() => Arena != null ? Arena.SpectatingNow() : null;

        /// kit_at_death: the walls, frags and med kits carried when the player went out this round ({} before).
        public GDict KitAtDeath => kitAtDeath;

        /// last_shot_time: the player's own last shot (the room's SHOT), on the HUD's clock (seconds).
        public double LastShotTime => lastShotTime;

        /// can_see(point): a clear line from the eyes (MASK_SIGHT: the map and the walls).
        public bool CanSee(Vector3 point)
        {
            Vector3 eye = EyeUnity();
            Vector3 dir = point - eye;
            float dist = dir.magnitude;
            if (dist < 0.01f)
                return true;
            return !Physics.Raycast(eye, dir / dist, dist - 0.05f, Layers.CamMask, QueryTriggerInteraction.Ignore);
        }

        /// grenade_arc(): where a grenade thrown now would fly until it first lands (fighter.gd grenade_launch, the
        /// project's gravity 9.8 and linear damp 0.1, 1/30 s steps, against the map and the walls).
        public Vector3[] GrenadeArc()
        {
            if (!HasMe || Session == null)
                return NoArc;
            MatchSelf me = Me;
            double yaw = Session.Wish.Yaw, pitch = Session.Wish.Pitch;
            var dir = new Vector3((float)(-Math.Sin(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch), (float)(-Math.Cos(yaw) * Math.Cos(pitch)));
            var right = new Vector3((float)Math.Cos(yaw), 0f, (float)-Math.Sin(yaw));
            Vector3 p = GodotEye(me) + dir * 0.6f + right * 0.25f;
            Vector3 v = dir * 17f + Vector3.up * 4f + new Vector3((float)me.Vx, 0f, (float)me.Vz) * 0.5f;
            const float dt = 1f / 30f;
            var g = new Vector3(0f, -9.8f, 0f);
            int n = 0;
            arcWork[n++] = GodotSpace.ToUnity(new GVec3(p.x, p.y, p.z));
            arcNormal = Vector3.up;
            for (int i = 0; i < ArcSteps; i++)
            {
                v = (v + g * dt) * Mathf.Max(1f - 0.1f * dt, 0f);
                Vector3 from = arcWork[n - 1];
                Vector3 step = GodotSpace.ToUnity(new GVec3(v.x * dt, v.y * dt, v.z * dt));
                if (Physics.Raycast(from, step.normalized, out RaycastHit hit, step.magnitude, Layers.GrenadeMask, QueryTriggerInteraction.Ignore))
                {
                    arcWork[n++] = hit.point;
                    arcNormal = hit.normal;
                    break;
                }
                p += v * dt;
                arcWork[n++] = GodotSpace.ToUnity(new GVec3(p.x, p.y, p.z));
            }
            Vector3[] arc = arcs[n] ?? (arcs[n] = new Vector3[n]);
            Array.Copy(arcWork, arc, n);
            return arc;
        }

        /// arc_normal: the floor's (or wall's) normal where the arc lands.
        public Vector3 ArcNormal => arcNormal;

        // the eyes, Godot space (eye_position(): the feet and the stance's eye height)
        Vector3 GodotEye(in MatchSelf me)
        {
            MatchClient client = Session.Client;
            double x = me.X, y = me.Y, z = me.Z;
            if (client != null && client.Own.Has && !StateOverride.HasValue)
            {
                x = client.Own.X;
                y = client.Own.Y;
                z = client.Own.Z;
            }
            return new Vector3((float)x, (float)(y + FighterMotion.EyeHeight((MotionStance)(int)me.Stance)), (float)z);
        }

        Vector3 EyeUnity()
        {
            Vector3 e = GodotEye(Me);
            return GodotSpace.ToUnity(new GVec3(e.x, e.y, e.z));
        }

        // how fast the player goes, Unity space
        Vector3 OwnVelocity()
        {
            MatchClient client = Session.Client;
            if (client != null && client.Own.Has && !StateOverride.HasValue)
                return GodotSpace.ToUnity(new GVec3((float)client.Own.Vx, (float)client.Own.Vy, (float)client.Own.Vz));
            MatchSelf me = Me;
            return GodotSpace.ToUnity(new GVec3((float)me.Vx, (float)me.Vy, (float)me.Vz));
        }
    }
}
