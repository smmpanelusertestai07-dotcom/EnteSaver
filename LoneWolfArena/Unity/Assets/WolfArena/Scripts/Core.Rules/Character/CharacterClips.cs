// Chars lane: character_model.gd's clips outside its AnimationTree, engine-free: the AnimationPlayer's own playback for
// play_death, play_victory and play_lobby (anim.play(name, custom_blend) once tree.active is false), and the lobby's idle
// (play_lobby, _process, _lobby_base, _end_lobby: STAND TALL or lobby_idle at a pace that varies a little, and between them
// his acts, a small one and a big one by turns). Each frame Process() gives every clip its time and weight;
// the Unity CharacterModel plays them on a full-body layer over the tree's.
// The playback is Godot 4.7's AnimationPlayer: play() while a clip plays pushes that clip on the blend list with the
// blend time, the new one fades in as the old ones fade out (get_current_blend_amount: 1 less the old ones' blend_left,
// which falls by |speed_scale x delta| / blend_time a frame), the first process after a play holds the new clip at its
// start, a clip that does not loop holds its end (and drops the fades there), and nothing fades in when no clip was
// playing (the tree's last pose gives way at once: a death or a victory starts at its first frame). A clip on the blend
// list twice (back to the idle while it still fades out) shows the weight of both at the time of the stronger one.
// Ported from the Godot Engine (AnimationPlayer::play_section, _blend_playback_data, _process_playback_data,
// get_current_blend_amount and _stop_internal: scene/animation/animation_player.cpp), MIT: Copyright (c) 2014-present
// Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships
// with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;

namespace WolfArena.Core.Rules.Character
{
    public sealed class CharacterClips
    {
        public const int Death = 0, Victory = 1, VictoryPose = 2, LobbyIdle = 3, LobbyStance = 4, LobbyHip = 5,
            LobbyShift = 6, LobbyLook = 7, Idle = 8, LobbyEasy = 9;
        public const int ClipCount = 10;

        public static readonly string[] ClipNames =
        {
            "death", "victory", "victory_pose", "lobby_idle", "lobby_stance", "lobby_hip", "lobby_shift", "lobby_look", "idle",
            "lobby_easy",
        };

        /// The clips' lengths in the character's GLBs, until SetClipLength gives the imported ones.
        public static readonly double[] DefaultLengths = { 1.2, 2.0, 3.0, 4.0, 6.0, 3.0, 3.0, 3.0, 2.0, 6.0 };

        /// character_model.gd LOBBY_GESTURES (in its order) and STANCE (STAND TALL).
        public static readonly int[] LobbyGestures = { LobbyHip, LobbyShift, LobbyLook };
        public const string STANCE = "lobby_stance";

        /// How he stands unless the player picked something else (not in Godot): the weight on one leg, the other foot turned
        /// out, the arms beside him (tools/character/lobby_easy.py).
        public const string EASY = "lobby_easy";

        const int MaxBlends = 4;
        const double CmpEpsilon = 0.00001;          // Godot's CMP_EPSILON

        readonly double[] length = new double[ClipCount];
        readonly bool[] loops = new bool[ClipCount];
        readonly bool[] has = new bool[ClipCount];
        readonly float[] weight = new float[ClipCount];
        readonly double[] time = new double[ClipCount];

        // the playback (AnimationPlayer's Playback: current, blend, assigned)
        bool enabled;                   // current.is_enabled
        int current = -1;
        double pos;
        int assigned = -1;
        bool started;
        bool playing;
        readonly int[] blendClip = new int[MaxBlends];
        readonly double[] blendPos = new double[MaxBlends];
        readonly double[] blendLeft = new double[MaxBlends];
        readonly double[] blendTime = new double[MaxBlends];
        int blendCount;

        /// AnimationPlayer.speed_scale (the lobby's idle varies it).
        public double SpeedScale = 1.0;

