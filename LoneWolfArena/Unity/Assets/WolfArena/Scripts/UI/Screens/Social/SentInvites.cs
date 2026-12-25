// Whom this player has asked into his team, and how it stands with each (not in Godot, where a window over the list said it for the last
// one): several friends are asked side by side, one tap each, and their own rows say ASKED, how long the question still stands, and NO.
// Plain rules, no interface: SocialPanel draws them, SocialTeam tells them what happens. Allocates only when somebody is asked.
using System;
using System.Collections.Generic;

namespace WolfArena.UI
{
    public sealed class SentInvites
    {
        /// <summary>A question stands so long (s: Cloud's own), and a "no" is shown so long.</summary>
        public const double WAITS_S = 25.0, NO_S = 3.0;

        public enum State { None, Asked, Declined }

        sealed class One
        {
            public string Id, Name;
            public State Is;
            public double Left;
        }

        readonly List<One> all = new List<One>();

        /// <summary>Counts every change of what a row shows.</summary>
        public int Changes { get; private set; }

        One Find(string id)
        {
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].Id, id, StringComparison.Ordinal))
                    return all[i];
            return null;
        }

        /// <summary>The question went out to `id` (again, too: it stands its whole time).</summary>
        public void Ask(string id, string name)
        {
            One o = Find(id);
            if (o != null)
                all.Remove(o);
            all.Add(new One { Id = id ?? "", Name = name ?? "", Is = State.Asked, Left = WAITS_S });
            Changes++;
        }

        /// <summary>He is in the team, or it is over: nothing stands any more.</summary>
        public void Forget(string id)
        {
            One o = Find(id);
            if (o == null)
                return;
            all.Remove(o);
            Changes++;
        }

        /// <summary>One of this name said no (the answer comes with the name alone): the one asked last. False: nobody of it was
        /// asked.</summary>
        public bool Decline(string name)
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i].Is != State.Asked || !string.Equals(all[i].Name, name, StringComparison.Ordinal))
                    continue;
                all[i].Is = State.Declined;
                all[i].Left = NO_S;
                Changes++;
                return true;
            }
            return false;
        }

        public State Of(string id) => Find(id)?.Is ?? State.None;

        /// <summary>How much of the question's time is left, 1 to 0.</summary>
        public float Share(string id) => Find(id) is One o && o.Is == State.Asked ? (float)(o.Left / WAITS_S) : 0f;

        /// <summary>`delta` s later.</summary>
        public void Step(double delta)
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if ((all[i].Left -= delta) > 0.0)
                    continue;
                all.RemoveAt(i);
                Changes++;
            }
        }
    }
}
