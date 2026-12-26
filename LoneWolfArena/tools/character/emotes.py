"""The twelve emotes, for every body of the game: written here as keyframes on the characters' own 53 bones
(30 pictures a second, in place) and packed into Unity/Assets/WolfArena/Resources/Art/character/emotes.bytes
(emotes_pack.py: the turns of the bones, read by Core.Rules/Character/EmoteMoves.cs). Every movement is this
project's own: no recorded motion, nothing copied from a dance, a film, a sport or a game, so the clips are ours
(CC0 like the character).

  emote_wave      2.4 s   the weight goes onto one leg, the whole right arm swings up and waves high
  emote_come      2.3 s   both hands call the others here, twice, then open: well?
  emote_clap      2.5 s   three claps, the last one from far out
  emote_laugh     3.7 s   bent over, a hand on the belly, a finger pointing
  emote_salute    2.1 s   heels together, the hand to the brow, down again
  emote_dhol      6.0 s   loop: drums in the air, shoulders bounce, one knee up, a turn (120 beats a minute)
  emote_rain      6.0 s   loop: stamps in a puddle, then arms wide and the face to the sky
  emote_champion  3.6 s   a jump, both fists, then he stands with folded arms
  emote_sixer     3.4 s   a ball hit high with an unseen bat, a hand over the eyes after it, one arm straight up
  emote_kick      3.2 s   both fists on unseen handle bars, two kicks down on the starter, the throttle opened three times
  emote_thok      2.8 s   a slap on each thigh as that knee comes up, arms wide, both hands call: come on
  emote_swag      2.6 s   the shoulder brushed off twice, the collar set, open arms and a shrug

How it is made: a pose function for each clip gives the hips, the chest, the look, the feet (planted, or on a step's
arc: a planted foot's ball never moves) and the wrists with the palms' directions; the arms and legs are solved exactly
(animlib.two_bone), the collar bone goes along with a raised arm, half of the hand's turn is the forearm's.

Run headless (Blender 5):
  blender -b --factory-startup -P tools/character/emotes.py -- [--only a,b] [--out X.bytes] [--glb X.glb] [--npz X.npz] [--no-export]
(--glb keeps the GLB the keys are packed from; else it goes with the temporary folder).
The strips, the measures of feet and hands on every body and the wheel's pictures: emotes_look.py reads the --npz file."""
import math
import os
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bpy  # noqa: E402
import emotes_pack  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

import anim_extra as AE  # noqa: E402
import animate as AN  # noqa: E402
import animlib as A  # noqa: E402
from animlib import lerp, rot, smooth  # noqa: E402

FPS = 30
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJECT, "Unity", "Assets", "WolfArena", "Resources", "Art", "character", "emotes.bytes")
X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
TAU = 2 * math.pi

# hands: the fingers' curls (three joints each) and the thumb's (animlib.Pose.fingers), and how far they spread
RELAX = ({"index": (10, 14, 9), "middle": (13, 18, 11), "ring": (16, 20, 12), "pinky": (19, 22, 13)}, (4, 10, 6), 0.0)
FLAT = ({"index": (1, 2, 1), "middle": (1, 2, 1), "ring": (1, 2, 1), "pinky": (2, 3, 2)}, (-12, 6, 4), -2.0)
OPEN = ({"index": (2, 5, 3), "middle": (4, 7, 4), "ring": (5, 8, 5), "pinky": (6, 9, 6)}, (-22, 2, 0), 7.0)
FIST = ({"index": (80, 95, 58), "middle": (85, 95, 58), "ring": (88, 95, 58), "pinky": (90, 95, 58)}, (45, 38, 30), 0.0)
POINT = ({"index": (2, 3, 2), "middle": (78, 92, 55), "ring": (84, 94, 56), "pinky": (88, 95, 56)}, (40, 36, 28), 0.0)
CALL = ({"index": (52, 48, 26), "middle": (58, 52, 28), "ring": (62, 55, 30), "pinky": (66, 56, 30)}, (6, 14, 10), 3.0)
STICK = ({"index": (58, 72, 40), "middle": (70, 80, 46), "ring": (76, 84, 48), "pinky": (80, 86, 50)}, (38, 30, 22), 0.0)


# ============================================================================= curves
def K(t, *keys):
    """A curve through keys (time, value[, stop]): AE.spline (stop False: it goes through without stopping)."""
    return AE.spline(list(keys), t)


def V(*v):
    return Vector(v)


def bump(t, at, before, after):
    """0 .. 1 at `at` .. 0: up in `before` s, down in `after` s."""
    if t < at:
        return smooth(1.0 - (at - t) / before) if before > 0 else 0.0
    return smooth(1.0 - (t - at) / after) if after > 0 else 0.0


def ramp(t, a, b):
    return smooth((t - a) / (b - a))


def hand_mix(a, b, w):
    """Between two hands (curls, thumb, spread)."""
    w = max(0.0, min(1.0, w))
    return (AE.lerp_curls(a[0], b[0], w), tuple(lerp(p, q, w) for p, q in zip(a[1], b[1])), lerp(a[2], b[2], w))


class Follow:
    """A damped spring that runs after a curve: the lag and the little overshoot of a head or of loose cloth-like parts.
    `fn` t -> float; sampled at 240 Hz; a loop is run twice so that its end meets its start."""

    def __init__(self, fn, seconds, hz=3.2, damp=0.62, loop=False):
        self.dt, self.n = 1.0 / 240.0, int(round(seconds * 240)) + 1
        w = TAU * hz
        x, v = fn(0.0), 0.0
        rounds = 3 if loop else 1
        for _ in range(rounds):
            self.y = []
            for i in range(self.n):
                self.y.append(x)
                a = w * w * (fn(min(i * self.dt, seconds)) - x) - 2 * damp * w * v
                v += a * self.dt
                x += v * self.dt
            if loop:
                x = self.y[-1]

    def __call__(self, t):
        u = max(0.0, min(self.n - 1.0001, t / self.dt))
        i = int(u)
        return lerp(self.y[i], self.y[min(i + 1, self.n - 1)], u - i)


# ============================================================================= the body
def turn3(lean, side, turn):
    """lean > 0: forward, side > 0: to his left, turn > 0: to his left."""
    return rot(Z, turn) @ rot(Y, side) @ rot(X, lean)


def body(pose, pos, hips, chest, look, up=(0.0, 0.0), fore=(0.0, 0.0)):
    """The hips' place (from their rest) and turn, the chest's turn against them, the head's in the room (but for the hips'
    turn about up), each (lean, side, turn) in degrees; `up`, `fore`: the left and the right shoulder raised / brought forward."""
    pose.set_pelvis(AN.PELVIS_REST + Vector(pos), turn3(*hips))
    lean, side, turn = chest
    for n, k in (("spine_01", 0.30), ("spine_02", 0.34), ("spine_03", 0.36)):
        pose.set_delta(n, turn3(lean * k, side * k, turn * k))
    pose.fk()
    C = pose.P["spine_03"].to_3x3() @ A.REST["spine_03"].to_3x3().inverted()
    H = rot(Z, hips[2]) @ turn3(*look)
    R = (C.inverted() @ H).to_quaternion()
    one = Quaternion((1, 0, 0, 0))
    pose.set_delta("neck_01", one.slerp(R, 0.42).to_matrix())
    pose.set_delta("head", one.slerp(R, 0.58).to_matrix())
    pose.base_clav = {"l": (up[0], fore[0]), "r": (up[1], fore[1])}
    for s in "lr":
        clav(pose, s, *pose.base_clav[s])
    pose.fk()


def clav(pose, s, up, fore):
    k = 1.0 if s == "l" else -1.0
    pose.set_delta("clavicle_" + s, rot(Y, -k * up) @ rot(Z, -k * fore))


def chest(pose):
    """Maps a place given for a man standing straight to where it is on this chest (and `turn`: a direction)."""
    return AE.chest_frame(pose)


def hips(pose):
    """The same for the hips."""
    D = pose.P["pelvis"].to_3x3() @ A.REST["pelvis"].to_3x3().inverted()
    return AE.mat(D, pose.head("pelvis") - D @ (AN.PELVIS_REST + Vector((0, 0, STAND_Z))))


def arm(pose, s, wrist, elbow, f, p, hand, frame=None, twist=0.5, free=True):
    """One arm: the wrist's place, which way the elbow looks (from the middle of the arm), the hand's direction f and the
    palm's p, all in `frame` (the chest's unless another is given; False: the room), and the fingers. The collar bone goes
    along with a raised or a crossed arm (`free`), and `twist` of the hand's turn about the forearm is the forearm's own."""
    F = chest(pose) if frame is None else (Matrix.Identity(4) if frame is False else frame)
    F3 = F.to_3x3()
    W, e = F @ Vector(wrist), (F3 @ Vector(elbow)).normalized()
    up, lo = "upperarm_" + s, "lowerarm_" + s

    def solve():
        S = pose.head(up)
        pose.two_bone(up, lo, W, (S + W) * 0.5 + e * 0.6)
    if free:
        clav(pose, s, *pose.base_clav[s])
        pose.fk()
        solve()
        C3 = chest(pose).to_3x3()
        u = (C3.inverted() @ (pose.head(lo) - pose.head(up))).normalized()
        k = 1.0 if s == "l" else -1.0
        el = math.degrees(math.acos(max(-1.0, min(1.0, -u.z))))              # 0: hanging, 90: level, 180: straight up
        raised = 24.0 * smooth((el - 25.0) / 140.0)
        ahead = 15.0 * max(-0.5, min(1.0, -u.y * 0.7 - u.x * k * 0.7))
        clav(pose, s, pose.base_clav[s][0] + raised, pose.base_clav[s][1] + ahead)
        pose.fk()
    solve()
    f, p = (F3 @ Vector(f)).normalized(), F3 @ Vector(p)
    p = (p - f * p.dot(f)).normalized()
    H = AE.hand_matrix(s, W, f, p).to_3x3()
    if twist:
        # the hand's turn about the forearm's own axis, from how the two lie in the rest pose
        L = pose.P[lo].to_3x3()
        q = (A.REL["hand_" + s].to_3x3().inverted() @ L.inverted() @ H).to_quaternion()
        rest = A.REL["hand_" + s].to_3x3()
        axis = rest.inverted() @ Vector((0, 1, 0))
        a = 2.0 * math.atan2(Vector((q.x, q.y, q.z)).dot(axis), q.w)
        a = (a + math.pi) % TAU - math.pi
        pose.set_orient(lo, L @ Matrix.Rotation(a * twist, 3, Vector((0, 1, 0))))
        pose.fk()
    pose.set_orient("hand_" + s, H)
    curls, thumb, spread = hand
    pose.fingers(s, curls, thumb=thumb)
    if spread:
        f0, p0 = A.HAND0[s]
        k = 1.0 if s == "l" else -1.0
        for n, w in (("index", 1.0), ("middle", 0.25), ("ring", -0.5), ("pinky", -1.25)):
            b = "%s_01_%s" % (n, s)
            D = A.REST[b].to_3x3() @ pose.B[b].to_3x3() @ A.REST[b].to_3x3().inverted()
            pose.set_delta(b, rot(p0, -k * w * spread) @ D)
    pose.fk()


# a man at rest in a clip's first and last picture: the feet a little apart, the knees soft, the arms beside him
STAND_X, STAND_Y, STAND_YAW, STAND_Z = 0.175, -0.130, 12.0, -0.006
FLOOR = 0.008                       # the ball of a foot over the floor (the shoe's sole)


def hang(s, dx=0.0, dy=0.0, dz=0.0):
    """The wrist of an arm that hangs, for a man standing straight."""
    k = 1.0 if s == "l" else -1.0
    return Vector((k * (0.352 + dx), -0.035 + dy, 0.932 + dz))


def side(s):
    return 1.0 if s == "l" else -1.0


HANG_F, HANG_ELBOW = (0.04, -0.16, -1.0), (0.45, 0.75, 0.1)


def hang_p(s):
    return (-side(s), 0.10, 0.0)


def hanging(pose, s, dx=0.0, dy=0.0, dz=0.0, hand=RELAX):
    k = side(s)
    arm(pose, s, hang(s, dx, dy, dz), (k * HANG_ELBOW[0], HANG_ELBOW[1], HANG_ELBOW[2]),
        (k * HANG_F[0], HANG_F[1], HANG_F[2]), hang_p(s), hand)


# ============================================================================= the feet
class Foot:
    """One foot over a clip: it stands at `at` (x, y of its ball, its turn out in degrees) until a step takes it to the next
    place: (start, end, (x, y, turn), height). Its ball does not move while it stands; `heel(t)` lifts the heel then."""

    def __init__(self, s, at=None, steps=(), heel=None, toe=None):
        self.s, self.k = s, side(s)
        self.at = at or (STAND_X, STAND_Y, STAND_YAW)
        self.steps, self.heel, self.toe = sorted(steps), heel, toe

    def place(self, p):
        return Vector((self.k * p[0], p[1], FLOOR)), self.k * p[2]

    def pose(self, t):
        cur = self.at
        for a, b, to, h in [st[:4] for st in self.steps]:
            if t >= b:
                cur = to
                continue
            if t <= a:
                break
            u = (t - a) / (b - a)
            P0, y0 = self.place(cur)
            P1, y1 = self.place(to)
            w = smooth(min(1.0, max(0.0, (u - 0.08) / 0.84)))
            P = P0.lerp(P1, w)
            P.z += h * math.sin(math.pi * min(1.0, u * 1.02)) ** 0.9 if u < 0.98 else 0.0
            pitch = -34.0 * min(1.0, h / 0.12) * math.sin(math.pi * min(1.0, u / 0.72)) if u < 0.72 else 7.0 * math.sin(math.pi * (u - 0.72) / 0.28)
            return AN.foot_at(self.s, P, lerp(y0, y1, w), pitch)
        P, y = self.place(cur)
        pitch = -self.heel(t) if self.heel else 0.0
        return AN.foot_at(self.s, P, y, pitch)