        public CharacterClips()
        {
            for (int i = 0; i < ClipCount; i++)
            {
                length[i] = DefaultLengths[i];
                loops[i] = Array.IndexOf(CharacterAnimTree.LoopAnims, ClipNames[i]) >= 0;
                has[i] = true;
            }
            loops[LobbyEasy] = true;
        }

        public void SetClipLength(int clip, double seconds) => length[clip] = seconds;

        /// Whether the GLBs have the clip (anim.has_animation).
        public void SetHas(int clip, bool on) => has[clip] = on;

        public bool Has(int clip) => has[clip];
        public double ClipLength(int clip) => length[clip];
        public bool Loops(int clip) => loops[clip];

        /// The clip's weight in the layer after the last Process (0 for a clip not playing).
        public float Weight(int clip) => weight[clip];

        /// Where the clip is (s) after the last Process.
        public double Time(int clip) => time[clip];

        /// Whether a clip plays (current.is_enabled: from a play() to a stop()).
        public bool Enabled => enabled;

        /// The clip played last (-1: none since the last stop).
        public int Current => enabled ? current : -1;

        /// AnimationPlayer.play(name, custom_blend) (custom_scale 1, from the start).
        public void Play(int clip, double customBlend)
        {
            if (enabled)
            {
                if (customBlend > CmpEpsilon && blendCount < MaxBlends)
                {
                    blendClip[blendCount] = current;
                    blendPos[blendCount] = pos;
                    blendLeft[blendCount] = CurrentBlendAmount();
                    blendTime[blendCount] = customBlend;
                    blendCount++;
                }
                else if (customBlend <= CmpEpsilon)
                {
                    blendCount = 0;
                }
            }
            enabled = true;
            current = clip;
            if (assigned != clip)
            {
                pos = 0.0;
                assigned = clip;
            }
            else if (pos >= length[clip] - CmpEpsilon)
            {
                pos = 0.0;          // resumed but already ended: from the start
            }
            else if (playing)
            {
                return;
            }
            started = true;
            playing = true;
        }

        /// [sp-lineup] AnimationPlayer.seek(seconds, true): the clip playing goes on from `seconds` (0 to its length;
        /// lobby.gd _add_member starts a member's idle at a place of its own). Nothing while no clip plays.
        public void Seek(double seconds)
        {
            if (!enabled || current < 0)
                return;
            pos = Math.Max(0.0, Math.Min(seconds, length[current]));
        }

        /// AnimationPlayer.stop() (revive): nothing plays; the next play starts its clip from the start.
        public void Stop()
        {
            blendCount = 0;
            pos = 0.0;
            enabled = false;
            playing = false;
            Array.Clear(weight, 0, ClipCount);
        }

        // get_current_blend_amount()
        double CurrentBlendAmount()
        {
            double b = 1.0;
            for (int i = 0; i < blendCount; i++)
                b -= blendLeft[i];
            return Math.Max(0.0, b);
        }

        /// One frame of the AnimationPlayer (its idle process, `delta` s).
        public void Process(double delta)
        {
            if (!enabled || !playing)
                return;
            Array.Clear(weight, 0, ClipCount);
            bool first = started;
            started = false;
            double curBlend = CurrentBlendAmount();
            bool endReached = Advance(current, ref pos, delta, first, true, ref curBlend);
            Put(current, pos, curBlend);
            if (endReached)
            {
                blendCount = 0;
                playing = false;          // (the pose holds the end)
                return;
            }
            int n = 0;
            for (int i = 0; i < blendCount; i++)
            {
                double left = Math.Max(0.0, blendLeft[i] - Math.Abs(SpeedScale * delta) / blendTime[i]);
                bool erase = left <= CmpEpsilon;
                if (erase)
                    left = CmpEpsilon;
                double unused = left;
                Advance(blendClip[i], ref blendPos[i], delta, false, false, ref unused);
                Put(blendClip[i], blendPos[i], left);
                if (!erase)
                {
                    blendClip[n] = blendClip[i];
                    blendPos[n] = blendPos[i];
                    blendLeft[n] = left;
                    blendTime[n] = blendTime[i];
                    n++;
                }
            }
            blendCount = n;
        }

