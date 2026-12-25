// The keys of the emotes, read from the file tools/character/emotes_pack.py writes (Resources/Art/character/emotes.bytes; its
// form is described there): for each of the eight the turns of the 53 bones and the hips' place, 30 pictures a second. The
// game puts them on the bones itself, over the finished pose, so they need no clip of the engine's own: 280 kB for all eight,
// and a man who makes none costs nothing. Engine-free, with the skeleton at rest, so that the moves are tested without Unity.
using System;
using System.Text;

namespace WolfArena.Core.Rules.Character
{
    public sealed class EmoteMoves
    {
        const int Version = 1;
        const float Turn = 1f / 32767f, Place = 1e-4f;

        sealed class Clip
        {
            public string Name;
            public int Frames, Hips;                // (Hips, At: where in `keys` they begin)
            public int[] At;
            public byte[] Step;
        }

        Clip[] clips;
        short[] keys;

        /// The bones' names, in the order of the turns Sample gives.
        public string[] Bones { get; private set; }

        /// Each bone's parent in Bones (-1: the root).
        public int[] Parents { get; private set; }

        /// Each bone's place in its parent at rest, three numbers a bone (Unity's axes: his left is -x, his front +z).
        public float[] Rest { get; private set; }

        /// Which of the bones the hips are: the only one whose place moves.
        public int Hips { get; private set; }

        public int PicturesASecond { get; private set; }

        public int Count => clips.Length;
        public string Name(int clip) => clips[clip].Name;
        public double Seconds(int clip) => (clips[clip].Frames - 1) / (double)PicturesASecond;

        /// The file's moves; null for a file that is none (cut short, or another version).
        public static EmoteMoves Read(byte[] data)
        {
            try
            {
                return Parse(data);
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        static EmoteMoves Parse(byte[] d)
        {
            if (d == null || d.Length < 8 || d[0] != 'E' || d[1] != 'M' || d[2] != 'O' || d[3] != 'T' || d[4] != Version)
                return null;
            int bones = d[5], count = d[6], p = 8;
            var m = new EmoteMoves
            {
                PicturesASecond = d[7], Bones = new string[bones], Parents = new int[bones], Rest = new float[bones * 3], clips = new Clip[count],
                keys = new short[(d.Length + 1) / 2],
            };
            if (m.PicturesASecond == 0)
                return null;
            for (int b = 0; b < bones; b++)
            {
                m.Parents[b] = d[p] == 255 ? -1 : d[p];
                p++;
                for (int k = 0; k < 3; k++, p += 4)
                    m.Rest[b * 3 + k] = BitConverter.ToSingle(d, p);
                m.Bones[b] = Text(d, ref p);
            }
            m.Hips = Array.IndexOf(m.Bones, "pelvis");
            int to = 0;
            for (int c = 0; c < count; c++)
            {
                var clip = m.clips[c] = new Clip { Name = Text(d, ref p), Frames = d[p] | d[p + 1] << 8, At = new int[bones], Step = new byte[bones] };
                p += 2;
                if (clip.Frames < 2)
                    return null;
                clip.Hips = to;
                m.Take(d, ref p, ref to, clip.Frames * 3);
                for (int b = 0; b < bones; b++)
                {
                    int step = clip.Step[b] = d[p++];
                    clip.At[b] = to;
                    m.Take(d, ref p, ref to, step == 0 ? 4 : ((clip.Frames - 1) / step + 1) * 4);
                }
            }
            return p == d.Length && m.Hips >= 0 ? m : null;
        }

        static string Text(byte[] d, ref int p)
        {
            string s = Encoding.ASCII.GetString(d, p + 1, d[p]);
            p += 1 + d[p];
            return s;
        }

        void Take(byte[] d, ref int p, ref int to, int numbers)
        {
            for (int i = 0; i < numbers; i++, p += 2)
                keys[to++] = (short)(d[p] | d[p + 1] << 8);
        }

        /// The pose `time` s into a clip: every bone's turn in its parent (x, y, z, w one after the other in `turns`, four numbers
        /// a bone) and the hips' place in theirs. Between two pictures it goes from one to the other; before the first and
        /// after the last it holds.
        public void Sample(int clip, double time, float[] turns, out float x, out float y, out float z)
        {
            Clip c = clips[clip];
            float at = (float)Math.Min(Math.Max(time * PicturesASecond, 0.0), c.Frames - 1);
            int i = Math.Min((int)at, c.Frames - 2), k = c.Hips + i * 3;
            float f = at - i;
            x = (keys[k] + (keys[k + 3] - keys[k]) * f) * Place;
            y = (keys[k + 1] + (keys[k + 4] - keys[k + 1]) * f) * Place;
            z = (keys[k + 2] + (keys[k + 5] - keys[k + 2]) * f) * Place;
            for (int b = 0, o = 0; b < c.At.Length; b++, o += 4)
            {
                int step = c.Step[b];
                k = c.At[b];
                if (step == 0)
                {
                    turns[o] = keys[k] * Turn;
                    turns[o + 1] = keys[k + 1] * Turn;
                    turns[o + 2] = keys[k + 2] * Turn;
                    turns[o + 3] = keys[k + 3] * Turn;
                    continue;
                }
                i = Math.Min((int)at / step, (c.Frames - 1) / step - 1);
                f = at / step - i;
                k += i * 4;
                float qx = keys[k] + (keys[k + 4] - keys[k]) * f, qy = keys[k + 1] + (keys[k + 5] - keys[k + 1]) * f;
                float qz = keys[k + 2] + (keys[k + 6] - keys[k + 2]) * f, qw = keys[k + 3] + (keys[k + 7] - keys[k + 3]) * f;
                float one = 1f / (float)Math.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
                turns[o] = qx * one;
                turns[o + 1] = qy * one;
                turns[o + 2] = qz * one;
                turns[o + 3] = qw * one;
            }
        }
    }
}
