//
//  LogFilesApiTest.cs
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

using System;
using System.IO;
using System.Text;
using log4net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Plugin.Webserver.Http;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class LogFilesApiTest : V1RouterFixture
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(LogFilesApiTest));
		string _folder;

		[SetUp]
		public void StartLogs()
		{
			_folder = Path.Combine(Path.GetTempPath(), "xg-logs-" + Guid.NewGuid().ToString("N"));
			FileLogging.Start(_folder, "info", 1, 50);
			Log.Info("a line of the log");
		}

		[TearDown]
		public void StopLogs()
		{
			FileLogging.Stop();
			Directory.Delete(_folder, true);
		}

		[Test]
		public void ListsShowsAndClearsTheFiles()
		{
			var list = Send(Request("GET", "/api/v1/log/file"));
			Assert.AreEqual(HttpStatus.OK, list.StatusCode);
			var files = JArray.Parse(list.BodyText());
			Assert.AreEqual(1, files.Count);
			Assert.AreEqual("xg.txt", (string) files[0]["filename"]);
			Assert.Greater((long) files[0]["size"], 0);
			Assert.IsNotNull(files[0]["lastWriteTime"]);

			var file = Send(Request("GET", "/api/v1/log/file/xg.txt"));
			Assert.AreEqual(HttpStatus.OK, file.StatusCode);
			StringAssert.StartsWith("text/plain", file.ContentType);
			StringAssert.Contains("a line of the log", Encoding.UTF8.GetString(file.Body));

			Assert.AreEqual(HttpStatus.NoContent, Send(Request("DELETE", "/api/v1/log/file")).StatusCode);
			StringAssert.DoesNotContain("a line of the log", Encoding.UTF8.GetString(Send(Request("GET", "/api/v1/log/file/xg.txt")).Body));
		}

		[Test]
		public void OnlyTheLogFiles()
		{
			File.WriteAllText(Path.Combine(_folder, "..", "xg-logs-secret.txt"), "outside");
			try
			{
				Assert.AreEqual(HttpStatus.NotFound, Send(Request("GET", "/api/v1/log/file/..%2Fxg-logs-secret.txt")).StatusCode);
				Assert.AreEqual(HttpStatus.NotFound, Send(Request("GET", "/api/v1/log/file/missing.txt")).StatusCode);
			}
			finally
			{
				File.Delete(Path.Combine(_folder, "..", "xg-logs-secret.txt"));
			}
		}

		[Test]
		public void BehindTheLogin()
		{
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("GET", "/api/v1/log/file", aLoggedIn: false)).StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("GET", "/api/v1/log/file/xg.txt", aLoggedIn: false)).StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("DELETE", "/api/v1/log/file", aLoggedIn: false)).StatusCode);
		}

		[Test]
		public void TheStatusNamesTheFolder()
		{
			var status = JObject.Parse(Send(Request("GET", "/api/v1/system/status")).BodyText());
			StringAssert.EndsWith("XG" + Path.DirectorySeparatorChar, (string) status["appData"]);
		}
	}
}
