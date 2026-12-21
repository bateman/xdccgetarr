//
//  PassiveDcc.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  This program is free software; you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation; either version 2 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program; if not, write to the Free Software
//  Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
//

using System.Threading;
using NUnit.Framework;
using XG.Plugin.Irc.Parser;


using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using NUnit.Framework;
using XG.Business.Helper;

namespace XG.Test.Business.Helper
{
	[TestFixture]
	public class PassiveDccTest
	{
		[TearDown]
		public void TearDown()
		{
			// nothing from the environment either
			PassiveDcc.Load(new PassiveDcc.Options(), aName => null);
		}

		static Func<string, string> Variables(params string[] aPairs)
		{
			var variables = new Dictionary<string, string>();
			for (int i = 0; i + 1 < aPairs.Length; i += 2)
			{
				variables[aPairs[i]] = aPairs[i + 1];
			}
			return aName => variables.TryGetValue(aName, out string value) ? value : null;
		}

		static MemoryAppender Capture()
		{
			var log = new MemoryAppender { Threshold = Level.Info };
			log.ActivateOptions();
			var hierarchy = (Hierarchy)log4net.LogManager.GetRepository();
			hierarchy.Root.AddAppender(log);
			hierarchy.Root.Level = Level.Info;
			hierarchy.Configured = true;
			return log;
		}

		static void Release(MemoryAppender aLog)
		{
			((Hierarchy)log4net.LogManager.GetRepository()).Root.RemoveAppender(aLog);
		}

		public static int FreePort()
		{
			var listener = new TcpListener(IPAddress.Loopback, 0);
			listener.Start();
			int port = ((IPEndPoint) listener.LocalEndpoint).Port;
			listener.Stop();
			return port;
		}

		[Test]
		public void ParsePortsTest()
		{
			var ports = PassiveDcc.ParsePorts("50000-50004");
			Assert.AreEqual(new[] { 50000, 50001, 50002, 50003, 50004 }, ports.Select(p => p.Listen).ToArray());
			Assert.AreEqual(new[] { 50000, 50001, 50002, 50003, 50004 }, ports.Select(p => p.Public).ToArray());

			// a router or VPN which forwards another outside port
			ports = PassiveDcc.ParsePorts("50000:61234, 50001\n");
			Assert.AreEqual(2, ports.Count);
			Assert.AreEqual(50000, ports[0].Listen);
			Assert.AreEqual(61234, ports[0].Public);
			Assert.AreEqual(50001, ports[1].Public);

			Assert.IsEmpty(PassiveDcc.ParsePorts(" "));
			Assert.Throws<FormatException>(() => PassiveDcc.ParsePorts("70000"));
			Assert.Throws<FormatException>(() => PassiveDcc.ParsePorts("50004-50000"));
			Assert.Throws<FormatException>(() => PassiveDcc.ParsePorts("abc"));
		}

		[Test]
		public void ConfigureTest()
		{
			Assert.IsFalse(PassiveDcc.Enabled);
			PassiveDcc.Configure("50000-50004", null, "203.0.113.7", null);
			Assert.IsTrue(PassiveDcc.Enabled);
			Assert.AreEqual(IPAddress.Parse("203.0.113.7"), PassiveDcc.PublicAddress);
			Assert.Throws<FormatException>(() => PassiveDcc.Configure("50000", null, "2001:db8::1", null));
		}

		[Test]
		public void DccAddressTest()
		{
			Assert.AreEqual("3405803783", PassiveDcc.ToDccAddress(IPAddress.Parse("203.0.113.7")));
			Assert.AreEqual("2130706433", PassiveDcc.ToDccAddress(IPAddress.Loopback));
		}

		[Test]
		public void ReserveClaimReleaseTest()
		{
			int port = FreePort();
			PassiveDcc.Configure("" + port, null, "127.0.0.1", null);
			var first = Guid.NewGuid();
			var second = Guid.NewGuid();

			var reservation = PassiveDcc.Reserve(first);
			Assert.IsNotNull(reservation);
			Assert.AreEqual(port, reservation.ListenPort);
			Assert.IsNull(PassiveDcc.Reserve(second), "the only port is taken");

			Assert.AreSame(reservation, PassiveDcc.Claim(first));
			Assert.IsNull(PassiveDcc.Claim(first), "a reservation is handed out once");

			PassiveDcc.Release(reservation);
			Assert.IsTrue(reservation.Stopped);
			var again = PassiveDcc.Reserve(second);
			Assert.IsNotNull(again, "a released port can be used again");
			PassiveDcc.Release(again);
		}

		[Test]
		public void PortsFileTest()
		{
			int port = FreePort();
			string file = System.IO.Path.GetTempFileName();
			try
			{
				System.IO.File.WriteAllText(file, port + "\n");
				PassiveDcc.Configure(null, file, "127.0.0.1", null);
				Assert.IsTrue(PassiveDcc.Enabled);
				var reservation = PassiveDcc.Reserve(Guid.NewGuid());
				Assert.AreEqual(port, reservation.ListenPort);
				PassiveDcc.Release(reservation);
			}
			finally
			{
				System.IO.File.Delete(file);
			}
		}

