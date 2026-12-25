// The led first round (this game's own, Tools/ported_from/growth.txt): a new player's first PLAY teaches the hands what they need,
// alone in the hall with nobody waiting for him. Five steps, each of them ended by doing it: MOVE to a chalk mark, LOOK at the
// dummy, FIRE until it is down, put up a SHIELD WALL, then beat one easy bot, which is a win for everybody: a round lost is
// played again, and the bot begins it with less of its health. The clock and the flood stand still all the while. Nothing of it is
// counted: no match, no record, no level points. The HUD draws the steps (UI.Hud/HUD.Lesson.cs, through ILessonView), the scene's
// SKIP and its last page are UI/Screens/Help/LessonScene.cs's.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;

namespace WolfArena.Game
{
    public enum LessonStep { None, Move, Look, Fire, Wall, Fight, Won }

    /// A led round as the HUD draws it; the match's IArenaView is one when it can be such a round (LessonStep None: it is none).
    public interface ILessonView
    {
        LessonStep LessonStep { get; }
        /// Seconds since the step began, or since the player last came nearer to its end.
        double LessonWait { get; }
        /// The way to the dummy across the screen while the player looks for it: -1 to the left, 1 to the right.
        int LessonSide { get; }
        /// The player is down: the step comes again in a moment.
        bool LessonAgain { get; }
    }

    /// What the lobby does by itself after the led round: nothing, PLAY as its mode card stands (SKIP, when PLAY led here: the player
    /// asked for a match), PLAY for a player nobody named (PLAY A REAL PLAYER), or a first fight of four against four with bots on this
    /// phone (4 VS 4 WITH BOTS).
    public enum LessonAfter { Nothing, Play, RealPlayer, Squad }

    /// What the lobby asks of the Arena scene, and what the round leaves to the lobby (as BayStart: a scene knows no other one).
    public static class LessonStart
    {
        static bool asked;
        static LessonAfter after;

        /// The next match of the Arena scene is the led round.
        public static bool Asked => asked;

        /// PLAY led to it, not PLAY THE LESSON.
        public static bool ByPlay { get; private set; }

        public static void Ask(bool byPlay)
        {
            asked = true;
            ByPlay = byPlay;
        }

        /// Whether the scene that opens now plays it: once for each Ask.
        public static bool Take()
        {
            bool was = asked;
            asked = false;
            return was;
        }

        /// What the lobby that opens next does by itself.
        public static void Next(LessonAfter what) => after = what;

        public static LessonAfter TakeNext()
        {
            LessonAfter was = after;
            after = LessonAfter.Nothing;
            return was;
        }
    }

    public sealed partial class Arena : ILessonView
    {
        /// How far ahead the chalk mark lies (m, in the order tried), and how near to it is there.
        public static readonly IReadOnlyList<double> LESSON_MARK = Array.AsReadOnly(new[] { 6.0, 5.0, 7.0, 4.0 });
        public const double LESSON_NEAR = 1.1;
        static readonly double[] MarkSides = { 0.0, -8.0, 8.0, -16.0, 16.0, -25.0, 25.0, -40.0, 40.0 };
        /// Where the dummy stands from the player's view (degrees, positive to the left; metres), and how near to it is looking at it.
        static readonly double[] LookSides = { -38.0, 38.0, -46.0, 46.0, -30.0, 30.0, -56.0, 56.0, -70.0, 70.0, -90.0, 90.0, -120.0, 120.0, 180.0 };
        static readonly double[] LookDists = { 10.0, 8.0, 12.0, 14.0 };
        public const double LESSON_LOOK = 4.0 * Math.PI / 180.0;
        /// After the dummy went down, after the wall stands, and after the player went down (s).
        public const double LESSON_NEXT_S = 1.2, LESSON_AGAIN_S = 1.8;
        /// What each lost round leaves the bot of its health at the next one's start, and the least it begins with.
        public const double LESSON_EASIER = 0.6, LESSON_LEAST = 0.25;

        double lessonBest;              // how near the player has come to the step's end: metres, radians, the dummy's health
        double lessonPause;             // seconds until the next step, or this one again
        LessonStep lessonNext;
        int lessonShields, lessonLost;
        bool lessonEarly;               // the mark was laid before the navigation was ready
        string lessonBot = "";
        Vector3 lessonGoal;             // the arena's own space
        LessonMark lessonMark;

        /// This match is the led first round.
        public bool Lesson { get; private set; }

        public LessonStep LessonStep { get; private set; }

        public double LessonWait { get; private set; }

        public int LessonSide => LookOff() > 0.0 ? -1 : 1;

