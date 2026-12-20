//
//  Db4oImport.cs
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
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Db4objects.Db4o.Activation;
using Microsoft.Data.Sqlite;
using XG.Model.Domain;

namespace XG.DB
{
	/// <summary>
	/// Copies xgobjects.db4o, XG 3.3's store, into a new SQLite store (Storage decides when). The db4o
	/// file is never changed: db4o opens a copy of it, as a writable file, so that it finishes a commit
	/// 3.3 was killed in (db4o skips that in a file opened read-only). Everything is written into a
	/// temporary file in one transaction, checked (integrity, foreign keys, a row for every object db4o
	/// returned, the roots' GUIDs) and only then renamed: an import that fails, or is cut short by a
	/// crash, leaves no xgobjects.sqlite behind, so the next start does it again.
	/// </summary>
	public static class Db4oImport
	{
		public const string TempSuffix = ".importing";

		// the copy of xgobjects.db4o db4o opens, next to the temporary file
		const string CopySuffix = ".db4o";

		/// <summary>
		/// What an import found and did.
		/// </summary>
		public sealed class Result
		{
			/// <summary>Objects per table (server, channel, bot, packet, file, search, api_key), each GUID once.</summary>
			public readonly Dictionary<string, int> Counts = Tables.ToDictionary(table => table.Key, table => 0);

			/// <summary>Objects listed a second time, in the same list or in another one: they get one row.</summary>
			public int Duplicates;

			/// <summary>Empty entries in a list: skipped.</summary>
			public int Empty;

			/// <summary>Children whose parent field names another object than the one listing them: they stay where they are listed.</summary>
			public int ParentMismatches;

			public TimeSpan Read;
			public TimeSpan Written;
			public TimeSpan Checked;

			/// <summary>Where the store that was replaced went (XG_DB_IMPORT=force), or null.</summary>
			public string Backup;

			public long Db4oSize;
			public DateTime Db4oTimeUtc;

			public override string ToString()
			{
				return string.Join(", ", Counts.Select(count => count.Value + " " + count.Key));
			}
		}

		// the tables and the type each holds, and what is listed below each type
		static readonly KeyValuePair<string, Type>[] Tables =
		{
			new KeyValuePair<string, Type>("server", typeof(Server)),
			new KeyValuePair<string, Type>("channel", typeof(Channel)),
			new KeyValuePair<string, Type>("bot", typeof(Bot)),
			new KeyValuePair<string, Type>("packet", typeof(Packet)),
			new KeyValuePair<string, Type>("file", typeof(File)),
			new KeyValuePair<string, Type>("search", typeof(Search)),
			new KeyValuePair<string, Type>("api_key", typeof(ApiKey))
		};

		static readonly Dictionary<Type, Type> ChildType = new Dictionary<Type, Type>
		{
			{ typeof(Servers), typeof(Server) },
			{ typeof(Server), typeof(Channel) },
			{ typeof(Channel), typeof(Bot) },
			{ typeof(Bot), typeof(Packet) },
			{ typeof(Files), typeof(File) },
			{ typeof(Searches), typeof(Search) },
			{ typeof(ApiKeys), typeof(ApiKey) }
		};

		/// <summary>
		/// For the tests: called with "written" and "checked", the two steps after which an import can
		/// still fail; an exception it throws fails the import there.
		/// </summary>
		internal static Action<string> OnStep;

		/// <summary>
		/// Imports aDb4o into aSqlite. An existing aSqlite is renamed to aSqlite.yyyyMMddTHHmmssZ first,
		/// with its log. On a failure nothing is left but what was there before, and the exception says
		/// what went wrong.
		/// </summary>
		public static Result Import(string aDb4o, string aSqlite, string aXgVersion)
		{
			var result = WriteChecked(aDb4o, aSqlite + TempSuffix, aXgVersion);
			try
			{
				if (System.IO.File.Exists(aSqlite))
				{
					result.Backup = aSqlite + "." + DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
					System.IO.File.Move(aSqlite, result.Backup);
					// its last batches may still be in the log; SQLite finds a log by the file's name
					if (System.IO.File.Exists(aSqlite + "-wal"))
					{
						System.IO.File.Move(aSqlite + "-wal", result.Backup + "-wal");
					}
				}
				// a log without its file (somebody deleted xgobjects.sqlite) must not be applied to the new one
				DeleteFile(aSqlite + "-wal");
				DeleteFile(aSqlite + "-shm");
				System.IO.File.Move(aSqlite + TempSuffix, aSqlite);
			}
			catch
			{
				if (result.Backup != null && !System.IO.File.Exists(aSqlite) && System.IO.File.Exists(result.Backup))
				{
					System.IO.File.Move(result.Backup, aSqlite);
					if (System.IO.File.Exists(result.Backup + "-wal"))
					{
						System.IO.File.Move(result.Backup + "-wal", aSqlite + "-wal");
					}
				}
				TryDeleteTemp(aSqlite + TempSuffix);
				throw;
			}
			return result;
		}

