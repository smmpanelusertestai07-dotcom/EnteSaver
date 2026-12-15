// matchmake lane: Assets/WolfArena/Scripts/UI/Screens/Search/CloudGroupMode.cs, assembly WolfArena.UI.
// cloud.gd set_group_mode on a base whose Cloud has none yet: the leader's SELECT MODE pick (mode, team size, DUEL) in
// the group, the members put on their default sides when the size changes, as the group's START needs them
// (cloud.gd group_start calls it before NetGroup.plan: a group of 3 that was SQUAD plays its own 2 VS 1 in DUO, a group
// of 3 that was DUO searches for the rest in SQUAD). An extension method, so LobbyOnline's c.SetGroupMode(...) reaches
// this one on a base without Cloud.SetGroupMode and the social lane's own (Cloud.Groups.cs, ulane/social) once it is
// merged: C# picks an instance method over any extension, with no edit here.
// TODO(social): at that merge this file goes (social's also sends the roster to the members, _group_roster, says
// group_changed, and keeps the leader's own sides, _grp.manual, which only its set_group_team sets: false here).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    /// cloud.gd set_group_mode until the social lane's Cloud.SetGroupMode is merged (the file's head).
    static class CloudGroupMode
    {
        /// The leader's SELECT MODE pick, shown to the members (their SELECT MODE follows it). Nothing for a member, a
        /// size other than 1, 2 or 4, or a room (a room keeps the mode its host opened it with).
        public static void SetGroupMode(this Cloud c, string mode, long size, bool duel = false)
        {
            if (c == null || c.Group.IsEmpty() || !string.Equals(GV.Str(c.Group.Get("leader", "")), c.MyId, StringComparison.Ordinal)
                || !(size == 1 || size == 2 || size == 4) || c.InRoom())
                return;
            mode = mode ?? "";
            c.Group["mode"] = GStr.Left(mode, 16);
            c.Group["duel"] = duel && string.Equals(mode, "lonewolf", StringComparison.Ordinal) && size == 1;    // (DUEL is LONE WOLF SOLO's)
            if (GV.Int(c.Group.Get("size", 0L)) == size)
                return;
            c.Group["size"] = size;
            if (c.Group.Get("members") is List<object> members)
                NetGroup.Arrange(members, size, false);
        }
    }
}
