//
//  HostOptionsTest.cs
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

using NUnit.Framework;
using XG.Plugin.Webserver;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// What the Host settings take: they go into Kestrel's listener, the pages and redirects.
	/// </summary>
	[TestFixture]
	public class HostOptionsTest
	{
		[Test]
		public void HostSettingsAreChecked()
		{
			string error;
			Assert.AreEqual("*", HostOptions.NormalizeBindAddress("", out error));
			Assert.AreEqual("*", HostOptions.NormalizeBindAddress(" * ", out error));
			Assert.AreEqual("localhost", HostOptions.NormalizeBindAddress("LocalHost", out error));
			Assert.AreEqual("192.168.1.5", HostOptions.NormalizeBindAddress("192.168.1.5", out error));
			Assert.AreEqual("::1", HostOptions.NormalizeBindAddress("[::1]", out error));
			Assert.IsNull(error);
			Assert.IsNull(HostOptions.NormalizeBindAddress("example.org", out error));
			StringAssert.Contains("'example.org' is not an IP address", error);

			Assert.AreEqual("", HostOptions.NormalizeUrlBase(" / ", out error));
			Assert.AreEqual("/xg", HostOptions.NormalizeUrlBase("xg/", out error));
			Assert.AreEqual("/apps/xg-1.0_x~", HostOptions.NormalizeUrlBase("/apps/xg-1.0_x~", out error));
			Assert.IsNull(error);
			foreach (string bad in new[] { "/x g", "/a//b", "/../x", "/x?y", "/x%2f", "/<script>", "/ä" })
			{
				Assert.IsNull(HostOptions.NormalizeUrlBase(bad, out error), bad);
				Assert.IsNotNull(error, bad);
			}

			Assert.AreEqual("Living room", HostOptions.NormalizeInstanceName(" Living room ", out error));
			Assert.IsNull(HostOptions.NormalizeInstanceName("", out error));
			Assert.IsNull(HostOptions.NormalizeInstanceName("a\nb", out error));
			Assert.IsNull(HostOptions.NormalizeInstanceName(new string('x', 65), out error));
		}

		[Test]
		public void TheApplicationUrlIsAnHttpUrlOrEmpty()
		{
			string error;
			Assert.AreEqual("", HostOptions.NormalizeApplicationUrl(null, out error));
			Assert.AreEqual("", HostOptions.NormalizeApplicationUrl("  ", out error));
			Assert.AreEqual("https://xg.example.com:5556/xg", HostOptions.NormalizeApplicationUrl(" https://xg.example.com:5556/xg ", out error));
			Assert.AreEqual("http://192.168.1.5:5556/", HostOptions.NormalizeApplicationUrl("http://192.168.1.5:5556/", out error));
			Assert.IsNull(error);
			foreach (string bad in new[] { "xg.example.com", "/xg", "ftp://xg.example.com", "file:///etc/passwd", "https://user:secret@xg.example.com", "https://", "javascript:alert(1)", "https://xg.example.com/xg?a=1", "https://xg.example.com/xg#f", "https://xg.example.com/?", "https://" + new string('x', 1020) + ".com" })
			{
				Assert.IsNull(HostOptions.NormalizeApplicationUrl(bad, out error), bad);
				StringAssert.Contains("is not a URL like https://xg.example.com:5556/xg", error, bad);
			}
		}

		[Test]
		public void WhatXgConfigHasThatIsNoValueStaysAtItsDefault()
		{
			var settings = new XG.Config.Properties.Settings { BindAddress = "nowhere", UrlBase = "/a b", InstanceName = "", WebserverPort = 5557 };
			var options = HostOptions.From(settings);
			Assert.AreEqual("*", options.BindAddress);
			Assert.AreEqual("", options.UrlBase);
			Assert.AreEqual("XDCCGetarr", options.InstanceName);
			Assert.AreEqual(5557, options.Port);

			settings = new XG.Config.Properties.Settings { BindAddress = "::1", UrlBase = "xg", InstanceName = "Den" };
			options = HostOptions.From(settings);
			Assert.AreEqual("::1", options.BindAddress);
			Assert.AreEqual("/xg", options.UrlBase);
			Assert.AreEqual("Den", options.InstanceName);
		}
	}
}