def legs(pose, feet, knee_out=(0.10, 0.10)):
    """animlib's legs with the toes flat under a lifted heel (as tools/anim/anim_extra2.py has them). A leg that would have
    to be longer than it is takes the hips down, so a standing foot stays where it stands."""
    pose.fk()
    for _ in range(3):
        low = 0.0
        for s in "lr":
            H, T = pose.head("thigh_" + s), feet[s][0]
            most = (A.LEN["thigh_" + s] + A.LEN["calf_" + s]) * 0.9975
            flat = (H.xy - T.xy).length
            low = max(low, H.z - T.z - math.sqrt(max(1e-6, most * most - flat * flat)))
        if low <= 1e-5:
            break
        pose.set_pelvis(pose.head("pelvis") - Vector((0, 0, low)), pose.P["pelvis"].to_3x3() @ A.REST["pelvis"].to_3x3().inverted())
        pose.fk()
    for s, ko in zip("lr", knee_out):
        ankle, Q, toe = feet[s]
        fwd = Q @ Vector((0, -1, 0))
        out = Q @ Vector((1 if s == "l" else -1, 0, 0))
        pose.two_bone("thigh_" + s, "calf_" + s, ankle, ankle + fwd * 0.7 + Vector((0, 0, 0.55)) + out * ko)
        pose.foot_orient(s, Q)
        pose.set_delta("ball_" + s, rot(X, toe))
        pose.fk()


def sway(t, T):
    """A breath: 0 .. 1 .. 0 over T seconds."""
    return 0.5 - 0.5 * math.cos(TAU * t / T)


# ============================================================================= 1 WAVE
WAVE_T = 2.4


def _wave_tracks():
    T = WAVE_T
    swing = lambda t: math.sin(TAU * (t - 0.60) / 0.50) * ramp(t, 0.42, 0.72) * (1.0 - ramp(t, 1.72, 1.92))
    return {
        "swing": swing,
        "drag": Follow(swing, T, hz=3.4, damp=0.55),
        "head": Follow(lambda t: K(t, (0, 0), (0.28, 5), (1.7, 4), (T, 0)) + 3.5 * swing(t), T, hz=2.6, damp=0.7),
        "chest": Follow(lambda t: K(t, (0, 0), (0.22, -3), (0.5, 8), (1.75, 7), (2.05, 2), (T, 0)) - 4.0 * swing(t), T, hz=3.4, damp=0.65),
    }


WAVE = None


def wave_pose(t):
    global WAVE
    WAVE = WAVE or _wave_tracks()
    T, sw, dr = WAVE_T, WAVE["swing"](t), WAVE["drag"](t)
    pose = A.Pose()
    x = K(t, (0, 0), (0.30, 0.058), (1.72, 0.052), (T, 0)) - 0.008 * sw
    z = STAND_Z + K(t, (0, 0), (0.17, -0.030), (0.42, 0.012), (0.62, 0.004), (1.78, 0.004), (2.02, -0.022), (T, 0)) - 0.006 * abs(sw)
    body(pose, (x, K(t, (0, 0), (0.2, 0.010), (0.5, -0.012), (1.8, -0.008), (T, 0)), z),
         (K(t, (0, 0), (0.18, 2.5), (0.5, -1.5), (1.8, -1), (2.05, 1.5), (T, 0)), K(t, (0, 0), (0.32, -4.5), (1.75, -4), (T, 0)),
          K(t, (0, 0), (0.18, 6), (0.5, -7), (1.75, -5), (T, 0))),
         (K(t, (0, 0), (0.18, 3), (0.5, -5), (1.75, -4), (2.05, 1), (T, 0)), WAVE["chest"](t), K(t, (0, 0), (0.18, 7), (0.5, -8), (1.75, -6), (T, 0))),
         (K(t, (0, 0), (0.18, 5), (0.5, -7), (1.75, -6), (2.1, 1), (T, 0)), WAVE["head"](t), K(t, (0, 0), (0.18, -2), (0.5, 3), (1.8, 2), (T, 0))),
         up=(0.0, K(t, (0, 0), (0.45, 5), (1.75, 4), (T, 0))))
    legs(pose, {"l": Foot("l").pose(t), "r": Foot("r", heel=lambda u: K(u, (0, 0), (0.18, 0), (0.42, 26), (1.70, 22), (2.0, 0), (T, 0))).pose(t)},
         knee_out=(0.10, K(t, (0, 0.10), (0.42, -0.02), (1.75, 0.0), (2.05, 0.10))))
    # the waving arm: down and across, out and up with the elbow first, then from side to side high over the shoulder
    high = V(-0.455 - 0.235 * sw, -0.115 - 0.02 * sw, 1.935 - 0.085 * max(0.0, sw) ** 1.4 - 0.015 * max(0.0, -sw))
    w = AE.spline([(0.0, hang("r")), (0.16, V(-0.345, -0.215, 0.965)), (0.33, V(-0.590, -0.235, 1.225), False), (0.52, high), (1.80, high),
                   (1.99, V(-0.640, -0.150, 1.300), False), (2.18, V(-0.372, 0.035, 0.955)), (T, hang("r"))], t)
    lift = ramp(t, 0.20, 0.52) * (1.0 - ramp(t, 1.82, 2.10))
    a = math.radians(-8.0 - 34.0 * dr)
    up_f = V(math.sin(a), -0.10, math.cos(a))
    f = AE.spline([(0.0, V(-0.04, -0.16, -1.0)), (0.16, V(0.25, -0.25, -1.0)), (0.34, V(-0.45, -0.35, -0.75), False), (0.56, up_f), (1.80, up_f),
                   (2.00, V(-0.75, -0.30, 0.45), False), (2.20, V(-0.10, 0.05, -1.0)), (T, V(-0.04, -0.16, -1.0))], t)
    p = AE.spline([(0.0, V(1.0, 0.10, 0.0)), (0.16, V(1.0, 0.45, 0.0)), (0.34, V(0.35, -0.55, -0.75), False), (0.56, V(0.10, -1.0, 0.0)), (1.80, V(0.10, -1.0, 0.0)),
                   (2.00, V(0.25, -0.80, -0.5), False), (2.20, V(1.0, 0.10, 0.0)), (T, V(1.0, 0.10, 0.0))], t)
    e = AE.spline([(0.0, V(-0.45, 0.75, 0.1)), (0.16, V(-0.70, 0.65, 0.1)), (0.34, V(-0.80, 0.50, 0.55), False), (0.56, V(-0.95, 0.10, -0.25)), (1.80, V(-0.95, 0.10, -0.25)),
                   (2.05, V(-0.70, 0.60, -0.2)), (T, V(-0.45, 0.75, 0.1))], t)
    arm(pose, "r", w, e, f, p, hand_mix(RELAX, OPEN, lift))
    # the other one: a little out for the balance, and with the swing
    b = K(t, (0, 0), (0.45, 1), (1.75, 0.9), (2.1, -0.15), (T, 0))
    hanging(pose, "l", 0.050 * b + 0.010 * dr, 0.035 * b + 0.012 * dr, 0.020 * b)
    return pose


# ============================================================================= 2 COME ON
COME_T = 2.3
COME = None


def come_pose(t):
    global COME
    T = COME_T
    COME = COME or {
        "nod": Follow(lambda u: K(u, (0, 0), (0.16, 6), (0.42, 3), (0.66, -11), (0.86, 1), (1.12, -14), (1.38, -7), (1.85, -5), (T, 0)), T, hz=3.0, damp=0.6),
        "tilt": Follow(lambda u: K(u, (0, 0), (0.42, 2), (0.66, -4), (0.86, 2), (1.12, 5), (1.40, -5), (1.85, -4), (T, 0)), T, hz=2.4, damp=0.6)}
    pose = A.Pose()
    lean = K(t, (0, 0), (0.15, 2), (0.42, 8), (0.66, -5), (0.86, 6), (1.12, -8), (1.40, -4), (1.85, -3), (T, 0))
    z = STAND_Z + K(t, (0, 0), (0.15, 0.004), (0.42, -0.040), (0.56, -0.012), (0.68, -0.036), (0.86, -0.045), (1.00, -0.008), (1.14, -0.040), (1.40, 0.006), (1.85, 0.0), (T, 0))
    body(pose, (K(t, (0, 0), (0.42, 0.015), (0.68, -0.020), (0.88, 0.012), (1.14, -0.030), (1.42, -0.022), (1.9, -0.018), (T, 0)),
                K(t, (0, 0), (0.42, 0.015), (0.68, -0.035), (0.86, 0.010), (1.13, -0.050), (1.40, -0.022), (1.9, -0.018), (T, 0)), z),
         (lean * 0.45, K(t, (0, 0), (0.68, 2.0), (0.88, -1.0), (1.14, 3.2), (1.9, 2.4), (T, 0)), K(t, (0, 0), (0.42, 3), (0.68, -2), (0.88, 3), (1.14, -4), (1.42, -2), (1.9, -2), (T, 0))),
         (lean * 0.95, K(t, (0, 0), (0.68, -2.0), (0.88, 1.0), (1.14, -3.4), (1.9, -2.4), (T, 0)), K(t, (0, 0), (0.42, 5), (0.68, -4), (0.88, 5), (1.14, -6), (1.42, 2), (1.9, 2), (T, 0))),
         (COME["nod"](t), COME["tilt"](t), K(t, (0, 0), (0.42, -2), (1.12, 3), (1.9, 2), (T, 0))),
         up=[K(t, (0, 0), (0.42, 2), (0.66, 6), (0.86, 2), (1.12, 7), (1.42, 13), (1.78, 11), (2.0, 0), (T, 0))] * 2,
         fore=[K(t, (0, 0), (0.42, 6), (0.66, -5), (0.86, 6), (1.12, -7), (1.42, -3), (1.85, -2), (T, 0))] * 2)
    heel_r = lambda u: K(u, (0, 0), (0.54, 0), (0.70, 0), (1.02, 0), (1.20, 18), (1.90, 16), (2.12, 0), (T, 0))
    legs(pose, {"l": Foot("l").pose(t), "r": Foot("r", heel=heel_r).pose(t)}, knee_out=(0.12, 0.12))
    for s in "lr":
        k, u = side(s), t - (0.028 if s == "l" else 0.0)
        w = AE.spline([(0.0, hang(s)), (0.15, V(k * 0.375, 0.045, 0.975)), (0.42, V(k * 0.285, -0.500, 1.200)), (0.66, V(k * 0.205, -0.250, 1.395)),
                       (0.86, V(k * 0.300, -0.510, 1.185)), (1.12, V(k * 0.190, -0.235, 1.430)), (1.42, V(k * 0.600, -0.270, 1.205)),
                       (1.80, V(k * 0.615, -0.250, 1.185)), (2.05, V(k * 0.380, -0.090, 0.960), False), (T, hang(s))], u)
        f = AE.spline([(0.0, V(k * 0.04, -0.16, -1.0)), (0.15, V(0, -0.35, -1.0)), (0.42, V(k * 0.02, -1.0, 0.18)), (0.66, V(-k * 0.38, -0.02, 1.0)),
                       (0.86, V(k * 0.05, -1.0, 0.10)), (1.12, V(-k * 0.42, 0.12, 1.0)), (1.42, V(k * 0.70, -0.72, 0.26)), (1.80, V(k * 0.72, -0.68, 0.12)),
                       (2.05, V(k * 0.25, -0.45, -0.8), False), (T, V(k * 0.04, -0.16, -1.0))], u)
        p = AE.spline([(0.0, V(-k, 0.10, 0.0)), (0.15, V(-k, -0.35, 0.10)), (0.42, V(-k * 0.20, 0.15, 1.0)), (0.66, V(-k * 0.25, 1.0, 0.05)),
                       (0.86, V(-k * 0.20, 0.10, 1.0)), (1.12, V(-k * 0.25, 1.0, 0.02)), (1.42, V(-k * 0.12, -0.30, 1.0)), (1.80, V(-k * 0.12, -0.36, 1.0)),
                       (2.05, V(-k * 0.8, -0.3, 0.3), False), (T, V(-k, 0.10, 0.0))], u)
        e = AE.spline([(0.0, V(k * 0.45, 0.75, 0.1)), (0.42, V(k * 0.50, 0.45, -0.80)), (0.66, V(k * 0.72, 0.45, -0.65)), (0.86, V(k * 0.50, 0.45, -0.80)),
                       (1.12, V(k * 0.75, 0.45, -0.60)), (1.42, V(k * 0.35, 0.75, -0.65)), (1.80, V(k * 0.35, 0.75, -0.65)), (T, V(k * 0.45, 0.75, 0.1))], u)
        call = max(bump(u, 0.67, 0.17, 0.17), bump(u, 1.13, 0.18, 0.22))
        h = hand_mix(hand_mix(RELAX, OPEN, ramp(u, 0.14, 0.36) * (1.0 - ramp(u, 1.88, 2.15))), CALL, call)
        arm(pose, s, w, e, f, p, h)
    return pose