        public bool LessonAgain => lessonPause > 0.0 && lessonNext == LessonStep;

        /// Android back in the led round (LessonScene: as its SKIP; an open pause page takes it first).
        public Action LessonBack { get; set; }

        /// Where the step leads: the mark, or the dummy's feet (the world's space).
        public Vector3 LessonGoal => transform.TransformPoint(lessonGoal);

        // _start_prep of the led round: no gun page and no countdown, the hands may move at once.
        bool LessonStarts()
        {
            if (!Lesson)
                return false;
            EliminatedBy = new GDict();
            downCause.Clear();
            ResetZone();
            ZoneWall.Visible = false;
            SetBarriers(false);
            ApplyPick(Weapons.DEFAULT_PICK);
            PickNote = "";
            lessonBot = Bot.DisplayName;
            Bot.DisplayName = DUMMY_NAME;
            Bot.HoldFire = true;
            Bot.Frozen = true;
            Player.HoldFire = false;
            Player.Frozen = false;
            TimeLeft = RoundTime();
            Phase = ArenaPhase.Fight;
            lessonMark = new LessonMark(transform);
            LessonBegins(LessonStep.Move);
            return true;
        }

        void LessonBegins(LessonStep step)
        {
            LessonStep = step;
            LessonWait = 0.0;
            lessonPause = 0.0;
            lessonNext = LessonStep.None;
            switch (step)
            {
                case LessonStep.Move:
                    LayMark();
                    break;
                case LessonStep.Look:
                    StandDummy();
                    lessonBest = Math.Abs(LookOff());
                    break;
                case LessonStep.Fire:
                    lessonBest = Bot.Hp;
                    break;
                case LessonStep.Wall:
                    if (Player.Shields < 1)
                        Player.SetShields(1);
                    lessonShields = Player.Shields;
                    break;
                case LessonStep.Fight:
                    LessonFight();
                    break;
            }
            lessonMark.Show(step == LessonStep.Move, step == LessonStep.Look || step == LessonStep.Fire, lessonGoal);
            Mark(GStr.Format("lesson step %d", (long)step));
        }

        // the chalk mark ahead of the spawn, on its floor and in plain sight
        void LayMark()
        {
            GVec3 from = GodotSpace.ToGodot(Player.transform.localPosition);
            lessonGoal = ClearSpot(from, (float)Player.AimYaw, MarkSides, LESSON_MARK, out Vector3 spot) ? spot
                : GodotSpace.ToUnity(ClosestNavPoint(ZoneCenterGodot));
            lessonEarly = !NavReady;
            lessonBest = LessonFar();
        }

        // the dummy whole again, a little to one side of where the player looks
        void StandDummy()
        {
            GVec3 from = GodotSpace.ToGodot(Player.transform.localPosition);
            from = new GVec3(from.x, GodotSpace.ToGodot(Map.SpawnA).y, from.z);      // (he may stand on a crate)
            lessonGoal = ClearSpot(from, (float)Player.AimYaw, LookSides, LookDists, out Vector3 spot) ? spot : DummySpot();
            Bot.ResetForRound(lessonGoal, 0.0);
            GVec3 d = from - GodotSpace.ToGodot(lessonGoal);
            Bot.AimYaw = Math.Atan2(-d.x, -d.z);
            Bot.HoldFire = true;
            Bot.Frozen = true;
        }

        // The bot comes from the far end. The first round is fought from where the player stands; a lost one again from the spawns.
        void LessonFight()
        {
            foreach (var frag in GetComponentsInChildren<Grenade>())
                Effects.Free(frag.gameObject);
            if (lessonLost > 0)
            {
                foreach (var wall in GetComponentsInChildren<ShieldWall>())
                    Effects.Free(wall.gameObject);
                Player.ResetForRound(Map.SpawnA, Map.SpawnAYaw);
            }
            Player.SetLoadout(PickedWeapon);
            Player.SetHp(FighterRules.MAX_HP);
            Vector3 p = Player.transform.localPosition;
            bool there = (p - Map.SpawnB).sqrMagnitude < (p - Map.SpawnA).sqrMagnitude;      // (he walked to the bot's end)
            Bot.DisplayName = lessonBot;
            Bot.ResetForRound(there ? Map.SpawnA : Map.SpawnB, there ? Map.SpawnAYaw : Map.SpawnBYaw);
            Bot.SetLoadout(PickedWeapon);
            Bot.SetHp(FighterRules.MAX_HP * Math.Max(Math.Pow(LESSON_EASIER, lessonLost), LESSON_LEAST));
            Bot.HoldFire = false;
            Bot.Frozen = false;
        }