        // _process_playback_data: the clip's next position (custom_scale 1); true when the current clip reached its end
        bool Advance(int clip, ref double p, double delta, bool first, bool isCurrent, ref double blend)
        {
            double d = first ? 0.0 : delta * SpeedScale;
            double next = p + d;
            double end = length[clip];
            bool reached = false;
            if (!loops[clip])
            {
                if (next < -CmpEpsilon)
                    next = 0.0;
                else if (next > end + CmpEpsilon)
                    next = end;
                if (isCurrent && d >= 0.0 && p <= end + CmpEpsilon && Math.Abs(next - end) <= CmpEpsilon * Math.Max(1.0, Math.Abs(end)))
                {
                    next = end;
                    reached = true;
                    blend = 1.0;
                }
            }
            else if (end > 0.0)
            {
                next = GMath.Fposmod(next, end);
            }
            p = next;
            return reached;
        }

        // a playing entry's weight and time (a clip on the list twice: the weights add, the stronger one's time)
        void Put(int clip, double at, double w)
        {
            float fw = (float)w;
            if (fw >= weight[clip])
                time[clip] = at;
            weight[clip] += fw;
        }

        // ---------------------------------------------------------------- the lobby's idle (play_lobby, _process)
        // Not as Godot, where STAND TALL, the game's own pose, held still for good, and the others made a gesture or a look round
        // every 5 to 9 s and the cheer in three turns of ten: here he does something by himself in every pose, a small act and a
        // big one by turns, and each kind takes its clips in turn, so none comes twice running.

        /// The lobby's first act, a small one, after it opened (s) ...
        public const double FIRST_ACT_MIN = 3.0, FIRST_ACT_MAX = 5.5;

        /// ... and from the start of one act of his to the start of the next (s): a small one and a big one take turns, so a big
        /// one comes every 15 to 20 s.
        public const double ACT_GAP_MIN = 7.5, ACT_GAP_MAX = 10.0;

        /// How fast the head follows a look round (a share of the way a second, as Godot's lerp).
        const double LOOK_RATE = 3.0;

        /// The player's thumb on him (Answer): his head turns to it at once, so far to a side at most (rad), so fast, and stays
        /// so long (s) ...
        public const double ANSWER_LOOK = 0.8, ANSWER_HOLD = 0.7;
        const double ANSWER_RATE = 14.0;

        /// ... and so long after the tap (s) one of his small acts begins.
        public const double ANSWER_AFTER = 0.1;

        /// pose_choice: EASY (the game's own), STANCE (STAND TALL), a LOBBY_GESTURES clip or "" (a random gesture each time).
        public string PoseChoice = "";

        bool lobby, lobbyCheer;
        double gestureIn, cheerLeft, look, lookTo, lookHold, lookRate = LOOK_RATE;
        double answerIn;            // an act for the thumb is on its way (s left; 0: none)
        int answerN;                // how many there were
        int emoteDue = Emotes.None, emoteAct = Emotes.None;     // an act that is an emote: not taken yet, and while it goes on
        bool emoteOver, answers;    // ... it is over, and was not taken back yet; the act is one for the thumb
        bool bigNext;               // the next act is a big one
        int smallN, bigN;           // how many of each there were (from a start of its own each time the lobby opens)

        /// The lobby's idle runs (play_lobby until _end_lobby).
        public bool InLobby => lobby;

        /// An act of his plays now: another clip than the one he stands in, or an emote over it.
        public bool Acting => lobby && cheerLeft > 0.0;

        /// Whoever draws him gives him his emotes too (the lobby's stage: TakeEmote, TakeEmoteEnd): they are among his acts then.
        public bool MakesEmotes;

