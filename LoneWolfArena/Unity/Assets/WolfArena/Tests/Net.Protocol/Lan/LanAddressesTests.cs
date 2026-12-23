// The lan lane: this phone's own addresses for PLAY WITHOUT INTERNET (Scripts/Net.Protocol/Lan/LanAddresses.cs; Unity only:
// Tools/ported_from/gap_lan_page.txt, THE PHONE'S OWN ADDRESSES): the system's list put right by Android's own list of the
// phone's networks (App/Platform/AndroidNetworks.cs reads it, here a stand-in), and how seldom Android is asked.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanAddressesTests
    {
        const string LO = "127.0.0.1", LO6 = "0:0:0:0:0:0:0:1", WIFI = "192.168.1.23", MOBILE = "10.61.2.3", TUNNEL = "10.8.0.2",
            HOTSPOT = "192.168.43.1";

        string[] system;
        List<PhoneNetwork> android;      // (null: Android gives no list)
        long now;
        int asked;

        [SetUp]
        public void APhone()
        {
            system = new[] { LO, LO6 };
            android = new List<PhoneNetwork>();
            now = 1_000_000;
            asked = 0;
        }

        LanAddresses Phone() => new LanAddresses(() => (string[])system.Clone(), () =>
        {
            asked++;
            return android?.ToArray();
        }, () => now);

        static PhoneNetwork Net(PhoneCarrier carrier, bool active, params string[] addresses) => new PhoneNetwork(carrier, active, addresses);

        [Test]
        public void MobileDataAndAVpnAreNoLocalNetwork()
        {
            // A hotspot phone that shares its mobile data: both addresses are private. Before, the first of the list was taken
            // for the local network's, and the beacon (name, player ID, key) went to the carrier's /24 too.
            system = new[] { MOBILE, "fe80:0:0:0:0:0:0:7", HOTSPOT, LO };
            android.Add(Net(PhoneCarrier.Mobile, true, "fe80::7", MOBILE));
            string[] list = Phone().List();
            Assert.That(list, Is.EqualTo(new[] { "fe80:0:0:0:0:0:0:7", HOTSPOT, LO }), "the hotspot's own address is on no list of Android's: it stays");
            Assert.That(Lan.LocalAddress(list), Is.EqualTo(HOTSPOT));
            Assert.That(Lan.BroadcastAddresses(list, "", true), Is.EqualTo(new[] { "192.168.43.255" }));
            // A VPN over the Wi-Fi: its tunnel is nobody's network either.
            system = new[] { TUNNEL, WIFI, LO };
            android.Clear();
            android.Add(Net(PhoneCarrier.Local, false, WIFI));
            android.Add(Net(PhoneCarrier.Vpn, true, TUNNEL));
            list = Phone().List();
            Assert.That(list, Is.EqualTo(new[] { WIFI, LO }));
            // Mobile data alone, Wi-Fi off: not on Wi-Fi (NOT ON WI-FI shows), whatever the carrier's address looks like.
            system = new[] { MOBILE, LO };
            android.Clear();
            android.Add(Net(PhoneCarrier.Mobile, true, MOBILE));
            Assert.That(Lan.LocalAddress(Phone().List()), Is.EqualTo(""));
        }

        [Test]
        public void APhoneWhoseSystemGivesNoListUsesAndroids()
        {
            system = Array.Empty<string>();
            android.Add(Net(PhoneCarrier.Local, true, "fe80::1", WIFI));
            android.Add(Net(PhoneCarrier.Mobile, false, MOBILE));
            string[] list = Phone().List();
            Assert.That(list, Is.EqualTo(new[] { WIFI }), "without the phone's own 127.0.0.1: not the system's list (Lan.DroppedOut asks)");
            Assert.That(Lan.AddressTowards("192.168.1.40", list), Is.EqualTo(WIFI));
            Assert.That(Lan.BroadcastAddresses(list, ""), Is.EqualTo(new[] { "255.255.255.255", "192.168.1.255" }));
            android.RemoveAt(0);
            Assert.That(Phone().List(), Is.Empty, "mobile data alone; and a hotspot's own address Android does not tell");
            android = null;
            Assert.That(Phone().List(), Is.Empty, "nobody gives a list");
            Assert.That(new LanAddresses(() => null, null, () => now).List(), Is.Empty);
        }

        [Test]
        public void AWifiTheSystemDoesNotListIsAdded()
        {
            system = new[] { MOBILE, LO };
            android.Add(Net(PhoneCarrier.Local, false, WIFI));
            android.Add(Net(PhoneCarrier.Mobile, true, MOBILE));
            Assert.That(Phone().List(), Is.EqualTo(new[] { LO, WIFI }));
            android.Add(Net(PhoneCarrier.Other, false, "10.9.9.9"));
            system = new[] { "10.9.9.8", LO };
            Assert.That(Phone().List(), Is.EqualTo(new[] { "10.9.9.8", LO, WIFI }), "a network of a kind this game does not know changes nothing");
        }

        [Test]
        public void AnAddressTheSystemLostIsGoneWhateverAndroidStillSays()
        {
            // The Wi-Fi goes away in a match: Android keeps the network on its list a moment longer. This phone dropped out at
            // once, as lan.gd says it.
            system = new[] { WIFI, LO };
            android.Add(Net(PhoneCarrier.Local, true, WIFI));
            LanAddresses phone = Phone();
            Assert.That(phone.List(), Is.EqualTo(new[] { WIFI, LO }));
            system = new[] { LO };
            now += 1000;
            Assert.That(phone.List(), Is.EqualTo(new[] { LO }));
            system = Array.Empty<string>();          // (one failed reading: Android's list stands in)
            now += 1000;
            Assert.That(phone.List(), Is.EqualTo(new[] { WIFI }));
        }

        [Test]
        public void WithoutAndroidsListTheSystemsIsUsedAsItIs()
        {
            system = new[] { MOBILE, WIFI, LO };
            android = null;                          // (the phone refused it)
            Assert.That(Phone().List(), Is.EqualTo(system));
            Assert.That(Phone().Hint(), Is.EqualTo(""));
            var elsewhere = new LanAddresses(() => system, null, () => now);     // (not Android)
            Assert.That(elsewhere.List(), Is.SameAs(system));
            Assert.That(elsewhere.Hint(), Is.EqualTo(""));
        }

        [Test]
        public void AndroidIsAskedOnlyWhenSomethingChanged()
        {
            system = new[] { WIFI, LO };
            android.Add(Net(PhoneCarrier.Local, true, WIFI));
            LanAddresses phone = Phone();
            Each(phone, 600);
            Assert.That(asked, Is.EqualTo(3), "the first question, and twice in the 8 s after it (a network is registered a moment after its address shows)");
            Each(phone, 600);
            Assert.That(asked, Is.EqualTo(3), "a match of ten minutes: never");
            system = new[] { WIFI, MOBILE, LO };     // mobile data on
            Each(phone, 60);
            Assert.That(asked, Is.EqualTo(6));
            phone.Look();                            // HOST tapped
            phone.List();
            Assert.That(asked, Is.EqualTo(7));
            phone.Look();                            // and again at once
            phone.List();
            Assert.That(asked, Is.EqualTo(7), "not twice within a second");
            Each(phone, 60);
            Assert.That(asked, Is.EqualTo(7));
            // One frame a minute or sixty a second: measured in time.
            system = new[] { LO };
            for (int i = 0; i < 6000; i++)
            {
                phone.List();
                now += 2;
            }
            Assert.That(asked, Is.EqualTo(10), "a change, asked three times in 12 s");
        }

        [Test]
        public void WhileTheSystemGivesNoListAndroidIsAskedEveryFewSeconds()
        {
            system = Array.Empty<string>();
            android.Add(Net(PhoneCarrier.Local, true, WIFI));
            LanAddresses phone = Phone();
            Each(phone, 60);
            Assert.That(asked, Is.InRange(19, 23), "every 3 s");
            android.Clear();                         // the Wi-Fi went away
            int s = 0;
            while (Array.IndexOf(phone.List(), WIFI) >= 0 && s < 60)
            {
                now += 1000;
                s++;
            }
            Assert.That(s, Is.LessThanOrEqualTo(3), "and that is how soon it is noticed");
        }

        // `seconds` of a Lan that asks once a second
        void Each(LanAddresses phone, int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                phone.List();
                now += 1000;
            }
        }

        [Test]
        public void AVpnAndMobileDataInUseAreSaid()
        {
            system = new[] { WIFI, MOBILE, LO };
            android.Add(Net(PhoneCarrier.Local, true, WIFI));
            android.Add(Net(PhoneCarrier.Mobile, false, MOBILE));
            LanAddresses phone = Phone();
            Assert.That(phone.Hint(), Is.EqualTo(""), "the Wi-Fi is what the app's connections take");
            // The other phone's hotspot without internet: Android keeps mobile data for the apps.
            android[0] = Net(PhoneCarrier.Local, false, WIFI);
            android[1] = Net(PhoneCarrier.Mobile, true, MOBILE);
            phone.Look();
            now += 1000;
            Assert.That(phone.Hint(), Is.EqualTo(LanAddresses.HINT_MOBILE));
            int before = asked;
            for (int i = 0; i < 10; i++)
                phone.Hint();
            Assert.That(asked, Is.EqualTo(before), "not at each look at the page");
            android[0] = Net(PhoneCarrier.Local, true, WIFI);
            android[1] = Net(PhoneCarrier.Mobile, false, MOBILE);
            now += 3000;
            Assert.That(phone.Hint(), Is.EqualTo(""), "gone within 3 s once Android uses the Wi-Fi, also when no address changed");
            // A VPN, on its own network's transport too.
            Assert.That(PhoneNetwork.CarrierOf(t => t == PhoneNetwork.VPN || t == PhoneNetwork.WIFI), Is.EqualTo(PhoneCarrier.Vpn));
            android.Add(Net(PhoneCarrier.Vpn, false, TUNNEL));
            system = new[] { TUNNEL, WIFI, MOBILE, LO };
            now += 1000;
            Assert.That(phone.Hint(), Is.EqualTo(""), "a VPN that does not carry this app");
            android[0] = Net(PhoneCarrier.Local, false, WIFI);
            android[2] = Net(PhoneCarrier.Vpn, true, TUNNEL);
            now += 9000;
            Assert.That(phone.Hint(), Is.EqualTo(LanAddresses.HINT_VPN));
            // A hotspot phone shares its mobile data: no Wi-Fi joined, nothing to say.
            Assert.That(LanAddresses.HintOf(new[] { Net(PhoneCarrier.Mobile, true, MOBILE) }), Is.EqualTo(""));
            Assert.That(LanAddresses.HintOf(null), Is.EqualTo(""));
        }

        [Test]
        public void WhatCarriesANetworkIsReadFromItsTransports()
        {
            Assert.That(PhoneNetwork.CarrierOf(t => t == PhoneNetwork.WIFI), Is.EqualTo(PhoneCarrier.Local));
            Assert.That(PhoneNetwork.CarrierOf(t => t == PhoneNetwork.ETHERNET), Is.EqualTo(PhoneCarrier.Local));
            Assert.That(PhoneNetwork.CarrierOf(t => t == PhoneNetwork.BLUETOOTH), Is.EqualTo(PhoneCarrier.Local));
            Assert.That(PhoneNetwork.CarrierOf(t => t == PhoneNetwork.CELLULAR), Is.EqualTo(PhoneCarrier.Mobile));
            Assert.That(PhoneNetwork.CarrierOf(t => t == PhoneNetwork.CELLULAR || t == PhoneNetwork.VPN), Is.EqualTo(PhoneCarrier.Vpn));
            Assert.That(PhoneNetwork.CarrierOf(t => false), Is.EqualTo(PhoneCarrier.Other));
        }

        [Test]
        public void ItsAddressesAreReadFromAndroidsText()
        {
            Assert.That(PhoneNetwork.AddressesOf("192.168.1.23/24,fe80::1/64, 10.61.2.3/8"), Is.EqualTo(new[] { "192.168.1.23", "fe80::1", "10.61.2.3" }));
            Assert.That(PhoneNetwork.AddressesOf(""), Is.Empty);
            Assert.That(PhoneNetwork.AddressesOf(null), Is.Empty);
            Assert.That(PhoneNetwork.AddressesOf(",/24,"), Is.Empty);
        }
    }
}