# ============================================================================= 3 CLAP
CLAP_T = 2.5
CLAPS = (0.50, 0.86, 1.52)          # when the palms meet (s): the sound's beats too
CLAP = None


def clap_pose(t):
    global CLAP
    T, (c1, c2, c3) = CLAP_T, CLAPS
    CLAP = CLAP or {"nod": Follow(lambda u: K(u, (0, 0), (0.24, -4), (c1 + 0.03, 5), (0.68, 0), (c2 + 0.03, 5), (1.22, -15), (c3 + 0.05, 10), (1.85, 1), (T, 0)), T, hz=3.4, damp=0.6)}
    pose = A.Pose()
    lean = K(t, (0, 0), (0.26, -3), (c1, 3), (0.68, 0), (c2, 4), (1.24, -11), (c3 + 0.04, 13), (1.86, 1), (T, 0))
    z = STAND_Z + K(t, (0, 0), (0.28, 0.006), (c1, -0.022), (0.68, 0.0), (c2, -0.026), (1.24, 0.030), (c3 + 0.05, -0.088), (1.84, 0.004), (T, 0))
    body(pose, (K(t, (0, 0), (0.5, 0.012), (0.86, -0.012), (1.24, 0.0), (T, 0)), K(t, (0, 0), (0.28, 0.008), (c1, -0.010), (1.24, 0.012), (c3 + 0.04, 0.030), (1.9, 0), (T, 0)), z),
         (lean * 0.45, 0, K(t, (0, 0), (c1, 2.5), (c2, -2.5), (1.24, 0), (T, 0))),
         (lean, 0, K(t, (0, 0), (c1, 3), (c2, -3), (1.24, 0), (T, 0))),
         (CLAP["nod"](t), K(t, (0, 0), (c1, 3), (c2, -3), (1.24, 0), (c3 + 0.1, 3), (T, 0)), 0),
         up=[K(t, (0, 0), (c1, 2), (c2, 2), (1.24, 6), (c3, 3), (1.9, 0), (T, 0))] * 2, fore=[K(t, (0, 0), (0.3, 0), (c1, 7), (0.68, 3), (c2, 8), (1.24, -14), (c3, 10), (1.9, 0), (T, 0))] * 2)
    heel = lambda u: K(u, (0, 0), (0.95, 0), (1.24, 17), (1.46, 4), (1.56, 0), (T, 0))
    legs(pose, {"l": Foot("l", heel=heel).pose(t), "r": Foot("r", heel=heel).pose(t)}, knee_out=(0.13, 0.13))
    for s in "lr":
        k = side(s)
        # where the palms meet, and how far each wrist is from there
        meet, meet3 = V(k * PALM_X, -0.315, 1.255 + (0.010 if s == "r" else -0.010)), V(k * PALM_X, -0.360, 1.330 + (0.012 if s == "r" else -0.012))
        w = AE.spline([(0.0, hang(s)), (0.26, V(k * 0.250, -0.330, 1.190)), (c1, meet), (0.68, V(k * 0.200, -0.340, 1.215)), (c2, meet), (0.96, V(k * 0.180, -0.320, 1.250), False),
                       (1.24, V(k * 0.660, -0.020, 1.455)), (c3, meet3), (c3 + 0.13, meet3 + V(0, 0.012, -0.020)), (1.84, V(k * 0.420, -0.260, 1.120), False), (2.20, V(k * 0.368, 0.010, 0.945)), (T, hang(s))], t)
        fx = 0.30 if s == "r" else 0.05
        fc = V(-k * 0.05 - k * fx * 0.5, -0.74, 0.70 if s == "r" else 0.52)
        f = AE.spline([(0.0, V(k * 0.04, -0.16, -1.0)), (0.26, V(-k * 0.12, -0.90, 0.36)), (c1, fc), (0.68, V(k * 0.10, -0.86, 0.50)), (c2, fc), (0.96, V(k * 0.20, -0.80, 0.55), False),
                       (1.24, V(k * 0.72, -0.40, 0.58)), (c3, fc), (c3 + 0.13, fc), (1.84, V(k * 0.40, -0.75, -0.20), False), (2.20, V(k * 0.02, -0.12, -1.0)), (T, V(k * 0.04, -0.16, -1.0))], t)
        p = AE.spline([(0.0, V(-k, 0.10, 0.0)), (0.26, V(-k, 0.0, 0.25)), (c1, V(-k, -0.05, 0.0)), (0.68, V(-k, -0.10, 0.15)), (c2, V(-k, -0.05, 0.0)), (0.96, V(-k, -0.2, 0.2), False),
                       (1.24, V(-k * 0.55, -0.83, 0.10)), (c3, V(-k, -0.05, 0.0)), (c3 + 0.13, V(-k, -0.05, 0.0)), (1.84, V(-k * 0.6, -0.2, 0.75), False), (2.20, V(-k, 0.10, 0.0)), (T, V(-k, 0.10, 0.0))], t)
        e = AE.spline([(0.0, V(k * 0.45, 0.75, 0.1)), (0.26, V(k * 0.70, 0.40, -0.60)), (c2, V(k * 0.78, 0.35, -0.55)), (1.24, V(k * 0.25, 0.85, -0.45)), (c3, V(k * 0.85, 0.30, -0.42)),
                       (1.70, V(k * 0.75, 0.40, -0.50)), (2.10, V(k * 0.45, 0.75, 0.0)), (T, V(k * 0.45, 0.75, 0.1))], t)
        arm(pose, s, w, e, f, p, hand_mix(hand_mix(RELAX, OPEN, ramp(t, 0.10, 0.36) * (1.0 - ramp(t, 1.80, 2.10))), FLAT, max(bump(t, c1, 0.12, 0.10), bump(t, c2, 0.12, 0.10), bump(t, c3, 0.12, 0.25)) * 0.8))
    return pose


PALM_X = 0.049                      # a wrist's distance from the middle when the palms meet (measured: emotes_look.py)


# ============================================================================= 4 LAUGH
LAUGH_T = 3.7
LAUGH = None


def _laugh_tracks():
    T = LAUGH_T
    # ha-ha-ha-ha, a breath, and once more
    env = lambda t: K(t, (0.30, 0), (0.55, 1), (1.30, 0.75), (1.62, 0.10), (1.85, 0.25), (2.08, 1.15), (2.85, 0.8), (3.20, 0.0))
    ha = lambda t: math.sin(TAU * 4.6 * t) * env(t)
    lean = lambda t: K(t, (0, 0), (0.24, -9), (0.66, 33), (1.30, 36), (1.72, 9), (2.12, 42), (2.85, 38), (3.32, -3), (T, 0))
    nod = lambda t: K(t, (0, 0), (0.24, -20), (0.66, 16), (1.30, 20), (1.70, -20), (2.12, 24), (2.80, 18), (3.30, -6), (T, 0))
    return {"env": env, "ha": ha, "lean": Follow(lean, T, hz=2.8, damp=0.72), "nod": Follow(nod, T, hz=2.3, damp=0.62),
            "shake": Follow(lambda t: K(t, (0, 0), (0.7, -5), (1.7, 5), (2.2, -5), (2.75, 6), (3.05, -8), (3.32, 6), (T, 0)), T, hz=2.6, damp=0.6),
            "bob": Follow(ha, T, hz=5.0, damp=0.6)}


def laugh_pose(t):
    global LAUGH
    LAUGH = LAUGH or _laugh_tracks()
    T, ha, bob, lean = LAUGH_T, LAUGH["ha"](t), LAUGH["bob"](t), LAUGH["lean"](t)
    pose = A.Pose()
    down = max(0.0, lean) / 40.0
    body(pose, (K(t, (0, 0), (0.6, 0.020), (1.35, 0.015), (1.75, -0.02), (2.12, 0.022), (2.9, 0.012), (T, 0)), 0.105 * down - 0.010 * (lean < 0) * 0, STAND_Z - 0.085 * down - 0.010 * ha),
         (lean * 0.50, K(t, (0, 0), (0.7, 2.5), (1.7, -1.5), (2.15, 3), (T, 0)), K(t, (0, 0), (0.66, 7), (1.35, 6), (1.75, 0), (2.12, 9), (2.85, 7), (T, 0))),
         (lean * 0.62 - 3.2 * ha, K(t, (0, 0), (0.7, 3), (1.7, -2), (2.15, 4), (T, 0)), K(t, (0, 0), (0.24, -4), (0.66, 7), (1.35, 6), (1.75, -4), (2.12, 8), (2.85, 6), (T, 0))),
         (LAUGH["nod"](t) + 5.0 * bob, LAUGH["shake"](t), K(t, (0, 0), (0.66, -4), (1.7, 3), (2.12, -5), (T, 0)) + 0.5 * LAUGH["shake"](t)),
         up=[5.5 * max(0.0, ha) + K(t, (0, 0), (0.26, 7), (0.7, 3), (1.7, 7), (2.2, 3), (3.0, 1), (T, 0))] * 2,
         fore=[K(t, (0, 0), (0.24, -6), (0.7, 5), (1.7, -4), (2.2, 6), (3.2, 0), (T, 0))] * 2)
    # his right foot stamps once in the second round
    legs(pose, {"l": Foot("l").pose(t), "r": Foot("r", steps=[(1.86, 2.10, (STAND_X, STAND_Y - 0.010, STAND_YAW + 4), 0.115), (3.02, 3.26, (STAND_X, STAND_Y, STAND_YAW), 0.050)]).pose(t)}, knee_out=(0.16, 0.16))
    # the pointing arm: along a line from the shoulder, forward and down (where the fallen one lies), with small jabs
    point = ramp(t, 0.16, 0.50) * (1.0 - ramp(t, 2.86, 3.24))
    back = K(t, (0, 0), (1.42, 0), (1.74, 1), (2.06, 0), (T, 0))
    S = pose.head("upperarm_r")
    d = V(0.06, -1.0, K(t, (0.3, -0.20), (0.7, -0.42), (1.35, -0.46), (1.74, -0.12), (2.12, -0.52), (2.85, -0.50)) + 0.035 * bob).normalized()
    reach = 0.492 - 0.016 * (1 + bob) - 0.150 * back
    tip = S + d * reach + V(-0.02 * back, 0, 0.03 * back)
    C = chest(pose)
    rest = C @ hang("r")
    raise_ = S + V(-0.12, -0.34, 0.06)
    w = AE.spline([(0.0, rest), (0.24, raise_, False), (0.48, tip), (2.86, tip), (3.10, C @ V(-0.330, -0.240, 1.060), False), (3.42, C @ hang("r", 0, 0.03)), (T, rest)], t)
    f = AE.spline([(0.0, C.to_3x3() @ V(-0.04, -0.16, -1.0)), (0.24, V(0.1, -0.75, 0.55), False), (0.48, d), (2.86, d), (3.14, V(0.0, -0.7, -0.7), False), (3.42, V(-0.04, -0.1, -1.0)), (T, V(-0.04, -0.16, -1.0))], t)
    p = AE.spline([(0.0, V(1.0, 0.1, 0.0)), (0.24, V(0.75, -0.2, -0.6), False), (0.48, V(0.62, 0.0, -0.78)), (2.86, V(0.62, 0.0, -0.78)), (3.2, V(1.0, 0.0, -0.3), False), (T, V(1.0, 0.1, 0.0))], t)
    e = AE.spline([(0.0, V(-0.45, 0.75, 0.1)), (0.40, V(-0.75, 0.15, -0.65)), (2.9, V(-0.75, 0.15, -0.65)), (3.4, V(-0.45, 0.75, 0.1))], t)
    arm(pose, "r", w, e, f, p, hand_mix(RELAX, POINT, point), frame=False)
    # the other hand holds the belly
    P = pose.P["spine_01"].to_3x3() @ A.REST["spine_01"].to_3x3().inverted()
    B = AE.mat(P, pose.head("spine_01") - P @ (A.REST["spine_01"].translation))
    belly = B @ V(*BELLY) + P @ V(0.0, 0.006 * ha - 0.030 * down, 0.012 * down)
    w = AE.spline([(0.0, C @ hang("l")), (0.20, C @ V(0.370, -0.190, 1.060), False), (0.52, belly), (2.98, belly), (3.20, C @ V(0.380, -0.170, 1.030), False), (T, C @ hang("l"))], t)
    f = AE.spline([(0.0, V(0.04, -0.16, -1.0)), (0.20, V(-0.40, -0.75, -0.40), False), (0.52, P @ V(-1.0, -0.22, 0.05)), (2.98, P @ V(-1.0, -0.22, 0.05)), (3.20, V(-0.25, -0.75, -0.55), False), (T, V(0.04, -0.16, -1.0))], t)
    p = AE.spline([(0.0, V(-1.0, 0.1, 0.0)), (0.20, V(-0.75, 0.45, -0.1), False), (0.52, P @ V(-0.18, 1.0, 0.0)), (2.98, P @ V(-0.18, 1.0, 0.0)), (3.20, V(-0.8, 0.4, 0.0), False), (T, V(-1.0, 0.1, 0.0))], t)
    e = AE.spline([(0.0, V(0.45, 0.75, 0.1)), (0.5, V(0.90, 0.35, 0.10)), (3.0, V(0.90, 0.35, 0.10)), (3.4, V(0.45, 0.75, 0.1))], t)
    arm(pose, "l", w, e, f, p, hand_mix(RELAX, OPEN, 0.45 * ramp(t, 0.2, 0.5) * (1 - ramp(t, 3.0, 3.3))), frame=False)
    return pose


