//
//  DownloadsSettingsApiTest.cs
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
using System.Linq;
using System.Net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Plugin.Webserver.Compat.Sabnzbd;
using XG.Plugin.Webserver.Http;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// Settings › Downloads: the category folders and passive DCC in xg.config and GET/PUT /config,
	/// under XG_CATEGORY_FOLDERS and XG_PASSIVE_DCC_*, in effect at once.
	/// </summary>
	[TestFixture]
	public class DownloadsSettingsApiTest : V1RouterFixture
	{
		string _dir;
		string _ready;

		[SetUp]
		public void SetUp()
		{
			_dir = Path.Combine(Path.GetTempPath(), "xg-downloads-test-" + Guid.NewGuid().ToString("N"));
			_ready = Path.Combine(_dir, "dl") + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(_ready);
			State.Settings.ReadyPath = _ready;
			State.CompatJobTracker = new CompatJobTracker(new CompatJobStore(Path.Combine(_dir, "arr-jobs.json")),
				XG.Plugin.Webserver.Search.Packets.GetPacket, () => State.Settings.ReadyPath);
			Reset();
		}

		// PUT saves xg.config (the tests' own): nothing of it, nor of the environment, for the next test
		[TearDown]
		public void TearDown()
		{
			Reset();
			Directory.Delete(_dir, true);
		}

		void Reset()
		{
			CategoryFolders.Environment = null;
			State.Settings.CategoryFolders = "[]";
			State.Settings.AllCategoryFolders = false;
			State.Settings.PassiveDccPorts = "";
			State.Settings.PassiveDccPortsFile = "";
			State.Settings.PassiveDccAddress = "";
			State.Settings.PassiveDccAddressUrl = "";
			State.Settings.MinimumFreeSpace = FreeSpace.DefaultMinimum;
			State.Settings.Save();
			PassiveDcc.Load(new PassiveDcc.Options(), aName => null);
		}

		JObject Config()
		{
			return (JObject)Body(Send("GET", "/api/v1/config"));
		}

		HttpResponseData Put(JObject aBody)
		{
			return Send("PUT", "/api/v1/config", aBody.ToString());
		}

		static JObject Folders(bool? aAll, params string[] aPairs)
		{
			var rows = new JArray();
			for (int i = 0; i + 1 < aPairs.Length; i += 2)
			{
				rows.Add(new JObject { { "category", aPairs[i] }, { "folder", aPairs[i + 1] } });
			}
			var body = new JObject { { "categoryFolders", rows } };
			if (aAll.HasValue)
			{
				body["allCategoryFolders"] = aAll.Value;
			}
			return body;
		}

		[Test]
		public void NothingBeforeItIsSet()
		{
			var config = Config();
			CollectionAssert.IsEmpty(config["categoryFolders"]);
			Assert.IsFalse((bool)config["allCategoryFolders"]);
			Assert.AreEqual("", (string)config["passiveDccPorts"]);
			Assert.AreEqual("", (string)config["passiveDccAddress"]);
			Assert.AreEqual(JTokenType.Null, config["passiveDccDetectedAddress"].Type);
			CollectionAssert.IsEmpty(config["fromEnvironment"]);
		}

		[Test]
		public void MinimumFreeSpaceAsSonarrs()
		{
			Assert.AreEqual(100, (int)Config()["minimumFreeSpace"]);

			// Sonarr's lowest is 100 MB
			var refused = Put(new JObject { { "minimumFreeSpace", 99 } });
			Assert.AreEqual(HttpStatus.BadRequest, refused.StatusCode);
			StringAssert.Contains("minimumFreeSpace must be a whole number from 100 to", refused.BodyText());
			Assert.AreEqual(HttpStatus.BadRequest, Put(new JObject { { "minimumFreeSpace", "lots" } }).StatusCode);

			var saved = Put(new JObject { { "minimumFreeSpace", 2048 } });
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());
			Assert.AreEqual(2048, (int)Body(saved)["minimumFreeSpace"]);
			Assert.AreEqual(2048, State.Settings.MinimumFreeSpace);

			// left out: kept
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "maxDownloads", 0 } }).StatusCode);
			Assert.AreEqual(2048, (int)Config()["minimumFreeSpace"]);
		}

		[Test]
		public void CategoryFoldersAreSavedAndInEffectAtOnce()
		{
			var saved = Put(Folders(true, "tv", "Series/TV", " Movies ", "films/"));
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());

			var rows = Body(saved)["categoryFolders"];
			Assert.AreEqual(new[] { "tv=Series/TV", "Movies=films" }, rows.Select(r => (string)r["category"] + "=" + (string)r["folder"]).ToArray());
			Assert.IsTrue((bool)Body(saved)["allCategoryFolders"]);
			StringAssert.Contains("Series/TV", State.Settings.CategoryFolders);
			Assert.IsTrue(State.Settings.AllCategoryFolders);

			// the next finished file, without a restart; a category without a row gets one named after it
			var tracker = State.CompatJobTracker;
			Assert.AreEqual("Series/TV", tracker.CategoryFolderName("TV"));
			Assert.AreEqual("films", tracker.CategoryFolderName("movies"));
			Assert.AreEqual("prowlarr", tracker.CategoryFolderName("prowlarr"));
			// XG makes the folders
			Assert.IsTrue(Directory.Exists(Path.Combine(_ready, "Series", "TV")));
			Assert.IsTrue(Directory.Exists(Path.Combine(_ready, "films")));

			// made again only when the rows or the Download Folder change
			Directory.Delete(Path.Combine(_ready, "films"));
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "maxDownloads", 2 } }).StatusCode);
			Assert.IsFalse(Directory.Exists(Path.Combine(_ready, "films")));
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "readyPath", _ready } }).StatusCode);
			Assert.IsFalse(Directory.Exists(Path.Combine(_ready, "films")), "the same Download Folder is no change");
			string moved = Path.Combine(_dir, "dl2");
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "readyPath", moved } }).StatusCode);
			Assert.IsTrue(Directory.Exists(Path.Combine(moved, "films")));
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "readyPath", _ready } }).StatusCode);

			// a field left out keeps its value
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "allCategoryFolders", false } }).StatusCode);
			Assert.AreEqual(2, Config()["categoryFolders"].Count());
			Assert.IsNull(tracker.CategoryFolderName("prowlarr"));

			// and an empty list takes them all away
			Assert.AreEqual(HttpStatus.OK, Put(Folders(null)).StatusCode);
			Assert.IsNull(tracker.CategoryFolderName("tv"));
			Assert.AreEqual("[]", State.Settings.CategoryFolders);
		}

		[Test]
		public void AFolderIsRelativeToTheDownloadFolderOnly()
		{
			string outside = Path.Combine(_dir, "outside");
			Directory.CreateDirectory(outside);
			Directory.CreateSymbolicLink(Path.Combine(_ready, "away"), outside);

			foreach (var refused in new[]
			{
				new[] { "/srv/tv", "/srv/tv" },
				new[] { "../tv", "../tv" },
				new[] { "tv/../../x", "tv/../../x" },
				new[] { "..", ".." },
				new[] { "~/tv", "~/tv" },
				// a name that shows another one than written
				new[] { "tv\u202e", "tv\u202e" },
				new[] { "t\u200bv", "t\u200bv" },
				// a tag beyond U+FFFF (two UTF-16 halves): shows as "tv"
				new[] { "tv\U000E0061", "tv\U000E0061" }
			})
			{
				var answer = Put(Folders(null, "tv", refused[0]));
				Assert.AreEqual(HttpStatus.BadRequest, answer.StatusCode, refused[0]);
				string message = (string)Body(answer)["message"];
				StringAssert.Contains("'" + refused[1] + "'", message, "the error names the folder");
				StringAssert.StartsWith("categoryFolders: ", message);
			}
			Assert.AreEqual("[]", State.Settings.CategoryFolders, "nothing is saved");

			foreach (var body in new[]
			{
				Folders(null, "tv", ""),
				Folders(null, "", "tv"),
				Folders(null, "*", "tv"),
				Folders(null, "../tv", "tv"),
				Folders(null, ".tv", "tv"),
				Folders(null, "t\u200bv", "tv"),
				Folders(null, "tv", "a", "TV", "b"),
				new JObject { { "categoryFolders", "tv" } },
				new JObject { { "categoryFolders", new JArray(new JObject { { "category", "tv" } }) } },
				new JObject { { "categoryFolders", new JArray(new JObject { { "category", "tv" }, { "folder", 5 } }) } },
				new JObject { { "allCategoryFolders", "yes" } }
			})
			{
				Assert.AreEqual(HttpStatus.BadRequest, Put(body).StatusCode, body.ToString());
			}

			// a link the owner made below the Download Folder, to another disk: followed, as it always was
			var linked = Put(Folders(null, "tv", "away", "movies", "away/movies"));
			Assert.AreEqual(HttpStatus.OK, linked.StatusCode, linked.BodyText());
			Assert.IsTrue(Directory.Exists(Path.Combine(outside, "movies")));
			Assert.AreEqual("away/movies", State.CompatJobTracker.CategoryFolderName("movies"));

			// a folder of the Download Folder sent with it is checked below that one
			var moved = Put(new JObject { { "readyPath", outside }, { "categoryFolders", new JArray(new JObject { { "category", "tv" }, { "folder", "tv" } }) } });
			Assert.AreEqual(HttpStatus.OK, moved.StatusCode, moved.BodyText());
			Assert.IsTrue(Directory.Exists(Path.Combine(outside, "tv")));
		}

		[Test]
		public void NeverACategoryFolderWhereTheUisFilesAreServed()
		{
			// the download folder XG's install folder, whose ui folder is served without the login
			State.Settings.ReadyPath = AppDomain.CurrentDomain.BaseDirectory;
			foreach (string folder in new[] { "ui", "ui/tv", "UI", "./ui" })
			{
				var answer = Put(Folders(null, "tv", folder));
				Assert.AreEqual(HttpStatus.BadRequest, answer.StatusCode, folder);
				StringAssert.Contains("inside XG's ui folder", (string)Body(answer)["message"]);
			}
		}

		[Test]
		public void TheEnvironmentWinsAndIsReadOnly()
		{
			State.Settings.CategoryFolders = "[{\"Category\":\"anime\",\"Folder\":\"anime\"}]";
			CategoryFolders.Environment = CategoryFolders.FromVariable("tv, movies");
			var config = Config();
			Assert.AreEqual(new[] { "tv=tv", "movies=movies" }, config["categoryFolders"].Select(r => (string)r["category"] + "=" + (string)r["folder"]).ToArray());
			CollectionAssert.IsSubsetOf(new[] { "categoryFolders", "allCategoryFolders" }, config["fromEnvironment"].Select(t => (string)t).ToArray());

			var refused = Put(Folders(null, "tv", "series"));
			Assert.AreEqual(HttpStatus.BadRequest, refused.StatusCode);
			StringAssert.Contains(CategoryFolders.Variable, (string)Body(refused)["message"]);
			Assert.AreEqual(HttpStatus.BadRequest, Put(new JObject { { "allCategoryFolders", true } }).StatusCode);
			// the same values sent back are no change, and not written into xg.config
			var same = Put(Folders(false, "movies", "movies", "tv", "tv"));
			Assert.AreEqual(HttpStatus.OK, same.StatusCode, same.BodyText());
			StringAssert.Contains("anime", State.Settings.CategoryFolders);

			// an empty variable is not set; a wrong category is left out
			Assert.IsNull(CategoryFolders.FromVariable(""));
			Assert.IsNull(CategoryFolders.FromVariable("  "));
			Assert.AreEqual(new[] { "tv" }, CategoryFolders.FromVariable("tv,../etc,.hidden").Folders.Select(f => f.Category).ToArray());
			Assert.IsTrue(CategoryFolders.FromVariable("all").All);
			CollectionAssert.IsEmpty(CategoryFolders.FromVariable("false").Folders);
		}

		[Test]
		public void PassiveDccIsSavedAndInEffectAtOnce()
		{
			Assert.IsFalse(PassiveDcc.Enabled);
			var saved = Put(new JObject { { "passiveDccPorts", " 50000-50004 " }, { "passiveDccAddress", "203.0.113.7" }, { "passiveDccAddressUrl", "https://ip.example.org" } });
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());
			Assert.AreEqual("50000-50004", State.Settings.PassiveDccPorts);
			Assert.AreEqual("50000-50004", (string)Body(saved)["passiveDccPorts"]);
			Assert.AreEqual("https://ip.example.org", (string)Body(saved)["passiveDccAddressUrl"]);
			Assert.IsTrue(PassiveDcc.Enabled);
			Assert.AreEqual(IPAddress.Parse("203.0.113.7"), PassiveDcc.PublicAddress);

			// empty is not set: off again
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "passiveDccPorts", "" } }).StatusCode);
			Assert.IsFalse(PassiveDcc.Enabled);

			foreach (var wrong in new[]
			{
				new[] { "passiveDccPorts", "70000" },
				new[] { "passiveDccPorts", "50004-50000" },
				new[] { "passiveDccAddress", "2001:db8::1" },
				new[] { "passiveDccAddress", "192.168.1" },
				new[] { "passiveDccAddress", "0x7f.0.0.1" },
				new[] { "passiveDccAddress", "xg.example.org" },
				new[] { "passiveDccAddressUrl", "ftp://ip.example.org" },
				new[] { "passiveDccAddressUrl", "https://user:secret@ip.example.org" }
			})
			{
				var answer = Put(new JObject { { wrong[0], wrong[1] } });
				Assert.AreEqual(HttpStatus.BadRequest, answer.StatusCode, wrong[1]);
				StringAssert.StartsWith(wrong[0] + ": ", (string)Body(answer)["message"]);
			}
			Assert.AreEqual("https://ip.example.org", State.Settings.PassiveDccAddressUrl, "nothing wrong is saved");
		}

		[Test]
		public void ThePortsFileIsNotReadByTheApi()
		{
			string file = Path.Combine(_dir, "secret");
			File.WriteAllText(file, "root:secret-hash:19000");
			var saved = Put(new JObject { { "passiveDccPortsFile", file }, { "passiveDccAddress", "127.0.0.1" } });
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());
			StringAssert.DoesNotContain("secret-hash", saved.BodyText());
			Assert.AreEqual(file, (string)Body(saved)["passiveDccPortsFile"]);
			Assert.IsTrue(PassiveDcc.Enabled);
		}

		[Test]
		public void APassiveVariableWinsAndIsReadOnly()
		{
			State.Settings.PassiveDccPorts = "50000";
			State.Settings.PassiveDccAddress = "198.51.100.1";
			PassiveDcc.Load(PassiveDcc.SavedIn(State.Settings), aName => aName == PassiveDcc.PortsVariable ? "51000" : (aName == PassiveDcc.AddressVariable ? "not an address" : null));

			var config = Config();
			Assert.AreEqual("51000", (string)config["passiveDccPorts"]);
			// the wrong variable is ignored: xg.config's address, and the field stays editable
			Assert.AreEqual("198.51.100.1", (string)config["passiveDccAddress"]);
			CollectionAssert.AreEqual(new[] { "passiveDccPorts" }, config["fromEnvironment"].Select(t => (string)t).ToArray());

			var refused = Put(new JObject { { "passiveDccPorts", "52000" } });
			Assert.AreEqual(HttpStatus.BadRequest, refused.StatusCode);
			StringAssert.Contains(PassiveDcc.PortsVariable, (string)Body(refused)["message"]);
			Assert.AreEqual(HttpStatus.OK, Put(new JObject { { "passiveDccPorts", "51000" }, { "passiveDccAddress", "198.51.100.2" } }).StatusCode);
			Assert.AreEqual("50000", State.Settings.PassiveDccPorts, "the variable's value is not written into xg.config");
			Assert.AreEqual(IPAddress.Parse("198.51.100.2"), PassiveDcc.PublicAddress);
		}

		[Test]
		public void TheStartSaysWhichFoldersXgConfigSets()
		{
			Assert.AreEqual("no category folders: downloads go into the Download Folder", CategoryFolders.None.Describe());
			var folders = new CategoryFolders(false, new[]
			{
				new CategoryFolder { Category = "tv", Folder = "tv" },
				new CategoryFolder { Category = "movies", Folder = "Movies/XDCC" }
			});
			Assert.AreEqual("downloads of tv into /tv, movies into /Movies/XDCC", folders.Describe());
			Assert.AreEqual("downloads of tv into /tv, every other category into a folder named after it",
				new CategoryFolders(true, new[] { new CategoryFolder { Category = "tv", Folder = "tv" } }).Describe());
			Assert.AreEqual("downloads of every category go into a folder named after it", new CategoryFolders(true, new CategoryFolder[0]).Describe());
		}
	}
}
