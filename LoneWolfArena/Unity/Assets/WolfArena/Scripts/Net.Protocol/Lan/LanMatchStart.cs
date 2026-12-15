// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanMatchStart.cs. The lobby's part of a PLAY WITHOUT
// INTERNET match start (lobby_lan.gd _on_session: lobby.start_btn, lobby.dialogs.close_modal(), Loading.start_match) for
// a lobby that has no seam for it yet. TODO(lobby): main's Lobby gives LanTab its ILanLobby instead: StartDisabled is
// StartButton.Disabled, CloseModal is Dialogs.CloseModal(), StartMatch greys START with LOADING and shows the match card
// (Loading.StartMatch(lobby, Viewport), which goes on to the arena), as Lobby.LoadMatch does but keeping Game.online
// (LoadMatch sets it false: the lobby needs an online variant, as matchmake's ISearchLobby.LoadMatch(true)).
// TODO(online): main's Loading.Session answers (the opponent's name, local true) for the card's "1 VS 1 LOCAL".
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// <summary>
    /// ILanLobby without the lobby's START button and match card: the window closes, START is held greyed, and the arena
    /// loads at once (ISceneFlow.GotoArena: the match card's end).
    /// </summary>
    public sealed class LanMatchStart : ILanLobby
    {
        readonly Action closeModal;
        readonly ISceneFlow flow;

        /// <param name="closeModal">lobby.dialogs.close_modal() (null: nothing to close).</param>
        /// <param name="flow">The scene flow the arena loads with.</param>
        public LanMatchStart(Action closeModal, ISceneFlow flow)
        {
            this.closeModal = closeModal;
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        /// <summary>start_btn.disabled: true from the match start on (the lobby is left for the arena).</summary>
        public bool StartDisabled { get; set; }

        public void CloseModal() => closeModal?.Invoke();

        /// <summary>START greyed, then the arena (Loading.start_match's end: SceneFlow.GotoArena).</summary>
        public void StartMatch()
        {
            StartDisabled = true;
            flow.GotoArena();
        }
    }
}
