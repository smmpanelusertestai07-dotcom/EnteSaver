// The emotes on the lobby's stage (IEmoteStage, UI's Lobby.Emotes.cs): the hero, or a member of the group's row, makes one
// over the loop he stands in, and goes back to it.
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage : IEmoteStage
    {
        /// <summary>The hero (`id` null) or the member `id` makes emote `emote`.</summary>
        public bool PlayEmote(string id, int emote)
        {
            if (id == null)
                return Hero != null && Hero.PlayEmote(emote);
            return members.TryGetValue(id, out Member m) && m.Model != null && m.Model.PlayEmote(emote);
        }
    }
}
