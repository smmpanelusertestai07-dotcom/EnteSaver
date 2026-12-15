// matchmake lane: Assets/WolfArena/Scripts/App/MatchmakeHooks.cs, assembly WolfArena.App. The lane's hooks (never
// AppRoot.cs): the lobby's search side (UI/Screens/Search/LobbyOnline.cs), one for the app, its Process in App's Pump
// (the searches ask the match server every frame they are due, as Godot's NetMatch and Cloud processed); the room
// tickets (RoomTickets.cs): THE ONE TICKET HOOK of the room screens (RoomsHooks.TicketStart) and the other lanes' entry
// points (RoomTickets.Online).
// TODO(lobby): once ulane/lobby's LobbyHooks.cs is in, Hook also sets `LobbyHooks.Online = Online;` (LobbyOnline then
// implements ILobbyOnline: its Start(Lobby, ...) and CodeRow(Lobby, ...) hand the lobby over as an ISearchLobby).
using UnityEngine;
using WolfArena.UI;

namespace WolfArena.App
{
    /// The matchmake lane's hooks into the app.
    public static class MatchmakeHooks
    {
        /// The lobby's search side (one for the app).
        public static LobbyOnline Online { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Online = new LobbyOnline();
            Pump.Add(Online.Process);
            RoomTickets.Online = Online;
            RoomsHooks.TicketStart = Online.TicketStart;
        }
    }
}
