// TODO(lobby): a stand-in for the lobby lane's LobbyHooks (Scripts/UI/Screens/Lobby/LobbyHooks.cs: the lobby's ways out
// to the pages other lanes build), which is not in this branch's base: only HelpContent, with the lobby lane's name and
// type, so App/SmalluiHooks.cs hands the lobby its help now and its line stays as it is at the merge. Delete this file
// (and its .meta) when the lobby lane's LobbyHooks is merged in (main has it): the two declare the same type, so the
// merge does not compile until this one goes (CS0101).
using System;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    public static class LobbyHooks
    {
        /// <summary>The lobby's help (lobby_dialogs.gd: HOW TO PLAY's page HowToPlay.page() for "", a mode's "?" popup
        /// ModeHelp.new(mode)): App/SmalluiHooks.HelpContent.</summary>
        public static Func<string, VisualElement> HelpContent;
    }
}
