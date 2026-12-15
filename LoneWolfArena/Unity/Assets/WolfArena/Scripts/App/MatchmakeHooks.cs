// matchmake lane: Assets/WolfArena/Scripts/App/MatchmakeHooks.cs, assembly WolfArena.App. The lane's hooks (never
// AppRoot.cs): the lobby's search side (UI/Screens/Search/LobbyOnline.cs), one for the app, its Process in App's Pump
// (the searches ask the match server every frame they are due, as Godot's NetMatch and Cloud processed); the room
// tickets (RoomTickets.cs): THE ONE TICKET HOOK of the room screens (RoomsHooks.TicketStart) and the other lanes' entry
// points (RoomTickets.Online).
// The Process goes into the Pump when a scene loads (the Bootstrap's first: after AppRoot.Start added the services'
// steps, so it runs after them each frame, as Godot's lobby processed after its autoloads), and again at every load
// (Pump.Add keeps one): a test's Pump.ResetForTests forgets it only until the next scene loads.
// TODO(lobby): once ulane/lobby's LobbyHooks.cs is in, Hook also sets `LobbyHooks.Online = Online;` (LobbyOnline then
// implements ILobbyOnline: its Start(Lobby, ...) and CodeRow(Lobby, ...) hand the lobby over as an ISearchLobby).
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.UI;

namespace WolfArena.App
{
    /// The matchmake lane's hooks into the app.
    public static class MatchmakeHooks
    {
        /// The lobby's search side (one for the app).
        public static LobbyOnline Online { get; private set; }

        static Action<double> step;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            if (step != null)
                Pump.Remove(step);                      // (a second play in one Editor session: the new side only)
            Online = new LobbyOnline();
            step = Online.Process;
            RoomTickets.Online = Online;
            RoomsHooks.TicketStart = Online.TicketStart;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Pump.Add(step);
    }
}
