//
//  UiPathsTest.cs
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
using XG.Plugin.Webserver.Nancy;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// The UI at /: the APIs and the hubs never get its index.html, /v2 sends to the same page at /.
	/// </summary>
	[TestFixture]
	public class UiPathsTest
	{
		[Test]
		public void TheApisAndHubsAreNoPages()
		{
			foreach (string path in new[] { "/api", "/api/", "/api/nonexistent", "/API/v1/nonexistent", "/api/v1/servers/x", "/sabnzbd/x", "/newznab/x", "/signalr/x" })
			{
				Assert.IsFalse(UiPaths.IsPage(path), path);
				Assert.IsFalse(UiPaths.MayBeFile(path), path);
			}
		}

		[Test]
		public void EveryOtherPathIsAPage()
		{
			foreach (string path in new[] { "/networks", "/networks/1d2e3f", "/settings/general", "/apis", "/sabnzbd2" })
			{
				Assert.IsTrue(UiPaths.IsPage(path), path);
			}
		}

		[Test]
		public void AMissingFileIsNoPage()
		{
			Assert.IsFalse(UiPaths.IsPage("/assets/index-1a2b3c.js"));
			Assert.IsFalse(UiPaths.IsPage("/favicon.ico"));
			Assert.IsTrue(UiPaths.MayBeFile("/assets/index-1a2b3c.js"));
		}

		[Test]
		public void NoFileOutsideTheUiFolder()
		{
			foreach (string path in new[] { "/../ui2/x.js", "/assets/../../x.txt", "/%2e%2e/x.txt", "/..%2fx.txt", "/\\x.txt" })
			{
				Assert.IsFalse(UiPaths.MayBeFile(path), path);
			}
		}

		[Test]
		public void TheOldBasePathSendsToTheSamePage()
		{
			Assert.IsTrue(UiPaths.Below("/v2", UiPaths.OldBasePath));
			Assert.IsTrue(UiPaths.Below("/V2/networks", UiPaths.OldBasePath));
			Assert.IsFalse(UiPaths.Below("/v2x", UiPaths.OldBasePath));

			Assert.AreEqual("/", UiPaths.FromOldBasePath("/v2", ""));
			Assert.AreEqual("/", UiPaths.FromOldBasePath("/v2/", null));
			Assert.AreEqual("/some/path?x=1", UiPaths.FromOldBasePath("/v2/some/path", "x=1"));
			// controls that arrive decoded are escaped: /<tab>/host would be another site, CR LF a header
			Assert.AreEqual("/%09/lab.example/x", UiPaths.FromOldBasePath("/v2/\t/lab.example/x", null));
			Assert.AreEqual("/x?a%0D%0AX:1", UiPaths.FromOldBasePath("/v2/x", "a\r\nX:1"));
			Assert.AreEqual("/some/path?x=1", UiPaths.FromOldBasePath("/v2/some/path", "?x=1"));
			Assert.AreEqual("/a%20b?q=%C3%A9", UiPaths.FromOldBasePath("/v2/a%20b", "q=\u00e9"));
			Assert.AreEqual("/%E6%97%A5%F0%9F%98%80", UiPaths.FromOldBasePath("/v2/\u65e5\ud83d\ude00", ""));
		}

		[Test]
		public void TheOldBasePathSendsToNoOtherSite()
		{
			Assert.AreEqual("/evil.example", UiPaths.FromOldBasePath("/v2//evil.example", ""));
			Assert.AreEqual("/evil.example", UiPaths.FromOldBasePath("/v2/\\evil.example", ""));
			Assert.AreEqual("/evil.example", UiPaths.FromOldBasePath("/v2/\\/evil.example", ""));
		}
	}
}