BELLY = (0.160, -0.178, 1.135)      # the left wrist when the hand lies on the belly (for a man standing straight)


# ============================================================================= 5 SALUTE
SALUTE_T = 2.1
SALUTE = None


def salute_pose(t):
    global SALUTE
    T = SALUTE_T
    SALUTE = SALUTE or {
        "chest": Follow(lambda u: K(u, (0, 0), (0.18, 4), (0.36, -7), (1.34, -6), (1.52, 1), (T, 0)), T, hz=3.6, damp=0.55),
        "head": Follow(lambda u: K(u, (0, 0), (0.18, 6), (0.38, -5), (1.34, -4), (1.54, 3), (1.80, 0), (T, 0)), T, hz=3.0, damp=0.6)}
    pose = A.Pose()
    z = STAND_Z + K(t, (0, 0), (0.17, -0.034), (0.36, 0.016), (1.34, 0.014), (1.60, -0.020), (T, 0)) + 0.002 * math.sin(TAU * t / 0.9) * ramp(t, 0.5, 0.7) * (1 - ramp(t, 1.2, 1.35))
    body(pose, (K(t, (0, 0), (0.14, -0.030), (0.30, 0.030), (0.46, 0.0), (1.36, 0.0), (1.52, 0.030), (1.74, -0.012), (T, 0)), K(t, (0, 0), (0.4, -0.012), (1.35, -0.012), (T, 0)), z),
         (K(t, (0, 0), (0.17, 3), (0.36, -1), (1.35, -1), (1.55, 2), (T, 0)), K(t, (0, 0), (0.14, -2), (0.30, 2), (0.46, 0), (1.36, 0), (1.55, 2), (T, 0)), 0),
         (SALUTE["chest"](t), 0, K(t, (0, 0), (0.18, 5), (0.44, -2), (1.36, -1), (1.55, 2), (T, 0))),
         (SALUTE["head"](t), K(t, (0, 0), (0.52, 2), (1.35, 1.5), (T, 0)), K(t, (0, 0), (0.18, 2), (0.45, 0), (T, 0))),
         up=(K(t, (0, 0), (0.36, -2), (1.35, -2), (T, 0)), K(t, (0, 0), (0.5, 1), (1.35, 1), (T, 0))), fore=[K(t, (0, 0), (0.36, -7), (1.35, -6), (1.6, 0), (T, 0))] * 2)
    heels = (0.113, STAND_Y + 0.018, 25.0)
    out = (STAND_X, STAND_Y, STAND_YAW)
    legs(pose, {"l": Foot("l", steps=[(0.03, 0.20, heels, 0.035), (1.62, 1.84, out, 0.035)]).pose(t),
                "r": Foot("r", steps=[(0.18, 0.40, heels, 0.075), (1.40, 1.62, out, 0.045)]).pose(t)}, knee_out=(0.10, 0.10))
    brow = V(*BROW)
    w = AE.spline([(0.0, hang("r")), (0.20, V(-0.368, 0.015, 0.935)), (0.37, V(-0.570, -0.200, 1.270), False), (0.54, brow), (0.62, brow + V(0.003, 0.004, -0.006)), (1.32, brow),
                   (1.44, V(-0.440, -0.330, 1.330), False), (1.58, V(-0.352, -0.050, 0.925)), (1.72, V(-0.356, 0.000, 0.932)), (T, hang("r"))], t)
    fb = V(*BROW_F)
    f = AE.spline([(0.0, V(-0.04, -0.16, -1.0)), (0.20, V(-0.04, 0.02, -1.0)), (0.37, V(-0.30, -0.65, 0.20), False), (0.54, fb), (1.32, fb), (1.44, V(0.20, -0.80, 0.10), False),
                   (1.58, V(-0.02, -0.10, -1.0)), (T, V(-0.04, -0.16, -1.0))], t)
    p = AE.spline([(0.0, V(1.0, 0.10, 0.0)), (0.20, V(1.0, 0.05, 0.0)), (0.37, V(0.55, -0.35, -0.70), False), (0.54, V(*BROW_P)), (1.32, V(*BROW_P)), (1.44, V(0.60, -0.10, -0.80), False),
                   (1.58, V(1.0, 0.0, 0.0)), (T, V(1.0, 0.10, 0.0))], t)
    e = AE.spline([(0.0, V(-0.45, 0.75, 0.1)), (0.24, V(-0.60, 0.75, 0.2)), (0.52, V(-0.98, 0.18, -0.10)), (1.34, V(-0.98, 0.18, -0.10)), (1.60, V(-0.55, 0.75, 0.1)), (T, V(-0.45, 0.75, 0.1))], t)
    arm(pose, "r", w, e, f, p, hand_mix(RELAX, FLAT, ramp(t, 0.10, 0.34) * (1.0 - ramp(t, 1.62, 1.95))))
    # the left arm goes straight along the seam
    b = ramp(t, 0.16, 0.38) * (1.0 - ramp(t, 1.60, 1.95))
    snap = bump(t, 0.40, 0.10, 0.14) * 0.012
    arm(pose, "l", hang("l", -0.006 * b + snap + 0.022 * bump(t, 0.13, 0.13, 0.17), 0.045 * b, -0.014 * b), (0.45, 0.75, 0.1), (0.02, lerp(-0.16, -0.02, b), -1.0), (-1.0, 0.10, 0.0), hand_mix(RELAX, FLAT, b))
    return pose


BROW = (-0.234, -0.184, 1.644)      # the right wrist at the salute (for a man standing straight)
BROW_F = (0.80, 0.12, 0.56)         # the hand from the wrist to the fingertips at the brow
BROW_P = (0.30, -0.62, -0.60)       # its palm: down and a little to the front


# ============================================================================= 6 DHOL
DHOL_T = 6.0                        # 12 beats of half a second
DHOL = None


def beat_wave(b):
    """1 on every beat, 0 between two (a round top)."""
    return 0.5 + 0.5 * math.cos(TAU * b)


def _turn(b):
    """The turn of the last four beats (degrees, to his left): it winds up a little before, and ends quietly."""
    if b < 7.0 or b > 12.2:
        return 0.0
    return K(b, (7.0, 0.0), (7.75, -16.0), (8.6, 40.0, False), (10.9, 318.0, False), (11.75, 360.0), (12.2, 360.0))


def _dhol_tracks():
    T = DHOL_T
    part = lambda t, a, b: ramp(t / 0.5, a - 0.35, a + 0.35) * (1 - ramp(t / 0.5, b - 0.35, b + 0.35))
    turn_steps = {"l": [], "r": []}
    # eight steps for the turn: each foot goes down where the hips will be when it carries him
    cur = {"l": (STAND_X, 0.0, STAND_YAW), "r": (STAND_X, 0.0, STAND_YAW)}
    return {"turn_steps": turn_steps,
            "head": Follow(lambda t: 7.0 * math.sin(math.pi * t / 0.5), T, hz=2.6, damp=0.65, loop=True),
            "nod": Follow(lambda t: 7.0 * beat_wave(t / 0.5) - 4.0, T, hz=4.0, damp=0.6, loop=True)}


def dhol_hop(b):
    """How high he hops (m) and how far a knee is up (0 .. 1), in the beats 4 to 8."""
    if not 4.0 <= b < 8.0:
        return 0.0, 0.0, "r"
    k = (b - 4.0) % 2.0
    hop = 0.050 * max(0.0, math.sin(math.pi * ((k - 0.55) / 0.42))) if 0.55 < k < 0.97 else 0.0
    up = smooth(k / 0.45) if k < 0.45 else (1.0 if k < 1.45 else 1.0 - smooth((k - 1.45) / 0.47))
    return hop, up, "r" if b < 6.0 else "l"


def dhol_pose(t):
    global DHOL
    DHOL = DHOL or _dhol_tracks()
    T = DHOL_T
    t = t % T
    b = t / 0.5
    beat = beat_wave(b)
    drum = 1.0 - ramp(b, 3.55, 4.15) + ramp(b, 11.55, 12.0)              # beats 0 to 4 (and the last one into the first)
    knee = ramp(b, 3.6, 4.2) * (1.0 - ramp(b, 7.6, 8.2))                 # beats 4 to 8
    spin = ramp(b, 7.6, 8.3) * (1.0 - ramp(b, 11.55, 12.0))              # beats 8 to 12
    hop, up, ks = dhol_hop(b)
    yaw = _turn(b)
    pose = A.Pose()
    # the weight goes over with each beat: to the left foot on the even ones
    over = math.cos(math.pi * b)
    x = 0.052 * over * drum + knee * ((0.105 if ks == "r" else -0.105) * lerp(0.35, 1.0, up)) + 0.012 * over * spin
    z = STAND_Z - 0.030 - 0.040 * beat * (drum + 0.9 * spin) - knee * (0.030 + 0.030 * bump((b - 4.0) % 1.0, 0.02, 0.4, 0.42) + 0.030 * bump((b - 4.0) % 1.0, 1.0, 0.25, 0.2)) + hop
    xy = rot(Z, yaw) @ V(x, 0.012 - 0.030 * beat * drum, 0.0)
    body(pose, (xy.x, xy.y, z),
         (4.0 * drum + 3.0 * beat * drum - 3.0 * knee + 3.0 * spin, -5.5 * over * drum + knee * (4.5 if ks == "r" else -4.5) * up, yaw + 8.0 * over * drum),
         (2.0 + 5.0 * beat * drum - 7.0 * knee - 2.0 * spin, 7.0 * over * drum - knee * (9.0 if ks == "r" else -9.0) * up + 7.0 * spin, -13.0 * over * drum + knee * (8.0 if ks == "r" else -8.0) * up + 6.0 * spin),
         (DHOL["nod"](t) - 6.0 * knee - 5.0 * spin, DHOL["head"](t) * (0.8 + 0.4 * knee), (6.0 * over) * drum + 14.0 * spin * (1 - ramp(b, 10.6, 11.6))),
         up=[13.0 * beat_wave(b + 0.5 + d) * (drum + 0.5 * knee + 0.7 * spin) for d in (0.0, 0.06)], fore=[4.0 * drum, 4.0 * drum])
    _dhol_legs(pose, b, yaw, up, ks, hop)
    _dhol_arms(pose, b, drum, knee, spin, up, ks)
    return pose


SPIN_STEPS = []                     # (foot, start, end, the turn it stands at), in beats


def spin_steps():
    if not SPIN_STEPS:
        for i in range(8):
            a = 7.85 + 0.5 * i
            mid = a + 0.50 + 0.25
            SPIN_STEPS.append(("l" if i % 2 == 0 else "r", a, a + 0.50, _turn(mid) if i < 6 else 360.0))
    return SPIN_STEPS


def _dhol_legs(pose, b, yaw, up, ks, hop):
    feet = {}
    for s in "lr":
        k = side(s)
        if 4.0 <= b < 7.85:
            stand = V(k * STAND_X, STAND_Y, FLOOR + hop)
            if s == ks and up > 0.0:
                # the knee up: the foot hangs under it, a little in, the toes down
                lift = V(k * 0.135, -0.235, 0.440)
                P = stand.lerp(lift, up) + V(0, -0.05, 0.0) * math.sin(math.pi * up)
                feet[s] = AN.foot_at(s, P, k * lerp(STAND_YAW, 6.0, up), -32.0 * up)
            else:
                feet[s] = AN.foot_at(s, stand, k * STAND_YAW, -30.0 * min(1.0, hop / 0.035))
            continue
        turn = 0.0
        P, y, pitch = None, None, 0.0
        for who, a, e, to in spin_steps():
            if who != s:
                continue
            if b >= e:
                turn = to
            elif b > a:
                u = (b - a) / (e - a)
                now = lerp(turn, to, smooth(u))
                P = rot(Z, now) @ V(k * STAND_X, STAND_Y, 0.0) + V(0, 0, FLOOR + 0.075 * math.sin(math.pi * u))
                y, pitch = now + k * STAND_YAW, -26.0 * math.sin(math.pi * min(1.0, u / 0.8)) if u < 0.8 else 0.0
                break
            else:
                break
        if P is None:
            P, y = rot(Z, turn) @ V(k * STAND_X, STAND_Y, 0.0) + V(0, 0, FLOOR), turn + k * STAND_YAW
            if b < 4.0:
                # the free foot's heel goes up while the other one carries him
                over = math.cos(math.pi * b) * (1.0 - ramp(b, 3.5, 4.0))
                pitch = -20.0 * max(0.0, -over * k) ** 1.2
        feet[s] = AN.foot_at(s, P, y, pitch)
    legs(pose, feet, knee_out=(0.17, 0.17))


def _stroke(b):
    """A drumstick's way over one beat, hit at a whole one: 0 down, 1 up; quick down, a small rebound."""
    u = b % 1.0
    if u < 0.10:
        return 0.16 * math.sin(math.pi * u / 0.20)
    if u < 0.52:
        return lerp(0.16, 1.0, smooth((u - 0.10) / 0.42))
    return 1.0 - ((u - 0.52) / 0.48) ** 1.8


