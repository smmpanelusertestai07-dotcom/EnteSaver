// what CharacterModel.Emote.cs, .PagePose.cs and the rest give the parts the rig compiles: nothing of it is drawn here
using UnityEngine;
namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        sealed class NoEmote { public bool Shown => false; public void End() { } public void Cut() { } }
        readonly NoEmote emote = new NoEmote();
        bool emoteStands = false, onPage = false;
        public bool EmoteShown => false;
        public void EndEmote() { }
        void DrawEmote() { }
    }
}
