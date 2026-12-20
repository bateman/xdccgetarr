//
//  UiHandlerTest.cs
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

using System;
using System.IO;
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Ui;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// What the UI answers to a path no file answered, without Nancy.
	/// </summary>
	[TestFixture]
	public class UiHandlerTest
	{
		string _folder;
		UiHandler _handler;

		[SetUp]
		public void SetUp()
		{
			_folder = Path.Combine(Path.GetTempPath(), "xg-ui-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(_folder);
			File.WriteAllText(Path.Combine(_folder, "index.html"), "<!doctype html>");
			_handler = new UiHandler(_folder);
		}

		[TearDown]
		public void TearDown()
		{
			Directory.Delete(_folder, true);
		}

		HttpResponseData Page(string aPath, string aQuery = "")
		{
			return _handler.Page(new HttpRequestData { Path = aPath, QueryString = aQuery });
		}

		static void AssertIndex(HttpResponseData aResponse, string aFolder)
		{
			Assert.AreEqual(HttpStatus.OK, aResponse.StatusCode);
			Assert.AreEqual("text/html; charset=utf-8", aResponse.ContentType);
			Assert.AreEqual(File.ReadAllText(Path.Combine(aFolder, "index.html")), aResponse.BodyText());
			// asked again each time: the files it links change with each build
			Assert.AreEqual("no-cache", aResponse.Header("Cache-Control"));
		}

		[Test]
		public void APageGetsTheIndex()
		{
			AssertIndex(_handler.Index(), _folder);
			foreach (string path in new[] { "/", "/networks", "/networks/1d2e3f", "/settings/general", "/sabnzbd2" })
			{
				AssertIndex(Page(path), _folder);
			}
		}

		[Test]
		public void TheApisAndHubsNeverGetTheIndex()
		{
			foreach (string path in new[] { "/api", "/api/v1/nonexistent", "/API/v1/servers/x", "/sabnzbd/api", "/newznab/api", "/signalr/hubs", "/assets/index-1a2b3c.js" })
			{
				var response = Page(path);
				Assert.AreEqual(HttpStatus.NotFound, response.StatusCode, path);
				// no body: the host answers with its own 404
				Assert.IsNull(response.Body, path);
				Assert.IsNull(response.FilePath, path);
			}
		}

		[Test]
		public void TheOldBasePathRedirects()
		{
			var response = Page("/v2/networks", "?x=1");
			Assert.AreEqual(HttpStatus.Found, response.StatusCode);
			Assert.AreEqual("/networks?x=1", response.Header("Location"));
			Assert.AreEqual("/", Page("/v2").Header("Location"));
			Assert.AreEqual("/evil.example", Page("/v2//evil.example").Header("Location"));
		}

		const string Built = "<!DOCTYPE html>\n<html><head>\n<base href=\"/\" />\n<title>XDCCGetarr</title>\n" +
			"<script type=\"module\" src=\"./assets/index.js\"></script></head><body></body></html>";

		[Test]
		public void TheIndexGetsTheUrlBaseAndTheInstanceName()
		{
			File.WriteAllText(Path.Combine(_folder, "index.html"), Built);
			// the defaults leave it as built
			Assert.AreEqual(Built, new UiHandler(_folder).Index().BodyText());

			string html = new UiHandler(_folder, "/xg", "Living <Room> & co").Index().BodyText();
			StringAssert.Contains("<base href=\"/xg/\" />", html);
			StringAssert.DoesNotContain("<base href=\"/\"", html);
			// HTML, not markup of its own
			StringAssert.Contains("<title>Living &lt;Room&gt; &amp; co</title>", html);
			// a $ is the name's own, not a substitution of the replacement ($' after HtmlEncode is $&#39;)
			StringAssert.Contains("<title>a$&#39;b $&amp; $1</title>", new UiHandler(_folder, "", "a$'b $& $1").Index().BodyText());
			// the files stay relative to the base
			StringAssert.Contains("src=\"./assets/index.js\"", html);
		}

		[Test]
		public void AnIndexWithoutABaseTagGetsOneForAUrlBase()
		{
			Assert.AreEqual("<html><head><base href=\"/xg/\" /><title>t</title></head></html>",
				new UiHandler(_folder, "/xg", "XDCCGetarr").Rewrite("<html><head><title>t</title></head></html>"));
			Assert.AreEqual("<!doctype html><base href=\"/a/b/\" /><title>lab-ui</title>",
				new UiHandler(_folder, "/a/b", "XDCCGetarr").Rewrite("<!doctype html><title>lab-ui</title>"));
			// none without a URL base
			Assert.AreEqual("<!doctype html><title>lab-ui</title>", new UiHandler(_folder).Rewrite("<!doctype html><title>lab-ui</title>"));
		}

		[Test]
		public void TheOldBasePathRedirectsBelowTheUrlBase()
		{
			var handler = new UiHandler(_folder, "/xg", "XDCCGetarr");
			Assert.AreEqual("/xg/networks?x=1", handler.Page(new HttpRequestData { Path = "/v2/networks", QueryString = "?x=1" }).Header("Location"));
			Assert.AreEqual("/xg/", handler.Page(new HttpRequestData { Path = "/v2" }).Header("Location"));
			// still a page of this XG
			Assert.AreEqual("/xg/evil.example", handler.Page(new HttpRequestData { Path = "/v2//evil.example" }).Header("Location"));
		}

		[Test]
		public void WithoutTheBuiltUiThereIsNoPage()
		{
			File.Delete(Path.Combine(_folder, "index.html"));
			Assert.AreEqual(HttpStatus.NotFound, _handler.Index().StatusCode);
			Assert.AreEqual(HttpStatus.NotFound, Page("/networks").StatusCode);
		}
	}
}