def _dhol_arms(pose, b, drum, knee, spin, up, ks):
    beat = beat_wave(b)
    for s in "lr":
        k = side(s)
        # drums in the air: the right hand on the beat, the left between two
        q = _stroke(b if s == "r" else b + 0.5)
        lead = _stroke((b if s == "r" else b + 0.5) + 0.07)
        wd = V(k * lerp(0.225, 0.330, q), lerp(-0.430, -0.300, q), lerp(1.165, 1.600, q))
        fd = V(-k * lerp(0.30, 0.12, lead), lerp(-0.92, -0.42, lead), lerp(-0.22, 0.95, lead))
        pd = V(-k * 0.62, lerp(0.05, -0.55, lead), lerp(-0.75, -0.42, lead))
        ed = V(k * 0.82, 0.30, lerp(-0.55, -0.42, q))
        # both hands high, over to the knee's other side; the wrists roll with each beat
        roll = TAU * b * 0.5 + (0.0 if s == "l" else math.pi * 0.35)
        lean = (1.0 if ks == "r" else -1.0) * lerp(0.4, 1.0, up)
        wk = V(k * 0.300 + 0.075 * lean, -0.150 - 0.030 * math.cos(roll), 1.905 + 0.030 * math.sin(roll) + 0.020 * k * lean)
        fk = V(0.42 * math.sin(roll) - 0.05 * k, -0.42 * math.cos(roll) - 0.05, 1.0)
        pk = V(-k * 0.55 * math.cos(roll), -0.8, 0.35 * math.sin(roll))
        ek = V(k * 0.95, 0.15, -0.20)
        # the turn: one arm high with a rolling wrist, the other wide
        if s == "r":
            ws, fs = V(-0.250 - 0.03 * math.cos(roll), -0.090, 1.930 + 0.02 * math.sin(roll)), V(0.35 * math.sin(roll) + 0.15, -0.35 * math.cos(roll), 1.0)
            ps, es = V(0.45 + 0.20 * math.cos(roll), -0.90, 0.10), V(-0.95, 0.15, -0.20)
        else:
            ws, fs = V(0.640, -0.140, 1.440 + 0.055 * beat), V(0.95, -0.28, 0.22 - 0.35 * beat)
            ps, es = V(0.05, -0.35, -1.0), V(0.30, 0.65, -0.70)
        n = max(1e-6, drum + knee + spin)
        a, c, d = drum / n, knee / n, spin / n
        w, f, p, e = wd * a + wk * c + ws * d, fd.normalized() * a + fk.normalized() * c + fs.normalized() * d, pd * a + pk * c + ps * d, ed * a + ek * c + es * d
        arm(pose, s, w, e, f, p, hand_mix(OPEN, STICK, a))


# ============================================================================= 7 RAIN DANCE
RAIN_T = 6.0
RAIN_STAMPS = ((0.50, "r"), (1.00, "l"), (1.50, "r"), (2.00, "l"), (2.75, "b"))        # when a foot meets the water (s)
RAIN = None


def _rain_tracks():
    T = RAIN_T
    sky = lambda t: ramp(t, 3.00, 3.60) * (1.0 - ramp(t, 5.45, 5.95))
    look = lambda t: K(t, (0, 20), (0.30, 6), (0.50, 24), (0.80, 6), (1.0, 24), (1.30, 6), (1.50, 24), (1.80, 4), (2.0, 24), (2.36, 14), (2.56, -12), (2.78, 16), (3.05, 8), (3.65, -46), (5.35, -48), (T, 20))
    turn = lambda t: K(t, (0, -8), (0.5, -14), (1.0, 14), (1.5, -14), (2.0, 14), (2.5, 0), (3.6, -16), (4.5, 17), (5.35, -10), (T, -8))
    return {"sky": sky, "look": Follow(look, T, hz=2.8, damp=0.66, loop=True), "turn": Follow(turn, T, hz=2.4, damp=0.7, loop=True)}


def _hit(t, at, before=0.10, after=0.30):
    return bump(t, at, before, after)


def rain_pose(t):
    global RAIN
    RAIN = RAIN or _rain_tracks()
    T = RAIN_T
    t = t % T
    sky = RAIN["sky"](t)
    pose = A.Pose()
    # the weight: over the foot that stays while the other one is up
    x = K(t, (0, 0.045), (0.28, 0.092), (0.50, 0.020), (0.78, -0.092), (1.0, -0.020), (1.28, 0.092), (1.5, 0.020), (1.78, -0.092), (2.0, -0.012), (2.30, 0.0), (3.1, 0.0), (3.9, 0.050), (4.8, -0.050), (5.55, 0.02), (T, 0.045))
    hit = sum(_hit(t, a, 0.09, 0.26) for a, w in RAIN_STAMPS)
    air = _rain_air(t)
    wind = bump(t, 2.36, 0.22, 0.14)
    z = STAND_Z - 0.012 - 0.052 * hit - 0.115 * wind + 0.012 * (bump(t, 0.28, 0.2, 0.2) + bump(t, 0.78, 0.2, 0.2) + bump(t, 1.28, 0.2, 0.2) + bump(t, 1.78, 0.2, 0.2)) + air + 0.016 * sky - 0.050 * bump(t, 2.84, 0.10, 0.36)
    lean = K(t, (0, 5), (0.28, -3), (0.52, 13), (0.78, -2), (1.02, 13), (1.28, -3), (1.52, 13), (1.78, -4), (2.02, 14), (2.36, 25), (2.56, -5), (2.80, 20), (3.10, 9), (3.70, -13), (5.35, -14), (T, 5))
    roll = K(t, (0, -1), (0.28, -5), (0.5, 1), (0.78, 5), (1.0, -1), (1.28, -5), (1.5, 1), (1.78, 5), (2.0, 0), (3.2, 0), (3.95, 4.5), (4.85, -4.5), (5.55, 0), (T, -1))
    body(pose, (x, K(t, (0, 0.0), (2.36, 0.060), (2.56, 0.0), (2.8, 0.045), (3.2, 0.01), (3.75, -0.055), (5.3, -0.058), (T, 0.0)), z),
         (lean * 0.40 - 3.0 * sky * 0, roll, 0.5 * RAIN["turn"](t)), (lean * 0.80, -1.5 * roll, 0.7 * RAIN["turn"](t)),
         (RAIN["look"](t), K(t, (0, 0), (2.9, 0), (3.95, -8), (4.85, 8), (5.5, 0), (T, 0)), K(t, (0, -4), (0.5, -8), (1.0, 8), (1.5, -8), (2.0, 8), (2.5, 0), (3.95, 7), (4.85, -7), (5.5, 0), (T, -4))),
         up=[6.0 * sky + 5.0 * wind * 0] * 2, fore=[-9.0 * sky] * 2)
    feet = {}
    for s in "lr":
        k = side(s)
        P, pitch, y = V(k * 0.195, STAND_Y, FLOOR), 0.0, k * 14.0
        for at, w in RAIN_STAMPS:
            if w != s:
                continue
            u = t - at
            if -0.46 < u < 0.0:
                # up in a round bow, held a moment, then down hard
                h = smooth((u + 0.46) / 0.24) if u < -0.22 else (1.0 if u < -0.12 else 1.0 - ((u + 0.12) / 0.12) ** 2)
                P = P + V(-k * 0.030 * h, -0.115 * h, 0.300 * h)
                pitch = -26.0 * h * (1.0 if u < -0.12 else 1.0 - (u + 0.12) / 0.12) + (10.0 * (1 - h) if u >= -0.12 and h < 0.7 else 0.0) * h
                y = k * lerp(14.0, 20.0, h)
        if air > 0.0:
            P = P + V(0, 0, air + 0.075 * math.sin(math.pi * min(1.0, air / 0.17)) * (air / 0.17))
            pitch = -30.0 * min(1.0, air / 0.06)
        if sky > 0.0:
            # on the sky's side: the heel of the foot without the weight comes up
            pitch = min(pitch, -16.0 * sky * max(0.0, -k * x / 0.050) ** 1.3)
        feet[s] = AN.foot_at(s, P, y, pitch)
    legs(pose, feet, knee_out=(0.20, 0.20))
    fling = [sum(bump(t, a + 0.05, 0.16, 0.24) for a, w in RAIN_STAMPS if w in (s, "b")) for s in "lr"]
    for s, own, other in (("l", fling[0], fling[1]), ("r", fling[1], fling[0])):
        k = side(s)
        stamp = max(own, other)
        # while a knee is up the arms gather, at the stamp they fly out
        low = V(k * 0.360, -0.235, 1.105 + 0.030 * math.sin(TAU * t))
        out = V(k * (0.600 + 0.03 * own), -0.190, 1.300 + 0.090 * own - 0.040 * other)
        w = low.lerp(out, stamp)
        f = V(k * 0.35, -0.85, -0.10).lerp(V(k * 0.88, -0.35, 0.10 + 0.28 * stamp), stamp)
        p = V(-k * 0.60, 0.0, -0.80).lerp(V(k * 0.05, -0.50, -0.85), stamp)
        e = V(k * 0.75, 0.50, -0.40).lerp(V(k * 0.40, 0.75, -0.45), stamp)
        # the jump: they swing back, low past the hips, up in front and over the head, and come down with him
        jump = ramp(t, 2.06, 2.24) * (1.0 - ramp(t, 2.72, 2.86))
        if jump > 0.0:
            wj = V(k * K(t, (2.06, 0.42), (2.24, 0.42), (2.44, 0.40), (2.58, 0.47), (2.70, 0.56), (2.86, 0.62)),
                   K(t, (2.06, 0.02), (2.24, 0.150), (2.34, -0.02), (2.44, -0.300), (2.58, -0.290), (2.70, -0.200), (2.86, -0.19)),
                   K(t, (2.06, 1.10), (2.24, 1.080), (2.34, 0.985), (2.44, 1.120), (2.58, 1.680), (2.70, 1.690), (2.86, 1.36)))
            fj = V(k * K(t, (2.06, 0.20), (2.44, 0.15), (2.60, 0.40), (2.86, 0.85)), K(t, (2.06, 0.10), (2.24, 0.25), (2.36, -0.35), (2.46, -0.90), (2.60, -0.45), (2.86, -0.35)),
                   K(t, (2.06, -0.95), (2.24, -0.90), (2.36, -0.90), (2.46, -0.15), (2.60, 0.85), (2.72, 0.70), (2.86, 0.25)))
            pj = V(-k * 0.8, K(t, (2.3, 0.0), (2.6, -0.65)), -0.15)
            ej = V(k * 0.85, 0.50, -0.35)
            w, f, p, e = w.lerp(wj, jump), f.normalized().lerp(fj.normalized(), jump), p.normalized().lerp(pj.normalized(), jump), e.lerp(ej, jump)
        # the sky: wide open, the palms up; they rise higher with a deep breath
        high = K(t, (3.0, 0), (3.7, 0.15), (4.6, 0.75), (5.3, 1.0), (T, 1.0))
        ws = V(k * lerp(0.690, 0.610, high), lerp(0.020, -0.010, high), lerp(1.470, 1.680, high) + 0.085 * k * math.sin(TAU * (t - 3.05) / 1.8))
        fs, ps, es = V(k * 0.93, -0.12, lerp(0.12, 0.42, high) + 0.30 * k * math.sin(TAU * (t - 3.17) / 1.8)), V(-k * lerp(0.10, 0.42, high), -0.22, 1.0), V(k * 0.10, 0.55, -0.85)
        w, f, p, e = w.lerp(ws, sky), f.normalized().lerp(fs.normalized(), sky), p.normalized().lerp(ps.normalized(), sky), e.lerp(es, sky)
        arm(pose, s, w, e, f, p, hand_mix(RELAX, OPEN, max(0.55, stamp, sky, jump)))
    return pose


def _rain_air(t):
    """The jump into the puddle with both feet: how high he is (m)."""
    a, b = 2.44, 2.75
    if not a < t < b:
        return 0.0
    u = t - a
    return max(0.0, 0.5 * 9.8 * u * (b - a - u))


# ============================================================================= 8 CHAMPION
CHAMPION_T = 3.6
CHAMP_UP, CHAMP_DOWN = 0.36, 0.86   # off the floor and on it again (s)
CHAMP = None


def _champ_air(t):
    if not CHAMP_UP < t < CHAMP_DOWN:
        return 0.0
    u = t - CHAMP_UP
    return 0.5 * 9.8 * u * (CHAMP_DOWN - CHAMP_UP - u)