        /// An emote the player picked himself goes on: his own acts wait till it is over, and AFTER_ONE s more.
        public bool Busy;

        /// Which of the emotes his body has begun was the last act of his (their count, -1: none yet): whoever draws him writes it
        /// here and so tells them from those the player picked, also from the same one.
        public int EmoteMark = -1;
        const double AFTER_ONE = 3.0;

        /// Those who stand beside him (null: he is alone): their acts and his begin one after the other.
        public ActTurns Turns;

        /// The act that goes on is an emote of his own (Emotes.None: it is none).
        public int EmoteAct => Acting ? emoteAct : Emotes.None;

        /// The emote that begins now as an act of his, once (Emotes.None: none).
        public int TakeEmote()
        {
            int e = emoteDue;
            emoteDue = Emotes.None;
            return e;
        }

        /// The emote TakeEmote gave is over, once: a dance too, after one round.
        public bool TakeEmoteEnd()
        {
            bool over = emoteOver;
            emoteOver = false;
            return over;
        }

        /// aim_mod.twist the lobby's look round gives (rad about up, + = to the character's left).
        public double Look => look;

        /// play_lobby(cheer)'s clip part (the model hides the gun and stops the tree): the lobby's loop (_lobby_base) at
        /// once, then his acts, and with `cheer` the victory poses among the big ones.
        public void PlayLobby(bool cheer, Pcg32 rng)
        {
            lobby = true;
            lobbyCheer = cheer;
            gestureIn = rng.RandfRange(FIRST_ACT_MIN, FIRST_ACT_MAX);
            bigNext = false;
            smallN = (int)(rng.Randi() % SMALL_ACTS);
            bigN = (int)(rng.Randi() % 2u);
            cheerLeft = 0.0;
            answerIn = 0.0;
            emoteOver |= emoteAct != Emotes.None;
            emoteDue = emoteAct = Emotes.None;
            lookTo = 0.0;
            lookRate = LOOK_RATE;
            SpeedScale = 1.0;
            Play(LobbyBase(), 0.2);
        }

        /// _end_lobby(): the lobby's idle stops (the head to the front, the pace back to 1).
        public void EndLobby()
        {
            if (!lobby)
                return;
            lobby = false;
            look = 0.0;
            SpeedScale = 1.0;
            emoteOver |= emoteAct != Emotes.None;
            emoteDue = emoteAct = Emotes.None;
        }

        /// His act ends in this moment and he stands again (not in Godot): a page opens, or the player turns him.
        public void CutAct()
        {
            answerIn = 0.0;
            if (!Acting)
                return;
            cheerLeft = 0.0;
            if (emoteAct == Emotes.None)
                Play(LobbyBase(), 0.2);
            EmoteEnds();
        }

        void EmoteEnds()
        {
            emoteOver |= emoteAct != Emotes.None && emoteDue == Emotes.None;
            emoteDue = emoteAct = Emotes.None;
        }

        /// His head turns to a side (rad about up, + = to his left) at once and stays so for `seconds`; nothing else of him moves.
        public void LookTo(double side, double seconds)
        {
            if (!lobby)
                return;
            lookTo = Math.Min(Math.Max(side, -ANSWER_LOOK), ANSWER_LOOK);
            lookHold = seconds;
            lookRate = ANSWER_RATE;
        }

        /// He makes this emote now, as an act of his (a friend who has just come waves). False while another act plays.
        public bool Make(int emote)
        {
            if (!lobby || !MakesEmotes || Busy || !Emotes.Known(emote) || cheerLeft > 0.0 || answerIn > 0.0)
                return false;
            Turns?.Taken();
            gestureIn = Math.Max(gestureIn, ACT_GAP_MIN);
            Act(EMOTE + emote);
            return true;
        }