        double LessonFar()
        {
            Vector3 d = lessonGoal - Player.transform.localPosition;
            return Math.Sqrt((double)d.x * d.x + (double)d.z * d.z);
        }

        // how far the dummy is from the middle of the player's view (radians, positive to the left)
        double LookOff()
        {
            if (Player == null)
                return 0.0;
            GVec3 d = GodotSpace.ToGodot(lessonGoal) - GodotSpace.ToGodot(Player.transform.localPosition);
            return Math.IEEERemainder(Math.Atan2(-d.x, -d.z) - Player.AimYaw, 2.0 * Math.PI);
        }

        // One tick of the led round (true: this match is one). Allocates nothing.
        bool LessonTick(double delta)
        {
            if (!Lesson)
                return false;
            if (worldBarriers && MapWorld.BarriersOn(World) != barriersWanted)
                MapWorld.SetBarriers(World, barriersWanted);
            if (Phase != ArenaPhase.Fight)
            {
                endT += delta;
                return true;
            }
            RefillPracticeAmmo();
            lessonMark.Tick(delta);
            LessonWait += delta;
            if (lessonPause > 0.0)
            {
                lessonPause -= delta;
                if (lessonPause <= 0.0)
                    LessonGoesOn();
                return true;
            }
            switch (LessonStep)
            {
                case LessonStep.Move:
                    if (lessonEarly && NavReady)
                    {
                        LayMark();
                        lessonMark.Show(true, false, lessonGoal);
                    }
                    if (LessonNearer(LessonFar(), 0.5) <= LESSON_NEAR)
                        LessonDone(LessonStep.Look, 0.0);
                    break;
                case LessonStep.Look:
                    if (LessonNearer(Math.Abs(LookOff()), 0.1) <= LESSON_LOOK)
                        LessonDone(LessonStep.Fire, 0.0);
                    break;
                case LessonStep.Fire:
                    LessonNearer(Bot.Hp, 1.0);          // (its end: LessonDied)
                    break;
                case LessonStep.Wall:
                    if (Player.Shields < lessonShields)
                        LessonDone(LessonStep.Fight, LESSON_NEXT_S);
                    break;
                case LessonStep.Fight:
                    MatchTime += delta;
                    break;
            }
            return true;
        }

        // the wait begins again whenever the player has come `by` nearer to the step's end
        double LessonNearer(double now, double by)
        {
            if (now > lessonBest - by)
                return now;
            lessonBest = now;
            LessonWait = 0.0;
            return now;
        }

        void LessonDone(LessonStep next, double after)
        {
            Play("ui_select", -2.0);
            lessonNext = next;
            lessonPause = after;
            if (after <= 0.0)
                LessonGoesOn();
        }

        void LessonGoesOn()
        {
            if (lessonNext == LessonStep && !Player.Alive && LessonStep != LessonStep.Fight)
            {
                Player.ResetForRound(Map.SpawnA, Map.SpawnAYaw);
                Player.SetLoadout(PickedWeapon);
            }
            LessonBegins(lessonNext);
        }

        // Somebody went down in the led round (true: it is one, and no round of a match ends).
        bool LessonDied(IFighterView victim, IFighterView killer, bool headshot)
        {
            if (!Lesson)
                return false;
            if (IsPlayer(victim))
            {
                if (LessonStep == LessonStep.Fight)
                    lessonLost++;
                Bot.HoldFire = true;
                Bot.Frozen = true;
                lessonNext = LessonStep;
                lessonPause = LESSON_AGAIN_S;
                return true;
            }
            if (IsPlayer(killer))
                Hud?.KillBanner(Bot.DisplayName, headshot);
            if (LessonStep == LessonStep.Fight)
                LessonWins();
            else if (LessonStep == LessonStep.Look || LessonStep == LessonStep.Fire)
                LessonDone(LessonStep.Wall, LESSON_NEXT_S);
            return true;
        }

        void LessonWins()
        {
            LessonStep = LessonStep.Won;
            LessonWait = 0.0;
            ScorePlayer = 1;
            FreezeAll();
            Phase = ArenaPhase.End;
            endT = 0.0;
            draw = false;
            winner = Player;
            combat.PlayVictory(Player);
            Play("victory_sting", 0.0);
            LessonIsOver();
        }

        /// The player leaves it (SKIP, back, the pause page's QUIT MATCH), or it is won: it does not come by itself again.
        public void LessonIsOver()
        {
            if (Lesson && Services.TryGet<GameState>(out var game))
                game.FinishLesson();
        }
    }
}