		/// <summary>
		/// Does all of the import but the rename: into aSqlite.importing, which is deleted afterwards.
		/// </summary>
		public static Result DryRun(string aDb4o, string aSqlite, string aXgVersion)
		{
			var result = WriteChecked(aDb4o, aSqlite + TempSuffix, aXgVersion);
			DeleteTemp(aSqlite + TempSuffix);
			return result;
		}

		static Result WriteChecked(string aDb4o, string aTemp, string aXgVersion)
		{
			var result = new Result();
			var info = new System.IO.FileInfo(aDb4o);
			result.Db4oSize = info.Length;
			result.Db4oTimeUtc = info.LastWriteTimeUtc;

			// what an import cut short by a crash left
			DeleteTemp(aTemp);
			try
			{
				var watch = Stopwatch.StartNew();
				var guids = Tables.ToDictionary(table => table.Value, table => new HashSet<Guid>());
				Guid[] roots;
				// db4o completes an interrupted commit only in a file it may write: it gets a copy
				string copy = aTemp + CopySuffix;
				System.IO.File.Copy(aDb4o, copy, true);
				var dao = new Dao(copy, false);
				try
				{
					dao.Open();
					var trees = new AObjects[] { dao.Servers, dao.Files, dao.Searches, dao.ApiKeys };
					foreach (var root in trees)
					{
						Activate(root, guids, result);
					}
					roots = trees.Select(root => root.Guid).ToArray();
					result.Read = watch.Elapsed;

					watch.Restart();
					using (var store = new SqliteStore(aTemp, aXgVersion, TimeSpan.FromDays(1)))
					{
						store.WriteTree(dao.Servers, dao.Files, dao.Searches, dao.ApiKeys);
					}
				}
				finally
				{
					dao.Stop();
					DeleteFile(copy);
				}
				foreach (var table in Tables)
				{
					result.Counts[table.Key] = guids[table.Value].Count;
				}
				result.Written = watch.Elapsed;
				Step("written");

				watch.Restart();
				Check(aTemp, roots, result, aXgVersion);
				result.Checked = watch.Elapsed;
				Step("checked");
				return result;
			}
			catch
			{
				TryDeleteTemp(aTemp);
				throw;
			}
		}

		/// <summary>
		/// Activates every object below aParent: the store reads the fields, which db4o fills only when
		/// an object is activated, as XG's getters do it. Counts them by type and GUID on the way.
		/// </summary>
		static void Activate(AObjects aParent, Dictionary<Type, HashSet<Guid>> aGuids, Result aResult)
		{
			aParent.Activate(ActivationPurpose.Read);
			Type expected = ChildType[aParent.GetType()];
			foreach (var child in aParent.Children)
			{
				if (child == null)
				{
					aResult.Empty++;
					continue;
				}
				if (child.GetType() != expected)
				{
					throw new NotSupportedException("a " + child.GetType().Name + " is listed in " + aParent + ", where only " + expected.Name + " belong");
				}
				child.Activate(ActivationPurpose.Read);
				if (!aGuids[expected].Add(child.Guid))
				{
					aResult.Duplicates++;
				}
				if (child.ParentGuid != aParent.Guid)
				{
					aResult.ParentMismatches++;
				}
				var children = child as AObjects;
				if (children != null)
				{
					Activate(children, aGuids, aResult);
				}
			}
		}

