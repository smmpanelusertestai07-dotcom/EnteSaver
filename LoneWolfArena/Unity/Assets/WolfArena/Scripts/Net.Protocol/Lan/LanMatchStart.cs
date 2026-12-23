// The lan lane, STEP 3: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanMatchStart.cs. The lobby's part of a PLAY WITHOUT
// INTERNET match start (lobby_lan.gd _on_session: lobby.start_btn, lobby.dialogs.close_modal(), Loading.start_match).
// Each lobby gets its own (App's LanHooks makes one with the lobby's page, and lets it go when the lobby scene leaves): a
// lobby that comes back after a match has START enabled again, as Godot's new lobby scene has. START greyed is this match
// start's own once it started a match, or the lobby's (startBusy: START pressed, a match against the bot loading). The
// match card is the lobby's (card: App's LanHooks gives Lobby.LoadMatch(true): START greyed with LOADING, Game.online
// kept, Loading.StartMatch, which goes on to the arena itself).
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// <summary>
    /// ILanLobby over the lobby's own parts: the window closes, START is held greyed, and the match card shows (`card`),
    /// which loads the arena once it has been seen; without a lobby to show it on, the arena loads at once
    /// (ISceneFlow.GotoArena: the match card's end).
    /// </summary>
    public sealed class LanMatchStart : ILanLobby
    {
        readonly Action closeModal;
        readonly ISceneFlow flow;
        readonly Func<bool> startBusy;
        readonly Func<bool> card;
        bool held;

        /// <param name="closeModal">lobby.dialogs.close_modal() (null: nothing to close).</param>
        /// <param name="flow">The scene flow the arena loads with.</param>
        /// <param name="startBusy">The lobby's start_btn.disabled, read each time: START pressed, a match against the bot
        /// loading (null: a lobby without START).</param>
        /// <param name="card">Loading.start_match(lobby): the match card over the lobby, which goes on to the arena; false:
        /// there is no lobby to show it on (null: never one).</param>
        public LanMatchStart(Action closeModal, ISceneFlow flow, Func<bool> startBusy = null, Func<bool> card = null)
        {
            this.closeModal = closeModal;
            this.flow = flow ?? throw new ArgumentNullException(nameof(flow));
            this.startBusy = startBusy;
            this.card = card;
        }

        /// <summary>start_btn.disabled: true from this match start on (the lobby is left for the arena), or while the
        /// lobby's START is greyed (startBusy). Set: held greyed, or no longer (a test's START tapped).</summary>
        public bool StartDisabled
        {
            get => held || (startBusy != null && startBusy());
            set => held = value;
        }

        public void CloseModal() => closeModal?.Invoke();

        /// <summary>START greyed, then the match card (Loading.start_match), else the arena at once
        /// (SceneFlow.GotoArena).</summary>
        public void StartMatch()
        {
            StartDisabled = true;
            if (card == null || !card())
                flow.GotoArena();
        }
    }
}
