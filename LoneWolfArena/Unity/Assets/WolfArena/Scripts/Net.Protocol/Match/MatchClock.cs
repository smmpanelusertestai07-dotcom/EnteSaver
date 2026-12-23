// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchClock.cs, assembly WolfArena.Net.Protocol
// (engine-free). The phone's side of TIMING in design/MATCH_SERVER.txt (lane/matchsrv at c59ec9c,
// Tools/ported_from/unet.txt): which seq the phone samples when, so that each input reaches the room just before
// the room steps it, and the room's tick now.
//
// THE CONTRACT. The room steps seq s on tick s + D, D = WELCOME.tick + 1 - WELCOME.next_seq, fixed for the match (a
// reconnect's WELCOME gives the same D), whether the input came or not: a tick that comes after its step is late (the
// newest of them is what the room steps while none comes in time: the design's LATE TICKS), one that comes far ahead of
// it is early (dropped). So the phone keeps tick_now =
// the room's tick (PONG 0x85's tick + half the round trip, smoothed; HALF A TICK), sends seq tick_now + lead - D with
// lead = half the round trip + 2 ticks, and keeps the room's queue of its ticks near 2 (SNAPSHOT byte 9) by running its
// 60 Hz input clock up to 2 % faster when the queue is under 1 and up to 2 % slower when it is over 3 (THE QUEUE'S
// BAND). Byte 9's bit 5 (late) with ack_seq at or past the newest seq sent: the phone is behind and jumps to ack_seq +
// 1 + the round trip in ticks + 2. Bit 6 (early): it is ahead and goes on from ack_seq + queue + 1 at the room's pace
// (THE EARLY REBASE: once the room's clock reaches it). After a stall (the app paused, a long frame, a reconnect) it
// never sends the ticks it missed (the room played them with the last input): it goes on with the seq for the room's
// tick now plus its lead. PING 4 times in the first second of a socket (a quick start), then every 2 s (and a few more
// when the ticks come late: A LINE THAT STAYS SLOWER).
//
// THE QUEUE'S BAND. The design names its ends: under 1 the clock runs the whole 2 % faster, over 3 the whole 2 %
// slower. Between them it steers toward 2 in proportion (1 % faster at 1.5, 60 Hz at 2, 1 % slower at 2.5): a clock
// that left the band alone rested in the simulated room (MatchRoomSim) wherever its run had started (1 to 3), and on
// a phone whose clock runs 500 ppm slow at 1, the edge, with late ticks. And the band's numbers are for 2 ticks an
// INPUT (up to 8 players): the queue drops by one a tick and rises by a whole INPUT at once, so a longer INPUT
// swings it further, and the band steers byte 9 less (input_batch - 2) / 2: near 3 for 4 ticks an INPUT, near 5 for
// 8 (QueueTarget). Held near 2, 4 ticks an INPUT left each INPUT's first tick half a tick to spare where the lead
// means 2: in the simulated 50-player room 3.4 % of the ticks came late on a line whose delay varies by up to 40 ms
// each way, against 0.1 % near 3 (8 ticks an INPUT, which the newer design weighs for big rooms: 23 % late near 2,
// under 0.1 % near 5). The room sees only a queue nearer what the lead means; with 2 ticks an INPUT nothing changes.
// The design (main) lets a phone aim deeper on a line whose delay swings, by the swing it measures (half of how far
// its smoothed round trip is over the lowest of its last 8); this clock does not: aimed that way in the simulated
// room, a line of 150 ms + up to 150 each way had ticks dropped as early (the swing measured there is a fraction of
// how far the line's delay moves), and the room drops and counts every tick that comes early.
//
// WHERE AN INPUT STARTS. With a snapshot every 2 ticks and 2 ticks an INPUT (up to 8 players), what byte 9 says
// hangs on where INPUTs start. When an INPUT's first tick is the first the room steps after a snapshot, byte 9 counts
// whole INPUTs (0, 2 or 4): under 1 says the next INPUT came less than a tick before its step, over 3 that two wait,
// and the band keeps the INPUTs that come last off their step. When its second tick is, byte 9 counts that tick too
// (1 or 3), and the band steers the middle one to 2 ticks before its step instead. A run got one or the other by
// where it happened to start: in the simulated room (101 matches, each way 150 ms + up to 80) 96.7 % of the ticks on
// time against 96.0 %, and with byte 9 at 1 or 3 the band steered at every snapshot. So every run starts at a seq
// whose tick is the first after a snapshot (Phased), whenever an INPUT's ticks are a whole number of snapshots': a
// seq it passes over is stepped as a missing one (never late, never early), and its first INPUT still leaves as x
// reaches it. Phased takes the room's snapshots to fall on the ticks a whole number of snap_every from 0, as room.js
// makes them (its loop snapshots when tick % snap_every is 0); the design names only how many ticks lie between. A
// room that snapshots on other ticks would have the runs start a tick off them: byte 9 at 1 or 3 again, the band
// steering at every snapshot (as above), no tick early or late for it.
//
// THE PHONE'S OWN CLOCK. A phone's clock runs a little fast or slow against the room's (500 ppm in
// MatchClockSimTests). The band alone made up for it only with the queue held off its middle by what the trim takes
// (a 40th of a tick at 500 ppm), and with byte 9 counting whole INPUTs that is 1 snapshot in 80 at 0, out of the band
// (98.8 % in it). So what the band adds while byte 9 is inside the band goes, each snapshot's share of 2 minutes of
// it, into the room's pace by the phone's clock (RoomPace, at most 0.1 % off 60 Hz): the input clock runs at that
// pace plus the band's trim (never more than 2 % off 60 Hz in all), a new run and a hold go at that pace, and the
// queue goes back to its middle: 99.7 % in the band at 500 ppm, fast or slow.
//
// HALF A TICK. PONG's tick is the last tick the room stepped: when it answered, the room's clock was already in the
// tick after it, half a tick in on average. tick_now adds that half (the design's "that tick + half the round trip"
// taken literally runs half a tick behind the room), so that lead = half the round trip + 2 really leaves the 2 ticks
// the room's queue is meant to hold when a run starts (the first PONG, a stall, a reconnect). In the simulated room
// (MatchClockSimTests) the literal formula had tick_now 0.9 of a tick behind the room (0.4 with the half: the rest is
// the phone's frame, which reads an answer a little after it came) and its runs started at a queue near 1.
//
// THE FRAME'S SWING. The phone samples its input once a frame, so the ticks a frame gives leave together and the next
// ones wait for the next frame: a 60 FPS phone loses up to one tick of the lead's 2 that way (an INPUT's first tick
// leaves 1 to 2 ticks before its step), a 10 FPS phone up to six, and the design's numbers (a queue near 2, a stall
// after 100 ms, which is the room's own loop's rule) are a 60 FPS phone's. Taken as they are, a phone whose frames are
// more than 100 ms apart had a "stall" every frame: every PONG counted stale (its PING went out before the last
// stall), so the input clock never started and the room stepped the player standing still; and a phone that slowed
// to 9 FPS in a match started a new run every frame, each INPUT's first tick waiting a frame for its second and coming
// late (MatchClockSimTests: 0 % on time below 10 FPS, where Godot still plays: project.godot's
// max_physics_steps_per_frame 6 steps 6 of the 6.7 ticks a 9 FPS frame owes). So the clock learns the phone's frames
// (Advance's gaps up to 400 ms: their mean and mean deviation), and:
// - a stall is a gap of more than 3 of the phone's long frames (mean + 2 deviations), and never one of 100 ms or less
//   (6 ticks, as before): a slow frame is no stall. Its ticks all come (a frame gives at most StallTicks +
//   input_batch + the ahead; any more are the oldest, which would come late anyway, and are skipped).
// - the clock samples ahead by its long frame less one tick (Ahead: its mean frame, and two mean deviations past a
//   quarter of a tick; 0 at a steady 60 FPS), so that every INPUT leaves at least one tick before its step at any
//   frame rate, as at 60 FPS, and the queue it steers byte 9 to moves up with it (QueueTarget: 2.5 at a steady 30 FPS,
//   near 5 at 10). The ahead stops where the newest tick of a frame would reach the room more than 10 ticks before
//   its step (the clock keeps every tick it sends near its step): 10 - (input_batch + 1) - the line's jitter (half
//   the smoothed round trip over the lowest of the last 8 PONGs; 0 to 6 ticks). Below about 8 FPS a frame then has
//   more ticks than that, and the oldest of a frame come late, never early (5 FPS: 81 % on time).
// - every new run samples its ahead past where it starts, the early rebase's too.
//
// THE EARLY REBASE. Bit 6: the room dropped ticks as early and holds the phone's up to ack_seq + queue. The phone goes
// on from the next seq at the room's pace, its first INPUT leaving when the room's clock as the snapshot shows it
// (ack_seq + 1 + the line's best round trip in ticks + 2) reaches that seq, so that the queue the room
// holds runs down to what the lead keeps first. Sent at once, the room's queue stayed near where the early bit had
// left it (a round trip less than the most it held) for the seconds the band takes at 2 % (MatchClockSimTests, the
// room standing still 400 ms: a queue of 3.35 in the next 5 s at 60 FPS, 2.35 now), and a slow phone's run that left
// out its ahead (to keep its ticks near their steps) came late: 83 % on time at 10 FPS, 73 % at 8 (99 % and 100 %
// now). The room's clock it goes by is a round trip on from the snapshot: the line at its best (THE LINE AT ITS BEST:
// the early bit says the line is fast again), so that the run never starts past where the room is. But a phone
// reads its snapshots once a frame:
// the one with the early bit may have waited most of a frame (6 ticks at 10 FPS), and the room's clock it shows is
// that far behind. So a later snapshot read in the same frame, while none of the run has gone, moves the run on to
// where it shows the room's clock, and past what it shows the room holding (RebasesMoved): the newest of a frame
// waited no more than the 2 ticks between snapshots. The room standing still 400 ms with the phone at 10 and 8 FPS
// (41 matches each): 97.4 % and 97.6 % of the ticks on time in the next 5 s by the first snapshot, 12 and 11 of the
// matches under 98 %; 99.2 % at both by the newest, none under 98 %. (The ticks a room that stands still drops as
// early were on time as they left: its loop skips what it owes and its clock falls behind the phone's, 15 to 21 of
// them a match there. The phone cannot know before the snapshot says so.)
//
// A LINE THAT HOLDS. A phone's line may hold what one of its ways carries for seconds (a radio waking, a change of
// cell, a router's queue), then let it all through at once. A PONG that waited in such a hold measures the hold, not
// the line, and the first clock took it as a round trip: after the way up held 9.5 s (MatchClockSimTests) its round
// trip read near a second and its room's clock ran ticks ahead, the band had run it 2 % fast all through the hold (the
// room's queue of the phone's ticks was empty: they were on the line), and each new run it started went far past the
// room's tick: 2763 ticks went ahead of their steps in the next 12 s, at 4 times the room's pace. So the clock keeps
// the room's pace through a hold:
// - a PONG later than the line takes (HeldAfterMs: the lowest of this socket's last 8 round trips, before the first
//   the round trip of its HELLO and WELCOME, + 250 ms, more on a line whose round trip swings, + the phone's long
//   frame) waited on the line: it moves neither the round trip nor the room's clock and starts no run (PongsHeld; a
//   socket that has no run yet PINGs again at once). Two in a row that came apart (not let through together) and
//   agree say the line is slower now: from then on they are its round trips. A socket's first PONG counts no slower
//   than its HELLO and WELCOME's round trip (the line's own a moment before: a slower one waited on it).
// - while a PING waits longer than that, the line holds one way (Holding): byte 9 then tells of what the hold kept
//   from the room, not of the clock's pace, so the input clock runs at the room's pace (THE PHONE'S OWN CLOCK) until
//   the PING is answered, and the queue's average starts afresh after.
// - the way up may hold alone: the snapshots still come, and byte 9 reads an empty queue (the ticks wait on the
//   line). The band read that as a clock running late and ran it 2 % fast until a PING was found late, which can take
//   its 2 s and more; at 8 FPS, whose newest ticks reach the room near the window's end already (THE FRAME'S SWING),
//   one or two ticks then came early as the hold let go (in the simulated room: 9 in 1600 holds of the way up, 1 to
//   5 s at 6 to 12 FPS; none now). So snapshots that show none of the run's ticks (no queue, no late bit) for longer than the line
//   takes since the run's first INPUT went, or since the last that showed them, say the way up holds too (Holding),
//   until one shows them again.
// In the simulated room the way up, the way down and both held 0.5, 2, 5, 9.5 and 15 s, and from the WELCOME: no
// tick went ahead of its step, and from a second after the line came back every tick was on time, at 60 a second.
//
// THE LINE AT ITS BEST. A way up that slows down and then drains (a router's queue filling behind an upload: 450 ms
// to a second for 5 s and more, then the line's own 40 ms within 0 to 2 s) holds nothing: its PONGs come slow and
// agree, so they are the line's round trip (A LINE THAT HOLDS), every tick comes late, and the band runs the clock 2 %
// fast all along. Once the queue drained, the ticks that waited in it reached the room up to 20 past what it holds,
// and each early rebase went a slow round trip past the room's clock again: hundreds of ticks early in the simulated
// room, and the room's KICK IMPOSSIBLE. A tick may come late (the room steps it as a missing one and counts it), never
// early, and the line may be at its best again at any moment. So the newest tick the clock samples is never further
// ahead than the room's clock as the snapshots show it (the most any showed, run on 0.2 % slower than the phone's
// clock: ShownSlack) + 1 + the line's best round trip in ticks (the lowest of the socket's last 16, its HELLO and
// WELCOME's among them: about 30 s of PINGs) + BestLineMostTicks (9): it reaches the room at most 9 ticks before its
// step, plus what a frame adds to a round trip (a phone reads its PONGs once a frame: at 8 FPS a line of 80 ms
// measures about 115), under the 12 the room keeps. Frames held back so count in BestLineHolds. An early rebase goes
// by that round trip too, from ack_seq. In the simulated room (the way up from 40 ms to 450, 600 or 1000 for 5 or
// 10 s, back within 0, 1 or 2 s, 3 matches each at 60, 30 and 10 FPS: MatchClockSimTests; to 300 ms and at 8 FPS
// too) no tick came early and none twice (288 to 365 early before at 60 FPS, and kicks). The price: a way up more than
// about 100 ms slower than its best sends its ticks late until the clock knows that it stays so (A LINE THAT STAYS
// SLOWER: some 3 s; 15 s from about 350 ms on; from about 500 ms on not before the 16 round trips are all slow ones,
// about 30 s, and the band has then brought the queue back). At 5 FPS a frame's ticks span the room's whole queue, and
// a few may still come early.
// A way up slow for longer than the 16 remember is the line's own by then, and the clock goes by it: when it drains,
// the ticks on the line then come early, once (no clock can know a queue will drain). The early bit says the line is
// faster than its round trips of late: the lowest this socket ever measured is its best again (it goes into the 16), so
// no rebase and no tick after it goes past the room. And an early bit before the room has stepped past the newest tick
// of the run an early rebase replaced may be that run's ticks, still on the line and dropped as they arrive: it
// rebases nothing (EarlyBitsOfTheRunBefore), for the new run's ticks went where the line at its best keeps them in
// time, and going back over them would send them twice. But when the clock is past that place itself, by the room's
// clock as this snapshot shows it, the room stood still a second time and this run's ticks come early too: it rebases
// again. (Before, the clock waited for the room to reach it, for as long as the room had stood, and the player's fighter
// did nothing meanwhile: in the simulated room 44 to 55 % of the ticks on time in the second after a second standstill
// of 0.4 to 1.7 s; 92 to 100 % now, as after one alone.) In the simulated room (the way up 300 to 1000 ms for 40 or
// 60 s, back within 0 or 1 s, at 60, 30 and 10 FPS) one early rebase, 7 to 43 ticks early and up to 6 twice, far from
// KICK IMPOSSIBLE; before, a rebase after each burst went by the slow round trip again: up to 420 early and the kick.
//
// THE LATE HOLD. The design's late jump goes on only when the room has stepped every seq the phone sent (the late bit
// with ack_seq at the newest sent): a phone that keeps sending never meets it, however late its ticks come. A way up
// that slows by a little (a radio's queue, a busier cell: 70 to 150 ms more) left the band alone to bring the queue
// back, 2 % at a time, for seconds (MatchClockSimTests, the way up 70 or 100 ms slower from 20 s: 84 % and 40 % of the
// ticks on time from 21 to 25 s at 60 FPS, 92 % and 57 % at 30; the round trip stepping from 60 to 200 ms: 82 %; NOTES
// finding 9). So LateHeldSnapshots (8) of the run's snapshots with the late bit, none with a queue between them (one
// with neither counts for nothing), say the phone is behind: the clock goes on from where it is now by LateStepTicks
// (3), or to where a late jump would start its run when that is further, as a new run (the seqs it passes over would
// come late anyway: the room steps them as missing ones). Never past the line at its very best (LowestLineMost: the
// lowest round trip this socket ever measured, or since the line stays slower (below), less the ahead, as THE LINE AT
// ITS BEST holds the clock), not the lowest of the last 16: a way up slow for longer than those remember has raised
// that, and a first try that went by it made the burst as the way up drained bigger (32 early and 3 twice, where 13 to
// 19 and at most one were). None while the line holds (A LINE THAT HOLDS: its late bits are the hold's), and none that
// would move the clock half a tick or less.
// In the simulated room (seeds 1 to 3): from 21 to 25 s 100 % on time at 70 ms and 97 % and more at 100 ms, at
// 60 and at 30 FPS; 100 % after the round trip's step; 99.8 % and more while the way up stays slow, and nothing late on
// the way back. On the line's jitter at the contract's limit (each way 150 ms + up to 150) it went on twice in the
// minute: 85 % on time with the queue at 2.13 (87 % and 2.07 without). At 10 FPS it seldom goes on, and the band does
// it as before. Never early: no tick of the slowed way up came early or twice, and the drains of THE LINE AT ITS BEST
// are as they were (13 to 20 early once, at most one twice, after 40 s slow).
//
// A LINE THAT STAYS SLOWER. A way up may also turn slower and stay so (a busier cell, another network, a long upload
// behind the same router). By the line at its best alone the clock then stood where no tick came in time until the 16
// round trips were all slow ones, and all that while the room moved the player by the last stick and look that had: 160
// to 300 ms slower, the fighter did not obey for 33 to 40 s, in the simulated room and in the server's own. So when the
// ticks come late again and again (the late hold's eight snapshots, or LateShareStarts of them all with the late bit
// while the line at its best holds the clock back: with 4 ticks an INPUT only its first ones may be late), the clock
// asks the line: a PING at once, then one every SlowerPingMs. These PONGs move neither the round trip nor what the line
// at its best goes by, until those of SlowerMs all say that it is slower than its best by more than SlowerLeastMs and
// the phone's long frame, the way up by at most SlowerSoonMs (what the way down takes of it shows in how late the
// snapshots come and brings no tick early later), and none SlowerRiseMs over the first (a router's queue still filling:
// they start anew). Then the line stays slower (SlowerLines): the lowest of them is its round trip and its best, the
// clock goes at once to where a late jump goes, and THE LINE AT ITS BEST and THE LATE HOLD go by it. Up to SlowerMostMs
// it takes SlowerSureMs of them (a queue that big may drain at any moment, its ticks then come early), and above that
// it is as it was. The first round trip that is faster by as much says that the line is itself again, and so does the
// room's early bit: the slower one's round trips are forgotten, and the early bit counts even in a snapshot from before
// the first seq of the run that went to the slower line, or that the late hold began (the ticks it tells of are that
// run's: taken for the run before's, it left the clock where each tick came early until the room's own clock had come up
// to it).
// In the simulated room (10 matches each at 60 FPS, the line slower for 45 s; MatchClockSimTests plays three): the way up
// 160, 200 and 300 ms slower, the fighter obeys again after 3 s (33, 35 and 40 before), 400 ms: 15.5 s (45 before); both
// ways 200 and 300 ms slower: 3.5 and 4.5 s (38 and 43); in a 50-player room the way up 130 ms slower: 3 s (33). As the
// line is itself again 7 to 25 ticks at most come early once, as before. A way up that swings, 160 to 300 ms slower and
// back every 5 to 20 s: 66 to 95 % of the ticks in time (48 to 60 before); every 3 s it is about as it was. At most 42
// ticks early or twice in any 10 s of all these (KICK IMPOSSIBLE: 240), and the drains of THE LINE AT ITS BEST, slow for
// 5 and 10 s from 450 ms on, bring none early, as before.
//
// WHICH TICK THE ROOM STEPS NOW. A tick whose own input has not come is stepped with the newest the room has, a late one
// too (the design's LATE TICKS): on a line that turned slower by more than the lead keeps, the fighter obeys, so many
// ticks late, until this clock has caught up (A LINE THAT STAYS SLOWER). SNAPSHOT says only that some came late, not by
// how much. But the socket keeps the order: as the room answers a PING it has read every INPUT that went before it, and
// PONG has the tick it had stepped. So each PONG tells whether the newest tick that went before its PING was late, and if
// so LateLine: what leaves the phone at t is there as the room steps seq LateLine + t x ticks a ms (floor). MatchPrediction
// steps the fighter by it. NaN again with the first PONG that finds that tick in time, or a snapshot that shows ticks
// waiting and none late.
//
// WHAT THE CLOCK DECIDES NOTHING ABOUT. It never says what an input holds or what the room did with it: the room
// steps and decides everything (the design's WHY AND WHAT). It only paces the phone's sampling.
//
// HOW IT IS USED (the session, STEP 3b). Every call takes the phone's own clock in ms, the same for every call (the
// tests drive it with a simulated one): a monotonic one that goes on counting while the app is in the background, so
// that a pause is seen as the stall it is. For a message, the time it arrived if the transport stamps it, else the
// frame's (tick_now then runs up to half a frame behind; the band makes up for it).
//   OnWelcome(w, now, helloAt) every WELCOME (the first, and a reconnect's on its new socket); helloAt: when its
//                              socket's HELLO went (its round trip is the line's before the first PONG)
//   TryPing(now, out t)        each frame: true when a PING 0x03 with phone_time t is due (send it at once)
//   OnPong(t, tick, now)       PONG 0x85 (the first after a WELCOME starts the input clock)
//   OnSnapshot(snap, now)      every SNAPSHOT 0x82 (its tick, ack_seq and byte 9)
//   Advance(now)               each frame: n input ticks are due now, seqs FirstSeq .. FirstSeq + n - 1: sample the
//                              input once per tick, oldest first, and pack them (STEP 1e)
//   NoteSent(seq)              after every INPUT sent: the newest seq in it
//   OnClosed(now)              the socket closed: nothing is due until the next WELCOME
// NewRun says that FirstSeq does not follow the last tick given: a new INPUT run starts there. Send what is waiting
// of the run before when FirstSeq is past it (late, but the room keeps the presses of a tick at most 30 ticks late),
// drop it when FirstSeq is not (those seqs come again). A forward run skips seqs that are never sent: the room steps
// them with the last input's held values and no presses.
//
// Where the INPUT's seq sits. "It sends seq tick_now + lead - D": an INPUT's seq is its FIRST tick (INPUT: "the
// sequence number of the first tick here"), so the clock samples input_batch - 1 ticks ahead of it, the newest tick
// of a message being sampled as it leaves. With 4 ticks per INPUT (above 8 players) a clock that sampled at
// tick_now + lead - D would send every message's first tick 3 ticks late, past the 2 ticks the lead keeps. A new
// run (the start, a stall, a jump) therefore has input_batch - 1 ticks due at once (input_batch when its target is a
// whole seq), and its first INPUT leaves as tick_now + lead - D reaches that INPUT's seq.
//
// Zero allocations per tick: everything is in fields, the arrays are made once.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// The phone's input clock and its estimate of the room's clock (TIMING). One per match; Reset() for the next.
    public sealed class MatchClock
    {
        // ------------------------------------------------------------------------------------- the design's numbers

        /// The lead past half the round trip: the input for seq s reaches the room 2 ticks before tick s + D.
        public const double LeadMarginTicks = 2;
        /// The input clock runs up to 2 % faster or slower than 60 Hz ...
        public const double MaxTrim = 0.02;
        /// ... all of it faster when the room's queue of the phone's ticks is under 1, all of it slower when it is
        /// over 3, and 60 Hz at 2 (keep it near 2), for INPUTs of 2 ticks (THE QUEUE'S BAND).
        public const double QueueLow = 1;
        public const double QueueHigh = 3;
        /// PING 4 times in a socket's first second (a quick start: every 250 ms), then every 2 s.
        public const int QuickPings = 4;
        public const double QuickPingMs = 250;
        public const double PingMs = 2000;
        /// More ticks than this due at once is a stall, unless the phone's own frames are that long (THE FRAME'S
        /// SWING): the ticks missed are not sent. The room's own loop steps at most 6 ticks a wake and skips the rest
        /// (TIMING: "a stall longer than 100 ms").
        public const int StallTicks = 6;
        /// A stall is also a gap of more than this many of the phone's long frames (THE FRAME'S SWING).
        public const double StallFrames = 3;
        /// A gap between two frames longer than this is no frame (a pause, a load): the frame estimate leaves it out.
        public const double FrameCeilingMs = 400;
        /// The ahead stops where the newest tick of a frame would reach the room more than this many ticks before its
        /// step, the line's jitter counted (the clock keeps every tick it sends near its step).
        public const double AheadQueueMost = 10;
        /// A smoothed value follows its samples by 1/8: the round trip and the room's clock (their first 8 samples
        /// averaged; room.js smooths its own round trip by 1/8 too) and the queue (from its first reading).
        public const int Smoothing = 8;
        /// A PONG later than this is not an answer to a PING of this socket (room.js ignores its own the same way).
        public const double MaxRttMs = 30000;
        /// The room's clock is believed to have moved when two PONGs in a row lie this many ticks beyond what their
        /// own round trip allows (their tick is a whole tick: the room's timer may be a little late).
        public const double ClockSlackTicks = 1;

        /// The room's clock is this far into the tick after the one a PONG or a WELCOME names, on average (HALF A
        /// TICK).
        public const double HalfTick = 0.5;
        /// A PONG this much later than the line's lowest round trip of late (at least: more on a line whose round
        /// trip swings, and the phone's long frame on top) waited on the line: no round trip (A LINE THAT HOLDS).
        public const double HeldMs = 250;
        /// Two PONGs that waited on the line, came apart and are no further apart than this are the line's new round
        /// trip (A LINE THAT HOLDS).
        public const double SlowerAgreeMs = 250;

        /// The room's pace by the phone's clock (THE PHONE'S OWN CLOCK) moves by the band's trim of each snapshot read
        /// inside the band, times the snapshot's share of this long: it learns a phone's clock in about 2 minutes ...
        public const double PaceLearnMs = 120000;
        /// ... and never by more than this (a phone's clock 1000 ppm off is broken, not slow).
        public const double PaceMost = 0.001;

        /// The newest tick the clock samples reaches the room at most this many ticks before its step, should the line
        /// be at its best (THE LINE AT ITS BEST; the room drops one 12 or more ahead).
        public const double BestLineMostTicks = 9;
        /// The room's clock as the snapshots show it runs on this much slower than the phone's clock (THE LINE AT ITS
        /// BEST: a phone's clock that runs fast cannot carry it past the room's).
        public const double ShownSlack = 0.002;

        /// The run's snapshots that carry the late bit, with none that held a queue between them, after which the phone
        /// is behind although the room has not stepped every seq it sent (THE LATE HOLD) ...
        public const int LateHeldSnapshots = 8;
        /// ... and jumps on by at least this many ticks (THE LATE HOLD).
        public const double LateStepTicks = 3;
        /// The ticks come late again and again (A LINE THAT STAYS SLOWER): the late hold goes on, or this share of the
        /// snapshots has the late bit (smoothed by 1/LateSmoothing) while the line at its best holds the clock back; until
        /// fewer than LateShareEnds have it.
        public const double LateShareStarts = 0.4;
        public const double LateShareEnds = 0.15;
        public const int LateSmoothing = 16;
        /// From then on the line stays slower when the PONGs of this long (ms, from PING to PING) say so, its way up at
        /// most SlowerSoonMs over the line's best in every one ...
        public const double SlowerMs = 1500;
        public const double SlowerSoonMs = 350;
        /// ... or those of this long, at most SlowerMostMs over it.
        public const double SlowerSureMs = 12000;
        public const double SlowerMostMs = 500;
        /// A PONG this much over the first of them starts them anew: the line still grows slower.
        public const double SlowerRiseMs = 100;
        /// A line slower than its best by no more than this and the phone's long frame is that line.
        public const double SlowerLeastMs = 50;
        /// The PINGs of SlowerMs go this long after the one before, once it is answered.
        public const double SlowerPingMs = 500;

        const int PingRing = 8;                         // PINGs waiting for their PONG at once (16 s of them)
        const int RttRing = 8;                          // the last round trips measured, for the lowest (16 s of them)
        const int BestRing = 16;                        // the round trips the line at its best is the lowest of (30 s)
        const double Whole = 1e-6;                      // a target this close to a whole seq is that seq

        // ------------------------------------------------------------------------------------- state

        // WELCOME
        bool welcomed;
        long d;                                         // seq s is stepped on tick s + D
        int tickHz = MatchProtocol.TickHz;
        double perMs = MatchProtocol.TickHz / 1000.0;   // ticks a millisecond
        int snapEvery = 2;
        int batch = 2;
        long floorSeq;                                  // this socket's WELCOME.next_seq (all before it are stepped)

        // the round trip and the room's clock
        int rttSamples;
        double srtt;                                    // ms, smoothed
        readonly double[] rttLast = new double[RttRing];    // this socket's last round trips (the lowest: the jitter)
        int rttLastCount;
        int rttLastNext;
        bool tickKnown;
        bool tickGuessed;                               // only WELCOME's tick so far (no round trip yet)
        double offset;                                  // tick_now(t) = offset + t x perMs
        int offsetSamples;
        bool suspect;                                   // the last PONG lay outside what the estimate allows
        double suspectOffset;
        bool socketFirstPong;                           // the first PONG on a socket is taken as it is
        double rttHello = double.NaN;                   // this socket's HELLO to WELCOME, ms (NaN: not known)
        bool pongHere;                                  // a PONG came on this socket ...
        double pongAt;                                  // ... when (the phone's ms) ...
        double pongPingAt;                              // ... and when its PING went
        double heldRtt = double.NaN;                    // the last PONG waited on the line and came apart: its round trip
        bool holding;                                   // the line holds one way (A LINE THAT HOLDS) ...
        bool upHeld;                                    // ... the way up, by the snapshots: none showed the run's ticks
        double firstSentAt = double.NaN;                // the run's first INPUT went (the phone's ms; NaN: none yet)
        double heardAt;                                 // the last snapshot that showed the run's ticks came

        // the line at its best (THE LINE AT ITS BEST), this socket's
        readonly double[] bestRtt = new double[BestRing]; // its last round trips (HELLO and WELCOME's, PONGs'), ms
        int bestCount, bestNext;
        double rttBest = double.NaN;                    // the lowest of them (NaN: none yet)
        double rttLowest = double.NaN;                  // the lowest of all this socket's (NaN: none yet)
        bool roomShown;                                 // a snapshot showed the room's clock ...
        double roomShownSeq;                            // ... the seq it had stepped: the most any showed, run on ...
        double roomShownAt;                             // ... from when it was read (the phone's ms)
        long replacedNewest = long.MinValue;            // the newest seq of the runs early rebases replaced

        // whether the line stays slower (A LINE THAT STAYS SLOWER), this socket's
        bool heldBack;                                  // the line at its best held the last frame's clock back
        double lateShare;                               // the share of the snapshots with the late bit, smoothed
        bool comesLate;                                 // the ticks come late again and again, since ...
        double lateFrom;                                // ... then (the phone's ms)
        double slowerFrom = double.NaN;                 // the first PONG that counts: when its PING went (NaN: none), ...
        double slowerFirst;                             // ... and its round trip; ...
        double slowerLow, slowerMost;                   // ... the lowest and the highest round trip from it on ...
        double slowerDown;                              // ... and the least ticks a snapshot came after RoomShown
        double rttSlower = double.NaN;                  // the line stays slower: the lowest round trip since (NaN: no)

        // the PINGs
        readonly uint[] pingTime = new uint[PingRing];
        readonly double[] pingAt = new double[PingRing];
        readonly bool[] pingWaiting = new bool[PingRing];
        int pingNext;
        bool pinging;
        int quickSent;
        double pingDue;

        // (WHICH TICK THE ROOM STEPS NOW: the newest tick that went before each PING, and when)
        readonly long[] pingSeq = new long[PingRing];
        readonly double[] pingSeqAt = new double[PingRing];
        double newestSentAt;                            // the INPUT of newestSent went (the phone's ms)

        // the input clock
        bool syncing;                                   // a WELCOME came: waiting for its socket's first PONG
        bool running;
        double pos;                                     // the sampling position: seqs up to floor(pos) are due
        double posAt;                                   // the phone's time of pos
        long next;                                      // the next seq to give
        long lastGiven = -1;                            // the last seq given (-1: none on this socket)
        long givenFrom;                                 // every seq from this one to the last was given
        long runStart;
        bool runLate;                                   // the run began as the ticks came late (THE LATE HOLD's jump)
        long newestSent;
        double rate = 1;
        double pace = 1;                                // the room's pace by the phone's clock (THE PHONE'S OWN CLOCK)
        double rebaseAt = double.NaN;                   // the early rebase's snapshot was read then (the phone's ms)
        int lateHeld;                                   // late bits since a snapshot held a queue (THE LATE HOLD)
        double queueAvg;
        bool queueKnown;
        double lastSeen;                                // the phone's time of the last call (stalls)
        bool seen;
        double stallAt = double.NegativeInfinity;

        // the phone's frames (Advance's gaps; THE FRAME'S SWING), ms
        bool framed;
        double frameAt;
        int frameSamples;
        double frameMean;
        double frameDev;

        // Advance's answer
        uint firstSeq;
        bool newRun;

        // ------------------------------------------------------------------------------------- readouts

        /// A WELCOME came (D and the rates are the room's).
        public bool Welcomed => welcomed;
        /// D: seq s is stepped on tick s + D. Fixed for the match.
        public long D => d;
        /// WELCOME's tick_hz, snap_every and input_batch (60, 2 or 3, 2 or 4 in v1).
        public int TickHz => tickHz;
        public int SnapEvery => snapEvery;
        public int InputBatch => batch;
        /// Between a WELCOME and its socket's first PONG: no input tick is due yet (the lead needs the round trip).
        public bool Syncing => syncing;
        /// The input clock runs: Advance gives ticks.
        public bool Running => running;
        /// The round trip in ms, smoothed over this socket's PONGs (the last socket's until its first; 0 before any).
        public double RttMs => srtt;
        /// The lowest round trip of this socket's last 8 PONGs, in ms; before its first, the round trip of its HELLO
        /// and WELCOME; 0 when neither is known.
        public double RttLowMs
        {
            get
            {
                double low = LowestRtt();
                return double.IsNaN(low) ? 0 : low;
            }
        }
        /// A PONG later than this after its PING (ms) waited on the line (A LINE THAT HOLDS): the lowest round trip of
        /// late + HeldMs, or 4 times the smoothed round trip's swing over it when that is more, + the phone's long
        /// frame (it reads the answer). Infinite while no round trip of this socket is known.
        public double HeldAfterMs
        {
            get
            {
                double low = LowestRtt();
                if (double.IsNaN(low)) return double.PositiveInfinity;
                double swing = rttSamples > 0 ? 4 * (srtt - low) : 0;
                return low + Math.Max(HeldMs, swing) + frameMean + 2 * frameDev;
            }
        }
        /// A PING of this socket waits longer than HeldAfterMs: the line holds one of its ways, and the input clock
        /// runs at the room's pace (A LINE THAT HOLDS).
        public bool Holding => holding;
        /// The lead in ticks: half the round trip plus 2.
        public double LeadTicks => srtt * perMs / 2 + LeadMarginTicks;
        /// The room's clock is known (from a WELCOME, then the PONGs).
        public bool TickKnown => tickKnown;
        /// The input clock's speed against 60 Hz: 0.98 .. 1.02.
        public double Rate => rate;
        /// The room's pace by the phone's clock, as the band found it (THE PHONE'S OWN CLOCK): the input clock's speed
        /// where the queue is in its middle, 1 until the band has steered a while, 0.999 .. 1.001.
        public double RoomPace => pace;
        /// The room's queue of this phone's ticks, smoothed (SNAPSHOT byte 9); NaN before the run's first reading.
        public double QueueAverage => queueKnown ? queueAvg : double.NaN;
        /// The queue the clock steers byte 9 to: 2 for INPUTs of 2 ticks from a 60 FPS phone, 1 more for each 2
        /// ticks more an INPUT (THE QUEUE'S BAND: 3 for 4 ticks an INPUT, 5 for 8), and the ahead less half of what
        /// the phone's frames add to one tick (THE FRAME'S SWING: 2.5 at 30 FPS, near 5 at 10).
        public double QueueTarget => (QueueLow + QueueHigh) / 2 + BatchSwing + Ahead - (FrameTicksMean - 1) / 2;

        // How much further than an INPUT of 2 ticks one of input_batch swings the room's queue, on average.
        double BatchSwing => (batch - 2) / 2.0;

        /// The phone's frames, from Advance's gaps (those up to FrameCeilingMs): their smoothed mean and mean
        /// deviation in ms (THE FRAME'S SWING). 1000 / tick_hz and 0 before the first.
        public double FrameMs => frameMean;
        public double FrameDeviationMs => frameDev;

        // A frame in ticks, at least one (a phone faster than 60 FPS samples each tick on its own frame anyway), less a
        // twentieth of a tick, so that a steady 60 FPS phone's frames (a little over or under 1000/60 ms each) are the
        // design's phone exactly.
        double FrameTicksMean => Math.Max(1, frameMean * perMs - 0.05);

        /// The ticks the clock samples ahead of its position (THE FRAME'S SWING): the phone's mean frame less one tick,
        /// and two mean deviations of its frames past the first quarter of a tick (a frame's ordinary wobble moves
        /// nothing), so that the ticks due before the next frame leave in this one; 0 at a steady 60 FPS; never more
        /// than AheadMost.
        public double Ahead
        {
            get
            {
                double a = FrameTicksMean - 1;
                double wobble = 2 * frameDev * perMs - DevSlackTicks;
                if (wobble > 0) a += wobble;
                double most = AheadMost;
                return a > most ? most : a;
            }
        }

        // Two mean deviations of the phone's frames up to this much (4 ms at 60 ticks a second) add no ahead.
        const double DevSlackTicks = 0.25;

        /// The most the clock samples ahead: where the newest tick of a frame reaches the room AheadQueueMost ticks
        /// before its step, the line's jitter counted (THE FRAME'S SWING).
        public double AheadMost => Math.Max(0, AheadQueueMost - (batch + 1) - JitterTicks);

        /// How much sooner than the smoothed round trip says an INPUT may reach the room, in ticks: half the smoothed
        /// round trip over the lowest of this socket's last 8 (0 before the second).
        public double JitterTicks
        {
            get
            {
                if (rttLastCount < 2) return 0;
                double low = double.PositiveInfinity;
                for (int i = 0; i < rttLastCount; i++)
                    if (rttLast[i] < low) low = rttLast[i];
                double j = (srtt - low) / 2 * perMs;
                return j > 0 ? j : 0;
            }
        }

        /// A gap between two calls longer than this is a stall: StallTicks, or StallFrames of the phone's long frames.
        public double StallMs => Math.Max(StallTicks / perMs, StallFrames * (frameMean + 2 * frameDev));
        /// The next seq the clock will give, and the first seq of the run it is in.
        public long NextSeq => next;
        /// How far the picture of this frame is, at the last Advance, from the last input tick but one the clock gave to
        /// the last (1: at the last; under 0, to -1: before the last but one): what a picture between two ticks blends by
        /// (MatchOwnFighter), so that it moves by a frame's time in every frame (THE FRAME'S OWN TIME: Steady) and is
        /// never past the newest tick the room will step. It never goes back (the ahead may shrink, the line may hold the
        /// clock). 1 with no run: the newest place as it is.
        public double Fraction { get; private set; } = 1;
        public long RunStart => runStart;
        /// The newest seq the room has surely stepped with the tick this socket sent for it, -1 before the first. ack_seq alone
        /// does not say it: the room steps a tick that never came, or came late, with the last one it has. A snapshot that
        /// shows later ticks waiting and none come late does: they come in order, so all the run's before them were there.
        public long TookSeq { get; private set; } = -1;
        /// The newest seq of an INPUT sent in this run (NoteSent), RunStart - 1 before the first.
        public long NewestSent => newestSent;

        /// The first seq of the ticks the last Advance gave.
        public uint FirstSeq => firstSeq;
        /// The last Advance's ticks do not follow the tick before: a new INPUT run starts at FirstSeq.
        public bool NewRun => newRun;

        // Counts, for the tests and the report (an honest phone's network makes them all).
        public int Welcomes { get; private set; }
        /// A reconnect's WELCOME that gave another D (the design says it never does): the room's is taken.
        public int DChanges { get; private set; }
        /// A SNAPSHOT whose ack_seq is not its tick - D.
        public int DMismatches { get; private set; }
        public int PingsSent { get; private set; }
        /// PONGs that measured the line (its round trip and the room's clock).
        public int Pongs { get; private set; }
        /// PONGs that answer no PING of this socket (or after 30 s).
        public int PongsRefused { get; private set; }
        /// PONGs whose round trip has a stall of the phone in it: not a measure of the line.
        public int PongsStale { get; private set; }
        /// PONGs that waited on the line (A LINE THAT HOLDS): not a measure of it.
        public int PongsHeld { get; private set; }
        /// Times a PING of a run waited longer than the line takes: the input clock ran at the room's pace until its
        /// PONG came (A LINE THAT HOLDS).
        public int Holds { get; private set; }
        /// Times the room's clock was found to have moved (a stall it skipped, a restart).
        public int ClockResets { get; private set; }
        public int Stalls { get; private set; }
        /// Seqs never sent: the start, a stall or a jump went past them, or a frame longer than the most a frame
        /// gives (the room stepped them with the last input).
        public long SkippedTicks { get; private set; }
        /// Frames that owed more ticks than a frame gives (their oldest skipped) without being a stall.
        public int LongFrames { get; private set; }
        public int LateJumps { get; private set; }
        /// Jumps of THE LATE HOLD: the run's ticks came late with no queue, snapshot after snapshot, while the room had
        /// not stepped every seq sent.
        public int LateHoldJumps { get; private set; }
        public int EarlyRebases { get; private set; }
        /// Frames the clock was held back where the line at its best would bring its newest tick too early (THE LINE
        /// AT ITS BEST).
        public int BestLineHolds { get; private set; }
        /// The line's best round trip on this socket (THE LINE AT ITS BEST), ms; NaN before its HELLO's.
        public double RttBestMs => rttBest;
        /// Times the clock went over to a line that stays slower (A LINE THAT STAYS SLOWER).
        public int SlowerLines { get; private set; }

        /// The newest seq the clock may sample now (THE LINE AT ITS BEST); +inf while no snapshot or round trip says.
        public double BestLineMost(double nowMs)
        {
            if (!roomShown || double.IsNaN(rttBest)) return double.PositiveInfinity;
            return RoomShown(nowMs) + 1 + rttBest * perMs + BestLineMostTicks;
        }

        /// The newest seq a jump of THE LATE HOLD may take the clock to: where the line at its very best (the lowest
        /// round trip this socket measured, not the lowest of its last 16; the lowest since it stays slower: A LINE THAT
        /// STAYS SLOWER) brings it BestLineMostTicks before its step; +inf while no snapshot or round trip says.
        public double LowestLineMost(double nowMs)
        {
            if (!roomShown || double.IsNaN(rttLowest)) return double.PositiveInfinity;
            return RoomShown(nowMs) + 1 + (double.IsNaN(rttSlower) ? rttLowest : rttSlower) * perMs + BestLineMostTicks;
        }

        double RoomShown(double nowMs) => roomShownSeq + (nowMs - roomShownAt) * perMs * (1 - ShownSlack);
        /// Early rebases moved on by a later snapshot read in the same frame (THE EARLY REBASE).
        public int RebasesMoved { get; private set; }
        /// Early bits that rebased nothing: the room had not stepped past the newest tick of the run an early rebase
        /// replaced, whose ticks may still have been on the line (THE LINE AT ITS BEST).
        public int EarlyBitsOfTheRunBefore { get; private set; }
        /// The lowest round trip this socket measured (its HELLO and WELCOME's, its PONGs'), ms; NaN before the first.
        public double RttLowestMs => rttLowest;
        /// SNAPSHOTs made before the run's first INPUT reached the room: their byte 9 is about the run before.
        public int StaleSnapshots { get; private set; }
        public int Runs { get; private set; }
        public long TicksGiven { get; private set; }

        /// The room's tick now, with its fraction: PONG's tick + half a tick + half the round trip, smoothed, run on
        /// with the phone's clock. Before the first PONG, WELCOME's (its way here not counted). NaN before any WELCOME.
        public double TickNow(double nowMs) => tickKnown ? offset + nowMs * perMs : double.NaN;

        /// WHICH TICK THE ROOM STEPS NOW: NaN while the ticks come in time; else what leaves the phone at t (its ms) is
        /// there as the room steps the seq floor(LateLine + t x ticks a ms).
        public double LateLine { get; private set; } = double.NaN;

        /// The INPUT seq the design names for the phone's time now: tick_now + lead - D.
        public double TargetSeq(double nowMs) => TickNow(nowMs) + LeadTicks - d;

        // ------------------------------------------------------------------------------------- a match

        public MatchClock() => Reset();

        /// A new match: everything forgotten.
        public void Reset()
        {
            welcomed = false;
            d = 0;
            tickHz = MatchProtocol.TickHz;
            perMs = tickHz / 1000.0;
            snapEvery = 2;
            batch = 2;
            floorSeq = 0;
            rttSamples = 0;
            srtt = 0;
            rttLastCount = 0;
            rttLastNext = 0;
            tickKnown = false;
            tickGuessed = false;
            offset = 0;
            offsetSamples = 0;
            suspect = false;
            suspectOffset = 0;
            socketFirstPong = false;
            rttHello = double.NaN;
            bestCount = bestNext = 0;
            rttBest = double.NaN;
            rttLowest = double.NaN;
            roomShown = false;
            roomShownSeq = roomShownAt = 0;
            replacedNewest = long.MinValue;
            heldBack = comesLate = false;
            lateShare = 0;
            rttSlower = double.NaN;
            BestLineHolds = EarlyBitsOfTheRunBefore = SlowerLines = 0;
            pongHere = false;
            pongAt = pongPingAt = 0;
            heldRtt = double.NaN;
            holding = false;
            Array.Clear(pingWaiting, 0, PingRing);
            pingNext = 0;
            pinging = false;
            quickSent = 0;
            pingDue = 0;
            LateLine = double.NaN;
            syncing = false;
            running = false;
            pos = 0;
            posAt = 0;
            next = 0;
            lastGiven = TookSeq = -1;
            givenFrom = 0;
            runStart = 0;
            runLate = false;
            newestSent = -1;
            rate = 1;
            pace = 1;
            rebaseAt = double.NaN;
            upHeld = false;
            firstSentAt = double.NaN;
            heardAt = 0;
            queueAvg = 0;
            queueKnown = false;
            seen = false;
            lastSeen = 0;
            stallAt = double.NegativeInfinity;
            framed = false;
            frameAt = 0;
            steadyRead = double.NaN;
            steadyAt = steadyStep = steadyOff = 0;
            steadyCount = steadyOdd = 0;
            Fraction = 1;
            frameSamples = 0;
            frameMean = 1000.0 / tickHz;
            frameDev = 0;
            firstSeq = 0;
            newRun = false;
            Welcomes = DChanges = DMismatches = PingsSent = Pongs = PongsRefused = PongsStale = PongsHeld = ClockResets = 0;
            Holds = 0;
            Stalls = LateJumps = EarlyRebases = RebasesMoved = StaleSnapshots = Runs = LongFrames = 0;
            LateHoldJumps = lateHeld = 0;
            SkippedTicks = TicksGiven = 0;
        }

        /// A WELCOME 0x81 on a new socket; helloAtMs: when that socket's HELLO went (the phone's ms; NaN: not known),
        /// whose round trip is the line's before the socket's first PONG (A LINE THAT HOLDS). False for one this clock
        /// cannot run (a tick_hz, snap_every or input_batch of 0, or more than 8 ticks an INPUT): the room's codec makes
        /// none, so the session treats it as a broken room.
        public bool OnWelcome(in MatchWelcome w, double nowMs, double helloAtMs = double.NaN)
        {
            if (w.TickHz == 0 || w.SnapEvery == 0 || w.InputBatch == 0 || w.InputBatch > MatchProtocol.MaxInputTicks)
                return false;
            long dNow = (long)w.Tick + 1 - w.NextSeq;
            if (welcomed && dNow != d) DChanges++;      // the room's word decides when it steps a seq
            d = dNow;
            if (w.TickHz != tickHz) tickKnown = false;  // another tick rate: the estimate of the room's clock is void
            welcomed = true;
            Welcomes++;
            tickHz = w.TickHz;
            perMs = tickHz / 1000.0;
            snapEvery = w.SnapEvery;
            batch = w.InputBatch;
            // Everything before next_seq is stepped; everything the old socket sent past it the room forgot (its
            // queue goes when a socket goes), so this socket may send those seqs again.
            floorSeq = w.NextSeq;
            next = w.NextSeq;
            lastGiven = -1;
            // (a room that restarted steps seqs again: what it had for them before tells nothing of this socket's)
            TookSeq = -1;
            if (!tickKnown || tickGuessed)
            {
                // Before any round trip: the tick WELCOME gives, as if it took no time on the way (the first PONG
                // replaces it; a later WELCOME's is a better guess). Something to show the lobby's clock with.
                offset = w.Tick + HalfTick - nowMs * perMs;
                tickKnown = true;
                tickGuessed = true;
                offsetSamples = 0;
            }
            suspect = false;
            socketFirstPong = true;
            // The input clock waits for this socket's first PONG: the lead is half ITS round trip (a reconnect may
            // come over another network), averaged afresh from it.
            rttSamples = 0;
            rttLastCount = 0;
            rttLastNext = 0;
            double hello = nowMs - helloAtMs;
            rttHello = hello >= 0 && hello <= MaxRttMs ? hello : double.NaN;
            // The line at its best is this socket's (a reconnect may come over another network).
            bestCount = bestNext = 0;
            rttBest = rttLowest = double.NaN;
            if (!double.IsNaN(rttHello)) TakeBest(rttHello);
            roomShown = false;
            replacedNewest = long.MinValue;
            heldBack = comesLate = false;
            lateShare = 0;
            rttSlower = double.NaN;
            pongHere = false;
            heldRtt = double.NaN;
            holding = false;
            upHeld = false;
            firstSentAt = double.NaN;
            rebaseAt = double.NaN;
            running = false;
            syncing = true;
            newRun = false;
            rate = pace;
            queueKnown = false;
            Array.Clear(pingWaiting, 0, PingRing);
            LateLine = double.NaN;
            pinging = true;
            quickSent = 0;
            pingDue = nowMs;
            seen = true;
            lastSeen = nowMs;
            return true;
        }

        /// The socket closed (dropped, kicked, or left): nothing is due and no PING is sent until the next WELCOME.
        /// D, the round trip and the room's clock are kept for a reconnect.
        public void OnClosed(double nowMs)
        {
            Seen(nowMs);
            running = false;
            syncing = false;
            pinging = false;
            holding = false;
            upHeld = false;
            Array.Clear(pingWaiting, 0, PingRing);
        }

        // ------------------------------------------------------------------------------------- PING and PONG

        /// True when a PING 0x03 is due now: send it at once with phoneTime (the phone's clock in whole ms, kept to
        /// 32 bits: MatchCodec.WritePing). 4 in the first second of a socket, then every 2 s; and one at once, then every
        /// half second for a while, when the ticks come late (A LINE THAT STAYS SLOWER).
        public bool TryPing(double nowMs, out uint phoneTime)
        {
            phoneTime = 0;
            if (!pinging) return false;
            Seen(nowMs);
            if (nowMs < pingDue) return false;
            phoneTime = PhoneTime(nowMs);
            pingTime[pingNext] = phoneTime;
            pingAt[pingNext] = nowMs;
            pingWaiting[pingNext] = true;
            pingSeq[pingNext] = newestSent;
            pingSeqAt[pingNext] = newestSentAt;
            pingNext = (pingNext + 1) % PingRing;
            double every = quickSent < QuickPings - 1 ? QuickPingMs : PingMs;
            if (quickSent < QuickPings) quickSent++;
            // On the schedule (a late frame does not push the next PING later), but never two at once after a stall.
            pingDue += every;
            if (pingDue <= nowMs) pingDue = nowMs + every;
            PingsSent++;
            return true;
        }

        /// The phone_time a PING sent at nowMs carries: the phone's clock in whole ms, kept to 32 bits (it wraps
        /// after 49.7 days: the round trip is taken from the time the PING was sent, never from this number).
        public static uint PhoneTime(double nowMs) => unchecked((uint)(long)Math.Floor(nowMs));

        /// PONG 0x85: the phone_time of a PING of this socket and the room's tick when it answered. False when it
        /// answers no PING of this socket (or came after 30 s). The first one after a WELCOME starts the input clock.
        public bool OnPong(uint phoneTime, uint roomTick, double nowMs)
        {
            Seen(nowMs);
            int i = WaitingPing(phoneTime);
            if (i < 0)
            {
                PongsRefused++;
                return false;
            }
            pingWaiting[i] = false;
            double sentAt = pingAt[i];
            TellLate(pingSeq[i], pingSeqAt[i], sentAt, roomTick);
            double rtt = nowMs - sentAt;
            if (rtt < 0 || rtt > MaxRttMs)
            {
                PongsRefused++;
                return false;
            }
            bool quick = QuickPing(sentAt);
            if (rtt < rttSlower - LineSlack) ItselfAgain(rtt);
            if (!quick || rtt < rttBest) TakeBest(rtt);
            // The socket keeps the order: a PING sent before this one that is still waiting was never answered.
            for (int k = 0; k < PingRing; k++)
                if (pingWaiting[k] && pingAt[k] < sentAt) pingWaiting[k] = false;
            // Two PONGs that came together although their PINGs went apart were let through together by the line.
            bool together = pongHere && nowMs - pongAt < (sentAt - pongPingAt) / 2;
            pongHere = true;
            pongAt = nowMs;
            pongPingAt = sentAt;
            if (sentAt < stallAt)
            {
                // The phone itself stood still while this PING was out (or before it read the answer): the time is
                // not the line's. A start waits for the next one. (A PING sent by the call that found the stall left
                // after it.)
                PongsStale++;
                return true;
            }
            bool taken = comesLate && !together && StaysSlower(sentAt, rtt, nowMs);
            if (quick && !taken) return true;
            if (rtt > HeldAfterMs)
            {
                // It waited on the line (A LINE THAT HOLDS): no round trip, no room's clock, no start. Two in a row
                // that came apart and agree are the line's round trip now: the ones before are forgotten.
                if (together || double.IsNaN(heldRtt) || Math.Abs(rtt - heldRtt) > SlowerAgreeMs)
                {
                    heldRtt = together ? double.NaN : rtt;
                    PongsHeld++;
                    if (syncing) pingDue = nowMs;       // measure the line again at once: the run waits for it
                    return true;
                }
                rttLastCount = 0;
                rttLastNext = 0;
                TakeRtt(heldRtt);
            }
            Pongs++;
            heldRtt = double.NaN;
            // A socket's first round trip is no longer than its HELLO and WELCOME's, the line's a moment before.
            if (rttLastCount == 0 && rtt > rttHello) rtt = rttHello;
            // A slow answer (more than twice the round trip so far: a queue on one way) says little about which
            // way was slow: it moves the round trip, and the room's clock only as far as it is sure of: not at all.
            bool slow = rttSamples > 0 && rtt > 2 * srtt;
            TakeRtt(rtt);
            double half = rtt * perMs / 2;
            TakeClock(roomTick + HalfTick + half - nowMs * perMs, half, slow);
            if (syncing) Start(nowMs);
            // The line stays slower: at once to where a late jump goes, by the PONG's tick.
            else if (taken && running) LateHold(nowMs, (long)roomTick - d, 0);
            return true;
        }

        // The room had stepped roomTick as it read a PING sent at sentAt, and every INPUT before it, the newest of them seq,
        // which went at seqAt: late, or in time (WHICH TICK THE ROOM STEPS NOW).
        void TellLate(long seq, double seqAt, double sentAt, uint roomTick)
        {
            if (!running || seq < runStart) return;     // (no tick of this run's went before it)
            double line = roomTick + HalfTick + 1 - d - sentAt * perMs;
            LateLine = Math.Floor(line + seqAt * perMs) > seq ? line : double.NaN;
        }

        // One round trip of the line, for the line at its best: the lowest of the last 16, and of all (THE LINE AT ITS
        // BEST).
        void TakeBest(double rtt)
        {
            if (double.IsNaN(rttLowest) || rtt < rttLowest) rttLowest = rtt;
            if (rtt < rttSlower) rttSlower = rtt;
            bestRtt[bestNext] = rtt;
            bestNext = (bestNext + 1) % BestRing;
            if (bestCount < BestRing) bestCount++;
            rttBest = bestRtt[0];
            for (int i = 1; i < bestCount; i++)
                if (bestRtt[i] < rttBest) rttBest = bestRtt[i];
        }

        /// The ticks come late again and again: from now on the PONGs say whether the line stays slower (A LINE THAT STAYS
        /// SLOWER), with a PING at once unless one is on its way.
        void ComesLate(double nowMs)
        {
            if (comesLate) return;
            comesLate = true;
            lateFrom = nowMs;
            slowerFrom = double.NaN;
            for (int k = 0; k < PingRing; k++)
                if (pingWaiting[k]) return;
            if (pingDue > nowMs) pingDue = nowMs;
        }

        // A PING of SlowerMs, between those of every 2 s: its PONG says only whether the line stays slower.
        bool QuickPing(double sentAt) =>
            comesLate && sentAt >= lateFrom && (double.IsNaN(slowerFrom) || sentAt - slowerFrom < SlowerMs);

        // Round trips no further apart than this may be the same line's: a frame reads each a little later.
        double LineSlack => SlowerLeastMs + frameMean + 2 * frameDev;

        // The line that stayed slower is itself again: rtt is its round trip, the slower line's are forgotten.
        void ItselfAgain(double rtt)
        {
            rttSlower = double.NaN;
            rttSamples = rttLastCount = rttLastNext = 0;
            TakeRtt(rtt);
        }

        /// A PONG while the ticks come late, with those before it since they do (A LINE THAT STAYS SLOWER). True when they
        /// say that the line stays slower: the lowest of them is its round trip from now on.
        bool StaysSlower(double sentAt, double rtt, double nowMs)
        {
            if (sentAt >= lateFrom)
            {
                if (double.IsNaN(slowerFrom) || rtt > slowerFirst + SlowerRiseMs)
                {
                    slowerFrom = sentAt;
                    slowerFirst = slowerLow = slowerMost = rtt;
                    slowerDown = double.PositiveInfinity;
                }
                slowerLow = Math.Min(slowerLow, rtt);
                slowerMost = Math.Max(slowerMost, rtt);
                // (the way up's: a way down that is itself again brings no tick early)
                double over = slowerMost - rttLowest - (double.IsInfinity(slowerDown) ? 0 : slowerDown / perMs);
                if (over <= SlowerMostMs && sentAt - slowerFrom >= (over <= SlowerSoonMs ? SlowerMs : SlowerSureMs)
                    && slowerLow > rttBest + LineSlack)
                {
                    SlowerLines++;
                    comesLate = false;
                    rttSlower = slowerLow;
                    bestCount = bestNext = 0;
                    TakeBest(slowerLow);
                    rttSamples = rttLastCount = rttLastNext = 0;
                    TakeRtt(slowerLow);
                    return true;
                }
            }
            if (double.IsNaN(slowerFrom) || sentAt - slowerFrom < SlowerMs)
                pingDue = Math.Min(pingDue, Math.Max(nowMs, sentAt + SlowerPingMs));
            return false;
        }

        // One round trip of the line: into the smoothed one and the last 8.
        void TakeRtt(double rtt)
        {
            rttSamples++;
            srtt = rttSamples == 1 ? rtt : srtt + (rtt - srtt) / Math.Min(rttSamples, Smoothing);
            rttLast[rttLastNext] = rtt;
            rttLastNext = (rttLastNext + 1) % RttRing;
            if (rttLastCount < RttRing) rttLastCount++;
        }

        // The lowest of this socket's last 8 round trips; before the first, its HELLO and WELCOME's; NaN: neither.
        double LowestRtt()
        {
            if (rttLastCount == 0) return rttHello;
            double low = rttLast[0];
            for (int i = 1; i < rttLastCount; i++)
                if (rttLast[i] < low) low = rttLast[i];
            return low;
        }

        /// Whether a PING of the run waits longer than the line takes, or the snapshots have shown none of the run's
        /// ticks for that long (A LINE THAT HOLDS). As a hold starts, the input clock goes to the room's pace; as it
        /// ends, the queue's average starts afresh (what byte 9 said in it was the hold's).
        bool CheckHold(double nowMs)
        {
            bool h = false;
            if (running)
            {
                h = upHeld;
                double after = HeldAfterMs;
                for (int k = 0; k < PingRing && !h; k++) h = pingWaiting[k] && nowMs - pingAt[k] > after;
            }
            if (h && !holding)
            {
                Holds++;
                rate = pace;
            }
            else if (!h && holding) queueKnown = false;
            holding = h;
            return h;
        }

        int WaitingPing(uint phoneTime)
        {
            for (int i = 0; i < PingRing; i++)
                if (pingWaiting[i] && pingTime[i] == phoneTime) return i;
            return -1;
        }

        /// One PONG's estimate of the room's clock: tick_now = its tick + half a tick + half the round trip, which
        /// is right to within that half (the way there and the way back need not be equal) and half a tick (the
        /// room's tick is a whole one). Smoothed; a sample outside what the estimate allows is a sign that the room's
        /// clock moved (its loop skipped a stall, or it restarted), believed when the next PONG agrees with it.
        void TakeClock(double o, double half, bool slow)
        {
            bool fits = Math.Abs(o - offset) <= half + 1 + ClockSlackTicks;
            if (tickGuessed || (socketFirstPong && !fits))
            {
                if (!tickGuessed)
                {
                    ClockResets++;
                    roomShown = false;
                }
                SetClock(o);
            }
            else if (!fits)
            {
                if (suspect && Math.Abs(o - suspectOffset) <= half + 1 + ClockSlackTicks)
                {
                    ClockResets++;
                    roomShown = false;
                    SetClock(o);
                }
                else
                {
                    suspect = true;
                    suspectOffset = o;
                }
            }
            else
            {
                suspect = false;
                if (!slow)
                {
                    offsetSamples++;
                    offset += (o - offset) / Math.Min(offsetSamples, Smoothing);
                }
            }
            socketFirstPong = false;
        }

        void SetClock(double o)
        {
            offset = o;
            offsetSamples = 1;
            tickKnown = true;
            tickGuessed = false;
            suspect = false;
        }

        // ------------------------------------------------------------------------------------- SNAPSHOT byte 9

        /// SNAPSHOT 0x82's tick, ack_seq and queue byte (QueueFlags).
        public void OnSnapshot(MatchSnapshot s, double nowMs) => OnSnapshot(s.Tick, s.AckSeq, s.Queue, nowMs);

        /// SNAPSHOT 0x82's tick, ack_seq and queue byte (QueueFlags).
        public void OnSnapshot(uint tick, uint ackSeq, byte queue, double nowMs)
        {
            Seen(nowMs);
            if (welcomed)
            {
                // The room's clock as the snapshots show it: the seq it stepped on the snapshot's tick, the most any
                // showed (THE LINE AT ITS BEST).
                double shown = (long)tick - d;
                double after = roomShown ? RoomShown(nowMs) - shown : 0;
                if (after < slowerDown) slowerDown = Math.Max(0, after);
                if (!roomShown || after <= 0)
                {
                    roomShownSeq = shown;
                    roomShownAt = nowMs;
                    roomShown = true;
                }
            }
            if (ackSeq == MatchProtocol.NoSeq) return;
            long ack = ackSeq;
            // ack_seq is the seq the room stepped on the snapshot's tick: tick - D (SEQ AND TICK MOVE TOGETHER).
            if (welcomed && (long)tick - ack != d) DMismatches++;
            if (!running) return;
            int q = queue & QueueFlags.CountMask;
            if (nowMs == rebaseAt && newestSent < runStart && (queue & (QueueFlags.Early | QueueFlags.Late)) == 0)
            {
                // Read in the frame whose snapshot rebased, after it (a slow phone reads a frame's snapshots at once:
                // the one that rebased may have waited most of a frame): the room's clock as this one shows it is the
                // nearer. The run, none of it sent yet, goes by it, and on after what the room holds by it.
                RebasesMoved++;
                double x = RebaseTarget(ack);
                if (x + batch - 1 > pos) pos = x + batch - 1;
                long from = Phased(ack + q + 1);
                if (from > next)
                {
                    SkippedTicks += from - next;
                    next = from;
                    runStart = from;
                    newestSent = from - 1;
                }
                return;
            }
            if (ack < runStart && !(runLate && (queue & QueueFlags.Early) != 0))
            {
                // Made before the run's first INPUT reached the room: byte 9 tells of the run before (a stall, a
                // jump). Acting on it again would undo what the jump just did. (But for an early bit after a run whose
                // ticks came late: it is this run's, and the line was itself again as it began.)
                StaleSnapshots++;
                return;
            }
            if (q > 0 && ack >= givenFrom && (queue & (QueueFlags.Late | QueueFlags.Early)) == 0) TookSeq = Math.Max(TookSeq, ack);
            if (q > 0 && (queue & QueueFlags.Late) == 0) LateLine = double.NaN;
            if ((queue & QueueFlags.Late) != 0 && ack >= newestSent)
            {
                // Behind: the room has stepped every seq the phone sent. The next seq it steps is ack + 1; an INPUT
                // sent now reaches it a round trip after the snapshot left (the snapshot's way here, the INPUT's way
                // there), and 2 ticks of lead on top.
                LateJumps++;
                Run(nowMs, ack + 1 + srtt * perMs + LeadMarginTicks, false);
                return;
            }
            if ((queue & QueueFlags.Early) != 0)
            {
                // Ahead: the room dropped ticks as early. It holds the ones up to ack + queue: go on from the next,
                // when the room's clock as this snapshot shows it reaches it (the line at its best on: never past it),
                // and an INPUT sent then reaches the room as the queue it holds runs down to what the lead keeps. A
                // later snapshot read in the same frame moves it on (rebaseAt). The room's clock is no further on than
                // this snapshot shows it (THE LINE AT ITS BEST: a room that stood still).
                roomShownSeq = ack;
                roomShownAt = nowMs;
                roomShown = true;
                if (ack < replacedNewest && At(nowMs) <= BestLineMost(nowMs))
                {
                    // The room has not stepped past the newest tick of the run an early rebase replaced: its ticks may
                    // still be on the line, dropped as they arrive. This run's went where the line at its best keeps
                    // them in time, and going back over them would send them twice (THE LINE AT ITS BEST). But the clock
                    // past that place: the room stood still again, and this run's own ticks come early too.
                    EarlyBitsOfTheRunBefore++;
                    return;
                }
                EarlyRebases++;
                if (newestSent > replacedNewest) replacedNewest = newestSent;
                // The line is faster than its round trips of late say (a way up slow for longer than the 16 remember,
                // drained): its best is the lowest this socket measured again (THE LINE AT ITS BEST).
                if (!double.IsNaN(rttSlower)) ItselfAgain(rttLowest);
                if (!double.IsNaN(rttLowest)) TakeBest(rttLowest);
                Run(nowMs, RebaseTarget(ack), true, ack + q + 1);
                rebaseAt = nowMs;
                return;
            }
            // The room has the run's ticks: some wait in its queue, or one came late. None for longer than the line
            // takes since the run's first INPUT went: the way up holds (A LINE THAT HOLDS).
            if (q > 0 || (queue & QueueFlags.Late) != 0) heardAt = nowMs;
            upHeld = !double.IsNaN(firstSentAt) && nowMs - Math.Max(heardAt, firstSentAt) > HeldAfterMs;
            // While the line holds, byte 9 tells of what the hold kept from the room: the clock keeps the room's pace.
            if (CheckHold(nowMs))
            {
                lateHeld = 0;
                return;
            }
            // The run's ticks come late and none waits in the room's queue, snapshot after snapshot (THE LATE HOLD).
            bool late = (queue & QueueFlags.Late) != 0;
            lateShare += ((late ? 1 : 0) - lateShare) / LateSmoothing;
            if (lateShare < LateShareEnds) comesLate = false;
            else if (late && heldBack && lateShare >= LateShareStarts) ComesLate(nowMs);
            if (q > 0) lateHeld = 0;
            else if (late && ++lateHeld >= LateHeldSnapshots)
            {
                ComesLate(nowMs);
                if (LateHold(nowMs, ack, LateStepTicks)) return;
            }
            queueAvg = queueKnown ? queueAvg + (q - queueAvg) / Smoothing : q;
            queueKnown = true;
            double band = RateFor(queueAvg - (QueueTarget - 2)) - 1;
            if (Math.Abs(band) < MaxTrim)
            {
                // Inside the band, what the band adds is what the room's pace by the phone's clock still lacks (THE
                // PHONE'S OWN CLOCK): a snapshot's share of PaceLearnMs of it goes into the pace.
                pace += band * snapEvery * 1000.0 / tickHz / PaceLearnMs;
                if (pace > 1 + PaceMost) pace = 1 + PaceMost;
                else if (pace < 1 - PaceMost) pace = 1 - PaceMost;
            }
            rate = pace + band;
            if (rate > 1 + MaxTrim) rate = 1 + MaxTrim;
            else if (rate < 1 - MaxTrim) rate = 1 - MaxTrim;
        }

        /// Where an early rebase's run goes by the snapshot whose ack_seq is ack: the room's clock as the snapshot
        /// shows it the line's best round trip on (never past it: THE LINE AT ITS BEST), and the lead's 2 ticks (THE
        /// EARLY REBASE).
        double RebaseTarget(long ack)
        {
            double low = double.IsNaN(rttBest) ? LowestRtt() : rttBest;
            return ack + 1 + (double.IsNaN(low) ? srtt : low) * perMs + LeadMarginTicks;
        }

        /// THE LATE HOLD's jump, at the snapshot whose ack_seq is ack: on from where the clock is now by step ticks
        /// (LateStepTicks), or to where a late jump goes (ack + 1 + the round trip + 2, the run's first INPUT there) when
        /// that is further, as a forward run; never past LowestLineMost (less the ahead: as Advance holds the clock to the
        /// line at its best). False, and nothing done, where that moves the clock half a tick or less: the band goes on.
        bool LateHold(double nowMs, long ack, double step)
        {
            double at = At(nowMs);
            double to = Math.Max(at + step, ack + 1 + srtt * perMs + LeadMarginTicks + batch - 1);
            double most = LowestLineMost(nowMs) - Ahead;
            if (double.IsInfinity(most)) return false;  // (never: a run has a round trip, and the room was shown)
            if (to > most) to = most;
            if (!(to > at + 0.5)) return false;
            LateHoldJumps++;
            Run(nowMs, to - (batch - 1), false);
            runLate = true;
            return true;
        }

        // Where the sampling position is at nowMs.
        double At(double nowMs) => nowMs > posAt ? pos + (nowMs - posAt) * perMs * rate : pos;

        /// The seq at or after s whose tick is the first the room steps after a snapshot, when an INPUT's ticks are a
        /// whole number of snapshots' (WHERE AN INPUT STARTS); s itself when they are not.
        long Phased(long s)
        {
            if (batch % snapEvery != 0) return s;
            long r = (s + d - 1) % snapEvery;
            if (r < 0) r += snapEvery;
            return r == 0 ? s : s + snapEvery - r;
        }

        /// The input clock's speed for a smoothed queue of INPUTs of 2 ticks from a 60 FPS phone (THE QUEUE'S BAND:
        /// a longer INPUT's and a slower phone's come here less what QueueTarget adds to 2): 2 % faster at 1 and
        /// under, 60 Hz at 2, 2 % slower at 3 and over, in proportion between.
        public static double RateFor(double queue)
        {
            double mid = (QueueLow + QueueHigh) / 2;
            double e = (mid - queue) / (mid - QueueLow);
            if (e > 1) e = 1;
            else if (e < -1) e = -1;
            return 1 + MaxTrim * e;
        }

        // ------------------------------------------------------------------------------------- the input clock

        /// The input ticks due now: seqs FirstSeq .. FirstSeq + n - 1 (NewRun when FirstSeq does not follow the last
        /// tick given). Sample the input once for each, oldest first. 0 before the first PONG after a WELCOME. Call it
        /// once a frame, also before the WELCOME: its gaps are the phone's frames (THE FRAME'S SWING).
        public int Advance(double nowMs)
        {
            newRun = false;
            Seen(nowMs);
            Frame(nowMs);
            if (!running)
            {
                Fraction = 1;
                return 0;
            }
            CheckHold(nowMs);
            double dt = nowMs - posAt;
            if (dt > 0)
            {
                pos += dt * perMs * rate;
                posAt = nowMs;
            }
            double ahead = Ahead;
            // Never further ahead than the line at its best brings a tick in time (THE LINE AT ITS BEST).
            double best = BestLineMost(nowMs) - ahead;
            heldBack = pos > best;
            if (heldBack)
            {
                pos = best;
                BestLineHolds++;
            }
            double at = pos + ahead + Whole;
            long last = (long)Math.Floor(at);
            double shown = at + (Steady(nowMs) - nowMs) * perMs * rate;     // the picture's own place on the clock
            if (last < next)
            {
                Fraction = Math.Max(Fraction, Math.Min(shown - (next - 1), 1));
                return 0;
            }
            Fraction = lastGiven >= 0 ? Math.Max(shown - last, lastGiven + Fraction - last) : shown - last;
            Fraction = Math.Max(-1, Math.Min(Fraction, 1));
            // A frame gives at most a stall's ticks, one INPUT and the ahead (never a flood: a stall started a new run
            // already, and a run starts with at most input_batch ticks and the ahead due). A longer frame that is no
            // stall skips its oldest ticks: they would come late behind newer ones, and the room steps a tick that never
            // came with the newest input it has, held.
            long most = StallTicks + batch + (long)Math.Ceiling(ahead);
            if (last - next + 1 > most)
            {
                LongFrames++;
                long to = Phased(last - most + 1);
                SkippedTicks += to - next;
                next = to;
            }
            firstSeq = (uint)next;
            newRun = lastGiven < 0 || next != lastGiven + 1;
            if (newRun) givenFrom = next;
            int n = (int)(last - next + 1);
            next = last + 1;
            lastGiven = last;
            TicksGiven += n;
            return n;
        }

        /// THE FRAME'S OWN TIME. The screen shows the frames evenly (vsync), but the phone reads its clock in each a little
        /// sooner or later, a millisecond or two: a picture placed by the time as read would tremble by that much of its way
        /// (4.6 m/s: half a centimetre a millisecond). So the time of a frame is where the frames before say it is: a frame's
        /// length (FrameLength: what the last SteadyFrames say) on from the last, or several (frames left out), drawn by
        /// SteadyPull of the way toward the time as read, less SteadyDev deviations, so that the ticks due by then were given;
        /// never past the time as read. A reading farther off than SteadyFar of a frame is passed over, the third in a row
        /// counts. The time as read before SteadyFrames, and from a pause on.
        double Steady(double nowMs)
        {
            double gap = nowMs - steadyRead;
            if (gap <= 0) return Math.Min(steadyAt - SteadyDev * steadyOff, nowMs);
            steadyRead = nowMs;
            if (!(gap <= FrameCeilingMs)) steadyCount = 0;
            else steadyGaps[steadyCount++ % SteadyFrames] = gap;
            if (steadyCount < SteadyFrames)
            {
                steadyStep = 0;
                steadyOdd = 0;
                steadyAt = nowMs;
                return nowMs;
            }
            double step = FrameLength();
            if (Math.Abs(step - steadyStep) <= SteadyOther * steadyStep) steadyStep += (step - steadyStep) * SteadyPull;
            else steadyStep = step;             // (the screen's rate changed)
            double p = steadyAt + steadyStep * Math.Max(1, Math.Round((nowMs - steadyAt) / steadyStep)), e = nowMs - p;
            steadyAt = p;
            if (Math.Abs(e) <= SteadyFar * steadyStep)
            {
                steadyOdd = 0;
                steadyAt += SteadyPull * e;
                steadyOff += (Math.Abs(e) - steadyOff) * SteadyPull / 2;
            }
            else if (++steadyOdd == 3)
            {
                steadyOdd = 0;
                steadyAt = nowMs;
            }
            return Math.Min(steadyAt - SteadyDev * steadyOff, nowMs);
        }

        // The length of a frame: the last SteadyFrames gaps over the frames in them, a gap being as many as it has of the
        // middle one's length (of a short one's, where the middle one is a frame and one left out).
        double FrameLength()
        {
            for (int i = 0; i < SteadyFrames; i++)
            {
                double g = steadyGaps[i];
                int k = i;
                for (; k > 0 && steadySorted[k - 1] > g; k--) steadySorted[k] = steadySorted[k - 1];
                steadySorted[k] = g;
            }
            double one = steadySorted[SteadyFrames / 2], few = steadySorted[SteadyFrames / 4], sum = 0, n = 0;
            if (one > few * 1.35) one = few;
            for (int i = 0; i < SteadyFrames; i++)
            {
                sum += steadyGaps[i];
                n += Math.Max(1, Math.Round(steadyGaps[i] / one));
            }
            return sum / n;
        }

        const int SteadyFrames = 16;
        const double SteadyPull = 0.1, SteadyFar = 0.4, SteadyOther = 0.06, SteadyDev = 2;
        readonly double[] steadyGaps = new double[SteadyFrames], steadySorted = new double[SteadyFrames];
        double steadyRead = double.NaN, steadyAt, steadyStep, steadyOff;
        int steadyCount, steadyOdd;

        /// One more frame (Advance's call): its gap goes into the frame estimate unless it is no frame
        /// (FrameCeilingMs). The first 8 are averaged, then each moves the estimate 1/8 of the way, as the round trip's
        /// do.
        void Frame(double nowMs)
        {
            if (framed && nowMs > frameAt)
            {
                double gap = nowMs - frameAt;
                if (gap <= FrameCeilingMs)
                {
                    frameSamples++;
                    if (frameSamples == 1)
                    {
                        frameMean = gap;
                        frameDev = 0;
                    }
                    else
                    {
                        int k = Math.Min(frameSamples, Smoothing);
                        frameDev += (Math.Abs(gap - frameMean) - frameDev) / k;
                        frameMean += (gap - frameMean) / k;
                    }
                }
            }
            if (!framed || nowMs > frameAt) frameAt = nowMs;
            framed = true;
        }

        /// An INPUT went: newestSeq is its newest tick's seq (its seq + count - 1).
        public void NoteSent(uint newestSeq)
        {
            if (newestSeq > newestSent)
            {
                newestSent = newestSeq;
                newestSentAt = lastSeen;
            }
            if (double.IsNaN(firstSentAt)) firstSentAt = lastSeen;
        }

        /// Every call says the phone runs. A gap of more than StallMs is a stall: the phone stood still (the app
        /// paused, a frame far longer than its others; a slow phone's every frame is none: THE FRAME'S SWING). The
        /// ticks it missed are not sent: the input clock starts again at the seq for the room's tick now plus its lead,
        /// unless it is ahead of that already.
        void Seen(double nowMs)
        {
            if (seen && nowMs - lastSeen > StallMs)
            {
                Stalls++;
                stallAt = nowMs;
                if (running)
                {
                    double target = TargetSeq(nowMs);
                    if (Math.Ceiling(target - Whole) > next) Run(nowMs, target, false);
                    else posAt = nowMs;     // ahead of the target even so: the stalled time is not made up
                }
            }
            if (!seen || nowMs > lastSeen) lastSeen = nowMs;
            seen = true;
        }

        /// The first PONG after a WELCOME: the run starts at the seq the design names, tick_now + lead - D.
        void Start(double nowMs)
        {
            syncing = false;
            Run(nowMs, TargetSeq(nowMs), false);
        }

        /// A new run whose first INPUT has the seq x names (the next whole seq at or after it) and leaves when x
        /// reaches it: the clock is input_batch - 1 ticks past x (and Advance samples the ahead past that). Never
        /// before this socket's WELCOME.next_seq; never back over seqs this socket sent (it goes on from the next at
        /// once), but for an early rebase (back: the room dropped them): that one goes on from `from`, the seq after
        /// what the room holds, its first INPUT leaving when x reaches it (THE EARLY REBASE).
        void Run(double nowMs, double x, bool back, long from = 0)
        {
            rebaseAt = double.NaN;
            long lo = back ? Math.Max(floorSeq, from) : Math.Max(floorSeq, next);
            if (!double.IsFinite(x)) x = lo;            // (never: a run needs a round trip; but never a cast of NaN)
            long k0 = back ? lo : (long)Math.Ceiling(x - Whole);
            if (k0 < lo)
            {
                k0 = lo;
                x = lo;
            }
            // (its first INPUT still leaves as x reaches k0: a seq it passes over is stepped as a missing one)
            k0 = Phased(k0);
            if (k0 > next) SkippedTicks += k0 - next;
            Runs++;
            running = true;
            syncing = false;
            pos = x + batch - 1;
            posAt = nowMs;
            next = k0;
            runStart = k0;
            runLate = false;
            newestSent = k0 - 1;
            // at the room's pace again: the queue the clock steered by was the run before's
            rate = pace;
            queueKnown = false;
            upHeld = false;
            firstSentAt = double.NaN;
            heardAt = nowMs;
            lateHeld = 0;
        }
    }
}
