//
//  ConfigTest.cs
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

using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.V1;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class ConfigTest
	{
		// a settings object of its own, nothing is saved
		static Settings Secrets()
		{
			var settings = new Settings();
			settings.IrcPasswort = "irc-secret-1";
			settings.Password = "web-secret-3";
			return settings;
		}

		static ConfigUpdate Parse(string aJson, List<string> aErrors)
		{
			return ConfigUpdate.Parse((JObject)Json.Parse(aJson), aErrors);
		}

		[Test]
		public void NoSecretIsSent()
		{
			var settings = Secrets();
			string json = Json.Serialize(ConfigResource.From(settings));
			foreach (string secret in new[] { "irc-secret-1", "web-secret-3" })
			{
				Assert.IsFalse(json.Contains(secret), json);
			}

			var config = (JObject)Json.Parse(json);
			Assert.IsTrue((bool)config["ircPasswordSet"]);
			Assert.IsNull(config["password"]);
			Assert.IsNull(config["ircPasswort"]);
			Assert.IsNull(config["ircPassword"]);
			Assert.IsNull(config["jabberPasswordSet"]);
			Assert.IsNull(config["useElasticSearch"]);
			Assert.IsNotNull(config["webserverPort"]);
			Assert.IsNotNull(config["maxDownloadSpeedInKB"]);
			Assert.AreEqual(JTokenType.Array, config["fileHandlers"].Type);

			settings.IrcPasswort = "";
			config = (JObject)Json.Parse(Json.Serialize(ConfigResource.From(settings)));
			Assert.IsFalse((bool)config["ircPasswordSet"]);
		}

		[Test]
		public void EmptyPasswordsAreKeptAndFileHandlersIgnored()
		{
			var settings = Secrets();
			string fileHandlers = settings.FileHandlers;
			var errors = new List<string>();

			// what a client sends back after a GET, with a changed nick
			var update = Parse("{\"ircPassword\":\"\",\"ircNick\":\"lab-nick\",\"maxDownloads\":3," +
				"\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\"rm\",\"arguments\":\"%PATH%\"}}],\"ircPasswordSet\":false,\"unknown\":1}", errors);
			CollectionAssert.IsEmpty(errors);
			update.ApplyTo(settings);

			Assert.AreEqual("irc-secret-1", settings.IrcPasswort);
			Assert.AreEqual("web-secret-3", settings.Password);
			Assert.AreEqual("lab-nick", settings.IrcNick);
			Assert.AreEqual(3, settings.MaxDownloads);
			Assert.AreEqual(fileHandlers, settings.FileHandlers);

			Parse("{\"ircPassword\":\"irc-new\"}", errors).ApplyTo(settings);
			CollectionAssert.IsEmpty(errors);
			Assert.AreEqual("irc-new", settings.IrcPasswort);
			// the web password is not a field of the config
			Parse("{\"password\":\"web-new\"}", errors).ApplyTo(settings);
			Assert.AreEqual("web-secret-3", settings.Password);
		}

		[Test]
		public void MissingFieldsKeepTheirValue()
		{
			var settings = new Settings();
			settings.WebserverPort = 5556;
			settings.MaxDownloadSpeedInKB = 100;
			var errors = new List<string>();
			Parse("{}", errors).ApplyTo(settings);
			CollectionAssert.IsEmpty(errors);
			Assert.AreEqual(5556, settings.WebserverPort);
			Assert.AreEqual(100, settings.MaxDownloadSpeedInKB);
		}

		[Test]
		public void InvalidValuesAreRefused()
		{
			foreach (string body in new[]
			{
				"{\"webserverPort\":0}",
				"{\"webserverPort\":65536}",
				"{\"webserverPort\":\"5556\"}",
				"{\"maxDownloadSpeedInKB\":-5}",
				"{\"maxDownloads\":-1}",
				"{\"maxDownloads\":1.5}",
				"{\"maxDownloads\":99999999999999999999}",
				"{\"useWebserver\":\"yes\"}",
				"{\"ircNick\":\"\"}",
				"{\"ircNick\":\"a nick\"}",
				"{\"ircNick\":\"nick\\r\\nQUIT\"}",
				"{\"ircPassword\":\"pass\\nword\"}",
				"{\"readyPath\":5}"
			})
			{
				var errors = new List<string>();
				Parse(body, errors);
				Assert.IsNotEmpty(errors, body);
			}

			var valid = new List<string>();
			Parse("{\"webserverPort\":65535,\"maxDownloadSpeedInKB\":0,\"maxDownloads\":0,\"useWebserver\":true}", valid);
			CollectionAssert.IsEmpty(valid);
		}
	
		[Test]
		public void NoFolderInsideTheUiFolderWhoseFilesAreServedToAnyone()
		{
			string ui = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "ui");
			string link = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-ui-link-" + System.Guid.NewGuid().ToString("N"));
			string deep = link + "-deep";
			System.IO.Directory.CreateDirectory(System.IO.Path.Combine(ui, "sub"));
			System.IO.Directory.CreateSymbolicLink(link, ui);
			// a link into a folder below ui, and up from there: the system ends in ui, a text walk in the temp folder
			System.IO.Directory.CreateSymbolicLink(deep, System.IO.Path.Combine(ui, "sub"));
			string loopA = link + "-a", loopB = link + "-b";
			System.IO.Directory.CreateSymbolicLink(loopA, loopB);
			System.IO.Directory.CreateSymbolicLink(loopB, loopA);
			try
			{
				foreach (string field in new[] { "readyPath", "tempPath", "backupFolder" })
				{
					// the folder itself, below it, by another case, and by a symbolic link to it
					foreach (string folder in new[] { ui, System.IO.Path.Combine(ui, "dl"), ui.ToUpperInvariant(), System.IO.Path.Combine(link, "dl"), "/proc/self/root" + ui, deep + "/../dl", deep + "/./../../ui", "/lib/.." + ui, System.IO.Path.GetTempPath() + "/.." + ui })
					{
						var errors = new List<string>();
						Parse(new JObject { { field, folder } }.ToString(), errors);
						Assert.AreEqual(1, errors.Count, field + " " + folder);
						StringAssert.Contains("inside XG's ui folder", errors[0]);
					}
					// a loop of links can not be walked: refused, not a crash
					var loop = new List<string>();
					Parse(new JObject { { field, System.IO.Path.Combine(loopA, "x") } }.ToString(), loop);
					Assert.AreEqual(1, loop.Count, field + " loop");
					var none = new List<string>();
					Parse(new JObject { { field, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-elsewhere") } }.ToString(), none);
					Assert.IsEmpty(none, field);
				}
			}
			finally
			{
				System.IO.Directory.Delete(link);
				System.IO.Directory.Delete(deep);
				System.IO.File.Delete(loopA);
				System.IO.File.Delete(loopB);
			}
		}
}
}
