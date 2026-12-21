// lan21, Unity only (MI-1, VC-RISK-01; Tools/ported_from/unity_only.txt): Assets/WolfArena/Scripts/Net.Protocol/Lan/
// LanMicCheck.cs, assembly WolfArena.Net.Protocol (engine-free). PLAY WITHOUT INTERNET's mic check as its page runs it: UI's
// LanPage steps it every frame while the page is open, and HOST or JOIN (the Lan leaves its choice: a role, or getting
// ready) starts NetVoice.StartMicCheck, before any pairing, so Android's microphone questions come on this page and not
// while the LAN match loads. The page's status line gets the check's note (NetVoice.CheckNote) under the tab's own line.
// Godot has no such check (NetVoiceMicCheckTests).
namespace WolfArena.Net.Protocol
{
    /// <summary>PLAY WITHOUT INTERNET's mic check on HOST or JOIN, and its line on the page (see the file's head).</summary>
    public sealed class LanMicCheck
    {
        bool choosing = true;

        /// <summary>Every frame while the page is open: HOST or JOIN since the last step (the Lan no longer choosing)
        /// starts the hub's mic check. `lan` null: none yet (choosing); `voice` null: no hub, nothing.</summary>
        public void Step(Lan lan, NetVoice voice)
        {
            bool now = lan == null || (lan.Role == "" && !lan.GettingReady());
            if (choosing && !now)
                voice?.StartMicCheck();
            choosing = now;
        }

        /// <summary>The page's status line: the tab's `line`, and under it the mic check's note while it holds the
        /// mic OFF (NetVoice.CheckNote).</summary>
        public static string Status(string line, NetVoice voice)
        {
            string note = voice != null ? voice.CheckNote : "";
            if (note == "")
                return line;
            return string.IsNullOrEmpty(line) ? note : line + "\n" + note;
        }
    }
}
