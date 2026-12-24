// Not in Godot (Tools/ported_from/gap_doors.txt): what this phone keeps about the account that plays on it, for the time the server
// has not answered yet (a start without the net, the seconds before the first answer): whether it owns diamonds; and what it is asked
// once: that its player is 18 or older (ServerApi.Adult.cs). One small file (KEPT_PATH: {id, diamonds, adult}) for one account:
// another account on this phone starts from nothing, and DELETE MY DATA takes it along. It is read from the disk once and held; it is
// written when something in it changes. The server's switches are never in it (a part may have been switched off since:
// ServerApi.Config.cs SettingsKnown), nor any count or name.
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        public const string KEPT_PATH = "user://server_account.json";
        /// Its keys beside "id": the account owned diamonds when the server last said its wallets.
        internal const string KEPT_DIAMONDS = "diamonds";
        /// .. its player said that he is 18 or older, and the server took it (SayAdult).
        internal const string KEPT_ADULT = "adult";
        static readonly string[] KEPT_KEYS = { KEPT_DIAMONDS, KEPT_ADULT };

        GDict kept;                                  // the file as this run knows it (null: not read yet), and whose it is
        string keptOf = "";
        static readonly GDict NOTHING_KEPT = new GDict();

        /// Whether this account owns diamonds, as far as this phone knows: the server's count while the wallets are known, else what
        /// it was when the server last said them (the DIAMONDS show for who owns some, also before the first answer:
        /// CoinsPage.DiamondsShown). None once the account moved to another phone. Asked four times a second: allocates nothing.
        public bool OwnsDiamonds()
        {
            if (WalletsKnown())
                return WinCoins > 0;
            return !(Closed && !AccountBlocked) && Kept(KEPT_DIAMONDS);
        }

        /// The wallets came (TakeCoins): whether there are diamonds among them, for the next start.
        void KeepOwner()
        {
            if (WalletsKnown())
                Keep(KEPT_DIAMONDS, WinCoins > 0);
        }

        /// A mark kept of the account that plays now (false: not kept, or another account's).
        bool Kept(string key) => KeptRow().Get(key) is bool yes && yes;

        /// What is kept of the account that plays now: read once, then held (empty: nothing, or another account's; no key yet: nothing).
        GDict KeptRow()
        {
            ICloudLink cloud = Cloud;
            string id = cloud != null ? cloud.MyId : "";
            if (string.IsNullOrEmpty(id))
                return NOTHING_KEPT;
            if (kept == null || keptOf != id)
            {
                GDict row = saves.Read(KEPT_PATH);
                kept = row.Get("id") is string of && of == id ? row : new GDict();
                keptOf = id;
            }
            return kept;
        }

        /// Keeps a mark of the account that plays now; nothing is written while it is as it was. A file that cannot be written (a
        /// full phone): held for this run.
        void Keep(string key, bool value)
        {
            GDict row = KeptRow();
            if (keptOf == "" || !ReferenceEquals(row, kept) || Kept(key) == value)
                return;
            if (!row.Has("id"))
            {
                saves.Drop(KEPT_PATH);               // (another account's: nothing of it goes into this one's)
                row["id"] = keptOf;
            }
            row[key] = value;
            saves.Write(KEPT_PATH, row, replaced: KEPT_KEYS);
        }

        /// DELETE MY DATA (Forget): the file goes with the account.
        void DropKept()
        {
            kept = null;
            keptOf = "";
            saves.Drop(KEPT_PATH);
        }
    }
}
