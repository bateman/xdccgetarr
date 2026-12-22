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
using System.Collections.Generic;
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
			// the version is only in INFO
			StringAssert.IsMatch(@"^xg_\d{4}\.\d\d\.\d\d_\d{4}\.zip$", file.Name);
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
		public void TwoBackupsInTheSameMinute()
		{
			var names = Enumerable.Range(0, 3).Select(_ => _backups.Create(BackupType.Manual).Name).ToList();
			Assert.IsTrue(names.All(n => Backups.FileName.IsMatch(n)), string.Join(", ", names));
			Assert.AreEqual(3, _backups.List().Count);
			// as a finished download: _(1), _(2), … of the first; a new minute in between starts again
			string stem = names[0].Substring(0, names[0].Length - ".zip".Length);
			var expected = new[] { stem + ".zip", stem + "_(1).zip", stem + "_(2).zip" };
			if (names.All(n => n.StartsWith(stem, StringComparison.Ordinal)))
			{
				CollectionAssert.AreEqual(expected, names);
			}
			else
			{
				Assert.AreEqual(3, names.Distinct().Count(), string.Join(", ", names));
			}
		}

		[Test]
		public void TheNamesOfOlderXgsAreStillBackups()
		{
			string made = _backups.Create(BackupType.Manual).Path;
			foreach (BackupType type in new[] { BackupType.Manual, BackupType.Scheduled })
			{
				foreach (string name in new[] { "xg_backup_v4.0.0.0_2026.12.01_07.25.30.zip", "xg_backup_v3.5.1.0_2026.12.01_07.25.30_2.zip" })
				{
					string path = Path.Combine(_backups.FolderOf(type), name);
					Directory.CreateDirectory(Path.GetDirectoryName(path));
					File.Copy(made, path, true);
					File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-30));
					var found = _backups.Find(type, name);
					Assert.IsNotNull(found, name);
					Assert.AreEqual(type, found.Type);
					Assert.IsTrue(_backups.List().Any(f => f.Type == type && f.Name == name), name);
					_backups.PrepareRestore(found.Path);
					Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.RestoreSuffix), name);
				}
			}
			// the retention goes by the file's time, whatever its name: the scheduled ones go
			Assert.AreEqual(2, _backups.CleanupOld(28, DateTime.UtcNow));
			Assert.IsFalse(_backups.List().Any(f => f.Type == BackupType.Scheduled));
			Assert.AreEqual(3, _backups.List().Count(f => f.Type == BackupType.Manual));
		}

		[Test]
		public void NoOtherFileIsABackup()
		{
			string folder = _backups.FolderOf(BackupType.Scheduled);
			Directory.CreateDirectory(folder);
			var others = new[]
			{
				"xg_2026.12.21_1206_(x).zip", "xg_2026.12.21_1206_1.zip", "xg_2026.12.21_1206().zip", "xg_2026.12.21_120.zip",
				"xg_2026.12.21_12.06.zip", "xg_2026.12.21_1206.zip.tmp", ".xg_2026.12.21_1206.zip.sqlite", "xg_2026.12.21_1206 (1).zip",
				"xg_backup_.zip", "xg_backup_2026.12.01_07.25.30.zip", "xg_backup_v4.0.0.0_2026.12.01_07.25.30_(1).zip",
				"xg_backup_v4.0.0.0_2026.12.01_072530.zip", "sonarr_backup_v4.0.0.0_2026.12.01_07.25.30.zip", "notes.zip"
			};
			foreach (string name in others)
			{
				File.WriteAllText(Path.Combine(folder, name), "no backup");
				Assert.IsFalse(Backups.FileName.IsMatch(name), name);
				Assert.IsNull(_backups.Find(BackupType.Scheduled, name), name);
			}
			Assert.IsFalse(Backups.FileName.IsMatch("xg_2026.12.21_1206.zip\n"));
			Assert.IsEmpty(_backups.List());
			// nor is any of them aged out
			foreach (string name in others)
			{
				File.SetLastWriteTimeUtc(Path.Combine(folder, name), DateTime.UtcNow.AddDays(-30));
			}
			Assert.AreEqual(0, _backups.CleanupOld(28, DateTime.UtcNow));
			Assert.AreEqual(others.Length, Directory.GetFiles(folder).Length);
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
			// none yet: at the first check, so an XG restarted every day still gets one
			Assert.IsTrue(BackupJob.Run(_backups, DateTime.UtcNow, 7, 28));
			var first = _backups.List().Single();
			Assert.AreEqual(BackupType.Scheduled, first.Type);
			// then an interval after the newest scheduled one, however often XG starts
			Assert.IsFalse(BackupJob.Run(_backups, DateTime.UtcNow.AddDays(6), 7, 28));
			// the manual ones do not count
			_backups.Create(BackupType.Manual);
			Assert.IsFalse(BackupJob.Run(_backups, DateTime.UtcNow.AddDays(6), 7, 28));
			Assert.IsTrue(_backups.IsDue(DateTime.UtcNow.AddDays(7).AddMinutes(1), TimeSpan.FromDays(7)));

			// an old scheduled one and an old manual one: only the scheduled one goes
			File.SetLastWriteTimeUtc(first.Path, DateTime.UtcNow.AddDays(-30));
			var manual = _backups.List().Single(f => f.Type == BackupType.Manual);
			File.SetLastWriteTimeUtc(manual.Path, DateTime.UtcNow.AddDays(-30));
			Assert.AreEqual(1, _backups.CleanupOld(28, DateTime.UtcNow));
			Assert.IsFalse(File.Exists(first.Path));
			Assert.IsTrue(File.Exists(manual.Path));
		}

		[Test]
		public void TheBackupTaskOfSystemTasks()
		{
			// none yet: due at the next check
			Assert.IsNull(BackupJob.DueUtc(_backups, 7));
			Assert.IsNull(BackupJob.DueUtc(null, 7));

			// on schedule a run that made none is no execution of the task
			var job = new BackupJob { Backups = _backups };
			Assert.IsTrue(BackupJob.Run(_backups, DateTime.UtcNow, 7, 28));
			var scheduled = _backups.List().Single();
			job.Execute();
			Assert.IsFalse(job.Executed);
			Assert.AreEqual(scheduled.Time + TimeSpan.FromDays(7), BackupJob.DueUtc(_backups, 7));
			// as the setting is clamped
			Assert.AreEqual(scheduled.Time + TimeSpan.FromDays(7), BackupJob.DueUtc(_backups, 30));
			Assert.AreEqual(TimeSpan.FromDays(1), BackupJob.Interval(0));

			// a run from System → Tasks makes a manual backup, as Sonarr's, and the schedule stays
			job.ExecuteOnDemand();
			Assert.IsTrue(job.Executed);
			Assert.AreEqual(1, _backups.List().Count(f => f.Type == BackupType.Manual));
			Assert.AreEqual(scheduled.Time + TimeSpan.FromDays(7), BackupJob.DueUtc(_backups, 7));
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

			// a store with a trigger or a view XG does not make
			foreach (var sql in new[] { "CREATE TRIGGER t AFTER INSERT ON meta BEGIN DELETE FROM server; END", "CREATE VIEW v AS SELECT * FROM meta" })
			{
				string copy = _dir + "foreign-" + Guid.NewGuid().ToString("N") + ".sqlite";
				_store.BackupTo(copy);
				using (var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + copy + ";Pooling=False"))
				{
					connection.Open();
					using (var command = connection.CreateCommand())
					{
						command.CommandText = sql;
						command.ExecuteNonQuery();
					}
				}
				AssertRefused(Zip(("xgobjects.sqlite", File.ReadAllBytes(copy))), "it holds what XG does not make: " + (sql.Contains("TRIGGER") ? "trigger t" : "view v"));
			}
		}

		[Test]
		public void ARestoreReplacesTheOneBeforeAndIsNeverHalf()
		{
			var config = Encoding.UTF8.GetBytes(Config);
			// an earlier restore with a store; the next one has only the settings: the store of the first goes
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.RestoreSuffix));
			_backups.PrepareRestore(Zip(("xg.config", config)));
			CollectionAssert.AreEqual(new[] { "xg.config.restore" }, Directory.GetFiles(_dir, "*.restore").Select(Path.GetFileName));

			// a file in the way of one: nothing of that zip is left
			Directory.CreateDirectory(_dir + Backups.JobsFile + Backups.RestoreSuffix);
			Assert.Throws<BackupException>(() => _backups.PrepareRestore(Zip(("xg.config", config), ("arr-jobs.json", Encoding.ASCII.GetBytes("[]")))));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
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
			var done = Backups.ApplyPendingRestore(_dir).Lines;
			Assert.AreEqual(3, done.Count, string.Join("\n", done));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
			StringAssert.Contains("<value>xg</value>", File.ReadAllText(_dir + Backups.ConfigFile));
			StringAssert.Contains("<value>changed</value>", File.ReadAllText(_dir + Backups.ConfigFile + Backups.PreRestoreSuffix));
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix));
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			CollectionAssert.AreEqual(new[] { "from the backup" }, _store.ApiKeys.All.Select(k => k.Name).ToArray());

			// nothing pending: nothing happens
			Assert.IsEmpty(Backups.ApplyPendingRestore(_dir).Lines);
		}

		[Test]
		public void ARestoreThatFailsAtStartLeavesEverythingAsItWas()
		{
			_store.ApiKeys.Add(new ApiKey { Name = "from the backup", Enabled = true });
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.ApiKeys.Add(new ApiKey { Name = "after the backup", Enabled = true });
			_store.Dispose();
			// a WAL the old store left, and a .pre-restore of an earlier restore
			File.WriteAllText(_dir + Backups.DatabaseFile + "-wal", "old wal");
			File.WriteAllText(_dir + Backups.ConfigFile + Backups.PreRestoreSuffix, "earlier");
			var before = Directory.GetFiles(_dir).Select(Path.GetFileName).OrderBy(n => n).ToArray();
			var contents = before.ToDictionary(n => n, n => File.ReadAllBytes(_dir + n));

			// the move of xg.config.restore into place fails
			var result = Backups.ApplyPendingRestore(_dir, (aFrom, aTo) =>
			{
				if (aFrom.EndsWith(Backups.ConfigFile + Backups.RestoreSuffix))
				{
					throw new IOException("disk full");
				}
				File.Move(aFrom, aTo);
			});
			Assert.IsFalse(result.Fatal);
			var done = result.Lines;

			StringAssert.Contains("can not restore the backup", done[0]);
			StringAssert.Contains("disk full", done[0]);
			Assert.AreEqual(1, done.Count, string.Join("\n", done));
			CollectionAssert.AreEqual(before, Directory.GetFiles(_dir).Select(Path.GetFileName).OrderBy(n => n).ToArray());
			foreach (var file in contents)
			{
				CollectionAssert.AreEqual(file.Value, File.ReadAllBytes(_dir + file.Key), file.Key);
			}

			// the next start tries again, and keeps only this restore's files
			done = Backups.ApplyPendingRestore(_dir).Lines;
			Assert.AreEqual(3, done.Count, string.Join("\n", done));
			Assert.AreEqual("old wal", File.ReadAllText(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix + "-wal"));
			Assert.IsFalse(File.Exists(_dir + Backups.DatabaseFile + "-wal"));
			StringAssert.Contains("<value>xg</value>", File.ReadAllText(_dir + Backups.ConfigFile + Backups.PreRestoreSuffix));
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			CollectionAssert.AreEqual(new[] { "from the backup" }, _store.ApiKeys.All.Select(k => k.Name).ToArray());
		}
	
		[Test]
		public void AFileThatCanNotGoBackStopsXg()
		{
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.Dispose();
			bool undoing = false;
			var result = Backups.ApplyPendingRestore(_dir, (aFrom, aTo) =>
			{
				// xg.config can not be put in place, and the store, set aside, can not go back
				if (aFrom.EndsWith(Backups.ConfigFile + Backups.RestoreSuffix))
				{
					undoing = true;
					throw new IOException("disk full");
				}
				if (undoing && aFrom.EndsWith(Backups.DatabaseFile + ".restoring"))
				{
					throw new IOException("read-only");
				}
				File.Move(aFrom, aTo);
			});
			Assert.IsTrue(result.Fatal, string.Join("\n", result.Lines));
			StringAssert.Contains("can not move back", result.Lines.Last());
			StringAssert.Contains("read-only", result.Lines.Last());
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + ".restoring"));

			// the next start puts it back, as the real one is missing, and then restores
			result = Backups.ApplyPendingRestore(_dir);
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			StringAssert.StartsWith("put back xgobjects.sqlite", result.Lines[0]);
			Assert.IsFalse(File.Exists(_dir + Backups.DatabaseFile + ".restoring"));
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
		}

		[Test]
		public void LeftoversOfAnEarlierApplyDoNotBlockTheNext()
		{
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.Dispose();
			// beside the real file: the one an earlier restore replaced, its *.pre-restore step failed
			File.WriteAllText(_dir + Backups.ConfigFile + ".restoring", "replaced earlier");
			File.WriteAllText(_dir + Backups.ConfigFile + Backups.PreRestoreSuffix, "older");
			// without the real file: XG stopped in the middle
			File.WriteAllText(_dir + Backups.JobsFile + ".restoring", "[1]");
			File.Delete(_dir + Backups.JobsFile);

			var result = Backups.ApplyPendingRestore(_dir);
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			CollectionAssert.Contains(result.Lines, "kept xg.config.restoring of an earlier restore as xg.config.pre-restore");
			CollectionAssert.Contains(result.Lines, "put back arr-jobs.json, which a restore had set aside");
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restoring"));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
			// the restore ran after them: what it replaced is the *.pre-restore now
			Assert.AreEqual("[1]", File.ReadAllText(_dir + Backups.JobsFile + Backups.PreRestoreSuffix));
			StringAssert.Contains("<value>xg</value>", File.ReadAllText(_dir + Backups.ConfigFile));
		}
	
		[Test]
		public void SettingsThatCanNotGoBackStayAsTheyWere()
		{
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.Dispose();
			string config = File.ReadAllText(_dir + Backups.ConfigFile);
			bool undoing = false;
			var result = Backups.ApplyPendingRestore(_dir, (aFrom, aTo) =>
			{
				if (aFrom.EndsWith(Backups.JobsFile + Backups.RestoreSuffix))
				{
					undoing = true;
					throw new IOException("disk full");
				}
				if (undoing && aFrom.EndsWith(Backups.ConfigFile + ".restoring"))
				{
					throw new IOException("read-only");
				}
				File.Move(aFrom, aTo);
			});

			// XG stops here, before it reads or writes xg.config (Program): no default one takes its place
			Assert.IsTrue(result.Fatal, string.Join("\n", result.Lines));
			Assert.IsFalse(File.Exists(_dir + Backups.ConfigFile));
			Assert.AreEqual(config, File.ReadAllText(_dir + Backups.ConfigFile + ".restoring"));

			result = Backups.ApplyPendingRestore(_dir);
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			// the undo stopped at xg.config: the store, set aside before it, goes back too
			Assert.IsTrue(result.Lines.Any(l => l.StartsWith("put back xg.config,")), string.Join("\n", result.Lines));
			Assert.IsTrue(result.Lines.Any(l => l.StartsWith("put back xgobjects.sqlite,")), string.Join("\n", result.Lines));
			Assert.AreEqual(config, File.ReadAllText(_dir + Backups.ConfigFile + Backups.PreRestoreSuffix));
			Assert.IsTrue(File.Exists(_dir + Backups.ConfigFile));
		}

		[Test]
		public void AnOldWalNeverGoesBesideTheRestoredStore()
		{
			_store.ApiKeys.Add(new ApiKey { Name = "from the backup", Enabled = true });
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.ApiKeys.Add(new ApiKey { Name = "after the backup", Enabled = true });
			_store.Dispose();
			File.WriteAllText(_dir + Backups.DatabaseFile + "-wal", "the old store's WAL");

			// the restore is in place, but the old WAL can not be kept as *.pre-restore: it stays set aside
			var result = Backups.ApplyPendingRestore(_dir, (aFrom, aTo) =>
			{
				if (aFrom.EndsWith("-wal.restoring"))
				{
					throw new IOException("busy");
				}
				File.Move(aFrom, aTo);
			});
			Assert.IsFalse(result.Fatal);
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + "-wal.restoring"));
			Assert.IsFalse(File.Exists(_dir + Backups.DatabaseFile + "-wal"));

			// the next start keeps it, it does not put it back beside the restored store
			result = Backups.ApplyPendingRestore(_dir);
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			CollectionAssert.AreEqual(new[] { "kept xgobjects.sqlite-wal.restoring of an earlier restore as xgobjects.sqlite.pre-restore-wal" }, result.Lines);
			Assert.IsFalse(File.Exists(_dir + Backups.DatabaseFile + "-wal"));
			Assert.AreEqual("the old store's WAL", File.ReadAllText(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix + "-wal"));
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			CollectionAssert.AreEqual(new[] { "from the backup" }, _store.ApiKeys.All.Select(k => k.Name).ToArray());
		}

		[Test]
		public void AStorePutBackTakesItsWalWithIt()
		{
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.Dispose();
			// XG stopped after it set the store and its WAL aside, before the restore went in
			File.Move(_dir + Backups.DatabaseFile, _dir + Backups.DatabaseFile + ".restoring");
			File.WriteAllText(_dir + Backups.DatabaseFile + "-wal.restoring", "its WAL");

			var result = Backups.ApplyPendingRestore(_dir);
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			StringAssert.StartsWith("put back xgobjects.sqlite,", result.Lines[0]);
			StringAssert.StartsWith("put back xgobjects.sqlite-wal,", result.Lines[1]);
			// then the restore set both aside again, as the ones it replaced
			Assert.AreEqual("its WAL", File.ReadAllText(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix + "-wal"));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restoring"));
		}
	
		[Test]
		public void AnUndoThatFailsStopsAndLeavesTheRestToTheNextStart()
		{
			_store.ApiKeys.Add(new ApiKey { Name = "from the backup", Enabled = true });
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.ApiKeys.Add(new ApiKey { Name = "after the backup", Enabled = true });
			_store.Dispose();
			File.WriteAllText(_dir + Backups.DatabaseFile + "-wal", "the old store's WAL");

			// xg.config can not go in, and then the restored store can not go back to *.restore:
			// the undo must stop there, not put the old WAL back beside the restored store
			bool undoing = false;
			var moves = new List<string>();
			var result = Backups.ApplyPendingRestore(_dir, (aFrom, aTo) =>
			{
				if (aFrom.EndsWith(Backups.ConfigFile + Backups.RestoreSuffix))
				{
					undoing = true;
					throw new IOException("disk full");
				}
				if (undoing)
				{
					moves.Add(Path.GetFileName(aFrom));
					if (aTo.EndsWith(Backups.DatabaseFile + Backups.RestoreSuffix))
					{
						throw new IOException("read-only");
					}
				}
				File.Move(aFrom, aTo);
			});

			Assert.IsTrue(result.Fatal, string.Join("\n", result.Lines));
			CollectionAssert.AreEqual(new[] { "xgobjects.sqlite" }, moves, "the undo stops at its first failure");
			Assert.IsFalse(File.Exists(_dir + Backups.DatabaseFile + "-wal"));
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + "-wal.restoring"));

			// the next start: the restored store stays, the old one and its WAL are kept together
			result = Backups.ApplyPendingRestore(_dir);
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			Assert.IsFalse(File.Exists(_dir + Backups.DatabaseFile + "-wal"));
			Assert.AreEqual("the old store's WAL", File.ReadAllText(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix + "-wal"));
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.PreRestoreSuffix));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restoring"));
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			CollectionAssert.AreEqual(new[] { "from the backup" }, _store.ApiKeys.All.Select(k => k.Name).ToArray());
		}

		[Test]
		public void AtStartTheSettingsComeAfterTheRestoreAndNeverAfterAFatalOne()
		{
			_backups.PrepareRestore(_backups.Create(BackupType.Manual).Path);
			_store.Dispose();
			string config = File.ReadAllText(_dir + Backups.ConfigFile);
			File.WriteAllText(_dir + Backups.ConfigFile, "<configuration>changed since the backup</configuration>");
			bool undoing = false;
			Action<string, string> failing = (aFrom, aTo) =>
			{
				if (aFrom.EndsWith(Backups.JobsFile + Backups.RestoreSuffix))
				{
					undoing = true;
					throw new IOException("disk full");
				}
				if (undoing && aFrom.EndsWith(Backups.ConfigFile + ".restoring"))
				{
					throw new IOException("read-only");
				}
				File.Move(aFrom, aTo);
			};
			RestoreResult stopped = null;
			int settings = 0;

			// Fatal: XG stops, the settings are neither read nor written
			var result = Backups.RestoreAtStart(_dir, true, aFatal => stopped = aFatal, () => settings++, failing);
			Assert.IsTrue(result.Fatal);
			Assert.AreSame(result, stopped);
			Assert.AreEqual(0, settings);
			Assert.IsFalse(File.Exists(_dir + Backups.ConfigFile));

			// the next start: the restore first, then the settings, which find the restored xg.config
			stopped = null;
			string seen = null;
			result = Backups.RestoreAtStart(_dir, true, aFatal => stopped = aFatal, () => seen = File.ReadAllText(_dir + Backups.ConfigFile));
			Assert.IsFalse(result.Fatal, string.Join("\n", result.Lines));
			Assert.IsNull(stopped);
			Assert.AreEqual(config, seen);

			// without the lock no restore is applied, the settings come all the same
			File.WriteAllText(_dir + Backups.ConfigFile + Backups.RestoreSuffix, "pending");
			settings = 0;
			result = Backups.RestoreAtStart(_dir, false, aFatal => stopped = aFatal, () => settings++);
			Assert.AreEqual(1, settings);
			Assert.IsEmpty(result.Lines);
			Assert.IsTrue(File.Exists(_dir + Backups.ConfigFile + Backups.RestoreSuffix));
		}
	}
}
