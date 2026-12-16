// The phone's key store as the identity tests stand it in (IIdentityKeystore): keys under aliases with the numbers of
// the golden TEST KEYS (Goldens/Crypto key<n>_private / key<n>_public: Make gives the numbers queued in Next, in turn).
// It answers as Android Keystore does for such a key: NONEwithRSA with PKCS#1 padding (EMSA-PKCS1-v1_5 padding of the
// bytes given, no DigestInfo of its own, at most k - 11 of them) and RSA/ECB/PKCS1Padding, with System.Numerics on the
// key's own numbers: never through GCrypto, so a signature it gives is the key store's, not the key file's code.
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Net.Protocol.Tests.Relay;

namespace WolfArena.Net.Protocol.Tests.Identity
{
    internal sealed class FakeKeystore : IIdentityKeystore
    {
        sealed class Kept
        {
            internal BigInteger N, D;
            internal int K;
            internal byte[] PublicDer;
        }

        readonly Dictionary<string, Kept> keys = new Dictionary<string, Kept>(StringComparer.Ordinal);

        /// <summary>The golden keys Make gives, in turn (none left: Make makes nothing).</summary>
        public readonly Queue<int> Next = new Queue<int>();
        /// <summary>Every call, in order: "make a", "public a", "sign a", "decrypt a", "delete a", "aliases", "where a".</summary>
        public readonly List<string> Calls = new List<string>();
        /// <summary>The DigestInfos it signed, in order.</summary>
        public readonly List<byte[]> Signed = new List<byte[]>();
        /// <summary>Every call fails as a store that cannot be asked (null, false, empty).</summary>
        public bool Broken;
        /// <summary>What Make gives instead of the key's public key (null: the key's own).</summary>
        public byte[] MakeGives;
        /// <summary>Its keys sign but decrypt nothing (a key made for signing only).</summary>
        public bool SignsOnly;
        /// <summary>Make waits for it to be set before it makes the key (a store that takes its time: StrongBox), and
        /// sets Making once it waits (null: Make makes it at once).</summary>
        public ManualResetEventSlim Hold;
        /// <summary>Set when Make has begun.</summary>
        public readonly ManualResetEventSlim Making = new ManualResetEventSlim(false);

        public bool Available { get; set; } = true;

        /// <summary>The aliases it keeps now, in order.</summary>
        public List<string> Held => new List<string>(keys.Keys);

        /// <summary>Puts golden key n under `alias` (as a key an earlier run made).</summary>
        public void Put(string alias, int n) => keys[alias] = KeyOf(n);

        /// <summary>Golden key n's public key as the store gives it (DER).</summary>
        public static byte[] PublicDerOf(int n) => KeyOf(n).PublicDer;

        public byte[] Make(string alias)
        {
            Calls.Add("make " + alias);
            Making.Set();
            if (Hold != null)
                Assert.That(Hold.Wait(TimeSpan.FromSeconds(120)), Is.True, "the test let the store make its key");
            if (Broken || Next.Count == 0)
                return null;
            Kept k = KeyOf(Next.Dequeue());
            keys[alias] = k;
            return MakeGives ?? (byte[])k.PublicDer.Clone();
        }

        public byte[] PublicKey(string alias, out bool failed)
        {
            Calls.Add("public " + alias);
            failed = Broken;
            return !Broken && keys.TryGetValue(alias, out Kept k) ? (byte[])k.PublicDer.Clone() : null;
        }

        public byte[] SignDigestInfo(string alias, byte[] digestInfo)
        {
            Calls.Add("sign " + alias);
            if (Broken || !keys.TryGetValue(alias, out Kept k) || digestInfo == null || digestInfo.Length > k.K - 11)
                return null;
            Signed.Add((byte[])digestInfo.Clone());
            var block = new byte[k.K];
            block[1] = 0x01;
            for (int i = 2; i < k.K - digestInfo.Length - 1; i++)
                block[i] = 0xFF;
            Buffer.BlockCopy(digestInfo, 0, block, k.K - digestInfo.Length, digestInfo.Length);
            return Bytes(BigInteger.ModPow(Number(block), k.D, k.N), k.K);
        }