def champion_pose(t):
    global CHAMP
    T = CHAMPION_T
    CHAMP = CHAMP or {
        "nod": Follow(lambda u: K(u, (0, 0), (0.22, 12), (0.45, -16), (0.80, -10), (0.98, 14), (1.20, 8), (1.52, -9), (2.20, -8), (2.44, 3), (2.70, -9), (T, -7)), T, hz=2.8, damp=0.62),
        "turn": Follow(lambda u: K(u, (0, 0), (1.3, 0), (1.9, -7), (2.6, -6), (3.2, 7), (T, 6)), T, hz=1.6, damp=0.8)}
    air = _champ_air(t)
    pose = A.Pose()
    lean = K(t, (0, 0), (0.22, 34), (0.38, -2), (0.60, -11), (0.84, 6), (0.99, 24), (1.18, 15), (1.50, -5), (1.85, -4), (T, -4))
    z = STAND_Z + K(t, (0, 0), (0.22, -0.215), (CHAMP_UP, 0.030), (0.46, 0.022), (0.80, 0.010), (CHAMP_DOWN, -0.010), (0.99, -0.165), (1.18, -0.120), (1.52, 0.010), (T, 0.006)) + air
    fold = ramp(t, 1.30, 1.72)
    x = K(t, (0, 0), (1.45, 0.0), (1.80, -0.040), (2.8, -0.040), (T, -0.030))
    breath = sway(t - 1.7, 1.7) if t > 1.7 else 0.0
    body(pose, (x, K(t, (0, 0), (0.22, 0.090), (0.40, 0.0), (0.99, 0.060), (1.18, 0.040), (1.5, -0.010), (T, -0.010)), z),
         (lean * 0.55, K(t, (0, 0), (1.4, 0), (1.8, 4.0), (T, 3.5)), K(t, (0, 0), (1.18, 0), (1.8, 7), (T, 6))),
         (lean * 0.85 - 1.8 * breath, K(t, (0, 0), (1.4, 0), (1.8, -4.0), (T, -3.5)), K(t, (0, 0), (1.18, 0), (1.8, -6), (T, -5))),
         (CHAMP["nod"](t), K(t, (0, 0), (1.5, 0), (1.95, -4), (T, -3)), CHAMP["turn"](t)),
         up=[K(t, (0, 0), (0.22, 2), (0.5, 8), (0.99, 0), (1.2, 6), (1.6, 1), (T, 1)) + 1.5 * breath] * 2, fore=[K(t, (0, 0), (0.22, -8), (0.6, 0), (1.05, 9), (1.3, 6), (1.75, 5), (T, 5))] * 2)
    feet = {}
    wide = (0.215, STAND_Y, 16.0)
    for s in "lr":
        k = side(s)
        if t < CHAMP_UP:
            feet[s] = AN.foot_at(s, V(k * STAND_X, STAND_Y, FLOOR), k * STAND_YAW, -46.0 * ramp(t, 0.24, CHAMP_UP))
        elif t < CHAMP_DOWN:
            u = (t - CHAMP_UP) / (CHAMP_DOWN - CHAMP_UP)
            tuck = math.sin(math.pi * u) ** 1.2 * (0.150 if s == "r" else 0.045)
            P = V(k * lerp(STAND_X, wide[0], smooth(u)), STAND_Y + (0.11 if s == "r" else 0.02) * math.sin(math.pi * u), FLOOR + air + tuck)
            feet[s] = AN.foot_at(s, P, k * lerp(STAND_YAW, wide[2], u), -46.0 * (1.0 - smooth((u - 0.45) / 0.50)))
        else:
            # the left foot comes in when he straightens up, and his weight rests on the right one
            steps = [(1.42, 1.72, (0.165, STAND_Y - 0.070, 24.0), 0.040)] if s == "l" else []
            feet[s] = Foot(s, at=wide, steps=steps).pose(t)
    legs(pose, feet, knee_out=(0.16, 0.16))
    S = {s: pose.head("upperarm_" + s) for s in "lr"}
    for s in "lr":
        k = side(s)
        d = 0.018 if s == "l" else 0.0
        HIGH = V(k * 0.10, -0.12, 1.0)
        # back, up with both fists, down hard beside the chest, and they fold
        fold_w, fold_f, fold_p, fold_e = (V(*v) for v in FOLD[s])
        w = AE.spline([(0.0, hang(s)), (0.19, V(k * 0.385, 0.290, 1.095)), (0.35, V(k * 0.310, -0.400, 1.290), False), (0.51, V(k * 0.330, -0.120, 1.950)), (0.80, V(k * 0.350, -0.110, 1.940)),
                       (1.00, V(k * 0.335, -0.225, 1.215)), (1.20, V(k * 0.330, -0.235, 1.235)), (1.45, V(k * 0.260, -0.365, 1.230), False), (1.74, fold_w), (T, fold_w)], t - d * (t < 1.3))
        f = AE.spline([(0.0, V(k * 0.04, -0.16, -1.0)), (0.17, V(k * 0.10, 0.40, -0.88)), (0.28, V(k * 0.06, -0.45, -0.85), False), (0.38, V(0, -0.85, 0.35), False), (0.50, HIGH), (0.80, HIGH), (1.00, V(-k * 0.05, -0.75, 0.62)), (1.20, V(-k * 0.05, -0.72, 0.66)),
                       (1.45, V(-k * 0.55, -0.62, 0.35), False), (1.74, fold_f), (T, fold_f)], t)
        p = AE.spline([(0.0, V(-k, 0.10, 0.0)), (0.22, V(-k, 0.10, 0.0)), (0.36, V(-k, 0.05, 0.3), False), (0.50, V(-k * 0.25, -1.0, 0.0)), (0.80, V(-k * 0.25, -1.0, 0.0)), (1.00, V(-k * 0.70, 0.25, 0.60)), (1.20, V(-k * 0.70, 0.25, 0.60)),
                       (1.45, V(-k * 0.6, 0.7, 0.2), False), (1.74, fold_p), (T, fold_p)], t)
        e = AE.spline([(0.0, V(k * 0.45, 0.75, 0.1)), (0.19, V(k * 0.60, 0.55, 0.45)), (0.33, V(k * 0.55, 0.35, -0.75)), (0.40, V(k * 0.70, 0.20, -0.65)), (0.50, V(k * 0.95, 0.05, -0.20)), (0.80, V(k * 0.95, 0.05, -0.20)), (1.00, V(k * 0.55, 0.70, -0.50)), (1.24, V(k * 0.60, 0.65, -0.50)), (1.70, fold_e), (T, fold_e)], t)
        fist = ramp(t, 0.12, 0.36) * (1.0 - ramp(t, 1.32, 1.58))
        arm(pose, s, w, e, f, p, hand_mix(hand_mix(RELAX, FIST, fist), OPEN if s == "r" else RELAX, fold * (0.4 if s == "r" else 0.0)))
    return pose


# the folded arms, for a man standing straight: the wrist, the hand, its palm, the elbow; the right forearm over the left
FOLD = {"l": ((-0.112, -0.217, 1.198), (-1.005, 0.41, -0.093), (0.271, 0.957, 0.022), (0.707, -0.091, -0.526)),
        "r": ((0.094, -0.32, 1.288), (0.999, -0.019, 0.011), (-0.13, 0.97, 0.156), (-0.586, -0.408, -0.385))}


# ============================================================================= 9 SIXER
SHOULDER = (0.228, -0.019, 1.425)   # a shoulder of a man standing straight


def fist_on(s, at, along):
    """A fist round a handle, for a man standing straight: `at` the handle's middle in the fist, `along` the handle from the little
    finger to the thumb. Returns the wrist, the hand's direction and its palm; the hand goes on where the arm points."""
    k, h, at = side(s), V(*along).normalized(), V(*at)
    u = (at - V(k * SHOULDER[0], SHOULDER[1], SHOULDER[2])).normalized()
    f = (u - h * u.dot(h)).normalized()
    p = h.cross(f) if s == "r" else f.cross(h)
    return at - f * 0.090 - p * 0.040, f, p


def keyed(t, keys):
    """An arm's way through keys (time, (wrist, hand, palm, elbow)[, stop]): the four at t."""
    return [AE.spline([(k[0], V(*k[1][i])) + tuple(k[2:]) for k in keys], t) for i in range(4)]


def put(pose, s, way, hand, frame=None):
    """An arm where keyed says: the wrist, the hand, its palm, the elbow."""
    w, f, p, e = way
    arm(pose, s, w, e, f, p, hand, frame=frame)


def rest_arm(s):
    k = side(s)
    return hang(s), (k * HANG_F[0], HANG_F[1], HANG_F[2]), hang_p(s), (k * HANG_ELBOW[0], HANG_ELBOW[1], HANG_ELBOW[2])


def head_frame(pose):
    """Maps a place given for a man standing straight to where it is on this head."""
    D = pose.P["head"].to_3x3() @ A.REST["head"].to_3x3().inverted()
    return AE.mat(D, pose.head("head") - D @ A.REST["head"].translation)


SIXER_T = 3.4
SIXER_HIT = 0.93                    # the bat meets the ball (s): the sound's beat too
SIXER = None
# both hands on the bat, for a man standing straight: the wrist, the hand, its palm, the elbow. The palms face each other, the thumbs
# lie along the handle: before the right thigh, up behind the right shoulder, through the ball, over the left shoulder
BAT = {
    "r": [(0.44, ((-0.130, -0.330, 1.060), (0.14, -0.52, -0.84), (0.96, 0.24, 0.02), (-0.55, 0.70, -0.25))),
          (0.58, ((-0.130, -0.330, 1.035), (0.14, -0.52, -0.84), (0.96, 0.24, 0.02), (-0.55, 0.70, -0.25))),
          (0.80, ((-0.275, -0.225, 1.330), (0.22, -0.88, 0.42), (0.95, 0.28, 0.08), (-0.70, 0.40, -0.60))),
          (0.87, ((-0.165, -0.320, 1.190), (0.24, -0.86, -0.22), (0.94, 0.26, 0.10), (-0.68, 0.30, -0.62)), False),
          (0.93, ((-0.012, -0.385, 1.120), (0.32, -0.72, -0.58), (0.90, 0.32, 0.12), (-0.60, 0.05, -0.80)), False),
          (0.99, ((0.120, -0.400, 1.255), (0.62, -0.76, -0.08), (0.72, 0.60, 0.05), (-0.45, -0.25, -0.88)), False),
          (1.06, ((0.170, -0.325, 1.490), (0.74, -0.45, 0.42), (0.60, 0.72, -0.18), (-0.30, -0.50, -0.82)), False),
          (1.18, ((0.150, -0.260, 1.620), (0.74, -0.12, 0.66), (0.48, 0.74, -0.42), (-0.25, -0.58, -0.78))),
          (1.28, ((0.145, -0.265, 1.610), (0.74, -0.12, 0.66), (0.48, 0.74, -0.42), (-0.25, -0.58, -0.78)))],
    "l": [(0.44, ((-0.030, -0.335, 1.130), (-0.36, -0.52, -0.78), (-0.90, 0.36, 0.18), (0.60, 0.40, -0.55))),
          (0.58, ((-0.030, -0.335, 1.105), (-0.36, -0.52, -0.78), (-0.90, 0.36, 0.18), (0.60, 0.40, -0.55))),
          (0.80, ((-0.160, -0.310, 1.330), (-0.86, -0.48, 0.10), (-0.46, 0.86, 0.10), (0.20, -0.55, -0.80))),
          (0.87, ((-0.080, -0.365, 1.215), (-0.66, -0.68, -0.30), (-0.66, 0.72, 0.10), (0.35, -0.35, -0.85)), False),
          (0.93, ((0.040, -0.425, 1.150), (-0.32, -0.76, -0.56), (-0.90, 0.40, 0.05), (0.55, -0.10, -0.82)), False),
          (0.99, ((0.170, -0.420, 1.340), (0.02, -0.98, -0.02), (-0.98, 0.02, -0.10), (0.75, -0.05, -0.65)), False),
          (1.06, ((0.235, -0.340, 1.590), (0.06, -0.78, 0.60), (-0.94, -0.28, -0.16), (0.88, -0.15, -0.45)), False),
          (1.18, ((0.232, -0.265, 1.715), (0.04, -0.42, 0.90), (-0.84, -0.52, -0.12), (0.92, -0.25, -0.30))),
          (1.28, ((0.227, -0.270, 1.705), (0.04, -0.42, 0.90), (-0.84, -0.52, -0.12), (0.92, -0.25, -0.30)))],
}


