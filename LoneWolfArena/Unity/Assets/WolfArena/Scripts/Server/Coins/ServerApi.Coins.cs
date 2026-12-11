// The coins lane's part of ServerApi: what the COINS pages (WolfArena.UI: Screens/Coins) do to the account that
// lobby_coins.gd does with the autoload Server's own signal (Server.account_changed.emit()), which only ServerApi
// itself can raise here.
namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// Server.account_changed.emit() from a page: the COINS page after its payments' check (open_page's
        /// check_orders), so everything that shows the account reads it again.
        public void TellAccountChanged() => AccountChanged?.Invoke();

        /// I SAVED IT (lobby_coins.gd _account): the recovery code kept on this phone goes (drop_recovery) and
        /// account_changed tells the pages and the coin pill's dot (waiting_code).
        public void SavedRecovery()
        {
            DropRecovery();
            AccountChanged?.Invoke();
        }
    }
}
