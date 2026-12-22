// rematch lane, tests only: Assets/WolfArena/Tests/UI/Search/RematchPhone.cs (WolfArena.UI.Tests). One of two phones after
// their 1 vs 1 on the match server, in one process: its Cloud on the relay in memory (Net.Protocol's MemRelay), its game, the
// search side its rematch's match is made by (LobbyOnline), the match's view with its RESULT, the match's side of the rematch
// (OnlineRematch) and the results over the match (ResultsScreen), wired as App/NetarenaHooks.cs wires them (OnlineTalk's talk
// room, OnlineScreens' ShowResults and Process). The game's services are one phone's at a time: Use, before its frame
// (MemRelay.Turn) and its screens'.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    internal sealed class RematchPhone : IDisposable
    {
        public readonly MemRelay.Phone P;
        public readonly LobbyOnline Online;
        /// Its seat in the match (0 or 1, the team too) and the other phone's.
        public readonly int Slot;
        public MatchView View = new MatchView();
        /// The match itself, on a real seat (RematchStackTests; null: only its view).
        public OnlineMatch Match;
        public OnlineRematch Rematch;
        public ResultsScreen Screen;
        /// The match scene's UI document (the results go into it, and leave it with the scene).
        public GodotWindow Scene;
        /// StartRematch (into the rematch's match), LOBBY and PLAY AGAIN of its results, counted.
        public int Starts, Lobbies, Agains;
        /// Whether StartRematch, LOBBY and PLAY AGAIN take the match's scene away, as the scene flow does.
        public bool SceneGoes = true;
        /// The seat the rematch's match scene took as it loaded (TeamArenaNetEntry: Searches.TakeSeated).
        public MatchSearch Took;
        /// The match server's room it is in (EnterTalk's).
        public string Room = "";

        public RematchPhone(MemRelay.Phone p, LobbyOnline online, int slot, UiFonts fonts)
        {
            P = p;
            Online = online;
            Slot = slot;
            Scene = new GodotWindow(fonts);
        }

        public void Dispose() => Scene.Dispose();

        public string Name => GV.Str(P.Game.Profile["name"]);
        public UiButton Button => Screen.RematchButton;
        public string Caption => Button.Q<Label>("Caption").text;
        public string Status => Screen.StatusLabel.text;

        /// Its services are the game's from here on.
        public void Use()
        {
            Services.Register(P.C);
            Services.Register(P.Game);
        }

        /// The match server's room `room` with the other phone's player on the other seat: this phone's view of it (WELCOME,
        /// ROSTER) and its talk room (OnlineTalk.Enter).
        public void EnterMatch(string room, string other)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = (byte)Slot, Team = (byte)Slot, Mode = (byte)MatchMode.Solo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            View.OnWelcome(in w, 0);
            var m = new MatchRoomMessage();
            m.Clear();
            m.Type = RoomMsg.Roster;
            for (int i = 0; i < 2; i++)
                m.Roster.Players[m.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)i, Team = (byte)i, Flags = RosterFlags.Connected, Name = i == Slot ? Name : other, Outfit = "default",
                };
            View.OnMessage(m, 0);
            EnterTalk(room);
        }

        public void EnterTalk(string room)
        {
            Room = room;
            var seats = new List<object>();
            for (int i = 0; i < View.RosterCount; i++)
            {
                MatchRosterPlayer q = View.Player(i);
                seats.Add(new GDict
                {
                    { "slot", (long)q.Slot }, { "id", q.Slot == View.Slot ? P.Id : "" }, { "name", q.Name }, { "bundle", q.Outfit }, { "team", (long)q.Team },
                    { "left", false },
                });
            }
            P.C.EnterMatchTalk(MatchTalkKeys.Room(room), MatchTalkKeys.Aes(room), MatchTalkKeys.Mac(room), 1, seats);
        }

        /// The room's RESULT: `winner`'s side won (`reason`: the score, or the other side left).
        public void Result(int winner, ResultReason reason)
        {
            var m = new MatchRoomMessage();
            m.Clear();
            m.Type = RoomMsg.Result;
            m.Result.Winner = (byte)winner;
            m.Result.Reason = (byte)reason;
            m.Result.Tick = 900;
            View.OnMessage(m, 0);
        }

        /// The results over the match (App's OnlineScreens.ShowResults): `other` the other player, his id as the talk room
        /// heard it.
        public void ShowResults(string other, bool left = false)
        {
            Use();
            bool won = View.HasEnded && View.End.Won;
            string id = P.C.MatchTalkIdOf(1 - View.Slot);
            Rematch = new OnlineRematch(Match) { ViewOf = () => View, IdOf = slot => P.C.MatchTalkIdOf(slot), RoomId = () => Room };
            var s = new ResultsScreen
            {
                Server = Rematch,
                SearchSide = () => Online,
                StartRematch = () =>
                {
                    Starts++;
                    Gone();
                    Took = Searches.TakeSeated();
                },
                GoLobby = () =>
                {
                    Lobbies++;
                    Gone();
                },
            };
            Screen = s;
            Scene.Root.Add(s);
            s.Setup(new GDict
            {
                { "won", won }, { "draw", false }, { "invalid", false }, { "kills", 5L }, { "damage", 700L }, { "headshots", 1L }, { "accuracy", 40.0 },
                { "time", 140.0 }, { "xp", 200L }, { "enemy", other }, { "enemy_id", id }, { "mode", "LONE WOLF SOLO" }, { "mode_id", "lonewolf" },
                { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", won ? 5L : 1L }, { "score_bot", won ? 1L : 5L }, { "hp_left", 50L },
                { "difficulty", "ONLINE" }, { "taken", 150L }, { "deaths", 1L }, { "assists", 0L }, { "local", false }, { "opponent_left", left },
            }, null, new Vector2(1280f, 720f));
            s.TakeServerRematch(Rematch, false, () =>
            {
                Agains++;
                Gone();
            });
        }

        // the way out of the match's scene (NetarenaHooks.Out): the talk room left for good, the scene with its results gone
        void Gone()
        {
            if (!SceneGoes)
                return;
            P.C.LeaveMatchTalk();
            Rematch.LeaveSession();
            Rematch.Close();
            Screen.RemoveFromHierarchy();
        }

        /// One frame of its search side (MatchmakeHooks.Step) and of its results (OnlineScreens.Process).
        public void Frame(double dt)
        {
            if (P.Stopped)
                return;
            Use();
            Online.Process(dt);
            if (Screen == null || Screen.parent == null)
                return;
            Rematch.Step();
            Screen.Process(dt);
        }
    }
}