def sixer_pose(t):
    global SIXER
    T = SIXER_T
    yaw = lambda u: K(u, (0, 0), (0.40, -52), (0.80, -60), (0.96, -12, False), (1.12, 24), (1.40, 27), (2.50, 16), (2.80, 8), (T, 0))
    SIXER = SIXER or {
        "nod": Follow(lambda u: K(u, (0, 0), (0.42, 9), (0.80, 6), (0.93, 24), (1.02, 14), (1.40, -23), (2.10, -27), (2.52, -14), (2.76, -20), (3.0, -14), (T, 0)), T, hz=3.0, damp=0.7),
        "gaze": Follow(lambda u: K(u, (0, 0), (0.40, -6), (0.90, -16), (1.25, 30), (1.70, 26), (2.50, 2), (T, 0)), T, hz=2.6, damp=0.75)}
    pose = A.Pose()
    y0 = yaw(t)
    body(pose, (K(t, (0, 0), (0.42, -0.015), (0.80, -0.045), (1.05, 0.035), (1.6, 0.030), (2.6, 0.020), (T, 0)),
                K(t, (0, 0), (0.42, 0.085), (0.80, 0.110), (0.94, 0.0, False), (1.10, -0.105), (1.65, -0.090), (2.85, -0.080), (T, 0)),
                STAND_Z + K(t, (0, 0), (0.42, -0.085), (0.56, -0.095), (0.80, -0.060), (0.93, -0.110), (1.14, -0.030), (1.60, -0.020), (2.55, -0.022), (2.72, 0.0), (3.05, -0.030), (T, 0))),
         (K(t, (0, 0), (0.42, 14), (0.80, 7), (0.93, 10), (1.14, -7), (1.6, -4), (2.6, -4), (T, 0)), K(t, (0, 0), (0.80, -3), (1.14, 5), (1.7, 3), (2.5, 2), (T, 0)), y0),
         (K(t, (0, 0), (0.42, 17), (0.80, 4), (0.93, 13), (1.14, -9), (1.5, -7), (2.45, -5), (2.7, -8), (T, 0)), K(t, (0, 0), (0.80, -4), (0.95, 7), (1.2, 2), (1.7, -4), (2.5, -3), (T, 0)),
          K(t, (0, 0), (0.42, -4), (0.80, -20), (0.95, 6, False), (1.14, 24), (1.30, 20), (1.65, -4), (2.5, -3), (T, 0))),
         (SIXER["nod"](t), K(t, (0, 0), (0.42, 5), (0.9, 7), (1.3, 0), (T, 0)), SIXER["gaze"](t) - y0))
    out = (STAND_X, STAND_Y, STAND_YAW)
    # side on, the left foot strides out to the ball, the right one turns on its toes and comes in behind the stroke
    legs(pose, {"l": Foot("l", steps=[(0.20, 0.40, (0.130, -0.205, -26.0), 0.040), (0.68, 0.90, (0.150, -0.385, 0.0), 0.075), (2.86, 3.08, out, 0.045)]).pose(t),
                "r": Foot("r", steps=[(0.03, 0.26, (0.165, 0.085, 60.0), 0.050), (1.40, 1.64, (0.205, -0.060, 30.0), 0.060), (3.08, 3.30, out, 0.045)],
                          heel=lambda u: K(u, (0, 0), (0.84, 0), (1.06, 42), (1.36, 38), (1.40, 34), (1.64, 0), (T, 0))).pose(t)}, knee_out=(0.10, 0.12))
    C, Hd, Hp = chest(pose), head_frame(pose), hips(pose)
    # the right hand: the bat, the brow to look after the ball, the sky
    brow = [Hd @ V(*BROW), Hd.to_3x3() @ V(*BROW_F), Hd.to_3x3() @ V(*BROW_P)]
    inv = C.inverted()
    brow = (inv @ brow[0], inv.to_3x3() @ brow[1], inv.to_3x3() @ brow[2], (-0.95, 0.10, -0.25))
    sky = ((-0.275, -0.095, 1.925), (0.03, -0.12, 1.0), (0.20, -1.0, 0.0), (-0.95, 0.25, 0.0))
    if t <= 0.44:
        w = keyed(t, [(0.0, rest_arm("r")), (0.24, ((-0.36, -0.20, 1.02), (0.10, -0.75, -0.65), (0.95, 0.10, -0.1), (-0.75, 0.35, -0.3)), False), BAT["r"][0]])
    elif t <= 1.28:
        w = keyed(t, BAT["r"])
    else:
        w = keyed(t, [BAT["r"][-1], (1.42, ((-0.20, -0.42, 1.60), (0.55, -0.35, 0.70), (0.45, 0.75, -0.4), (-0.75, -0.45, -0.45)), False), (1.58, brow), (2.46, brow),
                      (2.58, ((-0.36, -0.36, 1.62), (0.15, -0.45, 0.9), (0.4, -0.8, -0.2), (-0.95, -0.05, -0.3)), False), (2.70, sky), (2.96, sky),
                      (3.16, ((-0.50, -0.20, 1.30), (-0.15, -0.60, -0.75), (0.9, -0.2, -0.3), (-0.75, 0.55, -0.1)), False), (3.36, rest_arm("r")), (T, rest_arm("r"))])
    hold = ramp(t, 0.22, 0.42) * (1.0 - ramp(t, 1.26, 1.44))
    look = ramp(t, 1.40, 1.56) * (1.0 - ramp(t, 2.44, 2.56))
    show = ramp(t, 2.50, 2.66) * (1.0 - ramp(t, 2.98, 3.2))
    put(pose, "r", w, hand_mix(hand_mix(hand_mix(RELAX, FIST, hold), FLAT, look), POINT, show))
    # the left one: the bat, then on his hip
    W, F3 = inv @ (Hp @ V(*HIP)), inv.to_3x3() @ Hp.to_3x3()
    on = (W, F3 @ V(*HIP_F), F3 @ V(*HIP_P), (0.85, 0.50, 0.05))
    if t <= 0.44:
        w = keyed(t, [(0.0, rest_arm("l")), (0.24, ((0.30, -0.24, 1.02), (-0.25, -0.75, -0.60), (-0.95, 0.10, -0.1), (0.75, 0.35, -0.3)), False), BAT["l"][0]])
    elif t <= 1.28:
        w = keyed(t, BAT["l"])
    else:
        w = keyed(t, [BAT["l"][-1], (1.46, ((0.46, -0.28, 1.32), (-0.10, -0.75, -0.60), (-0.9, 0.2, -0.3), (0.90, 0.20, 0.0)), False), (1.66, on), (2.92, on),
                      (3.10, ((0.40, -0.10, 1.02), (0.0, -0.45, -0.90), (-1.0, 0.1, 0.0), (0.70, 0.70, 0.1)), False), (3.32, rest_arm("l")), (T, rest_arm("l"))])
    put(pose, "l", w, hand_mix(hand_mix(RELAX, FIST, hold), FLAT, ramp(t, 1.44, 1.62) * (1.0 - ramp(t, 2.94, 3.2)) * 0.7))
    return pose


# the left hand on the hip, for a man standing straight
HIP, HIP_F, HIP_P = (0.262, 0.020, 1.040), (-0.36, -0.90, -0.22), (-0.92, 0.36, 0.0)


# ============================================================================= 10 KICK START
KICK_T = 3.2
KICK_STAMPS = (0.80, 1.30)          # the foot comes down on the starter (s): the sound's beats too
KICK_REVS = (1.60, 1.95, 2.30)      # the throttle is turned up
KICK = None


def _kick_foot(t):
    """How high the right foot is (0..1): up without haste, down hard."""
    a = ramp(t, 0.36, 0.64) * (1.0 - smooth((t - 0.67) / (KICK_STAMPS[0] - 0.67)))
    return a + 0.92 * ramp(t, 0.93, 1.15) * (1.0 - smooth((t - 1.17) / (KICK_STAMPS[1] - 1.17)))


def kick_pose(t):
    global KICK
    T = KICK_T
    down = lambda u: sum(bump(u, at + 0.03, 0.09, 0.22) for at in KICK_STAMPS)
    revs = lambda u: sum(ramp(u, at, at + 0.07) * (1.0 - ramp(u, at + 0.15, at + 0.29)) for at in KICK_REVS)
    KICK = KICK or {
        "nod": Follow(lambda u: K(u, (0, 0), (0.35, 9), (0.62, 5), (1.38, 7), (2.45, 5), (2.68, -13), (2.92, -10), (T, 0)) + 10 * down(u) - 7 * revs(u), T, hz=3.4, damp=0.55),
        "lean": Follow(lambda u: K(u, (0, 0), (0.35, 12), (1.40, 13), (2.45, 11), (2.72, 0), (T, 0)) + 9 * down(u) - 4 * revs(u), T, hz=3.0, damp=0.6)}
    up, dn, rev = _kick_foot(t), down(t), revs(t)
    on = ramp(t, 1.36, 1.50) * (1.0 - ramp(t, 2.50, 2.66))
    shake = on * math.sin(TAU * 9.0 * t)
    pose = A.Pose()
    wide = ramp(t, 0.05, 0.30) * (1.0 - ramp(t, 2.72, 3.05))
    body(pose, (K(t, (0, 0), (0.34, 0.010), (1.36, 0.0), (2.6, 0.0), (T, 0)) + 0.060 * up - 0.030 * dn, 0.050 * wide + 0.010 * dn,
                STAND_Z - 0.050 * wide + 0.030 * up - 0.055 * dn + 0.010 * rev + 0.0015 * shake),
         (KICK["lean"](t) * 0.50, -4.5 * up + 2.5 * dn, 5.0 * up - 4.0 * dn),
         (KICK["lean"](t) * 0.75, 3.5 * up - 2.0 * dn + 1.2 * shake, -4.0 * up + 3.0 * dn),
         (KICK["nod"](t), 1.5 * up + 0.8 * shake, K(t, (0, 0), (0.45, -9), (1.25, -9), (1.45, 0), (T, 0))),
         up=[3.0 * wide + 2.0 * shake + 5.0 * rev, 3.0 * wide - 2.0 * shake + 6.0 * rev], fore=[7.0 * wide, 7.0 * wide])
    out, base = (STAND_X, STAND_Y, STAND_YAW), (0.205, STAND_Y, 16.0)
    left = Foot("l", steps=[(0.03, 0.24, base, 0.035), (2.90, 3.10, out, 0.035)]).pose(t)
    if 0.34 < t < 1.34:
        # up beside the machine with the toes hanging, down flat
        right = AN.foot_at("r", V(-(base[0] + 0.030 * up), base[1] + 0.045 * up, FLOOR + 0.330 * up), -(base[2] + 6 * up), -30.0 * min(1.0, up * 1.6))
    else:
        right = Foot("r", steps=[(0.10, 0.31, base, 0.035), (2.70, 2.90, out, 0.035)]).pose(t)
    legs(pose, {"l": left, "r": right}, knee_out=(0.14, 0.14 + 0.16 * up))
    # the fists on the bar's ends, which stand still in the room; the right one turns the throttle
    C = chest(pose)
    for s in "lr":
        k = side(s)
        roll = 35.0 * rev if s == "r" else 0.0
        w, f, p = fist_on(s, (k * 0.330, -0.560, 1.060), (-k * 1.0, -0.12, 0.10))
        R = rot(X, -8.0 - roll)
        at = V(k * 0.330, -0.560, 1.060) + V(0, 0.0015 * shake, 0.002 * shake)
        w = at + R @ (w - V(k * 0.330, -0.560, 1.060))
        bar = (w, R @ f, R @ p, V(k * 0.80, 0.25, -0.50 + 0.25 * rev * (s == "r")))
        r = rest_arm(s)
        rest = (C @ r[0], C.to_3x3() @ V(*r[1]), C.to_3x3() @ V(*r[2]), C.to_3x3() @ V(*r[3]))
        off = 2.62 + (0.05 if s == "l" else 0.0)
        way = keyed(t, [(0.0, rest), (0.18, ((k * 0.37, -0.24, 1.06), (-k * 0.1, -0.85, -0.45), (-k * 0.7, 0.1, -0.65), (k * 0.75, 0.45, -0.3)), False), (0.34, bar), (off, bar),
                        (off + 0.20, ((k * 0.40, -0.26, 1.05), (k * 0.05, -0.60, -0.80), (-k * 0.9, 0.1, -0.3), (k * 0.70, 0.60, -0.1)), False), (off + 0.42, rest), (T, rest)])
        put(pose, s, way, hand_mix(RELAX, FIST, ramp(t, 0.18, 0.34) * (1.0 - ramp(t, off, off + 0.22))), frame=False)
    return pose


# ============================================================================= 11 TAAL THOK
THOK_T = 2.8
THOK_SLAPS = ((0.60, "r"), (1.10, "l"))     # the palm meets the thigh (s): the sound's beats too
THOK_STAMPS = (0.80, 1.30)                  # and that foot the floor
THOK = None


def _thok_knee(t, s):
    at, down = (0.60, 0.80) if s == "r" else (1.10, 1.30)
    return ramp(t, at - 0.24, at - 0.01) * (1.0 - smooth((t - at - 0.03) / (down - at - 0.03)))


