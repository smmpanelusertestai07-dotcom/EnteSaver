// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudTeamsGoldenTests.cs (NUnit; dotnet and Unity).
// STEP 2d, Cloud.Teams.cs and Cloud.QuickMatch.cs held to Godot's own answers (make_social.gd, Godot 4.7.2 at the pin
// 19eeff1): cloud_social.txt's team byte (team_byte 52: the sizes -1 to 20 with coop and quick each way; team_from_byte
// 48: the bytes -3 to 34, the high bits 40 to 258, negative ones and the 32-bit ends) and what a team invite and a duel
// challenge sign (team_invite_text 3, invite_text 3: empty fields and a "|" inside the wrapped keys). CloudTeamsTests.cs
// and CloudQuickMatchTests.cs hold the same functions to values typed by hand; these read Godot's.
// [Category("Golden")]: plain .NET and files under Goldens/ only.
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudTeamsGoldenTests
    {
        const string FILE = "cloud_social.txt";

        static string S(GoldenCase c, int i) => (string)c.Args[i];

        static long L(GoldenCase c, int i) => (long)c.Args[i];

        static bool B(GoldenCase c, int i) => (bool)c.Args[i];

        /// team_byte and team_from_byte: the byte after a team invite's 80 key bytes, packed and read back as Godot does
        /// ({} for a byte that names no team; the dictionary's keys in Godot's order).
        [Test]
        public void TheTeamByteIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "team_byte", c => Cloud.TeamByte(L(c, 0), B(c, 1), B(c, 2))), Is.EqualTo(52));
            Assert.That(SocialGolden.Check(FILE, "team_from_byte", c => SocialGolden.FromGodot(Cloud.TeamFromByte(L(c, 0)))), Is.EqualTo(48));
        }

        /// team_invite_text and invite_text: what a team invite ("tinv") and a duel challenge ("inv") sign.
        [Test]
        public void TheInvitesSignWhatGodotSigns()
        {
            Assert.That(SocialGolden.Check(FILE, "team_invite_text", c => Cloud.TeamInviteText(S(c, 0), S(c, 1), S(c, 2))), Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "invite_text", c => Cloud.InviteText(S(c, 0), S(c, 1), S(c, 2))), Is.EqualTo(3));
        }
    }
}
