// Combat lane, EditMode: Assets/WolfArena/Tests/Game/Fighters/JumpSoundTests.cs. A jump's sound in an offline match:
// fighter.gd _physics_process plays "jump" (-9 dB) where the body stands as it takes off, then tells the model
// (on_jump): the player's and every bot's, once a jump, as loud as the online match's (OnlineFighters.JUMP_DB). None for
// the button held through the air, for a jump that only stands up from a crouch, nor while the heal keeps the body down.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.Online;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game.Tests
{
    public sealed class JumpSoundTests : ArenaFightFixture
    {
        static readonly string[] None = { };
        static readonly string[] OneJump = { "PlayAt jump " + OnlineFighters.JUMP_DB.ToString(CultureInfo.InvariantCulture) };

        List<string> Heard(string sound) => audio.Calls.Where(c => c.Contains(" " + sound + " ")).ToList();

        // the player on the floor at a run, its sounds so far forgotten
        Player Running()
        {
            Player p = arena.Player;
            p.MoveDir = new Vector2(0f, 1f);
            for (int i = 0; i < 20; i++)
                p.Tick();
            Assert.That(p.Motion.OnFloor, Is.True);
            Assert.That(p.Motion.Velocity.Length(), Is.GreaterThan(2f), "at a run");
            audio.Calls.Clear();
            audio.Placed.Clear();
            return p;
        }

        [Test]
        public void ThePlayersJumpIsHeardOnceWhereItLeavesTheFloor()
        {
            Player p = Running();
            GVec3 from = GodotSpace.ToGodot(p.transform.position);
            p.DoJump();
            Assert.That(Heard("jump"), Is.EqualTo(None), "the button alone: nothing before the tick that jumps");
            p.Tick();
            Assert.That(p.Motion.OnFloor, Is.False, "it took off");
            Assert.That(Heard("jump"), Is.EqualTo(OneJump), "the online match's sound, as loud");
            (string name, GVec3 at, double reach) = audio.Placed.Single(s => s.Name == "jump");
            Assert.That(at.DistanceTo(from), Is.LessThan(1e-4f), name + " where the body stood as it took off");
            Assert.That(reach, Is.EqualTo(90.0), "heard as far as the landing (fighter.gd's play_at)");

            int air = 0;
            for (; air < 120 && !p.Motion.OnFloor; air++)
            {
                p.DoJump();                              // (held: asked again every tick of the flight)
                p.Tick();
            }
            Assert.That(air, Is.InRange(20, 119), "back on the floor");
            Assert.That(Heard("jump"), Is.EqualTo(OneJump), "one jump, one sound");
            Assert.That(Heard("land").Count, Is.EqualTo(1), "and the landing's own");
            p.DoJump();
            p.Tick();
            Assert.That(Heard("jump").Count, Is.EqualTo(2), "the next jump's own");
        }

        [Test]
        public void AJumpThatDoesNotLeaveTheFloorIsNotHeard()
        {
            Player p = Running();
            p.MoveDir = Vector2.zero;
            Assert.That(p.ToggleCrouch(), Is.True);
            for (int i = 0; i < 40; i++)
                p.Tick();
            p.DoJump();
            p.Tick();
            Assert.That(p.Motion.Stance, Is.EqualTo(MotionStance.Stand), "from a crouch the jump stands up");
            Assert.That(p.Motion.OnFloor, Is.True);
            Assert.That(Heard("jump"), Is.EqualTo(None), "and is not heard");

            for (int i = 0; i < 40; i++)
                p.Tick();
            p.TakeDamage(40.0, "zone", null, p.transform.position, "zone");
            Assert.That(p.StartHeal(), Is.True, "a medkit in hand");
            p.DoJump();
            p.Tick();
            Assert.That(p.Motion.OnFloor, Is.True, "the heal keeps it on the floor");
            Assert.That(Heard("jump"), Is.EqualTo(None));
            p.CancelHeal();
            p.DoJump();
            p.Tick();
            Assert.That(Heard("jump"), Is.EqualTo(OneJump), "the heal over: heard again");
        }

        [Test]
        public void ABotsJumpsAreHeardOnceEachWhereItLeavesTheFloor()
        {
            Player p = arena.Player;
            p.EndlessHp = true;                          // (the round goes on)
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Bot b = BotAhead(15f);
            b.EndlessHp = true;
            b.Configure(2, p);                           // HARD: a hop at one turn of its strafe in four, on its feet
            int jumps = 0;
            for (int t = 0; t < 7200 && jumps < 3; t++)  // (2 minutes: about one jump every 5 s)
            {
                bool floor = b.Motion.OnFloor;
                GVec3 from = GodotSpace.ToGodot(b.transform.position);
                audio.Calls.Clear();
                audio.Placed.Clear();
                now += FighterMotion.Dt;
                b.Tick();
                bool off = floor && !b.Motion.OnFloor && b.Motion.Velocity.y > 0f;
                Assert.That(Heard("jump"), Is.EqualTo(off ? OneJump : None), "tick " + t + (off ? ": the bot took off" : ": no take-off"));
                if (!off)
                    continue;
                jumps++;
                Assert.That(audio.Placed.Single(s => s.Name == "jump").At.DistanceTo(from), Is.LessThan(1e-4f), "where the bot stood");
            }
            Assert.That(jumps, Is.EqualTo(3), "a HARD bot in a fight jumps now and then");
        }
    }
}
