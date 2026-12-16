// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanMatchStart.cs. The lobby's part of a PLAY WITHOUT
// INTERNET match start (lobby_lan.gd _on_session: lobby.start_btn, lobby.dialogs.close_modal(), Loading.start_match) for
// a lobby that has no seam for it yet. Each lobby gets its own (App's LanHooks makes one with the lobby's page, and lets
// it go when the lobby scene leaves): a lobby that comes back after a match has START enabled again, as Godot's new lobby
// scene has. START greyed is this match start's own once it started a match, or the lobby's (startBusy: START pressed, a
// match against the bot loading). TODO(lobby): main's Lobby gives LanTab its ILanLobby instead: StartDisabled is
// StartButton.Disabled, CloseModal is Dialogs.CloseModal(), StartMatch greys START with LOADING and shows the match card
// (Loading.StartMatch(lobby, Viewport), which goes on to the arena), as Lobby.LoadMatch does but keeping Game.online
// (LoadMatch sets it false: the lobby needs an online variant, as matchmake's ISearchLobby.LoadMatch(true)); until then
// startBusy reads StartButton.Disabled (LanHooks.StartBusy).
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
        readonly Func<bool> startBusy;
        bool held;

        /// <param name="closeModal">lobby.dialogs.close_modal() (null: nothing to close).</param>
        /// <param name="flow">The scene flow the arena loads with.</param>
        /// <param name="startBusy">The lobby's start_btn.disabled, read each time: START pressed, a match against the bot
        /// loading (null: a lobby without START).</param>
        public LanMatchStart(Action closeModal, ISceneFlow flow, Func<bool> startBusy = null)
        {
            this.closeModal = closeModal;
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
            this.startBusy = startBusy;
        }

        /// <summary>start_btn.disabled: true from this match start on (the lobby is left for the arena), or while the
        /// lobby's START is greyed (startBusy). Set: held greyed, or no longer (a test's START tapped).</summary>
        public bool StartDisabled
        {
            get => held || (startBusy != null && startBusy());
            set => held = value;
        }

        public void CloseModal() => closeModal?.Invoke();

        /// <summary>START greyed, then the arena (Loading.start_match's end: SceneFlow.GotoArena).</summary>
        public void StartMatch()
        {
            StartDisabled = true;
            flow.GotoArena();
        }
    }
}
