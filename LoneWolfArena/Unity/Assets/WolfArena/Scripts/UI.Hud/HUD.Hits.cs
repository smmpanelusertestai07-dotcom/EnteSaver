// HUD's hit feedback and the match's marks (hud.gd main: _on_hit_landed, confirm_kill, _add_float_number, dmg_alive,
// _dmg_size, dmg_offset, _on_damaged, add_damage_dir, gun_alert, gun_alert_alpha, shot_heard, footstep, reveal,
// _update_seen, the HP bar's lag), with HudHits' fixed look: the hit marker, the hit sound and the damage direction
// always on, FLOAT damage numbers when the setting damage_numbers is on (its only setting left). The player's
// hit_landed and damaged reach these from Bind. The lists keep their entries (reused, never made per frame).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        public const int FLOAT_MAX = 10;
        /// Ours: a hit within FLOAT_RUN s of the last one on the same man adds to its number, which grows and stays; a man has
        /// FLOAT_MAN numbers at most (a new one takes the oldest's place), each in a lane of its own.
        public const double FLOAT_RUN = 0.35;
        public const int FLOAT_MAN = 3;
        /// How much a number pops when a hit is added to it (of the 0.08 s the pop lasts; a new number's is 4).
        public const double FLOAT_GROW = 1.5;
        public const double DIR_LIFE = 1.6;
        public const double GUN_ALERT_M = 60.0;
        public const double GUN_ALERT_S = 1.2;
        public const double STEP_SHOW = 2.2;           // s a footprint stays on the minimap
        public const double SHOT_SHOW = 2.0;           // s a shot's mark fades over on the minimap
        public const double SHOT_BUZZ_S = 0.15;       // the buzzes of enemies' shots are at least this far apart (a burst is no hum)
        public const double STEP_BUZZ_M = 20.0;        // an enemy's step this close buzzes (Game.vibrate "footsteps")

        static readonly string[] Grunts = { "grunt_1", "grunt_2", "grunt_3" };

        /// One damage number (FLOAT): where it stands (where its first hit was, going with the man: Off from his feet), how much
        /// in how many hits, a headshot's, how long since its last hit (T) and since its first (Age), its target, its lane,
        /// its last hit's tick.
        public sealed class DmgNumber
        {
            public Vector3 Pos, Off;
            public double Amount, T, Age;
            public bool Head;
            public IFighterView Target;
            public int Lane, Hits;
            public long Tick;
        }

        /// A damage direction's mark: from where, for how long more, from whom, how strong.
        public sealed class DmgDir
        {
            public Vector3 Pos;
            public double T, Dmg;
            public IFighterView Who;
        }

        /// A gunshot alert: who fired, where, how far, for how long more.
        public sealed class GunAlertMark
        {
            public IFighterView Who;
            public Vector3 Pos;
            public double Dist, T;
        }

        /// An enemy's footprint (steps) or an unseen shot's mark (shots_heard) on the minimap: Godot X / Z, its side
        /// (footprints: left -1, right 1), how long more.
        public sealed class MapMark
        {
            public GVec2 P, Dir;
            public int Side;
            public double T;
        }

        readonly List<DmgNumber> dmgNumbers = new List<DmgNumber>(FLOAT_MAX);
        readonly List<DmgDir> dmgDirs = new List<DmgDir>(4);
        readonly List<GunAlertMark> gunAlerts = new List<GunAlertMark>(4);
        readonly List<MapMark> steps = new List<MapMark>(14);
        readonly List<MapMark> shotsHeard = new List<MapMark>(12);
        readonly Stack<DmgNumber> freeNumbers = new Stack<DmgNumber>();
        readonly Stack<MapMark> freeMarks = new Stack<MapMark>();
        /// fighter -> in sight (refreshed 10x per second): the minimap's enemy arrows.
        readonly Dictionary<IFighterView, bool> seen = new Dictionary<IFighterView, bool>();

        double hitT;
        bool hitHead;
        long hitTick = -1;                 // physics frame of the last hit report (a shot reports its head and body parts)
        double ringR;                      // the crosshair ring's radius as last drawn (the marker's ticks start outside it)
        double flash;
        double zoneHurt;
        double hurtSoundT;
        double visT;
        double hpLag = HudPlayer.MAX_HP;
        double hpLast = HudPlayer.MAX_HP;
        double lagHold;
        double fpsSmooth = 60.0;
        readonly System.Random rng = new System.Random();
        Action<IFighterView, float, bool, Vector3, bool> onHitLanded;
        Action<float, Vector3, bool, IFighterView> onDamaged;
        Action<int> onStanceRefused;
        Action onWallRefused;

        /// Engine.get_physics_frames(): the physics tick a hit is reported on (a shot's head and body parts come in the
        /// same tick). Unity counts no ticks, so the tick of the fixed clock's time; the tests set their own.
        public static Func<long> PhysicsFrames = () => (long)Math.Round(Time.fixedTimeAsDouble / Math.Max(Time.fixedDeltaTime, 1e-4));

        // hud.gd bind: the player's signals (and the HP bar's lag from the HP the player has)
        void ConnectPlayer(IPlayerControls p)
        {
            onHitLanded ??= OnHitLanded;
            onDamaged ??= OnDamaged;
            onStanceRefused ??= _ => NoRoom();        // (JUMP from prone or a crouch)
            onWallRefused ??= NoRoom;
            try
            {
                p.HitLanded += onHitLanded;
                p.Damaged += onDamaged;
                p.StanceRefused += onStanceRefused;
                p.WallRefused += onWallRefused;
            }
            catch (NotSupportedException e)
            {
                Debug.Log("WolfArena: the HUD goes without the player's hits for now (" + e.Message + ")");
            }
            hpLag = player.Hp;
            hpLast = player.Hp;
        }

        void DisconnectPlayer()
        {
            if (player == null)
                return;
            try
            {
                player.Controls.HitLanded -= onHitLanded;
                player.Controls.Damaged -= onDamaged;
                player.Controls.StanceRefused -= onStanceRefused;
                player.Controls.WallRefused -= onWallRefused;
            }
            catch (NotSupportedException)
            {
            }
        }

        /// hud.gd _on_hit_landed: a shot reports its head part and its body part separately (head first), each the HP
        /// it really took: two numbers, one marker and one sound per shot.
        public void OnHitLanded(IFighterView target, float amount, bool headshot, Vector3 pos, bool killed)
        {
            long tick = PhysicsFrames();
            bool sameShot = tick == hitTick;
            hitTick = tick;
            if (!sameShot)
                killMarkT = 0.0;                           // (the next man is hit: his mark, no longer the last kill's)
            hitHead = headshot || (sameShot && hitHead);
            hitT = HudHits.Life(hitHead ? "head" : "body");      // (hit_marker: on in the fixed look)
            if (SettingOn("damage_numbers", true))
                AddFloatNumber(target, amount, headshot, pos, tick);
            if (!sameShot)                                 // (hit_sound: on in the fixed look)
                Play(headshot ? "hit_head" : "hit_body", headshot ? -2.0 : -6.0);
            if (killed)
                ConfirmKill(target == null ? pos : HudFighters.Chest(target));
        }

        /// The damage numbers now, oldest first.
        public IReadOnlyList<DmgNumber> DamageNumbers => dmgNumbers;

        // Ours (hud.gd _add_float_number gave every hit a number of its own): a shot's parts and a burst's hits of one kind on
        // one man are one number that grows; the hits of the other kind and a later run get the lanes beside it.
        void AddFloatNumber(IFighterView target, double amount, bool headshot, Vector3 pos, long tick)
        {
            int his = 0, oldest = -1, lanes = 0;
            for (int i = 0; i < dmgNumbers.Count; i++)
            {
                DmgNumber o = dmgNumbers[i];
                if (o.Target != target)
                    continue;
                if (o.Head == headshot && (o.Tick == tick || o.T < FLOAT_RUN))
                {
                    if (o.Tick != tick)
                        o.Hits++;
                    o.Amount += amount;
                    o.T = 0.0;
                    o.Tick = tick;
                    dmgNumbers.RemoveAt(i);                // (the newest again: the last to go)
                    dmgNumbers.Add(o);
                    return;
                }
                if (oldest < 0)
                    oldest = i;
                his++;
                lanes |= 1 << o.Lane;
            }
            if (his >= FLOAT_MAN)
            {
                lanes &= ~(1 << dmgNumbers[oldest].Lane);
                DropNumber(oldest);
            }
            int lane = 0;
            while ((lanes & (1 << lane)) != 0)
                lane++;
            DmgNumber n = freeNumbers.Count > 0 ? freeNumbers.Pop() : new DmgNumber();
            n.Pos = pos;
            n.Off = target != null ? pos - target.Position : Vector3.zero;
            n.Amount = amount;
            n.Head = headshot;
            n.T = n.Age = 0.0;
            n.Target = target;
            n.Lane = lane;
            n.Hits = 1;
            n.Tick = tick;
            dmgNumbers.Add(n);
            if (dmgNumbers.Count > FLOAT_MAX)
                DropNumber(0);
        }

        void DropNumber(int i)
        {
            freeNumbers.Push(dmgNumbers[i]);
            dmgNumbers.RemoveAt(i);
        }

        /// Whether a damage number is still shown (FLOAT: its last hit is younger than HudHits.FLOAT_LIFE).
        public static bool DmgAlive(DmgNumber n) => n.T < HudHits.FLOAT_LIFE;

        /// A number's place on screen relative to the point it hit, in px: its lane and its rise.
        public static Vector2 DmgOffset(DmgNumber n, double u) =>
            HudHits.FloatLane(n.Lane, u) - new Vector2(0f, (float)HudHits.FloatRise(n.Age, u));

        /// hud.gd confirm_kill: the player's own kill (a shot or a frag; online the other phone reports it as its death):
        /// the red X there, the kill's marker, the kill sound and a short buzz.
        public void ConfirmKill(Vector3 pos)
        {
            killXPos = pos;
            killXT = KILL_X_TIME;
            killMarkT = HudHits.KILL_T;                    // (hit_marker: on in the fixed look)
            Play("kill_confirm", 0.0);
            Vibrate(60, "shooting");
        }

        /// hud.gd _on_damaged: a hit taken; the zone (or a fall, no attacker) glows the edges instead of a flash.
        public void OnDamaged(float amount, Vector3 fromPos, bool headshot, IFighterView attacker)
        {
            if (attacker == null)
            {
                zoneHurt = 0.6;
                if (hurtSoundT <= 0.0)
                {
                    hurtSoundT = 0.8;
                    Play("hurt", -10.0, Range(0.95, 1.05));
                    Vibrate(25, "damage");
                }
                return;
            }
            flash = Math.Min(flash + 0.22 + amount / 140.0, 0.6);
            AddDamageDir(fromPos, amount, attacker);       // (damage_direction: on in the fixed look)
            if (hurtSoundT <= 0.0)
            {
                hurtSoundT = 0.12;
                Play("hurt", -6.0, Range(0.95, 1.05));
                if (rng.NextDouble() < 0.3)                // (a grunt now and then, never on every hit)
                    Play(Grunts[rng.Next(3)], -8.0, Range(0.94, 1.06));
            }
            Vibrate(35, "damage");
        }

        /// DAMAGE DIRECTION: a mark toward where a hit came from, DIR_LIFE s; a new hit from the same shooter moves and
        /// refreshes its mark (and adds to its strength) instead of stacking another; four marks at most.
        public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker)
        {
            for (int i = 0; i < dmgDirs.Count; i++)
            {
                DmgDir d = dmgDirs[i];
                if (attacker != null && d.Who == attacker)
                {
                    d.Pos = fromPos;
                    d.T = DIR_LIFE;
                    d.Dmg = Math.Min(d.Dmg * 0.5 + amount, 200.0);
                    return;
                }
            }
            dmgDirs.Add(new DmgDir { Pos = fromPos, T = DIR_LIFE, Who = attacker, Dmg = amount });
            if (dmgDirs.Count > 4)
                dmgDirs.RemoveAt(0);
        }

        /// The damage directions now (the checks read them).
        public IReadOnlyList<DmgDir> DamageDirs => dmgDirs;

        /// hud.gd reveal: nothing on main reads what it records (the arena still calls it).
        public void Reveal(IFighterView f, float seconds = 2.5f)
        {
        }

        /// An enemy fired (the arena's on_gunshot): out of sight, a red mark stays on the minimap where the shot was
        /// fired and fades over SHOT_SHOW s (never its live position); in sight its arrowhead shows anyway.
        public void ShotHeard(IFighterView f)
        {
            GunAlert(f);
            ShotBuzz(f);
            if (f == null || (seen.TryGetValue(f, out bool s) && s))
                return;
            Vector3 p = f.Position;
            if (arena != null && player != null && !MapWindow.Whole(Math.Max(arena.MapRect.width, arena.MapRect.height))
                && Vector3.Distance(p, player.Position) > MapWindow.SHOT_M)
                return;                                   // (on a big map a far shot is not on the small one)
            AddMark(shotsHeard, new GVec2(p.x, -p.z), GVec2.ZERO, 0, SHOT_SHOW, 12);
        }

        /// GUNSHOT ALERTS (setting gunshot_alerts): an enemy fired off screen within GUN_ALERT_M: a pale mark round the
        /// crosshair toward it for GUN_ALERT_S, fainter the further it is (none for a shooter on screen).
        public void GunAlert(IFighterView f)
        {
            if (player == null || f == null || f == player.Fighter || !SettingOn("gunshot_alerts", true))
                return;
            double dist = Vector3.Distance(f.Position, player.Position);
            if (dist > GUN_ALERT_M || OnScreen(HudFighters.Chest(f)))
                return;
            for (int i = 0; i < gunAlerts.Count; i++)
            {
                GunAlertMark g = gunAlerts[i];
                if (g.Who == f)
                {
                    g.Pos = f.Position;
                    g.Dist = dist;
                    g.T = GUN_ALERT_S;
                    return;
                }
            }
            gunAlerts.Add(new GunAlertMark { Who = f, Pos = f.Position, Dist = dist, T = GUN_ALERT_S });
            if (gunAlerts.Count > 4)
                gunAlerts.RemoveAt(0);
        }

        double shotBuzz;            // seconds until an enemy's shot may buzz again

        /// The vibration row ENEMY GUN SHOTS (off by default): a light buzz when an enemy fires within GUN_ALERT_M, on screen or not.
        void ShotBuzz(IFighterView f)
        {
            if (shotBuzz > 0.0 || !SettingOn("vibrate_enemy_shots", false) || player == null || f == null || f == player.Fighter
                || Vector3.Distance(f.Position, player.Position) > GUN_ALERT_M)
                return;
            shotBuzz = SHOT_BUZZ_S;
            Vibrate(12, "enemy_shots");
        }

        /// The gunshot alerts on screen now.
        public int GunAlertCount => gunAlerts.Count;

        /// A gunshot alert's opacity: 1 close by, 0 at GUN_ALERT_M.
        public static double GunAlertAlpha(double dist) => GMath.Clampf(1.0 - dist / GUN_ALERT_M, 0.0, 1.0);

        /// Someone ran: a footprint where the step landed (left and right in turn), shown on the minimap for a moment;
        /// close by, a light buzz (the vibration row ENEMY FOOTSTEPS).
        public void Footstep(IFighterView f)
        {
            if (f == null)
                return;
            if (player != null && Vector3.Distance(f.Position, player.Position) < STEP_BUZZ_M)
                Vibrate(15, "footsteps");
            int side = steps.Count == 0 || steps[steps.Count - 1].Side > 0 ? -1 : 1;
            Vector3 p = f.Position;
            AddMark(steps, new GVec2(p.x, -p.z), HudFighters.StepDir(f), side, STEP_SHOW, 14);
        }

        void AddMark(List<MapMark> list, GVec2 p, GVec2 dir, int side, double t, int max)
        {
            MapMark m = freeMarks.Count > 0 ? freeMarks.Pop() : new MapMark();
            m.P = p;
            m.Dir = dir;
            m.Side = side;
            m.T = t;
            list.Add(m);
            if (list.Count > max)
            {
                freeMarks.Push(list[0]);
                list.RemoveAt(0);
            }
        }

        /// The minimap's footprints and unseen shots now.
        public IReadOnlyList<MapMark> Steps => steps;
        public IReadOnlyList<MapMark> ShotsHeard => shotsHeard;

        /// Whether `f` was in the player's sight at the last look (10 times a second).
        public bool Seen(IFighterView f) => f != null && seen.TryGetValue(f, out bool s) && s;

        /// Everybody in the match (null: there is none).
        internal IReadOnlyList<IFighterView> Fighters => arena?.Fighters;

        // hud.gd _update_seen
        void UpdateSeen()
        {
            Camera cam = player?.Camera;
            if (arena == null || player == null || cam == null)
                return;
            IReadOnlyList<IFighterView> fighters = arena.Fighters;
            IFighterView me = player.Fighter;
            for (int i = 0; i < fighters.Count; i++)
            {
                IFighterView f = fighters[i];
                if (f == null || f == me)
                    continue;
                Vector3 p = HudFighters.Chest(f);
                seen[f] = f.Alive && !Behind(cam, p) && player.CanSee(p);
            }
        }

        /// Camera3D.is_position_behind(p): behind the camera's near plane.
        internal static bool Behind(Camera cam, Vector3 p)
        {
            Transform t = cam.transform;
            return Vector3.Dot(t.forward, p - t.position) < cam.nearClipPlane;
        }

        /// Camera3D.unproject_position(p): the point on the HUD's canvas (y down, canvas units).
        Vector2 Unproject(Camera cam, Vector3 p) => Project(cam, p, size.y);

        /// Camera3D.unproject_position(p) on a canvas `canvasH` units high (y down).
        internal static Vector2 Project(Camera cam, Vector3 p, float canvasH)
        {
            Vector3 sp = cam.WorldToScreenPoint(p);
            float k = cam.pixelHeight > 0 ? canvasH / cam.pixelHeight : 1f;
            return new Vector2(sp.x * k, (cam.pixelHeight - sp.y) * k);
        }

        // hud.gd _process's part for the hits, the marks and the HP bar
        void TickHits(double delta, double real)
        {
            if (player != null)
            {
                double hp = player.Hp, hpMax = player.HpMax;
                if (hp < hpLast)
                    lagHold = 0.35;
                hpLast = hp;
                lagHold = Math.Max(lagHold - real, 0.0);
                hpLag = Math.Min(hpLag, hpMax);
                if (hpLag <= hp)
                    hpLag = hp;
                else if (lagHold <= 0.0)
                    hpLag = Math.Max(hp, hpLag - hpMax * 0.6 * real);
            }
            hitT = Math.Max(hitT - real, 0.0);
            flash = Math.Max(flash - real * 1.1, 0.0);
            zoneHurt = Math.Max(zoneHurt - real, 0.0);
            hurtSoundT = Math.Max(hurtSoundT - real, 0.0);
            for (int i = dmgNumbers.Count - 1; i >= 0; i--)
            {
                DmgNumber n = dmgNumbers[i];
                n.T += real;
                n.Age += real;
                if (!DmgAlive(n))
                    DropNumber(i);
                else if (n.Target != null && n.Target.Alive)
                    n.Pos = n.Target.Position + n.Off;
            }
            for (int i = dmgDirs.Count - 1; i >= 0; i--)
            {
                dmgDirs[i].T -= real;
                if (dmgDirs[i].T <= 0.0)
                    dmgDirs.RemoveAt(i);
            }
            if (shotBuzz > 0.0)
                shotBuzz -= real;
            for (int i = gunAlerts.Count - 1; i >= 0; i--)
            {
                gunAlerts[i].T -= real;
                if (gunAlerts[i].T <= 0.0)
                    gunAlerts.RemoveAt(i);
            }
            TickMarks(steps, delta);
            TickMarks(shotsHeard, delta);
            visT -= real;
            if (visT <= 0.0)
            {
                visT = 0.1;
                UpdateSeen();
            }
            if (real > 0.0)
                fpsSmooth = GMath.Lerp(fpsSmooth, 1.0 / real, 0.05);
        }

        void TickMarks(List<MapMark> list, double delta)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                MapMark m = list[i];
                m.T -= delta;
                if (m.T <= 0.0)
                {
                    freeMarks.Push(m);
                    list.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------------ the app's sound and buzz

        internal static void Play(string sound, double volumeDb, double pitch = 1.0)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, volumeDb, pitch);
        }

        double Range(double lo, double hi) => lo + rng.NextDouble() * (hi - lo);

        /// game.gd vibrate(ms, kind): a buzz of `kind` when its row is on, on a phone.
        void Vibrate(int ms, string kind)
        {
            GameState g = Game;
            if (g == null || !g.VibrationOn(kind))
                return;
            if (Services.TryGet<IPlatform>(out var platform) && platform.HasFeature("mobile"))
                platform.Vibrate(ms);
        }
    }
}