        /// The player's thumb on him (not in Godot): his head turns to it at once (`toThumb`: rad about up, + = to his left),
        /// and ANSWER_AFTER s later he makes one of his small acts, each in its turn. One act at a time: while one plays, or is
        /// on its way, the head alone answers; but a dance he began by himself gives way. Returns whether an act comes.
        public bool Answer(double toThumb)
        {
            if (!lobby)
                return false;
            LookTo(toThumb, ANSWER_HOLD);
            if (Busy || answerIn > 0.0 || (cheerLeft > 0.0 && (answers || emoteAct == Emotes.None)))
                return false;
            cheerLeft = 0.0;
            EmoteEnds();
            answerIn = ANSWER_AFTER;
            return true;
        }

        /// _lobby_base(): the pose_choice's own loop (EASY, STAND TALL), else lobby_idle (idle without it).
        public int LobbyBase()
        {
            if (string.Equals(PoseChoice, EASY, StringComparison.Ordinal) && has[LobbyEasy])
                return LobbyEasy;
            if (string.Equals(PoseChoice, STANCE, StringComparison.Ordinal) && has[LobbyStance])
                return LobbyStance;
            return has[LobbyIdle] ? LobbyIdle : Idle;
        }

        /// _process(delta) in the lobby: his acts come and go, the head looks round and back (`hasAura`: the outfit worn has a
        /// lobby aura, so no arms go up: they would stick out of the fire).
        public void ProcessLobby(double delta, Pcg32 rng, bool hasAura)
        {
            if (!lobby)
                return;
            if (Busy && emoteAct != Emotes.None && emoteDue == Emotes.None)
            {
                cheerLeft = 0.0;            // (the player's own took the place of his: it is not ended for him)
                emoteAct = Emotes.None;
            }
            if (cheerLeft > 0.0)
            {
                cheerLeft -= delta;
                if (cheerLeft <= 0.0)
                {
                    if (emoteAct == Emotes.None)
                        Play(LobbyBase(), 0.5);
                    EmoteEnds();
                }
            }
            gestureIn = Busy ? Math.Max(gestureIn - delta, AFTER_ONE) : gestureIn - delta;
            if (answerIn > 0.0)
            {
                answerIn -= delta;
                if (answerIn <= 0.0 && !Busy)
                {
                    gestureIn = rng.RandfRange(ACT_GAP_MIN, ACT_GAP_MAX);       // (his own acts wait their turn again)
                    Turns?.Taken();
                    AnswerAct(hasAura);
                    answers = cheerLeft > 0.0;
                }
            }
            else if (gestureIn <= 0.0 && cheerLeft <= 0.0 && Math.Abs(look) < 0.02 && (Turns == null || Turns.Take()))
            {
                gestureIn = rng.RandfRange(ACT_GAP_MIN, ACT_GAP_MAX);
                SpeedScale = rng.RandfRange(0.88, 1.1);     // the weight shifts at a pace of their own
                int act = bigNext ? BigAct(hasAura) : SmallAct();
                bigNext = !bigNext;
                if (act >= 0)
                {
                    Act(act);
                }
                else
                {
                    lookTo = rng.RandfRange(0.45, 0.75);
                    lookTo *= rng.Randf() < 0.5 ? 1.0 : -1.0;
                    lookHold = rng.RandfRange(1.2, 2.0);
                }
            }
            if (lookTo != 0.0 && Math.Abs(look - lookTo) < 0.02)
            {
                lookHold -= delta;
                if (lookHold <= 0.0)
                {
                    lookTo = 0.0;
                    lookRate = LOOK_RATE;
                }
            }
            look = GMath.Lerp(look, lookTo, 1.0 - Math.Exp(-lookRate * delta));
        }

        // an act: a clip's number, or EMOTE and an emote's
        const int EMOTE = 100;