        public byte[] DecryptPkcs1(string alias, byte[] cipher)
        {
            Calls.Add("decrypt " + alias);
            if (Broken || SignsOnly || !keys.TryGetValue(alias, out Kept k) || cipher == null || cipher.Length != k.K)
                return null;
            byte[] block = Bytes(BigInteger.ModPow(Number(cipher), k.D, k.N), k.K);
            if (block[0] != 0 || block[1] != 2)
                return null;
            int zero = 2;
            while (zero < k.K && block[zero] != 0)
                zero++;
            if (zero == k.K || zero < 10)
                return null;
            var message = new byte[k.K - zero - 1];
            Buffer.BlockCopy(block, zero + 1, message, 0, message.Length);
            return message;
        }

        public bool Delete(string alias)
        {
            Calls.Add("delete " + alias);
            if (Broken)
                return false;
            keys.Remove(alias);
            return true;
        }

        public string[] Aliases()
        {
            Calls.Add("aliases");
            return Broken ? new string[0] : new List<string>(keys.Keys).ToArray();
        }

        public string Where(string alias)
        {
            Calls.Add("where " + alias);
            return keys.ContainsKey(alias) ? "tee" : "unknown";
        }

        /// <summary>The calls of one kind ("make", "sign", ...).</summary>
        public int CallsOf(string kind)
        {
            int n = 0;
            foreach (string c in Calls)
            {
                if (c == kind || c.StartsWith(kind + " ", StringComparison.Ordinal))
                    n++;
            }
            return n;
        }

        /// <summary>Golden key n: its private numbers (from its PEM text's DER) and its public key's DER (the
        /// SubjectPublicKeyInfo inside its public PEM text).</summary>
        static Kept KeyOf(int n)
        {
            string name = "key" + RelayGolden.Number(n);
            BigInteger[] numbers = Integers(Der(RelayGolden.KeyText(name + "_private")));
            byte[] little = numbers[1].ToByteArray();           // (a 0 on top when the top bit is set: not a byte of n)
            return new Kept
            {
                N = numbers[1],
                D = numbers[3],
                K = little.Length - (little[little.Length - 1] == 0 ? 1 : 0),
                PublicDer = Der(RelayGolden.KeyText(name + "_public")),
            };
        }

        /// <summary>A PEM text's DER: the base64 between its BEGIN and END lines.</summary>
        static byte[] Der(string pem)
        {
            var b64 = new StringBuilder();
            foreach (string line in pem.Split('\n'))
            {
                string l = line.Trim();
                if (l.Length > 0 && !l.StartsWith("-----", StringComparison.Ordinal))
                    b64.Append(l);
            }
            return Convert.FromBase64String(b64.ToString());
        }

        /// <summary>The INTEGERs of a DER SEQUENCE (an RSAPrivateKey: version, n, e, d, p, q, dp, dq, qinv).</summary>
        static BigInteger[] Integers(byte[] der)
        {
            int p = 0;
            Assert.That(der[p++], Is.EqualTo(0x30), "a SEQUENCE");
            int end = Length(der, ref p) + p;
            var found = new List<BigInteger>();
            while (p < end)
            {
                Assert.That(der[p++], Is.EqualTo(0x02), "an INTEGER");
                int len = Length(der, ref p);
                var big = new byte[len];
                Buffer.BlockCopy(der, p, big, 0, len);
                found.Add(Number(big));
                p += len;
            }
            return found.ToArray();
        }

        static int Length(byte[] der, ref int p)
        {
            int first = der[p++];
            if (first < 0x80)
                return first;
            int len = 0;
            for (int i = 0; i < (first & 0x7F); i++)
                len = (len << 8) | der[p++];
            return len;
        }

        /// <summary>An unsigned big-endian number.</summary>
        static BigInteger Number(byte[] bigEndian)
        {
            var little = new byte[bigEndian.Length + 1];
            for (int i = 0; i < bigEndian.Length; i++)
                little[i] = bigEndian[bigEndian.Length - 1 - i];
            return new BigInteger(little);
        }

        /// <summary>A number as exactly `size` big-endian bytes.</summary>
        static byte[] Bytes(BigInteger value, int size)
        {
            byte[] little = value.ToByteArray();
            var big = new byte[size];
            for (int i = 0; i < little.Length && i < size; i++)
                big[size - 1 - i] = little[i];
            return big;
        }
    }
}
