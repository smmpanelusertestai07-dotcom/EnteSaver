// Social lane, STEP 3 (the cloud rooms protocol): Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.GroupCode.cs, ported
// from scripts/cloud.gd on main 25416e0 (its last change 65f9cbc; Tools/ported_from/social.txt): "GROUP CODE (join by code)"
// (cloud.gd 5798-6165), so far what a group's roster says of it and how it reads one: group_code, code_topic,
// is_group_code and code_display. The rest of the section (the code's key and tag, JOIN BY CODE and its asks and
// answers: _tick_code, _on_code_ask, _on_code_answer, group_duel_tag ...) is the social lane's next step: its calls are
// still the stubs at the end of Cloud.cs and Cloud.Lobby.cs. Its consts and fields (CODE_*, my_code, code_join,
// code_state, _code_topic ...) are Cloud.cs's. Held to Godot's answers by Tests/Net.Protocol/Social/
// CloudRoomsGoldenTests.cs (cloud_social.txt: is_group_code, code_display, code_topic).
// The C# differences: decode_u32 is read little-endian, as Godot reads it on every platform it runs on; "%02d%08d" % [...]
// is GStr.Format.
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- GROUP CODE (cloud.gd 5798-6165)

        /// cloud.gd group_code: the GROUP CODE the GROUP bar shows: a member's is the leader's (from the roster), a
        /// leader's or a solo's its own; "" in a custom room.
        public string GroupCode()
        {
            if (InRoom())
                return "";
            if (!Group.IsEmpty() && GV.Str(Group.Get("leader", "")) != MyId)
                return GV.Str(Group.Get("code", ""));
            if (MyCode == "" && MyId != "")
            {
                byte[] r = GCrypto.GenerateRandomBytes(8);
                MyCode = GStr.Format("%02d%08d", (long)(DecodeU32(r, 0) % 100), (long)(DecodeU32(r, 4) % 100000000));
            }
            return MyCode;
        }

        /// cloud.gd code_topic: the bucket topic asks for a code go to: its first 2 digits, random and apart from the
        /// 8 secret ones (so the topic never narrows the secret down).
        public static string CodeTopic(string code) => ROOT + "/gc/" + GStr.Left(code ?? "", 2);

        /// cloud.gd is_group_code: true for a GROUP CODE as typed: CODE_LEN digits, nothing else (spaces taken out
        /// first). [C#: CODE_LEN UTF-16 units of 0-9 are exactly CODE_LEN such code points.]
        public static bool IsGroupCode(string code)
        {
            if (code == null || GStr.Length(code) != CODE_LEN)
                return false;
            foreach (char ch in code)
            {
                if (ch < '0' || ch > '9')
                    return false;
            }
            return true;
        }

        /// cloud.gd code_display: how the GROUP bar shows a code: "12 3456 7890" (COPY and the joiner use the bare
        /// digits).
        public static string CodeDisplay(string code)
        {
            if (code == null || GStr.Length(code) != CODE_LEN)
                return code;
            return GStr.Left(code, 2) + " " + GStr.Substr(code, 2, 4) + " " + GStr.Right(code, 4);
        }

        /// PackedByteArray.decode_u32(at): four bytes, little-endian.
        static uint DecodeU32(byte[] b, int at) =>
            (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
    }
}
