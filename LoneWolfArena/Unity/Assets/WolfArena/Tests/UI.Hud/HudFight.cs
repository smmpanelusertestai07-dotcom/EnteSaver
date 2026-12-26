// The HUD tests' scripted fight (hud lane): sixty seconds of a match, thirty pictures a second, played on one HUD or on several
// at once. Every HUD has a stand-in of everything it reads for itself (player, fighters, arena, online match, voice, settings,
// fingers, camera), and all of them are told the same at the same moment by one script and one clock: whatever two of them show
// must be the same in every picture. The script goes through what a match shows: the prep with the weapon pick, the round's band,
// the tips, every button tapped, the stick, FIRE with its rounds, hits and numbers, the reload's ring, damage, the zone, medkit,
// frag and wall, both sights, free look, kills, a break, being out and watching, the scoreboard, the voice and the chat, the
// result, a HUD hidden for a while, settings and a layout changed on the way; in DUO / SQUAD the team list, the tags, knocked
// teammates, REVIVE and the player's own knock. Long stretches are quiet, with one change at a time: what stands still there
// although it changed is seen.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    /// The fight's player: FakeControls with its kit and what the HUD asks the player's own camera for.
    sealed class FightPlayer : FakeControls, IKitView, IHudPlayerView
    {
        public readonly int[] AmmoIn = { 30, -1, 17 }, ReserveIn = { 120, -1, 34 };
        public bool Picking;
        public IFighterView Watched;
        public GDict KitThen = new GDict();
        public double LastShot = -99.0;
        public bool Blind;
        public Vector3[] Arc = Array.Empty<Vector3>();
        public Vector3 LandsOn = Vector3.up;

        public int KitSize => Kit.Length;
        public int AmmoOf(int index) => index == CurrentNow ? AmmoNow : AmmoIn[index];
        public int ReserveOf(int index) => index == CurrentNow ? ReserveNow : ReserveIn[index];
        public bool AwaitingPick => Picking;
        public IFighterView SpectatingNow() => Watched;
        public GDict KitAtDeath => KitThen;
        public double LastShotTime => LastShot;
        public bool CanSee(Vector3 point) => !Blind;
        public Vector3[] GrenadeArc() => Arc;
        public Vector3 ArcNormal => LandsOn;
    }

    /// A fighter with everything the HUD can read of one.
    sealed class FightFighter : IFighterView, IHudFighterView, ITeamFighterView, IAwayFighterView
    {
        public string Name, Id = "";
        public bool Me, AliveNow = true, KnockedNow, AwayNow, HealingNow;
        public float HpNow = 200f, KnockHpNow = 100f, HealLeftNow, Yaw;
        public int TeamNow = -1;
        public Vector3 At, Speed;
        public IFighterView RevivingNow;

        public string DisplayName => Name;
        public bool IsPlayer => Me;
        public bool Alive => AliveNow;
        public float Hp => HpNow;
        public int Team => TeamNow;
        public string PlayerId => Id;
        public Vector3 Position => At;
        public float DrawnYawGodot => Yaw;
        public float HpMax => 200f;
        public bool Healing => HealingNow;
        public float HealLeft => HealLeftNow;
        public Vector3 HeadPosition => At + Vector3.up * 1.62f;
        public Vector3 ChestPosition => At + Vector3.up * 1.28f;
        public float AimYawGodot => Yaw;
        public Vector3 Velocity => Speed;
        public bool Knocked => KnockedNow;
        public float KnockHp => KnockHpNow;
        public IFighterView Reviving => RevivingNow;
        public bool Away => AwayNow;
    }

    /// One HUD of the fight and what it reads.
    sealed class FightSide : IDisposable
    {
        public readonly HUD Hud;
        public readonly FightPlayer Player = new FightPlayer();
        public readonly FightFighter Me, Mate, Enemy;
        public readonly List<FightFighter> All = new List<FightFighter>();
        public readonly FakeArena Arena;
        /// The same in DUO / SQUAD, null in a 1 vs 1.
        public readonly FakeTeamArena Team;
        public readonly GameState Game = new GameState(new NoFiles(), null, null, null);
        public readonly FakeVoice Voice;
        public readonly FakeNetLink Link;
        public readonly ScriptedTouchSource Fingers = new ScriptedTouchSource();
        public readonly Camera Camera;
        readonly RenderTexture glass;

        public FightSide(IUiFonts fonts, bool squad)
        {
            Arena = squad ? new FakeTeamArena { TeamSizeNow = 4 } : new FakeArena();
            Team = Arena as FakeTeamArena;
            Me = Add("Asha", squad ? 0 : -1, "me");
            Me.Me = true;
            Mate = squad ? Add("Ravi", 0, "m2") : null;
            if (squad)
            {
                Add("A Very Long Name Of A Mate", 0, "m3");
                Add("BOT KITE", 0, "");
            }
            Enemy = Add("Rex", squad ? 1 : -1, "e1");
            for (int i = 0; squad && i < 3; i++)
                Add("BOT " + "ABC"[i], 1, "");
            for (int i = 0; i < All.Count; i++)
            {
                All[i].At = new Vector3(All[i].TeamNow == Me.TeamNow && All[i] != Me ? 3f * i - 6f : 4f * i - 14f, 0f, All[i] == Me ? 0f : 9f + 2f * i);
                Arena.FightersNow.Add(All[i]);
                (All[i].TeamNow == 0 ? Team?.Blue : Team?.Orange)?.Add(All[i]);
                if (Team != null)
                    Team.VoiceIds[All[i]] = All[i].Id;
            }
            if (Team != null)
                Team.Leader = Mate;
            else
                Arena.BotNow = Enemy;
            Arena.Watched = f => f is FightFighter x ? x.Id : "";
            Arena.OnlineNow = true;
            Arena.PhaseNow = 0;
            Arena.ZoneRadiusNow = 300f;
            Arena.ObstaclesNow = new[] { new Rect(-10f, -4f, 6f, 3f), new Rect(8f, 12f, 3f, 9f) };

            Voice = new FakeVoice(Game);
            Link = new FakeNetLink { VoiceNow = Voice, Multi = squad, Mates = squad ? 2 : 0, OpponentNow = new GDict { ["id"] = "e1", ["name"] = "Rex" } };
            foreach (FightFighter f in All)
                if (f.Id != "")
                    Link.Roster.Add(new GDict { ["id"] = f.Id, ["name"] = f.Name, ["team"] = (long)Math.Max(f.TeamNow, 0) });
            Link.MateIds.Add("m2");
            Link.MateIds.Add("m3");

            var eye = new GameObject("The fight's camera");
            Camera = eye.AddComponent<Camera>();
            glass = new RenderTexture(1280, 720, 0);
            Camera.targetTexture = glass;
            Player.FighterNow = Me;
            Player.CameraNow = Camera;
            Player.HoldFireNow = true;

            Hud = HUD.Create(null, Fingers, true, fonts);
            Hud.Game = Game;
            Hud.NetLink = Link;
            Hud.ReloadLayout();
            Hud.Bind(Player, Arena);
            Hud.enabled = false;                     // (its frames are the script's: HudFight.Next)
        }

        FightFighter Add(string name, int team, string id)
        {
            var f = new FightFighter { Name = name, TeamNow = team, Id = id };
            All.Add(f);
            return f;
        }

        public void Dispose()
        {
            Object.DestroyImmediate(Hud.gameObject);
            Camera.targetTexture = null;
            Object.DestroyImmediate(Camera.gameObject);
            Object.DestroyImmediate(glass);
            if (Arena.MinimapNow != null)
                Object.DestroyImmediate(Arena.MinimapNow);
        }
    }

    sealed class HudFight : IDisposable
    {
        public const int A_SECOND = 30, SECONDS = 60, PICTURES = A_SECOND * SECONDS;

        sealed class FightClock : IClock
        {
            public long Us;
            public long TicksMs => Us / 1000;
            public long TicksUs => Us;
            public double UnixTime => 1.7e9 + Us / 1e6;
            public long UnixMs => (long)(UnixTime * 1000.0);
        }

        readonly FightClock clock = new FightClock { Us = 5000000 };
        readonly Func<long> physicsFrames = HUD.PhysicsFrames;
        /// Where a place on the canvas is under a finger.
        public readonly CanvasSpace Space = CanvasSpace.OfScreen(Screen.width, Screen.height);
        /// The picture that is made now, 0 to PICTURES - 1, and its time in the fight (s).
        public int Picture { get; private set; } = -1;
        public double T { get; private set; }
        public readonly FightSide[] Sides;

        /// `sides` HUDs drawn with `fonts` (registered as the app's too: the panels' labels and buttons ask there).
        public HudFight(IUiFonts fonts, bool squad, int sides)
        {
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            HudLayout.Inset = GVec2.ZERO;
            CalmMotion.Forced = false;
            HUD.PhysicsFrames = () => Picture;
            Sides = new FightSide[sides];
            for (int i = 0; i < sides; i++)
                Sides[i] = new FightSide(fonts, squad);
        }

        public void Dispose()
        {
            foreach (FightSide s in Sides)
                s?.Dispose();
            HUD.PhysicsFrames = physicsFrames;
            CalmMotion.Forced = null;
            HudLayout.Inset = GVec2.ZERO;
            Services.Reset();
        }

        /// Plays the fight; `made` after each picture's frame of the HUDs.
        public void Play(Action made)
        {
            while (Next())
                made();
        }

        /// The next picture's frame of the HUDs; false when the fight is over.
        public bool Next()
        {
            if (Picture + 1 >= PICTURES)
                return false;
            Picture++;
            T = Picture / (double)A_SECOND;
            clock.Us = 5000000 + Picture * 1000000L / A_SECOND;
            foreach (FightSide s in Sides)
            {
                Script(s);
                s.Hud.PollTouches(Space);
                s.Hud.Process(1f / A_SECOND);
            }
            return true;
        }

        /// This picture is the one of second `at`.
        bool At(double at) => Picture == (int)Math.Round(at * A_SECOND);

        bool In(double from, double to) => T >= from - 1e-9 && T < to - 1e-9;

        /// How much of the time from `from` to `to` is over, 0 to 1.
        float Part(double from, double to) => (float)GMath.Clampf((T - from) / (to - from), 0.0, 1.0);

        // ------------------------------------------------------------------------------------------- the fingers

        static Vector2 CenterOf(FightSide s, string id)
        {
            GVec2 c = HudLayout.Center((GDict)s.Hud.Layout[id], new GVec2(s.Hud.Size.x, s.Hud.Size.y));
            return new Vector2(c.x, c.y);
        }

        /// Finger `id` goes down on `at` (canvas units) at `from`, stays (moved by `move` of the time held) and lifts at `to`.
        void Hold(FightSide s, int id, Vector2 at, double from, double to, Func<double, Vector2> move = null)
        {
            if (At(from))
                s.Fingers.Down(id, Space.ToScreen(at));
            else if (At(to))
                s.Fingers.Up(id);
            else if (move != null && In(from, to))
                s.Fingers.Move(id, Space.ToScreen(at + move(T - from)));
        }

        void Tap(FightSide s, Vector2 at, double when) => Hold(s, 9, at, when, when + 2.0 / A_SECOND);

        // --------------------------------------------------------------------------------------------- the script

        static readonly string[] Tapped =
        {
            "jump", "crouch", "crouch", "prone", "prone", "sprint", "sprint", "medkit", "wall", "grenade", "reload", "swap", "scope",
            "fire_l", "freelook", "settings",
        };

        void Script(FightSide s)
        {
            HUD h = s.Hud;
            FightPlayer p = s.Player;
            FakeArena a = s.Arena;
            bool squad = s.Team != null;

            // ---- the camera and the bodies stand still but for a walk (30 to 40 s)
            float walk = Part(30, 40);
            s.Me.At = new Vector3(6f * Mathf.Sin(walk * 6.283f), 0f, 5f * walk);
            s.Me.Yaw = 0.8f * Mathf.Sin(walk * 6.283f) + (In(28, 29) ? 0.4f * Part(28, 29) : 0f);
            s.Enemy.At = new Vector3(2f + 3f * Mathf.Sin(walk * 9f), 0f, 14f);
            s.Enemy.Yaw = 3f + walk;
            s.Enemy.Speed = In(30, 40) ? new Vector3(3f, 0f, 1f) : Vector3.zero;
            if (squad)
                s.Mate.At = new Vector3(-2f - 4f * walk, 0f, 8f);
            s.Camera.transform.SetPositionAndRotation(s.Me.At + new Vector3(0.4f, 1.7f, -2.6f),
                Quaternion.Euler(4f, -s.Me.Yaw * Mathf.Rad2Deg, 0f));

            // ---- 0 to 5: the prep, the weapon pick, PREPARE
            if (T < 5.0)
                a.PrepLeftNow = (float)(5.0 - T);
            if (At(0.3))
                h.OpenWeaponPick(HudKit.PICKABLE, "ar", 3f, id => p.Kit[0] = id, new Dictionary<string, int> { ["sg"] = 1 });
            if (In(0.9, 1.5))
                Tap(s, h.Panels.CardRect(h.Panels.CardOf("smg")).center, 1.0);
            if (In(1.4, 2.0))
                Tap(s, h.Panels.CardRect(h.Panels.CardOf("sniper")).center, 1.5);
            p.Picking = T < 2.5;
            if (At(2.5))
                h.CloseWeaponPick();
            if (At(3.0))
                a.PickNoteNow = "THE HOST PICKED FALCON SR";
            if (At(3.5))
                a.MinimapNow = Floor();                       // (the arena's render comes some pictures late)
            if (At(5.0))
            {
                a.PhaseNow = 1;
                a.PickNoteNow = "";
                a.StageLeftNow = 120f;
                p.HoldFireNow = false;
                h.ShowRoundBanner(1, "CARGO CAGE", "FIRST TO 5");
                h.TipsTime = 1.5f;
            }
            if (In(5, 53) && Picture % A_SECOND == 0)
                a.StageLeftNow -= 1f;

            // ---- 7 to 9: every button for a moment, one after the other; 9 to 10: the other weapons
            for (int i = 0; i < Tapped.Length; i++)
            {
                double when = 7 + 4.0 * i / A_SECOND;
                if (In(when, when + 3.0 / A_SECOND))
                    Tap(s, CenterOf(s, Tapped[i]), when);
            }
            if (At(9.0))
                p.CurrentNow = 1;
            if (At(9.3))
                p.CurrentNow = 2;
            if (At(9.6))
                p.CurrentNow = 0;

            // ---- 10 to 14: FIRE held, the finger pulls it along; the rounds go, one in three hits
            Hold(s, 1, CenterOf(s, "fire_r"), 10, 14, t => new Vector2(14f * (float)Math.Sin(t * 2.0), -6f * (float)t));
            p.FiringNow = In(10, 14);
            p.SpreadNow = In(10, 15) ? 0.4f + 3f * Part(10, 12) * (1f - Part(14, 15)) : 0.4f;
            if (In(10, 14) && Picture % 4 == 0)
            {
                p.AmmoNow--;
                p.LastShot = clock.TicksMs / 1000.0;
                if (Picture % 12 == 0)
                    p.Hit(s.Enemy, 17f + Picture % 5, Picture % 24 == 0, s.Enemy.At + new Vector3(0.1f, 1.3f, 0f), false);
            }
            p.OnTargetNow = In(11, 12.5);

            // ---- 14.5 to 16.5: the reload
            p.ReloadingNow = In(14.5, 16.5);
            p.ReloadNow = p.ReloadingNow ? Part(14.5, 16.5) : 0f;
            if (At(16.5))
            {
                p.ReserveNow -= 30 - p.AmmoNow;
                p.AmmoNow = 30;
            }

            // ---- 17 to 18.5: hits taken, a shot from behind, the zone; 19 to 21.5: the medkit
            if (At(17.0) || At(17.4))
            {
                p.HpNow -= 62f;
                p.Hurt(62f, s.Enemy.At, At(17.4), s.Enemy);
            }
            if (At(17.8))
                h.ShotHeard(s.All[s.All.Count - 1]);
            if (At(18.2))
            {
                p.HpNow -= 20f;
                p.Hurt(20f, Vector3.zero, false, null);
            }
            p.HealingNow = s.Me.HealingNow = In(19, 21.5);
            p.HealNow = p.HealingNow ? Part(19, 21.5) : 0f;
            s.Me.HealLeftNow = p.HealingNow ? 2.5f * (1f - p.HealNow) : 0f;
            if (In(20, 21.5) && Picture % 3 == 0)
                p.HpNow = Math.Min(p.HpNow + 5f, 200f);
            if (At(21.5))
                p.MedkitsNow--;
            if (!In(43, 47))
                s.Me.HpNow = p.HpNow;

            // ---- 22 to 24: a frag, then a wall in hand
            p.ReadyItemNow = In(22, 23) ? "grenade" : In(23, 24) ? "wall" : "";
            if (In(22, 23))
                p.Arc = ArcOf(s.Me.At, Part(22, 23));
            if (At(23.0))
                p.GrenadesNow--;
            if (At(24.0))
                p.ShieldsNow--;

            // ---- 24 to 27: the red dot, the sniper's scope; 28 to 29: free look; the stances
            p.AdsNow = In(24, 27);
            p.ScopedNow = In(25.5, 27);
            p.ScopeNow = In(25, 27.5) ? "sniper" : "reddot";
            if (At(25.0))
                p.Kit[0] = "sniper";
            if (At(27.5))
                p.Kit[0] = "ar";
            if (At(24.0) || At(28.0))
                s.Game.Settings["left_fire"] = At(24.0) ? 1L : 0L;        // (only while aiming, then always)
            p.FreeLookingNow = In(28, 29);
            if (At(29.0) || At(29.4))
                p.StanceNow = At(29.0) ? 1 : 0;

            // ---- 30 to 40: the stick held and led round, past its ring; steps and shots nearby; two kills
            Hold(s, 0, CenterOf(s, "joystick"), 30, 40, t => new Vector2(110f * (float)Math.Sin(t * 1.3), -150f * (float)Math.Cos(t * 0.6)));
            p.SprintingNow = In(33, 36);
            if (In(30, 40) && Picture % 11 == 0)
                h.Footstep(s.Enemy);
            p.Blind = In(34, 37);
            if (At(34.5) || At(35.5))
                h.ShotHeard(s.Enemy);
            if (At(36.0) || At(37.0))
            {
                FightFighter gone = At(36.0) || !squad ? s.Enemy : s.All[s.All.Count - 1];
                p.Hit(gone, 40f, At(36.0), gone.ChestPosition, true);
                h.KillBanner(gone.Name, At(36.0));
                if (squad)
                    h.AddTeamFeed("Asha", true, gone.Name, false, "M4A1", "weapon_ar", At(36.0), true);
                else
                    h.AddKillFeed("Asha", gone.Name, "M4A1", "weapon_ar", At(36.0), true);
                gone.AliveNow = false;
                gone.HpNow = 0f;
            }
            if (At(38.6))
                h.OutBanner("BOT B", "zone");
            if (At(39.4))
                h.KnockBanner("BOT C");
            if (At(39.0))
                h.NoRoom("wall");

            // ---- 40 to 43: the zone shrinks, the player stands outside
            a.ZoneStateNow = In(40, 43) ? "shrinking" : T < 43.0 ? "stationary" : "closed";
            a.ZoneRadiusNow = T < 5.0 ? 300f : 34f - 20f * Part(40, 43);
            a.ZoneNextNow = Math.Max((float)Math.Ceiling(40.0 - T), 0f);
            a.ZoneWarningNow = In(38, 40) ? "ZONE SHRINKS SOON" : "";
            a.InZoneNow = !In(42, 43);

            // ---- the voice, the chat, the markers, the ping, all through the match
            Online(s);
            if (squad)
                Squad(s);
            else
                Alone(s);

            // ---- 53 to 57: the round is over: the break
            if (At(53.0))
            {
                a.PhaseNow = 3;
                a.ScorePlayerNow = 1;
                h.ShowBreak("ROUND WON", 1, 0, 1, 2, "THE YARD", "ROUND 2");
                h.ShowCenter("ROUND WON", 1.2f, null, 64, "well played");
            }

            // ---- 57 to 60: the last one: hidden for half a second, VICTORY
            if (At(57.0))
            {
                a.PhaseNow = 2;
                h.MatchOver = true;
                h.ShowResult("VICTORY", "5 - 0", 0.4f);
            }
            if (At(57.6))
                h.Visible = false;
            if (At(57.8))
                a.ScorePlayerNow = 5;
            if (At(58.1))
                h.Visible = true;

            // ---- settings, the layout and the scoreboard on the way
            if (At(12.0) || At(13.0))
                s.Game.Settings["show_fps"] = At(12.0);
            if (At(31.0) || At(35.0))
                s.Game.Settings["minimap_turns"] = At(35.0);
            if (At(44.5))
            {
                var fire = (GDict)h.Layout["fire_r"];
                fire["o"] = 0.4;
                ((GDict)h.Layout["jump"])["o"] = 0.3;
            }
            if (In(45, 46.5))
            {
                Tap(s, h.ScoreRect().center, 45.0);
                Tap(s, h.ScoreRect().center, 46.2);
            }
            if (At(45.6))
                a.Rows.Add(new GDict { ["name"] = "Asha", ["me"] = true, ["alive"] = true, ["hp"] = 170L, ["kills"] = 2L, ["damage"] = 260L,
                    ["headshots"] = 1L, ["accuracy"] = 33L, ["rounds"] = 1L });
        }

        void Online(FightSide s)
        {
            HudNet net = s.Hud.Net;
            s.Link.Ping = T < 20.0 ? 42 : T < 21.0 ? 187 : T < 22.0 ? 388 : 61;
            s.Link.Tag = T < 26.5 ? "DIRECT" : "RELAY";
            s.Link.RejoiningNow = In(47.5, 48.5);
            s.Enemy.AwayNow = In(41.5, 42.5);
            string speaker = s.Team != null ? "m2" : "e1";
            if (At(6.2) || At(31.5))
                s.Voice.Talking.Add(speaker);
            if (At(6.8) || At(33.5))
                s.Voice.Talking.Remove(speaker);
            if (At(32.0))
                s.Voice.Talking.Add(HudNetRules.ME);
            if (At(33.0))
                s.Voice.Talking.Remove(HudNetRules.ME);
            if (At(16.7))
                s.Link.Say("behind the red container", speaker);
            if (At(18.8))
                s.Link.Say("a longer line that does not go into one row of the feed and is cut into two", speaker, s.Team != null);
            if (At(23.4))
                s.Link.Stick(2, speaker);
            if (At(26.2))
                net.OpenVoicePopup();
            if (At(26.5))
                s.Voice.Talking.Add(speaker);
            if (At(26.8))
                s.Voice.Talking.Remove(speaker);
            if (At(27.2))
                net.CloseVoicePopup();
            if (At(27.3))
                s.Voice.Note("MICROPHONE OFF");
            if (At(43.2))
                net.OpenBubble();
            if (At(43.6))
                net.CloseBubble();
            if (s.Team != null && At(13.5))
                s.Link.Markers.Add(new KeyValuePair<string, Vector3>("m2", new Vector3(5f, 0f, 20f)));
            if (At(32.5))
                s.Link.Markers.Clear();
        }

        /// DUO / SQUAD: a teammate knocked and helped up (40 to 43), the player knocked and helped up (43 to 47), out and watching
        /// (49 to 53).
        void Squad(FightSide s)
        {
            FakeTeamArena team = s.Team;
            s.Mate.KnockedNow = In(37.5, 43);
            s.Mate.KnockHpNow = 100f - 55f * Part(37.5, 43);
            s.Mate.HpNow = T < 25.0 ? 200f : T < 37.5 ? 90f : 200f;
            team.Candidate = In(40.5, 43) ? s.Mate : null;
            s.Me.RevivingNow = In(41, 43) ? s.Mate : null;
            if (In(41, 43))
                team.ReviveNow[s.Mate] = Part(41, 43);
            else
                team.ReviveNow.Remove(s.Mate);
            if (In(40.8, 41))
                Tap(s, s.Hud.Team.ReviveCenter(), 40.8);

            s.Me.KnockedNow = In(43, 47);
            s.Me.KnockHpNow = 100f - 60f * Part(43, 47);
            s.All[2].RevivingNow = In(45, 47) ? s.Me : null;
            if (In(45, 47))
                team.ReviveNow[s.Me] = Part(45, 47);
            else
                team.ReviveNow.Remove(s.Me);
            if (At(35.2))
                team.StatusNow[s.All[3]] = "left";
            if (At(43.0) || At(47.0))
                s.Player.HpNow = 80f;

            if (At(49.0))
            {
                s.Player.AliveNow = s.Me.AliveNow = false;
                s.Player.HpNow = s.Me.HpNow = 0f;
            }
            team.SpectatedNow = T < 49.0 ? null : T < 51.0 ? s.Mate : s.All[2];
            if (In(50.9, 51.1))
            {
                s.Hud.Team.SpectateRects(out _, out Rect next);
                Tap(s, next.center, 50.9);
            }
        }

        /// A 1 vs 1: out and watching the other player with the card and ADD FRIEND (49 to 53).
        void Alone(FightSide s)
        {
            if (At(37.5))
            {
                s.Enemy.AliveNow = true;
                s.Enemy.HpNow = 145f;
            }
            if (At(49.0))
            {
                s.Player.AliveNow = s.Me.AliveNow = false;
                s.Player.HpNow = s.Me.HpNow = 0f;
                s.Player.Watched = s.Enemy;
                s.Player.KitThen = new GDict { ["walls"] = 1L, ["frags"] = 0L, ["medkits"] = 2L };
                s.Arena.EliminatedByNow = new GDict { ["cause"] = "gun", ["name"] = "Rex", ["gun"] = "MP40", ["gun_id"] = "smg", ["damage"] = 180L };
            }
            if (At(50.0))
                s.Arena.PhaseNow = 2;
            if (At(51.0))
                s.Enemy.HpNow = 90f;
            if (In(51.4, 51.6))
                Tap(s, s.Hud.SpectateFriendRect.center, 51.4);
        }

        /// The arena's floor from above: a picture of its own for each HUD, as the arena makes one for its match.
        static Texture2D Floor()
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = "The fight's floor" };
            var px = new Color32[64 * 64];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32((byte)(i % 251), (byte)(i / 64 * 4), 90, 255);
            t.SetPixels32(px);
            t.Apply(true, false);
            return t;
        }

        static Vector3[] ArcOf(Vector3 from, float turn)
        {
            var arc = new Vector3[14];
            for (int i = 0; i < arc.Length; i++)
            {
                float k = i / (float)(arc.Length - 1);
                arc[i] = from + new Vector3(turn * 3f * k, 1.6f + 3f * k - 4.6f * k * k, 12f * k);
            }
            return arc;
        }
    }
}
