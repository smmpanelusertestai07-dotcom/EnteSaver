// Assembly WolfArena.Server (engine-free). The create page's draft (lobby_friends.gd `room_draft`) and what CREATE
// ROOM decides from it (lobby_friends.gd create_room / create_page, room_create.gd's rows): kept apart from the
// pages so the money rules (fee, host fee, NOT ENOUGH COINS, a fee the server no longer takes) run under dotnet.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Server
{
    /// <summary>What CREATE ROOM comes to for the draft as it is.</summary>
    public enum RoomCreateKind
    {
        /// <summary>A note on the page says why (RoomCreateStep.Note: the password, or the fee the server no longer takes).</summary>
        Note,
        /// <summary>A free room: opened at once.</summary>
        OpenFree,
        /// <summary>A paid room: its challenge is made on the server first (RoomCreateStep.Fee coins).</summary>
        CreatePaid,
        /// <summary>NOT ENOUGH COINS (Fee: the room's fee).</summary>
        NotEnough,
        /// <summary>The fee picked is not offered any more: the draft takes the one the server picks (FeeNow), the page says so.</summary>
        FeeGone,
        /// <summary>A phone in a group (not in a room) is asked LEAVE GROUP first (the CREATE ROOM tap is repeated when it said so).</summary>
        LeaveGroup,
        /// <summary>A paid room is being made (the _creating guard): the tap does nothing.</summary>
        Busy,
    }

    public readonly struct RoomCreateStep
    {
        public readonly RoomCreateKind Kind;
        public readonly string Note;
        public readonly long Fee;

        public RoomCreateStep(RoomCreateKind kind, string note = "", long fee = 0)
        {
            Kind = kind;
            Note = note;
            Fee = fee;
        }
    }

    /// <summary>The create page's draft: it lives with the lobby, so a tap that redraws the page keeps it.</summary>
    public sealed class RoomDraft
    {
        /// <summary>The open tab: "room" or "game".</summary>
        public string Page = "room";
        public string Name = "";
        public string Pin = "";
        /// <summary>The password was made up here (a PRIVATE room's first one), not typed: PUBLIC clears it again.</summary>
        public bool PinAuto;
        public long Size = 1;
        public GDict Rules = RoomRules.Classic(1);
        public bool Public = true;
        public long Fee;
        public bool Paid;
        /// <summary>The hall picked for a free room (Core.Rules.Map.Maps).</summary>
        public int Hall = Maps.First;
        /// <summary>The hall the room is played in: a paid one's is the first, which every version of the game has.</summary>
        public int HallPlayed => Paid ? Maps.First : Hall;

        static readonly string[][] Guns = {
            new[] { "pick", "PICK" }, new[] { "fixed", "ONE GUN" }, new[] { "random", "RANDOM" }, new[] { RoomRules.COUNTER, "COUNTER" } };

        /// <summary>The GUN radios [rule, word]; COUNTER (GUN COUNTER) is for a free room of four against four.</summary>
        public IEnumerable<string[]> GunChoices()
        {
            foreach (string[] g in Guns)
                if (g[0] != RoomRules.COUNTER || CounterFits)
                    yield return g;
        }

        bool CounterFits => Size == 4 && !Paid;

        /// <summary>The names of RoomRules's stepped rules, in the grid's order.</summary>
        public static readonly string[] STEPS = { "rounds", "hp", "speed", "jump" };

        /// <summary>The choices of a stepped rule.</summary>
        public static IReadOnlyList<long> Choices(string key)
        {
            switch (key)
            {
                case "rounds": return RoomRules.ROUNDS;
                case "hp": return RoomRules.HP;
                case "speed": return RoomRules.SPEED;
                default: return RoomRules.JUMP;
            }
        }

        /// <summary>The label of a stepped rule's row.</summary>
        public static string StepLabel(string key)
        {
            switch (key)
            {
                case "rounds": return "ROUNDS";
                case "hp": return "HP";
                case "speed": return "MOVEMENT SPEED";
                default: return "JUMP HEIGHT";
            }
        }

        /// <summary>A tap on a stepped rule's field: the next choice (a dark dropdown steps round).</summary>
        public void Step(string key)
        {
            IReadOnlyList<long> choices = Choices(key);
            long now = GV.Int(Rules[key]);
            int i = -1;
            for (int k = 0; k < choices.Count; k++)
                if (choices[k] == now)
                    i = k;
            Rules[key] = choices[(i + 1) % choices.Count];
        }

        /// <summary>The team-mode radios: CLASSIC follows the mode's rounds.</summary>
        public void SetSize(long n)
        {
            if (RoomRules.IsClassic(Rules, Size > 1))
                Rules = RoomRules.Classic(n, GV.Str(Rules.Get("name", "")));
            Size = n;
            if (!CounterFits && GV.Str(Rules["gun"]) == RoomRules.COUNTER)
                Rules["gun"] = "pick";
        }

        /// <summary>The ROOM TYPE radios: false when a PAID room is asked to be PRIVATE (it is always PUBLIC: the page says so).</summary>
        public bool SetPublic(bool on)
        {
            if (!on && Paid)
                return false;
            Public = on;
            if (on && PinAuto)
            {
                Pin = "";                       // a public room has no password unless the player types one
                PinAuto = false;
            }
            return true;
        }

        /// <summary>The ENTRY FEE radios (a paid room is always PUBLIC).</summary>
        public void SetFee(long fee)
        {
            Fee = fee;
            Public = true;
            if (PinAuto)
            {
                Pin = "";
                PinAuto = false;
            }
        }

        /// <summary>The password field: only digits, 6 at most; a typed one is kept (PinAuto off).</summary>
        public void TypePin(string s)
        {
            Pin = GStr.Left(RoomTexts.Digits(s), 6);
            PinAuto = false;
        }

        /// <summary>A PRIVATE room gets a made-up password to start from (6 digits from `random`, a secure source).</summary>
        public void EnsurePin(Func<long> random)
        {
            if (Pin == "" && !Public)
            {
                long n = random() % 1000000;
                if (n < 0)
                    n = -n;
                Pin = GStr.Format("%06d", n);
                PinAuto = true;
            }
        }

        /// <summary>The preset buttons: CLASSIC puts today's rules back (the room's name kept).</summary>
        public void SetPreset(string key)
        {
            if (key == "classic")
                Rules = RoomRules.Classic(Size, GV.Str(Rules.Get("name", "")));
            Page = "game";
        }

        /// <summary>The fee the page shows: the paid room's, else 0.</summary>
        public long FeeShown => Paid ? Fee : 0;

        /// <summary>lobby_friends.create_page: the draft for the form of a free room (no fee) or of a paid one (the fee kept
        /// while the server still takes it, else its pick; always PUBLIC).</summary>
        public void ForForm(bool paid, long pickedFee)
        {
            Paid = paid;
            Fee = paid ? pickedFee : 0;
            if (paid)
                Public = true;
        }

        /// <summary>The rules CREATE ROOM opens the room with: a copy, named (the typed name cleaned, else "NAME'S ROOM").</summary>
        public GDict RulesFor(string playerName)
        {
            GDict r = (GDict)GV.Deep(Rules);
            string clean = RoomRules.CleanName(Name);
            r["name"] = clean != "" ? clean : RoomRules.DefaultName(playerName);
            if (!CounterFits && GV.Str(r["gun"]) == RoomRules.COUNTER)
                r["gun"] = "pick";
            if (HallPlayed != Maps.First)
                r[RoomRules.MAP] = (long)HallPlayed;
            return r;
        }

        /// <summary>lobby_friends._creating: a paid room's challenge is being made (a second tap makes no second challenge).</summary>
        public bool Creating;

        /// <summary>lobby_friends.create_room: what CREATE ROOM comes to. `fees`: the server's fees now (Server.fees());
        /// `pick`: Server.pick_fee(fee); `askLeaveGroup`: in a group but not in a room, and not yet said LEAVE GROUP;
        /// `short_`: LobbyCoins.short_of(fee). The order is Godot's: the guard, the password, the group, the fee.</summary>
        public RoomCreateStep Check(IList<object> fees, long pick, bool askLeaveGroup, bool short_)
        {
            if (Creating)
                return new RoomCreateStep(RoomCreateKind.Busy);
            string p = Pin;
            if (p.Length < 4 && !(Public && p == ""))
                return new RoomCreateStep(RoomCreateKind.Note, !Public ? RoomTexts.PIN_NEEDS : RoomTexts.PIN_NEEDS_OR_NONE);
            if (askLeaveGroup)
                return new RoomCreateStep(RoomCreateKind.LeaveGroup);
            long fee = FeeShown;
            if (fee > 0)
            {
                bool offered = false;
                foreach (object f in fees)
                    if (GV.IsNum(f) && GV.Int(f) == fee)
                        offered = true;
                if (!offered)
                    return new RoomCreateStep(RoomCreateKind.FeeGone, ServerApi.FEE_GONE_TEXT, pick);
                if (short_)
                    return new RoomCreateStep(RoomCreateKind.NotEnough, "", fee);
                return new RoomCreateStep(RoomCreateKind.CreatePaid, "", fee);
            }
            return new RoomCreateStep(RoomCreateKind.OpenFree);
        }

        /// <summary>The paid challenge's info for ServerApi.CreateChallenge ({code, name, size, fee, rules, public, pw}).</summary>
        public GDict ChallengeInfo(string code, GDict rules, long fee) => new GDict
        {
            ["code"] = code,
            ["name"] = GV.Str(rules.Get("name", "")),
            ["size"] = Size,
            ["fee"] = fee,
            ["rules"] = RoomRules.Text(rules),
            ["public"] = true,
            ["pw"] = Pin != "",
        };

        /// <summary>After the room is opened: the password is let go.</summary>
        public void Opened()
        {
            Pin = "";
            PinAuto = false;
        }
    }
}