		/// <summary>
		/// Checks the written file with a connection of its own, records the import in meta and folds
		/// the log into the file, so that it can be renamed alone.
		/// </summary>
		static void Check(string aTemp, Guid[] aRoots, Result aResult, string aXgVersion)
		{
			var builder = new SqliteConnectionStringBuilder { DataSource = aTemp, Mode = SqliteOpenMode.ReadWrite, Pooling = false };
			using (var connection = new SqliteConnection(builder.ToString()))
			{
				connection.Open();
				string integrity = (string) Scalar(connection, "PRAGMA integrity_check");
				if (integrity != "ok")
				{
					throw new InvalidOperationException("integrity_check of the new file: " + integrity);
				}
				object foreignKey = Scalar(connection, "PRAGMA foreign_key_check");
				if (foreignKey != null)
				{
					throw new InvalidOperationException("foreign_key_check of the new file: a row of " + foreignKey + " has no parent");
				}
				foreach (var count in aResult.Counts)
				{
					long rows = (long) Scalar(connection, "SELECT COUNT(*) FROM " + count.Key);
					if (rows != count.Value)
					{
						throw new InvalidOperationException("the new file has " + rows + " rows in " + count.Key + ", xgobjects.db4o " + count.Value + " objects");
					}
				}
				string[] names = { "servers_guid", "files_guid", "searches_guid", "api_keys_guid" };
				for (int a = 0; a < names.Length; a++)
				{
					string guid = (string) Scalar(connection, "SELECT value FROM meta WHERE name = '" + names[a] + "'");
					if (guid != aRoots[a].ToString())
					{
						throw new InvalidOperationException("the new file has " + names[a] + " " + guid + ", xgobjects.db4o " + aRoots[a]);
					}
				}

				using (var transaction = connection.BeginTransaction())
				{
					SetMeta(connection, transaction, "imported_from", "xgobjects.db4o");
					SetMeta(connection, transaction, "imported_by", aXgVersion);
					SetMeta(connection, transaction, "imported_at", DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
					SetMeta(connection, transaction, "imported_counts", aResult.ToString());
					SetMeta(connection, transaction, "db4o_size", aResult.Db4oSize.ToString(CultureInfo.InvariantCulture));
					SetMeta(connection, transaction, "db4o_time", Db4oTime(aResult.Db4oTimeUtc));
					transaction.Commit();
				}

				// WAL mode keeps the last commits in xgobjects.sqlite.importing-wal; the rename would leave
				// them behind. The store turns WAL on again when it opens the file.
				string mode = (string) Scalar(connection, "PRAGMA journal_mode = DELETE");
				if (mode != "delete")
				{
					throw new InvalidOperationException("the new file stays in journal mode " + mode);
				}
			}
			if (System.IO.File.Exists(aTemp + "-wal"))
			{
				throw new InvalidOperationException(aTemp + "-wal is still there");
			}
		}

		/// <summary>
		/// How the time of the db4o file is kept in meta (db4o_time), to tell whether it changed since.
		/// </summary>
		public static string Db4oTime(DateTime aTimeUtc)
		{
			return aTimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
		}

		static void Step(string aStep)
		{
			var onStep = OnStep;
			if (onStep != null)
			{
				onStep(aStep);
			}
		}

		static object Scalar(SqliteConnection aConnection, string aSql)
		{
			using (var command = aConnection.CreateCommand())
			{
				command.CommandText = aSql;
				return command.ExecuteScalar();
			}
		}

		static void SetMeta(SqliteConnection aConnection, SqliteTransaction aTransaction, string aName, string aValue)
		{
			using (var command = aConnection.CreateCommand())
			{
				command.Transaction = aTransaction;
				command.CommandText = "INSERT INTO meta (name, value) VALUES ($0, $1) ON CONFLICT (name) DO UPDATE SET value = excluded.value";
				command.Parameters.AddWithValue("$0", aName);
				command.Parameters.AddWithValue("$1", aValue);
				command.ExecuteNonQuery();
			}
		}

		/// <summary>
		/// Deletes the temporary file, its log and the copy of xgobjects.db4o.
		/// </summary>
		static void DeleteTemp(string aTemp)
		{
			foreach (string suffix in new[] { "", "-wal", "-shm", "-journal", CopySuffix })
			{
				DeleteFile(aTemp + suffix);
			}
		}

		// after a failure, and at every start: what went wrong matters more; a file left behind goes
		// at the next start
		internal static void TryDeleteTemp(string aTemp)
		{
			try
			{
				DeleteTemp(aTemp);
			}
			catch (Exception) {}
		}

		static void DeleteFile(string aPath)
		{
			if (System.IO.File.Exists(aPath))
			{
				System.IO.File.Delete(aPath);
			}
		}
	}
}
