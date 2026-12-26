// duelnet lane, tests only (EditMode): arena.gd's session code (Arena.Net.cs) and hud_net.gd's session part
// (SessionHudLink) on main (50e2852) over a LoopbackLink: the checks of what the other phone sends, the results' calls
// (IMatchRematch: ask_rematch, hosted, session_up) and the match HUD's link (match_ping, link_tag, chat, stickers).
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Game.Tests
{
    public class DuelSessionTests : DuelFixture
    {
        /// <summary>
        /// What the other phone sends is checked before it counts: data of the wrong size or kind (a number that is
        /// none, a text where a flag goes, a round that is not this one, a point outside the hall) changes nothing and
        /// never throws, where Godot's script would stop at a script error with nothing done.
        /// </summary>
        [Test]
        public void MalformedEventsChangeNothing()
        {
            Arena h = Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(1.0);
            string gun = g.PickedWeapon;
            var junk = new List<KeyValuePair<string, List<object>>>
            {
                Ev("pick", "nope", 1L), Ev("pick", "ar", null),
                Ev("shot", 0.0, 1.0, 0.0, null, 0.0, 1.0), Ev("shot", 1e9, 1.0, 0.0, 0.0, 0.0, 1.0), Ev("shot", 1.0),
                Ev("hit", null, "head", 0.0, 1.0, 0.0), Ev("hit", new List<object> { 50.0 }, "head", 0.0, 1.0, 0.0),
                Ev("hit", 50.0, "neck", 0.0, 1.0, 0.0), Ev("hit", -50.0, "body", 0.0, 1.0, 0.0), Ev("hit", 50.0),
                Ev("died", true, "gun", null), Ev("died", true, "gun", 99L), Ev("died", "x", "gun"),
                Ev("grenade", 0.0, 1.0, 0.0, null, 0.0, 0.0), Ev("wall", 0.0, 0.0, 0.0, "x"), Ev("wall", 0.0, 0.0, 0.0, null),
                Ev("rend", 1L, "x", null, new GDict(), true, false, 0L), Ev("rend", 1L, 1L, 5L, 0L, "yes", false, 1L),
                Ev("rend", 2L, 1L, 5L, 0L, false, false, 1L), Ev("rend", 1L),
                Ev("fin", 1L, "x"), Ev("fin", 1L, -5.0, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L),
                Ev("rm", 1L, 2L), Ev("round", 2L, null, 0L), Ev("back", 1L),
                Ev("sync", 1L), Ev("sync", 1L, 1L, 2.0, 0L, 0L, 50.0, "true", 0.0, 0.0, 0.0, "ar", ""),
                Ev("sync", 99L, 1L, 2.0, 0L, 0L, 50.0, true, 0.0, 0.0, 0.0, "ar", ""),
                Ev("zzz", 1L),
            };
            foreach (KeyValuePair<string, List<object>> e in junk)
                link.Host.SendEvent(e.Key, e.Value);
            link.Host.SendState(new float[3]);
            var nan = new float[RemoteFighter.STATE_SIZE];
            for (int i = 0; i < nan.Length; i++)
                nan[i] = float.NaN;
            link.Host.SendState(nan);
            Run(0.5);
            Assert.That(guest.Player.HpValue, Is.EqualTo(200.0), "no hit landed, none healed");
            Assert.That(guest.Player.Alive && guest.Remote.Alive, Is.True);
            Assert.That(g.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(g.RoundIndex, Is.EqualTo(1));
            Assert.That(HostFirst(guest), Is.EqualTo("0:0"));
            Assert.That(g.PickedWeapon, Is.EqualTo(gun));
            Assert.That(g.TheirFinal, Is.Null);
            Assert.That(g.RematchWanted, Is.False);
            Assert.That(link.Guest.Rejoining(), Is.False);
            Assert.That(h.Phase, Is.EqualTo(ArenaPhase.Fight));
        }

        /// <summary>
        /// The round's gun is picked on one phone: neither waits out the rest of the pick's time (the Godot game does), and
        /// both fights start together, however long the news took.
        /// </summary>
        [Test]
        public void OnceTheGunIsPickedBothPhonesGoOnTogether()
        {
            link.DelayMs = 60;
            Arena h = Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => h.PrepLeft < Arena.PREP_TIME - 2.0 && g.PrepLeft < Arena.PREP_TIME - 2.0, 10.0), "round 1's prep never ran");
            Assert.That(h.Phase == ArenaPhase.Prep && g.Phase == ArenaPhase.Prep && h.PickedWeapon == "" && g.PickedWeapon == "", Is.True);
            h.OnWeaponPicked("sg");
            Assert.That(h.PrepLeft, Is.EqualTo(RoundRules.PICK_SEEN_S + Arena.PREP_SHORT));
            Run(0.5);
            Assert.That(g.PickedWeapon, Is.EqualTo("sg"));
            Assert.That(g.PrepLeft, Is.EqualTo(h.PrepLeft).Within(0.12));
            Assert.That(RunUntil(() => BothFighting(1), 6.0), "no fight after the short prep");
        }

        /// <summary>
        /// arena.gd ahead_trip(): half the round trip to the other phone (at most 1 s), at least 0.3 s before it is measured:
        /// what the opponent's body is carried on by for where its phone has it now (remote_fighter.gd _trip_ms).
        /// </summary>
        [Test]
        public void TheOpponentIsCarriedOnByTheSessionsTrip()
        {
            link.DelayMs = 60;
            Arena h = Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(link.Host.PeerRtt, Is.EqualTo(120), "the loopback's measured round trip");
            Assert.That(h.AheadTrip(), Is.EqualTo(0.06).Within(1e-12));
            Assert.That(g.AheadTrip(), Is.EqualTo(0.06).Within(1e-12));
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(0.5);
            Assert.That(guest.Remote.TripMs, Is.LessThan(0.0), "asked of the arena each tick");
            Assert.That(guest.Remote.AheadMotion(out NetAhead ahead), Is.True);
            // its newest state's age by its own clock (at most a state's interval and a frame here), the trip and the margin
            double least = 0.06 + NetSmoother.AHEAD_MARGIN_MS / 1000.0;
            Assert.That(ahead.Age, Is.InRange(least - 0.001, least + 0.05 + 2.0 * Dt + 0.001));
            Assert.That(ahead.Pos.DistanceTo(host.Player.Motion.Position), Is.LessThan(1e-4f), "where its phone has it");
        }

        /// <summary>
        /// Two players running at each other over the link's trip stop where they touch, on both phones: never through each
        /// other, neither deeper than ShowMax into the other (really, or as drawn on either phone), and they end up within
        /// MeetMax of touching (they walked through each other: the opponent had no body). The limits are the Godot game's
        /// own for its two phones (tests/collide_check.gd _head_on: SHOW_MAX, MEET_MAX).
        /// </summary>
        [Test]
        public void TwoPlayersRunningAtEachOtherNeverMeetInOnePlace()
        {
            const float ShowMax = 0.12f, MeetMax = 0.15f;
            link.DelayMs = 20;
            Load(host, 2);
            Load(guest, 2);
            TickPlayers = true;
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            float reach = (float)(2.0 * FighterMotion.StanceRadius(Stance.Stand));
            // both on the lane between the spawns, 6 m apart, facing each other
            GVec3 mid = (host.Player.Motion.Position + guest.Player.Motion.Position) * 0.5f;
            GVec3 way = (guest.Player.Motion.Position - host.Player.Motion.Position).Normalized();
            Assert.That(way.y, Is.EqualTo(0f).Within(0.01f));
            host.Player.NetPlace(GodotSpace.ToUnity(mid - way * 3f));
            guest.Player.NetPlace(GodotSpace.ToUnity(mid + way * 3f));
            host.Player.AimYaw = System.Math.Atan2(-way.x, -way.z);
            guest.Player.AimYaw = System.Math.Atan2(way.x, way.z);
            Run(0.5);
            // (as the Godot game's check has them: one straight on, the other to where it sees the first)
            host.Player.MoveDir = guest.Player.MoveDir = new Vector2(0f, 1f);
            float nearest = float.PositiveInfinity, drawn = float.PositiveInfinity, apart = 0f;
            for (int t = 0; t < 240; t++)
            {
                GVec3 to = guest.Remote.Motion.Position - guest.Player.Motion.Position;
                guest.Player.AimYaw = System.Math.Atan2(-to.x, -to.z);
                Step();
                GVec3 h = host.Player.Motion.Position, g = guest.Player.Motion.Position;
                apart = Flat(h, g);
                nearest = Mathf.Min(nearest, apart);
                Assert.That((g - h).Dot(way), Is.GreaterThan(0f), "tick " + t + ": through each other");
                foreach (Phone p in new[] { host, guest })
                    drawn = Mathf.Min(drawn, Flat(p.Player.Motion.Position, p.Remote.Motion.Position));
            }
            TestContext.WriteLine("nearest " + nearest + " m, drawn " + drawn + " m, at the end " + apart + " m; touching is " + reach);
            Assert.That(nearest, Is.GreaterThanOrEqualTo(reach - ShowMax), "the two players in one place");
            Assert.That(drawn, Is.GreaterThanOrEqualTo(reach - ShowMax), "the opponent drawn inside a phone's player");
            Assert.That(apart, Is.LessThanOrEqualTo(reach + MeetMax), "they came up to each other");
        }

        static float Flat(GVec3 a, GVec3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>
        /// _max_remote_hit: a reported hit counts for no more than one bullet (pellet), punch or frag of what that phone
        /// may hold can do in that zone (the round's gun, the fists, the sidearm at most), with a little headroom.
        /// </summary>
        [Test]
        public void AHitCountsForNoMoreThanOneBulletOfTheRoundsArms()
        {
            Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Run(1.0);
            double most = DuelNet.MaxRemoteHit(new List<WeaponDef>
            {
                Weapons.Def(g.RoundGun()), Weapons.Def("fists"), Weapons.Def(Weapons.SIDEARM),
            }, "head");
            Vector3 at = g.transform.InverseTransformPoint(guest.Remote.transform.position);
            GVec3 from = GodotSpace.ToGodot(at);
            link.Host.SendEvent("hit", new List<object> { 9999.0, "head", (double)from.x, (double)from.y, (double)from.z });
            Run(0.5);
            double lost = 200.0 - guest.Player.HpValue;
            Assert.That(lost, Is.GreaterThan(0.0), "the hit landed");
            Assert.That(lost, Is.LessThanOrEqualTo(most + 0.5), "one bullet's worth at most");
            Assert.That(guest.Player.Alive, Is.True);
        }

        /// <summary>
        /// The results' calls (IMatchRematch): REMATCH tells the other phone once ("rm" with whether this phone takes
        /// their challenges) while both are on their results; hosted() says which phone sends the fresh challenge;
        /// leave_session() ends it for both (the other's REMATCH then sends a fresh challenge instead).
        /// </summary>
        [Test]
        public void RematchIsAskedOnceWhileTheSessionIsUp()
        {
            Arena h = Load(host, 1);
            Arena g = Load(guest, 1);
            Assert.That(h.Rematch, Is.SameAs(h));
            Assert.That(g.Rematch, Is.SameAs(g));
            Assert.That(h.Hosted(), Is.True);
            Assert.That(g.Hosted(), Is.False);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Assert.That(g.AskRematch(true), Is.False, "not before the match is over");
            Run(1.0);
            ZoneDeath(guest);
            Assert.That(RunUntil(() => h.Phase == ArenaPhase.End && g.Phase == ArenaPhase.End, 20.0), "the match never ended");
            Assert.That(h.SessionUp() && g.SessionUp(), Is.True);
            int asked = 0;
            h.RematchAsked += () => asked++;
            Use(guest);
            Assert.That(g.AskRematch(false), Is.True);
            Assert.That(g.AskRematch(false), Is.True, "asked already: still up");
            Run(0.5);
            Assert.That(link.Guest.Sent.FindAll(k => k == "rm").Count, Is.EqualTo(1), "\"rm\" goes once");
            Assert.That(asked, Is.EqualTo(1));
            Assert.That(h.RematchWanted, Is.True);
            Assert.That(h.RematchTheyTake, Is.False, "their phone does not take this one's challenges");
            Use(host);
            h.LeaveSession();
            Assert.That(h.SessionUp(), Is.False);
            Assert.That(host.Game.Online, Is.False, "the next arena reads it from the next challenge");
            Run(0.5);
            Assert.That(g.SessionUp(), Is.False, "the other phone heard \"bye\"");
            Assert.That(link.Guest.LastEndReason, Is.EqualTo("left"));
            Use(guest);
            Assert.That(g.AskRematch(true), Is.False, "the session is gone: a fresh challenge instead");
            Assert.That(g.CalledOff, Is.False, "a match over keeps its result");
            Assert.That(guest.HudCalls("ShowCenter OPPONENT LEFT"), Is.Zero);
        }

        /// <summary>
        /// NOTIFICATION_APPLICATION_PAUSED in an online fight: the match runs on (the controls let go), no pause menu, no
        /// Time.timeScale 0; the other phone sees the player AWAY through the session, not through the arena.
        /// </summary>
        [Test]
        public void TheAppSentToTheBackgroundOpensNoPauseOnline()
        {
            Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            int from = guest.Hud.Calls.Count;
            Use(guest);
            g.AppPaused();
            Assert.That(guest.Screens.PauseOpen, Is.False);
            Assert.That(g.Paused, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(guest.HudCalls("ReleaseAll", from), Is.EqualTo(1), "the controls let go");
            double e0 = g.Elapsed;
            Run(1.0);
            Assert.That(g.Elapsed - e0, Is.EqualTo(1.0).Within(0.05), "the match runs on");
        }

        /// <summary>
        /// arena.gd _notification: a match called off (the session ended before its result: here the guest quit in the
        /// first prep) is not recorded as the app goes to the background or closes, neither on its OPPONENT LEFT band nor
        /// once on its way to the lobby: no result taken, nothing counted, no "recorded" for the session file.
        /// </summary>
        [Test]
        public void AMatchCalledOffIsNotRecordedAsTheAppGoes()
        {
            Arena h = Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => h.NetBegun && g.NetBegun, 10.0), "the match never began");
            Run(1.0);
            Use(guest);
            g.RecordLeft();                         // QUIT MATCH in the first prep, as the pause menu does it
            guest.Flow.GotoLobby();
            Assert.That(RunUntil(() => h.CalledOff, 10.0), "the host's match was not called off");
            Assert.That(host.Left, Is.False, "(its OPPONENT LEFT band is still up)");
            Assert.That(h.Phase, Is.EqualTo(ArenaPhase.End));
            Use(host);
            h.AppPaused();
            QuitApp(h);
            Assert.That(h.ResultShown, Is.False, "no result taken");
            Assert.That(link.Host.Notes, Has.No.Member("recorded"));
            Assert.That(host.History.Count, Is.Zero);
            Assert.That(host.Count("matches"), Is.Zero);
            Assert.That(RunUntil(() => host.Left, 5.0), "the host never went back to the lobby");
            Use(host);
            h.AppPaused();
            QuitApp(h);
            Assert.That(h.ResultShown, Is.False, "nor on its way to the lobby");
            Assert.That(link.Host.Notes, Has.No.Member("recorded"));
        }

        // NOTIFICATION_WM_CLOSE_REQUEST: the arena's OnApplicationQuit (a message only the engine sends).
        static void QuitApp(Arena a) =>
            typeof(Arena).GetMethod("OnApplicationQuit", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(a, null);

        /// <summary>
        /// hud_net.gd over the 1 vs 1 session: the match path's ping and the LAN's tag, the other player as opponent and
        /// no roster, chat lines, quick chat and stickers both ways, no TEAM lines and no map markers; out of the session
        /// everything says OFF and the ping is grey (-1).
        /// </summary>
        [Test]
        public void TheHudLinkReadsTheSession()
        {
            var mine = new SessionHudLink(link.Guest);
            var theirs = new SessionHudLink(link.Host);
            Assert.That(mine.InSession, Is.True);
            Assert.That(mine.MyId, Is.EqualTo(link.Guest.MyId));
            Assert.That(mine.Opponent["name"], Is.EqualTo("HOST"));
            Assert.That(mine.SessionMulti, Is.False);
            Assert.That(mine.SessionRoster.Count, Is.Zero);
            Assert.That(mine.VoiceMate(link.Host.MyId), Is.False);
            Assert.That(mine.VoiceMates(), Is.Zero);
            Assert.That(mine.TeamLineMates(), Is.EqualTo((0L, 0L)));
            Assert.That(mine.MatchPing(), Is.EqualTo(600L));
            Assert.That(mine.LinkTag(), Is.EqualTo("LOCAL"));
            Assert.That(mine.Rejoining(), Is.False);
            var heard = new List<string>();
            theirs.ChatFrom += (text, id, team) => heard.Add(text + "|" + (id == link.Guest.MyId ? "guest" : id) + "|" + team);
            theirs.StickerFrom += (id, fromId) => heard.Add(GStr.Format("sticker %d|", id) + (fromId == link.Guest.MyId ? "guest" : fromId));
            Assert.That(mine.SendChat("gg"), Is.EqualTo(""));
            Assert.That(mine.SendChat(""), Is.EqualTo("EMPTY"));
            Assert.That(mine.SendChat("push", true), Is.EqualTo("NO TEAM"));
            Assert.That(mine.SendQuick(3), Is.EqualTo(""));
            Assert.That(mine.SendQuick(3, true), Is.EqualTo("NO TEAM"));
            Assert.That(mine.SendSticker(7), Is.EqualTo(""));
            Assert.That(mine.SendMarker(Vector3.zero), Is.EqualTo("NO TEAM"));
            System.Func<double> held = FighterBase.Clock;
            FighterBase.Clock = () => 0.5;              // (the app's first second: the marker clock starts at -100000)
            var fresh = new SessionHudLink(link.Guest);
            Assert.That(fresh.SendMarker(Vector3.zero), Is.EqualTo("NO TEAM"), "never WAIT at the start");
            FighterBase.Clock = held;
            var markers = new List<KeyValuePair<string, Vector3>> { new KeyValuePair<string, Vector3>("x", Vector3.one) };
            mine.LiveMarkers(markers);
            Assert.That(markers, Is.Empty);
            Assert.That(heard, Is.Empty, "nothing arrives before its time");
            now += 0.4;
            link.Host.Pump();
            Assert.That(heard, Is.EqualTo(new[] { "gg|guest|False", "#3|guest|False", "sticker 7|guest" }));
            Assert.That(mine.FriendAsked(link.Host.MyId) || mine.RequestFriend(link.Host.MyId), Is.False);
            link.Guest.EndSession("left");
            Assert.That(mine.InSession, Is.False);
            Assert.That(mine.MatchPing(), Is.EqualTo(-1L), "grey: not measured");
            Assert.That(mine.SendChat("gg"), Is.EqualTo("OFF"));
            Assert.That(mine.SendSticker(7), Is.EqualTo("OFF"));
            Assert.That(mine.SendMarker(Vector3.zero), Is.EqualTo("OFF"));
        }

        static KeyValuePair<string, List<object>> Ev(string kind, params object[] data) =>
            new KeyValuePair<string, List<object>>(kind, new List<object>(data ?? new object[] { null }));
    }
}