        // With his emotes (not in Godot). The thumb's: a wave, a salute, a laugh, "come on", the collar. Under an aura, and for one who does
        // not cheer (a friend beside the player's man), no arms stay up: a wave, a salute, the hand on the hip. His own big ones,
        // a dance each second time: one round of it.
        static readonly int[] AnswerActs = { EMOTE + Emotes.Wave, EMOTE + Emotes.Salute, EMOTE + Emotes.Laugh, EMOTE + Emotes.ComeOn,
            EMOTE + Emotes.Swag };
        static readonly int[] CalmActs = { EMOTE + Emotes.Wave, EMOTE + Emotes.Salute, LobbyHip };
        static readonly int[] BigActs = { EMOTE + Emotes.RainDance, LobbyHip, EMOTE + Emotes.Champion, EMOTE + Emotes.Dhol, Victory,
            EMOTE + Emotes.Sixer };

        // the act for the thumb, by turns, in the order of the list, those his body has: LOBBY_GESTURES without his emotes
        void AnswerAct(bool hasAura)
        {
            int[] acts = !MakesEmotes ? LobbyGestures : hasAura ? CalmActs : AnswerActs;
            for (int i = 0; i < acts.Length; i++)
            {
                int act = acts[answerN++ % acts.Length];
                if (act < EMOTE && !has[act])
                    continue;
                Act(act);
                return;
            }
        }

        // an act's clip, then the clip he stands in again; an emote goes over the loop he stands in
        void Act(int act)
        {
            answers = false;
            if (act >= EMOTE)
            {
                emoteDue = emoteAct = act - EMOTE;
                emoteOver = false;
                cheerLeft = Emotes.Seconds(emoteAct) - EmotePlay.OUT;
                return;
            }
            EmoteEnds();
            Play(act, 0.4);
            cheerLeft = length[act] / SpeedScale - 0.35;
        }

        // the small ones, by turns: the weight over, a look round with the head alone (-1), a look round the yard; the gesture
        // picked in WARDROBE each time, when one is
        const uint SMALL_ACTS = 3;

        int SmallAct()
        {
            int own = Gesture(PoseChoice);
            if (own >= 0 && has[own])
                return own;
            int clip = (smallN++ % (int)SMALL_ACTS) switch { 0 => LobbyShift, 1 => -1, _ => LobbyLook };
            return clip >= 0 && has[clip] ? clip : -1;
        }

        // the big ones, by turns: the cheer, the hand on the hip, the fist up; without the victory poses, or under an aura, the
        // hand on the hip each time (the gesture picked in WARDROBE, when one is)
        int BigAct(bool hasAura)
        {
            int own = Gesture(PoseChoice), calm = own >= 0 && has[own] ? own : has[LobbyHip] ? LobbyHip : -1;
            if (MakesEmotes)
            {
                int[] acts = !lobbyCheer || hasAura ? CalmActs : BigActs;
                int act = acts[bigN++ % acts.Length];
                return act == LobbyHip || (act < EMOTE && !has[act]) ? calm : act;
            }
            if (!lobbyCheer || hasAura)
                return calm;
            int clip = (bigN++ % 3) switch { 0 => Victory, 1 => calm, _ => VictoryPose };
            return clip >= 0 && has[clip] ? clip : calm;
        }

        /// The clip of a name (ClipNames), -1 for another.
        public static int ClipOf(string clipName) => Array.IndexOf(ClipNames, clipName);

        static int Gesture(string clipName)
        {
            int c = ClipOf(clipName);
            return Array.IndexOf(LobbyGestures, c) >= 0 ? c : -1;
        }
    }

    /// The acts of people who stand beside each other (CharacterClips.Turns): one begins at the earliest GAP s after the last
    /// one of any of them, so that they never all move at once.
    public sealed class ActTurns
    {
        public const double GAP = 2.5;

        double since = GAP;

        public void Step(double delta) => since = Math.Min(since + delta, GAP);

        /// The next one may begin, and does.
        public bool Take()
        {
            if (since < GAP)
                return false;
            since = 0.0;
            return true;
        }

        /// One begins that asks nobody (an answer to the player's thumb).
        public void Taken() => since = 0.0;
    }
}