def thok_pose(t):
    global THOK
    T = THOK_T
    hit = lambda u: sum(bump(u, at + 0.03, 0.08, 0.20) for at in THOK_STAMPS)
    THOK = THOK or {
        "nod": Follow(lambda u: K(u, (0, 0), (0.34, 10), (0.60, 13), (0.86, 6), (1.10, 13), (1.34, 6), (1.60, -11), (1.96, -9), (2.12, 2), (2.35, -4), (T, 0)), T, hz=3.0, damp=0.6),
        "lean": Follow(lambda u: K(u, (0, 0), (0.34, 14), (0.60, 20), (0.85, 13), (1.10, 20), (1.34, 13), (1.58, -8), (2.05, -5), (2.40, 3), (T, 0)), T, hz=3.2, damp=0.6)}
    r, l, h = _thok_knee(t, "r"), _thok_knee(t, "l"), hit(t)
    pose = A.Pose()
    lean = THOK["lean"](t)
    body(pose, (0.075 * r - 0.075 * l, K(t, (0, 0), (0.34, 0.060), (1.34, 0.060), (1.6, 0.030), (2.3, 0.030), (T, 0)),
                STAND_Z + K(t, (0, 0), (0.34, -0.120), (1.34, -0.120), (1.58, -0.135), (2.10, -0.125), (2.70, -0.012), (T, 0)) + 0.045 * (r + l) - 0.045 * h),
         (lean * 0.45, -5.0 * r + 5.0 * l, 9.0 * r - 9.0 * l), (lean * 0.70, 8.0 * r - 8.0 * l, K(t, (0, 0), (0.60, 9), (0.85, 0), (1.10, -9), (1.35, 0), (T, 0))),
         (THOK["nod"](t), K(t, (0, 0), (0.60, 4), (0.85, 0), (1.10, -4), (1.4, 0), (2.02, -5), (2.4, 0), (T, 0)), -9.0 * r + 9.0 * l),
         up=[K(t, (0, 0), (1.34, 0), (1.55, 7), (2.05, 4), (T, 0))] * 2, fore=[K(t, (0, 0), (0.5, 5), (1.34, 3), (1.58, -8), (2.1, -4), (T, 0))] * 2)
    out, base, feet = (STAND_X, STAND_Y, STAND_YAW), (0.265, STAND_Y, 24.0), {}
    for s, u, first, last in (("l", l, (0.02, 0.20), (2.46, 2.68)), ("r", r, (0.14, 0.34), (2.26, 2.48))):
        k = side(s)
        if u > 0.0:
            feet[s] = AN.foot_at(s, V(k * (base[0] - 0.030 * u), base[1] - 0.090 * u, FLOOR + 0.360 * u), k * (base[2] - 4 * u), -26.0 * min(1.0, 1.6 * u))
        else:
            feet[s] = Foot(s, steps=[first + (base, 0.045), last + (out, 0.045)]).pose(t)
    legs(pose, feet, knee_out=(0.22, 0.22))
    C = chest(pose)
    inv = C.inverted()
    for s, (at, _) in zip("rl", THOK_SLAPS):
        k = side(s)
        # on the thigh, a little over half way to the knee; the palm along it and to the inside
        a, b = pose.head("thigh_" + s), pose.head("calf_" + s)
        along = (b - a).normalized()
        n = V(k * 0.22, -0.15, 1.0)
        n = (n - along * n.dot(along)).normalized()
        f = (along * 0.80 + V(-k * 0.45, 0, 0)).normalized()
        f = (f - n * f.dot(n)).normalized()
        slap = (inv @ (a.lerp(b, 0.60) + n * 0.150 - f * 0.080), inv.to_3x3() @ f, inv.to_3x3() @ (n * -1.0), (k * 0.80, 0.45, 0.15))
        high = ((k * 0.500, -0.170, 1.760), (k * 0.10, -0.25, 0.95), (-k * 0.35, -0.95, 0.0), (k * 0.95, 0.20, -0.25))
        guard = ((k * 0.400, -0.300, 1.150), (-k * 0.10, -0.85, 0.10), (-k * 0.85, 0.10, -0.40), (k * 0.80, 0.45, -0.20))
        open_ = ((k * 0.690, -0.090, 1.470), (k * 0.90, -0.30, 0.25), (0.0, -0.45, 0.90), (k * 0.10, 0.55, -0.85))
        swing = ((k * 0.545, -0.360, 1.330), (k * 0.02, -0.98, -0.20), (-k * 0.55, -0.15, -0.80), (k * 0.92, 0.35, 0.10))
        keys = [(0.0, rest_arm(s)), (0.25, high), (0.34, high)] if s == "r" else [(0.0, rest_arm(s)), (0.34, guard), (0.58, guard), (0.80, high), (0.86, high)]
        keys += [(at - 0.12, swing, False), (at, slap), (at + 0.05, slap), (at + 0.22 if s == "l" else 0.88, guard)]
        if s == "r":
            keys += [(1.30, guard)]
        keys += [(1.54, open_), (1.72, open_)]
        if s == "r":
            # one call: come on then
            call = ((-0.330, -0.420, 1.330), (0.05, -0.90, 0.35), (0.10, 0.30, 0.95), (-0.55, 0.25, -0.80))
            keys += [(1.94, call), (2.16, call), (2.34, ((-0.40, -0.26, 1.10), (-0.05, -0.70, -0.65), (0.9, 0.1, 0.1), (-0.65, 0.65, -0.2)), False)]
        else:
            keys += [(2.10, open_), (2.38, ((0.55, -0.14, 1.12), (0.25, -0.40, -0.80), (-0.7, -0.4, 0.3), (0.60, 0.75, -0.1)), False)]
        w = keyed(t, keys + [(2.62 if s == "r" else 2.76, rest_arm(s)), (T, rest_arm(s))])      # (the left leg comes in later)
        fist = ramp(t, 1.36, 1.54) * (1.0 - ramp(t, 1.72, 1.86) if s == "r" else 1.0 - ramp(t, 2.12, 2.34)) * 0.9
        flat = ramp(t, 0.16, 0.40) * (1.0 - ramp(t, 1.30, 1.45))
        hand = hand_mix(hand_mix(RELAX, FLAT, flat), FIST, fist)
        if s == "r" and 1.72 < t < 2.4:
            come = ramp(t, 1.74, 1.90) * (1.0 - ramp(t, 2.18, 2.36))
            hand = hand_mix(hand, hand_mix(OPEN, CALL, bump(t, 2.03, 0.09, 0.12)), come)
        put(pose, s, w, hand)
    return pose


# ============================================================================= 12 SWAG
SWAG_T = 2.6
SWAG_BRUSHES, SWAG_PULL = (0.45, 0.75), 1.30        # the hand goes over the shoulder, the collar is put right (s): the sound's beats too
SWAG = None


def swag_pose(t):
    global SWAG
    T = SWAG_T
    pull = bump(t, SWAG_PULL, 0.09, 0.16)
    SWAG = SWAG or {
        "nod": Follow(lambda u: K(u, (0, 0), (0.30, 4), (0.45, 6), (0.75, 5), (1.05, -3), (1.30, -9), (1.62, -10), (2.15, -9), (T, 0)), T, hz=2.8, damp=0.65),
        "turn": Follow(lambda u: K(u, (0, 0), (0.34, 24), (0.80, 22), (1.10, 0), (1.45, -2), (1.72, 15), (2.18, 14), (T, 0)), T, hz=2.6, damp=0.7)}
    pose = A.Pose()
    lead = ramp(t, 0.05, 0.36) * (1.0 - ramp(t, 2.20, 2.55))
    body(pose, (-0.058 * lead, -0.006 * lead, STAND_Z - 0.012 * lead + 0.012 * pull),
         (-2.0 * lead, 5.0 * lead, 7.0 * lead), (K(t, (0, 0), (0.4, 1), (1.05, -1), (1.30, -5), (1.65, -7), (2.15, -6), (T, 0)), -6.5 * lead, K(t, (0, 0), (0.40, 6), (0.80, 5), (1.1, -6), (1.7, 2), (2.15, 2), (T, 0))),
         (SWAG["nod"](t), K(t, (0, 0), (0.4, 5), (0.8, 4), (1.1, 0), (1.72, -4), (2.15, -4), (T, 0)), SWAG["turn"](t)),
         up=[8.0 * pull + K(t, (0, 0), (1.55, 0), (1.72, 6), (1.95, 1), (T, 0))] * 2, fore=[K(t, (0, 0), (0.5, 3), (1.3, 5), (1.7, -5), (2.15, -4), (T, 0))] * 2)
    legs(pose, {"l": Foot("l", steps=[(0.08, 0.30, (0.215, STAND_Y - 0.045, 26.0), 0.040), (2.28, 2.50, (STAND_X, STAND_Y, STAND_YAW), 0.040)],
                          heel=lambda u: K(u, (0, 0), (0.32, 0), (0.50, 9), (2.10, 8), (2.26, 0), (T, 0))).pose(t), "r": Foot("r").pose(t)}, knee_out=(0.20, 0.08))
    # over the left shoulder twice, outward, the fingers flat; then both hands put the collar right, and open: well?
    def brush(x, off):
        n = V(0.10, -0.62, 0.78).normalized()
        f = V(0.97, 0.16, 0.06)
        f = (f - n * f.dot(n)).normalized()
        at = V(x, -0.115, 1.505) + n * off
        return at - f * 0.105 + n * 0.022, f, n * -1.0, (-0.45, -0.70, -0.55)
    collar = {s: ((side(s) * 0.128, -0.245, 1.395), (-side(s) * 0.52, 0.20, 0.83), (-side(s) * 0.35, 0.90, -0.42), (side(s) * 0.85, -0.10, -0.50)) for s in "lr"}
    tug = {s: ((side(s) * 0.140, -0.310, 1.390), (-side(s) * 0.52, 0.12, 0.85), (-side(s) * 0.35, 0.90, -0.35), (side(s) * 0.90, -0.10, -0.40)) for s in "lr"}
    shrug = {s: ((side(s) * 0.455, -0.150, 1.040), (side(s) * 0.42, -0.45, -0.78), (side(s) * 0.10, -0.86, 0.50), (side(s) * 0.55, 0.80, -0.2)) for s in "lr"}
    fall = {s: ((side(s) * 0.330, -0.330, 1.200), (side(s) * 0.05, -0.88, 0.10), (-side(s) * 0.15, 0.15, 0.95), (side(s) * 0.75, 0.40, -0.45)) for s in "lr"}
    a, b = SWAG_BRUSHES
    w = keyed(t, [(0.0, rest_arm("r")), (0.18, ((-0.20, -0.36, 1.27), (0.55, -0.45, 0.45), (0.45, 0.65, -0.5), (-0.65, -0.35, -0.65)), False), (0.33, brush(0.16, 0.030)),
                  (a, brush(0.24, 0.0), False), (0.54, brush(0.33, 0.045)), (0.64, brush(0.17, 0.050)), (b, brush(0.24, 0.0), False), (0.85, brush(0.34, 0.050)),
                  (1.06, collar["r"]), (1.18, collar["r"]), (SWAG_PULL, tug["r"]), (1.42, collar["r"]), (1.60, fall["r"], False), (1.80, shrug["r"]), (2.16, shrug["r"]), (2.50, rest_arm("r")), (T, rest_arm("r"))])
    grab = ramp(t, 0.96, 1.08) * (1.0 - ramp(t, 1.44, 1.58))
    wide = ramp(t, 1.52, 1.74) * (1.0 - ramp(t, 2.16, 2.42))
    put(pose, "r", w, hand_mix(hand_mix(hand_mix(RELAX, FLAT, ramp(t, 0.16, 0.32) * (1.0 - ramp(t, 0.86, 1.0))), STICK, grab), OPEN, wide))
    w = keyed(t, [(0.0, rest_arm("l")), (0.40, (hang("l", 0.02, 0.02, 0.01), (0.10, -0.10, -1.0), (-1.0, 0.1, 0.0), (0.55, 0.75, 0.1))), (0.78, (hang("l", 0.02, 0.02, 0.01), (0.10, -0.10, -1.0), (-1.0, 0.1, 0.0), (0.55, 0.75, 0.1))),
                  (0.94, ((0.33, -0.30, 1.17), (-0.25, -0.55, 0.60), (-0.6, 0.6, 0.1), (0.75, 0.15, -0.65)), False), (1.08, collar["l"]), (1.18, collar["l"]), (SWAG_PULL, tug["l"]), (1.42, collar["l"]),
                  (1.60, fall["l"], False), (1.80, shrug["l"]), (2.16, shrug["l"]), (2.50, rest_arm("l")), (T, rest_arm("l"))])
    put(pose, "l", w, hand_mix(hand_mix(RELAX, STICK, grab), OPEN, wide))
    return pose


# ============================================================================= build
ANIMS = [
    ("emote_wave", WAVE_T, False, wave_pose), ("emote_come", COME_T, False, come_pose), ("emote_clap", CLAP_T, False, clap_pose),
    ("emote_laugh", LAUGH_T, False, laugh_pose), ("emote_salute", SALUTE_T, False, salute_pose), ("emote_dhol", DHOL_T, True, dhol_pose),
    ("emote_rain", RAIN_T, True, rain_pose), ("emote_champion", CHAMPION_T, False, champion_pose),
    ("emote_sixer", SIXER_T, False, sixer_pose), ("emote_kick", KICK_T, False, kick_pose), ("emote_thok", THOK_T, False, thok_pose),
    ("emote_swag", SWAG_T, False, swag_pose),
]


def build(only=None):
    arm_ob = AN.arm
    arm_ob.animation_data_create()
    info = {}
    for name, seconds, loop, fn in ANIMS:
        if only and name not in only:
            continue
        n = int(round(seconds * FPS))
        poses = [fn(i / FPS) for i in range(n + 1)]
        act = A.write_action(name, [AE.copy_B(p) for p in poses], FPS, loop)
        tr = arm_ob.animation_data.nla_tracks.new()
        tr.name = name
        tr.strips.new(name, 0, act)
        tr.mute = True
        info[name] = {"seconds": n / FPS, "loop": loop, "poses": poses}
        print("built", name, n + 1, "frames")
    arm_ob.animation_data.action = None
    return info


def write_npz(info, path):
    """Every bone's place in the room for every picture, for emotes_look.py: bones, rest [b, 4, 4], and a clip's [n, b, 4, 4]."""
    import numpy as np
    names = list(A.ORDER)
    data = {"bones": np.array(names), "rest": np.array([[list(r) for r in A.REST[b]] for b in names])}
    for name, d in info.items():
        data[name] = np.array([[[list(r) for r in p.P[b]] for b in names] for p in d["poses"]])
        data[name + "_loop"] = np.array(d["loop"])
    np.savez_compressed(path, **data)


def main(argv):
    def arg(name, default=None):
        return argv[argv.index(name) + 1] if name in argv else default
    only = arg("--only")
    AE.load_character()
    info = build(only.split(",") if only else None)
    if arg("--npz"):
        write_npz(info, arg("--npz"))
    if "--no-export" not in argv:
        AE.strip_for_export(set(info.keys()))
        with tempfile.TemporaryDirectory() as tmp:
            glb = arg("--glb", os.path.join(tmp, "emotes.glb"))
            AE.export(glb)
            emotes_pack.pack(glb, arg("--out", OUT), [a[0] for a in ANIMS])


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
