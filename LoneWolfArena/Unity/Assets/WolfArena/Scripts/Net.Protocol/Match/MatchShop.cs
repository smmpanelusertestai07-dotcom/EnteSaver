// SHOP 0x8c: the counter of the reader's own team, in a room with a counter before every round (GUN COUNTER; codec.js SHOP,
// core/shop.js). Sent with the counter's opening and after every order of a mate; an order itself is PICK 0x05's one number.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// One man's flags of SHOP (codec.js SHOP_FLAG).
    public static class ShopFlags
    {
        public const byte Helmet = 1, HelmetPaid = 2, Bags = 4, Frag = 8, Kits = 16, Laid = 32, Ready = 64, Left = 128;
    }

    /// One man at the counter (11 bytes).
    public struct MatchShopMan
    {
        public byte Slot;
        public ushort Points;
        public byte Gun;            // 255: none (the side arm)
        public byte GunOld;         // the gun he came to the counter with
        public ushort GunPaid;      // paid here for the gun he has now
        public byte Vest;           // 0, 1 light, 2 full; + 4 x the one he came with
        public ushort VestPaid;
        public byte Flags;          // ShopFlags
    }

    /// SHOP 0x8c (7 + 11 x men).
    public sealed class MatchShop
    {
        public const int HeadBytes = 7, ManBytes = 11;

        public byte Flags;          // 1: the last round, everybody has the most
        public ushort GotRound;     // the reader's own: what the round before brought him, and his kills in it
        public ushort GotKills;
        public int Count;
        public readonly MatchShopMan[] Men = new MatchShopMan[MatchProtocol.MaxItems];

        public static int Bytes(int men) => HeadBytes + ManBytes * men;

        /// Back to nothing decoded.
        public void Clear()
        {
            Flags = 0;
            GotRound = GotKills = 0;
            Count = 0;
        }

        public void CopyFrom(MatchShop o)
        {
            Flags = o.Flags;
            GotRound = o.GotRound;
            GotKills = o.GotKills;
            Count = o.Count;
            Array.Copy(o.Men, Men, o.Count);
        }
    }

    public static partial class MatchCodec
    {
        static void ReadShop(ref MatchReader r, MatchShop d)
        {
            d.Flags = r.U8();
            d.GotRound = r.U16();
            d.GotKills = r.U16();
            int count = r.U8();
            for (int i = 0; i < count; i++)
            {
                ref MatchShopMan m = ref d.Men[i];
                m.Slot = r.U8();
                m.Points = r.U16();
                m.Gun = r.U8();
                m.GunOld = r.U8();
                m.GunPaid = r.U16();
                m.Vest = r.U8();
                m.VestPaid = r.U16();
                m.Flags = r.U8();
            }
            d.Count = count;
        }

        static void WriteShop(ref MatchWriter w, MatchShop d)
        {
            w.U8(d.Flags);
            w.U16(d.GotRound);
            w.U16(d.GotKills);
            w.U8((byte)d.Count);
            for (int i = 0; i < d.Count; i++)
            {
                ref readonly MatchShopMan m = ref d.Men[i];
                w.U8(m.Slot);
                w.U16(m.Points);
                w.U8(m.Gun);
                w.U8(m.GunOld);
                w.U16(m.GunPaid);
                w.U8(m.Vest);
                w.U16(m.VestPaid);
                w.U8(m.Flags);
            }
        }
    }
}