		[Test]
		public void EachVariableWinsOverXgConfig()
		{
			var saved = new PassiveDcc.Options { Ports = "50000", Address = "198.51.100.1", AddressUrl = "https://ip.example.org" };
			PassiveDcc.Load(saved, Variables(PassiveDcc.PortsVariable, "51000-51001", PassiveDcc.AddressVariable, " ", PassiveDcc.AddressUrlVariable, ""));
			Assert.AreEqual("51000-51001", PassiveDcc.Environment.Ports);
			// an empty variable is not set
			Assert.IsNull(PassiveDcc.Environment.Address);
			Assert.IsNull(PassiveDcc.Environment.AddressUrl);
			Assert.AreEqual(IPAddress.Parse("198.51.100.1"), PassiveDcc.PublicAddress);

			// xg.config changes in effect at once, under the variable
			PassiveDcc.Apply(new PassiveDcc.Options { Ports = "50000", Address = "198.51.100.2" });
			Assert.AreEqual(IPAddress.Parse("198.51.100.2"), PassiveDcc.PublicAddress);
			PassiveDcc.Apply(new PassiveDcc.Options());
			Assert.IsTrue(PassiveDcc.Enabled, "the ports of the variable stay");
		}

		[Test]
		public void AWrongValueIsIgnoredAndLoggedNotASwitchOff()
		{
			var log = Capture();
			try
			{
				PassiveDcc.Load(new PassiveDcc.Options { Ports = "50000", Address = "203.0.113.7" },
					Variables(PassiveDcc.PortsVariable, "abc", PassiveDcc.AddressVariable, "2001:db8::1", PassiveDcc.AddressUrlVariable, "ftp://ip.example.org"));
				// before, one wrong variable turned passive DCC off
				Assert.IsTrue(PassiveDcc.Enabled);
				Assert.AreEqual(IPAddress.Parse("203.0.113.7"), PassiveDcc.PublicAddress);
				Assert.IsNull(PassiveDcc.Environment.Ports);
				var errors = log.GetEvents().Where(e => e.Level == Level.Error).Select(e => e.RenderedMessage).ToList();
				Assert.IsTrue(errors.Any(e => e.Contains(PassiveDcc.PortsVariable) && e.Contains("ignored")), string.Join("\n", errors));
				Assert.IsTrue(errors.Any(e => e.Contains(PassiveDcc.AddressVariable)));
				Assert.IsTrue(errors.Any(e => e.Contains(PassiveDcc.AddressUrlVariable)));

				// a wrong value of xg.config (written by hand) the same
				PassiveDcc.Load(new PassiveDcc.Options { Ports = "50000", Address = "nonsense" }, Variables());
				Assert.IsTrue(PassiveDcc.Enabled);
				Assert.IsFalse(PassiveDcc.HasPublicAddress);
			}
			finally
			{
				Release(log);
			}
		}

		[Test]
		public void TheAddressServiceIsHttpOrHttpsOnly()
		{
			Assert.IsNull(PassiveDcc.AddressUrlError("https://ip.example.org/plain"));
			Assert.IsNull(PassiveDcc.AddressUrlError("http://10.0.0.1:8080"));
			foreach (string url in new[] { "ftp://ip.example.org", "file:///etc/passwd", "ip.example.org", "https://user:secret@ip.example.org", "javascript:alert(1)" })
			{
				Assert.IsNotNull(PassiveDcc.AddressUrlError(url), url);
			}
			Assert.Throws<FormatException>(() => PassiveDcc.Configure("50000", null, null, "file:///etc/passwd"));
		}

		[Test]
		public void APortsFileIsNeverEchoed()
		{
			string file = System.IO.Path.GetTempFileName();
			var log = Capture();
			try
			{
				System.IO.File.WriteAllText(file, "root:secret-hash:19000:0:99999:7:::\n");
				PassiveDcc.Configure(null, file, "127.0.0.1", null);
				Assert.IsNull(PassiveDcc.Reserve(Guid.NewGuid()));
				var logged = string.Join("\n", log.GetEvents().Select(e => e.RenderedMessage + " " + e.GetExceptionString()));
				StringAssert.Contains(file, logged);
				StringAssert.DoesNotContain("secret-hash", logged);
				StringAssert.DoesNotContain("root:", logged);

				// a file without an end is read for its first bytes only
				if (System.IO.File.Exists("/dev/zero"))
				{
					PassiveDcc.Configure(null, "/dev/zero", "127.0.0.1", null);
					Assert.IsNull(PassiveDcc.Reserve(Guid.NewGuid()));
				}
			}
			finally
			{
				Release(log);
				System.IO.File.Delete(file);
			}
		}
	}
}
