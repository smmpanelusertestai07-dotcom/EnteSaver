// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineFighterView.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// A fighter of an online match as the HUD, the minimap and the kill feed read it (IFighterView, and IHudFighterView:
// fighter.gd's public state), over what the phone knows of it from the room: the player's own from YOUR STATE
// (MatchClient.Own, shown where MatchOwnFighter has it, facing the player's own look), every other one from the ROSTER
// and the snapshots (MatchOthers, drawn in the past at the render time). Refresh, once a frame (OnlineArenaView),
// keeps the newest of it: a fighter the room stops sending (an enemy out of sight: INTEREST) stays where it was last
// seen, alive or out as the last DOWN, REVIVED or a new round's PREP said (MarkOut, MarkUp).
// Its name is the ROSTER's; its team the room's (-1 in the 1 vs 1, as fighter.gd's team there); its HP the room's
// (another fighter's is whole points; 0 while knocked, the knock HP being its own); HpMax the room's HP rule (WELCOME).
// The hit boxes' places (head_position, chest_position) are where fighter.gd _update_hitboxes puts them on its model's
// bones (Model: OnlineFighters' puppet): the head's sphere HEAD_LIFT along head_up() over the head bone, the chest's
// capsule from spine2 to spine3 (its middle); with head_up() and the feet bones (FeetMiddle) the aim assist's body line
// (player.gd _body_miss_angle). Without a model they are a standing body's (the HUD's own HEAD_Y and CHEST_Y over the
// feet), lowered by the stance's eye height. The muzzle is the model's too (remote_shot's muzzle_position), else
// character_model.gd's fallback (MUZZLE_Y over the feet, lowered alike) a little ahead along the aim.
// The account id behind a fighter (PlayerId) is "" here: the room never says it (OnlineArenaView.WatchedPlayerId).
// The team modes (ITeamFighterView): knocked, its knock HP (the player's from YOUR STATE, another's the snapshot's hp,
// which is the knock HP while knocked), and the teammate it revives (Reviving: OnlineArenaView puts it each frame, from
// YOUR STATE's partner for the player and from the room's REVIVING bit for the others: OnlineTeamView). Its player AWAY
// (IAwayFighterView: the ROSTER says it is not connected and has not left: the room holds its fighter for a reconnect,
// team_arena_net.gd _on_peer_away) or LEFT for good (the ROSTER's left: out for the rest of the match).
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game.Online
{
    /// One fighter of an online match for the HUD (see the file's head).
    public sealed class OnlineFighterView : IFighterView, IHudFighterView, ITeamFighterView, IAwayFighterView
    {
        /// A standing fighter's head and chest over its feet (fighter.gd's skeleton at rest; the HUD's own numbers).
        public const float HEAD_Y = 1.62f;
        public const float CHEST_Y = 1.28f;
        /// character_model.gd's muzzle without a weapon model: 1.4 m over the feet; MUZZLE_AHEAD along the aim.
        public const float MUZZLE_Y = 1.4f;
        public const float MUZZLE_AHEAD = 0.3f;
        /// fighter.gd HEAD_LIFT: the head's hit zone this far along head_up() over the head bone.
        public const float HEAD_LIFT = (float)FighterRules.HEAD_LIFT;

        readonly MatchSession session;
        bool alive = true;
        bool knocked;
        float hp;
        float knockHp;
        bool revivingBit;
        IFighterView reviving;
        Vector3 feet;
        Vector3 feetBefore;             // the feet as the frame before ended (the velocity's, however often Refresh runs)
        int frameSeen = -1;
        Vector3 velocity;
        float yaw;
        float pitch;
        MatchStance stance;
        bool healing;
        float healLeft;
        string name = "";

        /// The fighter in roster slot `slot` of the match `session` plays (MatchProtocol.None: a fighter nobody can name,
        /// the one a sound or a hit came from out of sight: Place puts it).
        public OnlineFighterView(MatchSession session, int slot)
        {
            this.session = session;
            Slot = slot;
            hp = HpMaxOf(null);
        }

        /// The roster slot (MatchProtocol.None for the unseen one).
        public int Slot { get; }

        /// Whether the room sent this fighter in the newest frame drawn (or it is the player's own with YOUR STATE).
        public bool Shown { get; private set; }

        MatchClient Client => session != null ? session.Client : null;

        static float HpMaxOf(MatchView view) => view != null && view.HasWelcome && view.MaxHp > 0 ? view.MaxHp : 200f;

        /// The newest of what the phone knows (once a frame): see the file's head.
        public void Refresh()
        {
            MatchClient client = Client;
            if (client == null)
            {
                Shown = false;
                return;
            }
            MatchView view = client.View;
            string n = view.NameOf(Slot);
            if (n.Length > 0)
                name = n;
            if (IsPlayer)
            {
                MatchOwnFighter own = client.Own;
                Shown = own.Has;
                if (!own.Has)
                    return;
                ref readonly MatchSelf me = ref own.Me;
                alive = me.Alive;
                knocked = me.Knocked;
                hp = (float)me.Hp;
                knockHp = knocked ? (float)me.KnockHp : 0f;
                revivingBit = me.ReviveS > 0.0 && !knocked && me.Partner != MatchProtocol.None;
                feet = GodotSpace.ToUnity(new GVec3((float)own.X, (float)own.Y, (float)own.Z));
                velocity = GodotSpace.ToUnity(new GVec3((float)own.Vx, (float)own.Vy, (float)own.Vz));
                yaw = (float)session.Wish.Yaw;
                pitch = (float)session.Wish.Pitch;
                stance = own.Stance;            // as drawn (the prediction's, with the place)
                healing = me.Healing;
                healLeft = (float)me.HealS;
                return;
            }
            Shown = client.Others.TryGet(Slot, out MatchShownFighter f);
            if (!Shown)
                return;
            alive = !f.Dead;
            knocked = f.Knocked;
            hp = knocked || f.Dead ? 0f : f.Hp;
            knockHp = knocked && !f.Dead ? f.Hp : 0f;
            revivingBit = alive && !knocked && (f.Flags & OtherFlags.Reviving) != 0;
            int frame = Time.frameCount;
            if (frame != frameSeen)
            {
                feetBefore = feet;
                frameSeen = frame;
            }
            feet = GodotSpace.ToUnity(new GVec3((float)f.X, (float)f.Y, (float)f.Z));
            float dt = Time.deltaTime;
            velocity = dt > 0f ? (feet - feetBefore) / dt : Vector3.zero;
            yaw = (float)f.Yaw;
            pitch = (float)f.Pitch;
            stance = f.Stance;
            healing = (f.Flags & OtherFlags.Healing) != 0;
            healLeft = 0f;
        }

        /// A DOWN that took it out of the round (or a socket's new match): out until a new round's PREP.
        public void MarkOut()
        {
            alive = false;
            knocked = false;
            hp = 0f;
            knockHp = 0f;
            revivingBit = false;
            reviving = null;
        }

        /// Knocked (a DOWN in the team modes), or up again (REVIVED).
        public void MarkKnocked(bool on)
        {
            knocked = on;
            knockHp = on ? OnlineArenaView.KNOCK_HP : 0f;
            revivingBit = false;
            reviving = null;
            if (on)
                hp = 0f;
        }

        /// A new round: everyone in again with full HP; a fighter whose player left stays out (team_arena_net.gd
        /// _put_gone_down).
        public void MarkUp()
        {
            if (Left)
            {
                MarkOut();
                return;
            }
            alive = true;
            knocked = false;
            knockHp = 0f;
            revivingBit = false;
            reviving = null;
            hp = HpMaxOf(Client?.View);
        }

        /// The teammate it revives now (OnlineArenaView's word each frame; null: none).
        public void PutReviving(IFighterView target) => reviving = target;

        /// The room says it revives someone now: YOUR STATE's revive for the player, the REVIVING bit for another.
        public bool RevivingNow => revivingBit;

        /// Its player left the match for good (the ROSTER's left).
        public bool Left
        {
            get
            {
                MatchClient client = Client;
                return client != null && client.View.TryGetPlayer(Slot, out MatchRosterPlayer p) && (p.Flags & RosterFlags.Left) != 0;
            }
        }

        /// Where a fighter nobody can name is (the unseen one: a NOISE, a hit from out of sight), Godot space.
        public void Place(double x, double y, double z)
        {
            feet = GodotSpace.ToUnity(new GVec3((float)x, (float)y, (float)z));
            feetBefore = feet;
            velocity = Vector3.zero;
            Shown = false;
        }

        // ------------------------------------------------------------------ ITeamFighterView, IAwayFighterView

        /// Knocked: down, waiting for a revive (team modes).
        public bool Knocked => knocked;

        /// knock_hp: what is left of KNOCK_HP while knocked (0 otherwise).
        public float KnockHp => knocked ? knockHp : 0f;

        /// reviving: the knocked teammate it revives now (null: none).
        public IFighterView Reviving => reviving;

        /// RemoteFighter.away: another player whose line dropped (the ROSTER: not connected, not left); the room holds
        /// its fighter, standing, until it is back or RECONNECT's wait ends (then LEFT). Never the player's own; nobody while the
        /// room waits for its players before the first round (LOBBY): who is not there yet has not been there, and the match says whom
        /// it waits for (OnlineArenaView.PickNote); and in a team's match that began without him nobody the room has no name for: it
        /// learns a player's name as he comes in.
        public bool Away
        {
            get
            {
                MatchClient client = Client;
                if (client == null || IsPlayer || (client.View.HasRound && client.View.Phase == MatchPhase.Lobby)
                    || !client.View.TryGetPlayer(Slot, out MatchRosterPlayer p))
                    return false;
                return (p.Flags & RosterFlags.Connected) == 0 && (p.Flags & RosterFlags.Left) == 0 && !string.IsNullOrEmpty(p.Name);
            }
        }

        // ------------------------------------------------------------------ IFighterView

        public string DisplayName => name;

        public bool IsPlayer
        {
            get
            {
                MatchClient client = Client;
                return client != null && client.View.HasWelcome && Slot == client.View.Slot;
            }
        }

        public bool Alive => alive;
        public float Hp => hp;

        public int Team
        {
            get
            {
                MatchClient client = Client;
                if (client == null || !client.View.TeamMode)
                    return -1;
                return client.View.TeamOf(Slot);
            }
        }

        public string PlayerId => "";
        public Vector3 Position => feet;
        public float DrawnYawGodot => yaw;

        // ------------------------------------------------------------------ IHudFighterView

        public float HpMax => HpMaxOf(Client?.View);
        public bool Healing => healing;
        public float HealLeft => healLeft;
        /// head_position(): the head's hit zone on the model (the head bone, HEAD_LIFT along head_up()); see the file's head.
        /// [sp-zones] The offline fighters' rule (HitZone.CentreOnModel, fighter.gd _update_hitboxes), not a copy of it.
        public Vector3 HeadPosition =>
            Model != null ? HitZone.CentreOnModel(Model, HitZone.HeadIndex) : feet + Vector3.up * (HEAD_Y * StanceShare());

        /// chest_position(): the chest's hit zone on the model (the capsule from spine2 to spine3, its middle; HitZone's rule).
        public Vector3 ChestPosition =>
            Model != null ? HitZone.CentreOnModel(Model, HitZone.ChestIndex) : feet + Vector3.up * (CHEST_Y * StanceShare());

        /// model.head_up(): the way the top of the head points (the model's; straight up without one).
        public Vector3 HeadUp => Model != null ? Model.HeadUp() : Vector3.up;

        /// Between the feet (player.gd _body_miss_angle's bottom: the feet bones' middle; the feet without a model).
        public Vector3 FeetMiddle => Model != null ? (Model.BonePosition("foot_l") + Model.BonePosition("foot_r")) * 0.5f : feet;
        public float AimYawGodot => yaw;
        public Vector3 Velocity => velocity;
        /// Of the own fighter, as the phone steps him ahead (nobody asks for another's).
        public bool InAir => IsPlayer && Client is MatchClient client && client.Own.Has && !client.Own.OnFloor;

        /// The aim's direction, Unity space (the yaw and pitch the room shows; the player's own look for the player).
        public Vector3 AimForward
        {
            get
            {
                float c = Mathf.Cos(pitch);
                return GodotSpace.ToUnity(new GVec3(-Mathf.Sin(yaw) * c, Mathf.Sin(pitch), -Mathf.Cos(yaw) * c));
            }
        }

        /// Another's shots told so far (OnlineArenaView.TellShot): OnlineFighters turns his drawn body to his aim for each.
        public int Shots { get; set; }

        /// His drawn body faces another way than his aim (OnlineFighters: he runs another way): his gun points there too, and a
        /// shot told now leaves from his aim all the same.
        public bool TurnedAway { get; set; }

        /// Where its shots leave the gun (see the file's head).
        public Vector3 MuzzlePosition =>
            Model != null && !TurnedAway ? Model.MuzzlePosition() : feet + Vector3.up * (MUZZLE_Y * StanceShare()) + AimForward * MUZZLE_AHEAD;

        /// The character model drawn for it (OnlineFighters puts it while it draws one; null: none, the capsule).
        public ICharacterModel Model { get; set; }

        /// MuzzlePosition where this frame has the fighter: OnlineFighters moves the model after OnlineArenaView's frame (the
        /// order of their Updates), so until then its gun hangs where the frame before had it, some 20 cm behind a run at 30 FPS.
        public Vector3 MuzzleNow =>
            Model != null ? Model.MuzzlePosition() + (feet - Model.Root.transform.position) : MuzzlePosition;

        /// The aim's pitch the room shows (Godot radians; the player's own look for the player).
        public float AimPitchGodot => pitch;

        /// fighter.gd eye_height(): the stance's eye height over the feet.
        public float EyeHeight => (float)FighterMotion.EyeHeight((MotionStance)(int)stance);

        // how much of its standing height the stance leaves the head (the hit boxes come down with the body)
        float StanceShare() => HeadShare[(int)stance];

        static readonly float[] HeadShare = { 1f, Head(MotionStance.Crouch), Head(MotionStance.Prone) };

        static float Head(MotionStance s)
        {
            StandInSkeleton.Zone(s, HitZone.HeadIndex, out GVec3 at, out _, out _, out _);
            StandInSkeleton.Zone(MotionStance.Stand, HitZone.HeadIndex, out GVec3 stands, out _, out _, out _);
            return at.y / stands.y;
        }
    }
}
