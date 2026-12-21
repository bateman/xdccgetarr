//
//  BackupsTest.cs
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
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Business.Job;
using XG.DB;
using XG.Model.Domain;
using File = System.IO.File;

namespace XG.Test.Business.Helper
{
	/// <summary>
	/// System → Backup on a real store in a folder of its own: the zip, the list, the scheduled
	/// backups and their retention, and a restore of a zip that is no XG backup.
	/// </summary>
	[TestFixture]
	public class BackupsTest
	{
		const string Config = "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><userSettings><XG.Config.Properties.Settings><setting name=\"IrcNick\"><value>xg</value></setting></XG.Config.Properties.Settings></userSettings></configuration>";

		string _dir;
		SqliteStore _store;
		Backups _backups;
		int _saved;

		[SetUp]
		public void SetUp()
		{
			_dir = Path.Combine(Path.GetTempPath(), "xg-backup-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(_dir);
			File.WriteAllText(_dir + Backups.ConfigFile, Config);
			File.WriteAllText(_dir + Backups.JobsFile, "[]");
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			_saved = 0;
			_backups = new Backups(_dir, () => "Backups", "4.0.0.0", _store, () => _saved++);
		}

		[TearDown]
		public void TearDown()
		{
			_store.Dispose();
			try
			{
				Directory.Delete(_dir, true);
			}
			catch (IOException) {}
		}

		[Test]
		public void TheZipHoldsTheStoreTheSettingsAndTheJobs()
		{
			// pending in the store, not yet written: the backup has it
			_store.ApiKeys.Add(new ApiKey { Name = "sonarr", Enabled = true });

			var file = _backups.Create(BackupType.Manual);

			Assert.AreEqual(1, _saved, "xg.config is written first");
			StringAssert.IsMatch(@"^xg_backup_v4\.0\.0\.0_\d{4}\.\d\d\.\d\d_\d\d\.\d\d\.\d\d\.zip$", file.Name);
			Assert.AreEqual(Path.Combine(_dir, "Backups", "manual", file.Name), file.Path);
			using (var zip = ZipFile.OpenRead(file.Path))
			{
				CollectionAssert.AreEquivalent(new[] { "xgobjects.sqlite", "xg.config", "arr-jobs.json", "INFO" }, zip.Entries.Select(e => e.FullName));
				string db = _dir + "copy.sqlite";
				zip.GetEntry("xgobjects.sqlite").ExtractToFile(db);
				Assert.IsNull(SqliteStore.Check(db));
				using (var copy = new SqliteStore(db, "4.0.0.0", TimeSpan.FromHours(1)))
				{
					Assert.AreEqual("sonarr", copy.ApiKeys.All.Single().Name);
				}
				using (var reader = new StreamReader(zip.GetEntry("INFO").Open()))
				{
					StringAssert.StartsWith("v4.0.0.0\n", reader.ReadToEnd());
				}
			}
			// nothing else is left in the folder
			CollectionAssert.AreEqual(new[] { file.Name }, Directory.GetFiles(_backups.FolderOf(BackupType.Manual)).Select(Path.GetFileName));
			Assert.AreEqual(file.Name, _backups.List().Single().Name);
			Assert.IsNotNull(_backups.Find(BackupType.Manual, file.Name));
			Assert.IsNull(_backups.Find(BackupType.Manual, "../" + file.Name));
			Assert.IsNull(_backups.Find(BackupType.Scheduled, file.Name));
		}

		[Test]
		public void AnAbsoluteFolderIsTakenAsItIs()
		{
			string other = _dir + "elsewhere";
			var backups = new Backups(_dir, () => other, "4.0.0.0", _store, () => {});
			Assert.AreEqual(Path.Combine(other, "scheduled"), backups.FolderOf(BackupType.Scheduled));
		}

		[Test]
		public void ScheduledBackupsComeEveryIntervalAndGoAfterTheRetention()
		{
			var start = DateTime.UtcNow;
			// none yet: an interval after the start, not at every start
			Assert.IsFalse(BackupJob.Run(_backups, start.AddDays(6), start, 7, 28));
			Assert.IsTrue(BackupJob.Run(_backups, start.AddDays(7), start, 7, 28));
			var first = _backups.List().Single();
			Assert.AreEqual(BackupType.Scheduled, first.Type);
			// the newest scheduled one counts, the manual ones not
			_backups.Create(BackupType.Manual);
			Assert.IsFalse(BackupJob.Run(_backups, DateTime.UtcNow.AddDays(6), start, 7, 28));

			// an old scheduled one and an old manual one: only the scheduled one goes
			File.SetLastWriteTimeUtc(first.Path, DateTime.UtcNow.AddDays(-30));
			var manual = _backups.List().Single(f => f.Type == BackupType.Manual);
			File.SetLastWriteTimeUtc(manual.Path, DateTime.UtcNow.AddDays(-30));
			Assert.AreEqual(1, _backups.CleanupOld(28, DateTime.UtcNow));
			Assert.IsFalse(File.Exists(first.Path));
			Assert.IsTrue(File.Exists(manual.Path));
		}

		string Zip(params (string Name, byte[] Content)[] aEntries)
		{
			string path = _dir + "upload-" + Guid.NewGuid().ToString("N") + ".zip";
			using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
			{
				foreach (var entry in aEntries)
				{
					using (var stream = zip.CreateEntry(entry.Name).Open())
					{
						stream.Write(entry.Content, 0, entry.Content.Length);
					}
				}
			}
			return path;
		}

		void AssertRefused(string aZip, string aMessage)
		{
			var ex = Assert.Throws<BackupException>(() => _backups.PrepareRestore(aZip));
			StringAssert.Contains(aMessage, ex.Message);
			// nothing is left for the next start, nothing behind in the folder
			Assert.IsEmpty(Directory.GetFiles(_dir, "*" + Backups.RestoreSuffix));
			Assert.IsEmpty(Directory.Exists(_backups.Folder) ? Directory.GetDirectories(_backups.Folder, ".restore-*") : new string[0]);
		}

		[Test]
		public void ARestoreTakesOnlyAnXgBackup()
		{
			var config = Encoding.UTF8.GetBytes(Config);
			// zip-slip: a path is never followed
			AssertRefused(Zip(("../xg.config", config)), "It is no XG backup: it holds ../xg.config");
			AssertRefused(Zip(("sub/xg.config", config)), "it holds sub/xg.config");
			AssertRefused(Zip(("sonarr.db", new byte[10])), "it holds sonarr.db");
			AssertRefused(Zip(("INFO", Encoding.ASCII.GetBytes("v1"))), "neither xgobjects.sqlite nor xg.config");
			AssertRefused(Zip(("xg.config", Encoding.UTF8.GetBytes("<configuration/>"))), "xg.config: it is no settings file of XG");
			AssertRefused(Zip(("xg.config", Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><configuration>&e;</configuration>"))), "xg.config: it is no XML");
			AssertRefused(Zip(("xgobjects.sqlite", Encoding.ASCII.GetBytes("not a database at all"))), "xgobjects.sqlite: it is no SQLite database");
			AssertRefused(Zip(("xg.config", config), ("arr-jobs.json", Encoding.ASCII.GetBytes("[{"))), "arr-jobs.json: it is no JSON");
			AssertRefused(Zip(("INFO", new byte[5000]), ("xg.config", config)), "INFO is too large");
			File.WriteAllText(_dir + "not.zip", "plain text");
			AssertRefused(_dir + "not.zip", "It is no zip file");

			// a SQLite file that is not a store
			string other = _dir + "other.sqlite";
			using (var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + other + ";Pooling=False"))
			{
				connection.Open();
				using (var command = connection.CreateCommand())
				{
					command.CommandText = "CREATE TABLE x (y INTEGER)";
					command.ExecuteNonQuery();
				}
			}
			AssertRefused(Zip(("xgobjects.sqlite", File.ReadAllBytes(other))), "it is no XG store: no table meta");
		}

		[Test]
		public void ARestoreIsPutInPlaceAtTheNextStart()
		{
			_store.ApiKeys.Add(new ApiKey { Name = "from the backup", Enabled = true });
			var backup = _backups.Create(BackupType.Manual);
			_store.ApiKeys.Add(new ApiKey { Name = "after the backup", Enabled = true });

			_backups.PrepareRestore(backup.Path);
			CollectionAssert.AreEquivalent(new[] { "xgobjects.sqlite.restore", "xg.config.restore", "arr-jobs.json.restore" },
				Directory.GetFiles(_dir, "*.restore").Select(Path.GetFileName));

			// XG stops, and starts again
			_store.Dispose();
			File.WriteAllText(_dir + Backups.ConfigFile, Config.Replace("<value>xg</value>", "<value>changed</value>"));
			var done = Backups.ApplyPendingRestore(_dir);
			Assert.AreEqual(3, done.Count, string.Join("\n", done));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
			StringAssert.Contains("<value>xg</value>", File.ReadAllText(_dir + Backups.ConfigFile));
			StringAssert.Contains("<value>changed</value>", File.ReadAllText(_dir + Backups.ConfigFile + Backups.PreRestoreSuffix));
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix));
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			CollectionAssert.AreEqual(new[] { "from the backup" }, _store.ApiKeys.All.Select(k => k.Name).ToArray());

			// nothing pending: nothing happens
			Assert.IsEmpty(Backups.ApplyPendingRestore(_dir));
		}
	}
}
