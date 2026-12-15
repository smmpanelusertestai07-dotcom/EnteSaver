// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineFighterView.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// A fighter of an online match as the HUD, the minimap and the kill feed read it (IFighterView, and IHudFighterView:
// fighter.gd's public state), over what the phone knows of it from the room: the player's own from YOUR STATE
// (MatchClient.Own, shown where MatchOwnFighter has it, facing the player's own look), every other one from the ROSTER
// and the snapshots (MatchOthers, drawn in the past at the render time). Refresh, once a frame (OnlineArenaView),
// keeps the newest of it: a fighter the room stops sending (an enemy out of sight: INTEREST) stays where it was last
// seen, alive or out as the last DOWN, REVIVED or a new round's PREP said (MarkOut, MarkUp).
// Its name is the ROSTER's; its team the room's (-1 in the 1 vs 1, as fighter.gd's team there); its HP the room's
// (another fighter's is whole points; 0 while knocked, the knock HP being its own); HpMax the room's HP rule (WELCOME).
// The hit boxes' places (head_position, chest_position) are a standing body's (the HUD's own HEAD_Y and CHEST_Y over
// the feet), lowered by the stance's eye height; the muzzle is character_model.gd's fallback (MUZZLE_Y over the feet,
// lowered alike) a little ahead along the aim. TODO(chars): the character model's own hit boxes and muzzle socket.
// The account id behind a fighter (PlayerId, for ADD FRIEND) is "" here (STEP 2: watched_player_id).
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game.Online
{
    /// One fighter of an online match for the HUD (see the file's head).
    public sealed class OnlineFighterView : IFighterView, IHudFighterView
    {
        /// A standing fighter's head and chest over its feet (fighter.gd's skeleton at rest; the HUD's own numbers).
        public const float HEAD_Y = 1.62f;
        public const float CHEST_Y = 1.28f;
        /// character_model.gd's muzzle without a weapon model: 1.4 m over the feet; MUZZLE_AHEAD along the aim.
        public const float MUZZLE_Y = 1.4f;
        public const float MUZZLE_AHEAD = 0.3f;

        readonly MatchSession session;
        bool alive = true;
        bool knocked;
        float hp;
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
                feet = GodotSpace.ToUnity(new GVec3((float)own.X, (float)own.Y, (float)own.Z));
                velocity = GodotSpace.ToUnity(new GVec3((float)me.Vx, (float)me.Vy, (float)me.Vz));
                yaw = (float)session.Wish.Yaw;
                pitch = (float)session.Wish.Pitch;
                stance = me.Stance;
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
        }

        /// Knocked (a DOWN in the team modes), or up again (REVIVED).
        public void MarkKnocked(bool on)
        {
            knocked = on;
            if (on)
                hp = 0f;
        }

        /// A new round: everyone in again with full HP (a fighter whose player left stays out: STEP 2's marks).
        public void MarkUp()
        {
            alive = true;
            knocked = false;
            hp = HpMaxOf(Client?.View);
        }

        /// Where a fighter nobody can name is (the unseen one: a NOISE, a hit from out of sight), Godot space.
        public void Place(double x, double y, double z)
        {
            feet = GodotSpace.ToUnity(new GVec3((float)x, (float)y, (float)z));
            feetBefore = feet;
            velocity = Vector3.zero;
            Shown = false;
        }

        /// Knocked: down, waiting for a revive (team modes).
        public bool Knocked => knocked;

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
        public Vector3 HeadPosition => feet + Vector3.up * (HEAD_Y * StanceShare());
        public Vector3 ChestPosition => feet + Vector3.up * (CHEST_Y * StanceShare());
        public float AimYawGodot => yaw;
        public Vector3 Velocity => velocity;

        /// The aim's direction, Unity space (the yaw and pitch the room shows; the player's own look for the player).
        public Vector3 AimForward
        {
            get
            {
                float c = Mathf.Cos(pitch);
                return GodotSpace.ToUnity(new GVec3(-Mathf.Sin(yaw) * c, Mathf.Sin(pitch), -Mathf.Cos(yaw) * c));
            }
        }

        /// Where its shots leave the gun (see the file's head).
        public Vector3 MuzzlePosition => feet + Vector3.up * (MUZZLE_Y * StanceShare()) + AimForward * MUZZLE_AHEAD;

        // the stance's eye height against the standing one's (the hit boxes come down with the body)
        float StanceShare() => (float)(FighterMotion.EyeHeight((MotionStance)(int)stance) / FighterMotion.EYE_HEIGHT);
    }
}
