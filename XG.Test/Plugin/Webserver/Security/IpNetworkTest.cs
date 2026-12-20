//
//  IpNetworkTest.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System.Collections.Generic;
using System.Net;
using NUnit.Framework;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver.Security
{
	[TestFixture]
	public class IpNetworkTest
	{
		static bool Contains(string aNetwork, string aAddress)
		{
			return IpNetwork.Parse(aNetwork).Contains(IPAddress.Parse(aAddress));
		}

		[Test]
		public void NetworksAreParsedWithTheirHostBitsCleared()
		{
			Assert.AreEqual("10.0.0.0/8", IpNetwork.Parse("10.0.0.0/8").ToString());
			Assert.AreEqual("192.168.0.0/16", IpNetwork.Parse(" 192.168.1.7/16 ").ToString());
			Assert.AreEqual("192.168.1.7/32", IpNetwork.Parse("192.168.1.7").ToString());
			Assert.AreEqual("0.0.0.0/0", IpNetwork.Parse("0.0.0.0/0").ToString());
			Assert.AreEqual("fc00::/7", IpNetwork.Parse("fd12:3456::1/7").ToString());
			Assert.AreEqual("::1/128", IpNetwork.Parse("::1").ToString());
			Assert.AreEqual("fe80::/10", IpNetwork.Parse("FE80::/10").ToString());
			// an IPv4-mapped network is the IPv4 network
			Assert.AreEqual("10.0.0.0/8", IpNetwork.Parse("::ffff:10.0.0.0/104").ToString());
		}

		[Test]
		public void WhatIsNoNetworkIsRefused()
		{
			foreach (string text in new[] { "", " ", "/8", "10.0.0.0/", "10.0.0.0/33", "10.0.0.0/-1", "10.0.0.0/8/8", "10.0.0/8", "10", "10.1",
				"256.0.0.0/8", "10.0.0.0/ 8", "10.0.0.0/0x8", "::1/129", "fe80::1%eth0/64", "example.org", "10.0.0.0/8,", "::ffff:10.0.0.0/64", "1.2.3.4.5", "010.0.0.1", "010.0.0.0/8", "10.00.0.1" })
			{
				IpNetwork network;
				Assert.IsFalse(IpNetwork.TryParse(text, out network), "'" + text + "' parsed as " + network);
			}
		}

		[Test]
		public void AnAddressIsInItsNetworkOnly()
		{
			Assert.IsTrue(Contains("10.0.0.0/8", "10.255.1.2"));
			Assert.IsFalse(Contains("10.0.0.0/8", "11.0.0.1"));
			Assert.IsTrue(Contains("172.16.0.0/12", "172.31.255.255"));
			Assert.IsFalse(Contains("172.16.0.0/12", "172.32.0.0"));
			Assert.IsTrue(Contains("192.168.1.7/32", "192.168.1.7"));
			Assert.IsFalse(Contains("192.168.1.7/32", "192.168.1.8"));
			Assert.IsTrue(Contains("0.0.0.0/0", "203.0.113.5"));
			Assert.IsTrue(Contains("fc00::/7", "fd00::1"));
			Assert.IsFalse(Contains("fc00::/7", "fe00::1"));
			Assert.IsTrue(Contains("::1/128", "::1"));
			Assert.IsFalse(Contains("::1/128", "::2"));
			// a scope does not matter
			Assert.IsTrue(Contains("fe80::/10", "fe80::1%2"));
		}

		[Test]
		public void IPv4MappedAddressesAreIPv4()
		{
			// a dual-stack socket reports an IPv4 client so
			Assert.IsTrue(Contains("192.168.0.0/16", "::ffff:192.168.1.5"));
			Assert.IsTrue(Contains("127.0.0.0/8", "::ffff:127.0.0.1"));
			Assert.IsFalse(Contains("192.168.0.0/16", "::ffff:10.0.0.1"));
			// and no IPv6 network takes it
			Assert.IsFalse(Contains("::/0", "::ffff:192.168.1.5"));
			// the families never mix
			Assert.IsFalse(Contains("0.0.0.0/0", "::1"));
			Assert.IsFalse(Contains("::/0", "127.0.0.1"));
		}

		[Test]
		public void AListNamesWhatIsNoNetwork()
		{
			var invalid = new List<string>();
			var networks = IpNetwork.ParseList("10.0.0.0/8, 192.168.0.0/16;bad\n::1  10.0.0.0/8 300.1.1.1", invalid);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8", "192.168.0.0/16", "::1/128" }, networks.ConvertAll(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "bad", "300.1.1.1" }, invalid);
			Assert.AreEqual("10.0.0.0/8,192.168.0.0/16,::1/128", IpNetwork.Join(networks));
			Assert.AreEqual(0, IpNetwork.ParseList("", invalid).Count);
		}
	}
}
