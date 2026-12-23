//
//  SqliteStore.cs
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
using System.Linq;
using System.Text;
using System.Reflection;
using System.Threading;
using Microsoft.Data.Sqlite;
using XG.Extensions;
using XG.Model.Domain;
using log4net;

namespace XG.DB
{
	/// <summary>
	/// Keeps XG's objects (Servers → Channels → Bots → Packets, Files, Searches, ApiKeys) in a
	/// SQLite file, and the statistics snapshots. It loads the whole tree when it is
	/// created and then follows the model's events: a change is written by one writer thread in
	/// batches, a batch every BatchDelay at most, in one transaction, so that a crash loses the last
	/// batch at most and never leaves half of one. The threads that change the model only note what
	/// changed; they never wait for the disk. Dispose() writes what is left.
	/// The stored fields are the model's fields but those marked [Transient].
	/// </summary>
	public sealed class SqliteStore : IDisposable
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const int SchemaVersion = 1;

		/// <summary>The version of the native SQLite, like "3.54.0"</summary>
		public static string SqliteVersion { get { return sqliteVersion.Value; } }

		static readonly Lazy<string> sqliteVersion = new Lazy<string>(() =>
		{
			using (var connection = new SqliteConnection("Data Source=:memory:"))
			{
				connection.Open();
				// what comes before a space, as Sonarr's DatabaseVersionParser
				return connection.ServerVersion.Split(' ')[0];
			}
		});

		public static readonly TimeSpan DefaultBatchDelay = TimeSpan.FromSeconds(2);

		#region SCHEMA

		// version 1; a new version gets its own upgrade step in Open()
		const string Schema = @"
CREATE TABLE meta (
	name TEXT PRIMARY KEY NOT NULL,
	value TEXT
);
CREATE TABLE server (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	port INTEGER NOT NULL
);
CREATE TABLE channel (
	guid TEXT PRIMARY KEY NOT NULL,
	server_guid TEXT NOT NULL REFERENCES server (guid) ON DELETE CASCADE,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	topic TEXT,
	user_count INTEGER NOT NULL,
	ask_for_version INTEGER NOT NULL,
	message_after_connect TEXT
);
CREATE INDEX channel_server ON channel (server_guid);
CREATE TABLE bot (
	guid TEXT PRIMARY KEY NOT NULL,
	channel_guid TEXT NOT NULL REFERENCES channel (guid) ON DELETE CASCADE,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	last_message TEXT,
	last_message_time INTEGER NOT NULL,
	last_contact INTEGER NOT NULL,
	info_speed_max INTEGER NOT NULL,
	info_speed_current INTEGER NOT NULL,
	info_slot_total INTEGER NOT NULL,
	info_slot_current INTEGER NOT NULL,
	info_queue_total INTEGER NOT NULL,
	info_queue_current INTEGER NOT NULL,
	passive_dcc_time INTEGER NOT NULL
);
CREATE INDEX bot_channel ON bot (channel_guid);
CREATE TABLE packet (
	guid TEXT PRIMARY KEY NOT NULL,
	bot_guid TEXT NOT NULL REFERENCES bot (guid) ON DELETE CASCADE,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	id INTEGER NOT NULL,
	size INTEGER NOT NULL,
	real_size INTEGER NOT NULL,
	real_name TEXT,
	last_updated INTEGER NOT NULL,
	last_mentioned INTEGER NOT NULL
);
CREATE INDEX packet_bot ON packet (bot_guid);
CREATE TABLE file (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	tmp_name TEXT,
	size INTEGER NOT NULL,
	current_size INTEGER NOT NULL
);
CREATE TABLE search (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	size INTEGER NOT NULL
);
CREATE TABLE api_key (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	error_count INTEGER NOT NULL,
	success_count INTEGER NOT NULL
);
CREATE TABLE snapshot (
	id INTEGER PRIMARY KEY,
	time INTEGER NOT NULL,
	bytes_received INTEGER NOT NULL,
	bots_online INTEGER NOT NULL,
	packets INTEGER NOT NULL
);
CREATE INDEX snapshot_time ON snapshot (time);
CREATE TABLE snapshot_server (
	id INTEGER PRIMARY KEY,
	server_guid TEXT NOT NULL UNIQUE,
	name TEXT
);
CREATE TABLE snapshot_network (
	snapshot_id INTEGER NOT NULL REFERENCES snapshot (id) ON DELETE CASCADE,
	server INTEGER NOT NULL REFERENCES snapshot_server (id),
	connected INTEGER NOT NULL,
	PRIMARY KEY (snapshot_id, server)
) WITHOUT ROWID;
";

		// Activity › History, added in 4.0 without a new schema version: 3.4 and 3.5 leave a table they
		// do not know alone, so going back to them still works
		const string HistorySchema = @"
CREATE TABLE download (
	id INTEGER PRIMARY KEY,
	nzo_id TEXT,
	name TEXT,
	manual INTEGER NOT NULL,
	client TEXT,
	category TEXT,
	bot TEXT,
	network TEXT,
	size INTEGER NOT NULL,
	started INTEGER,
	finished INTEGER NOT NULL,
	completed INTEGER NOT NULL,
	message TEXT,
	path TEXT
);
CREATE INDEX download_finished ON download (finished);
";

		/// <summary>
		/// A table of objects: its columns and the fields they hold. The first column is the GUID, then
		/// comes the parent's GUID for the tree tables; the parent is not a field, it is where the
		/// object hangs.
		/// </summary>
		sealed class Table
		{
			public readonly string Name;
			public readonly Type Type;
			public readonly string ParentColumn;
			public readonly string[] Columns;
			public readonly FieldInfo[] Fields;
			public readonly int Level;

			public Table(string aName, Type aType, string aParentColumn, int aLevel, params string[] aColumnsAndFields)
			{
				Name = aName;
				Type = aType;
				ParentColumn = aParentColumn;
				Level = aLevel;

				var columns = new List<string>();
				var fields = new List<FieldInfo>();
				var all = Common.Concat(aColumnsAndFields).ToArray();
				for (int a = 0; a < all.Length; a += 2)
				{
					columns.Add(all[a]);
					fields.Add(FindField(aType, all[a + 1]));
				}
				Columns = columns.ToArray();
				Fields = fields.ToArray();
			}

			static readonly string[] Common =
			{
				"guid", "_guid",
				"name", "_name",
				"enabled", "_enabled",
				"enabled_time", "_enabledTime",
				"connected_time", "_connectedTime"
			};

			static FieldInfo FindField(Type aType, string aName)
			{
				for (Type type = aType; type != null; type = type.BaseType)
				{
					FieldInfo field = type.GetField(aName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
					if (field != null)
					{
						if (!IsSupported(field.FieldType))
						{
							throw new NotSupportedException(aType.Name + "." + aName + " is a " + field.FieldType.Name);
						}
						return field;
					}
				}
				throw new MissingFieldException(aType.Name, aName);
			}

			public IEnumerable<string> AllColumns
			{
				get { return ParentColumn == null ? Columns : new[] { Columns[0], ParentColumn }.Concat(Columns.Skip(1)); }
			}

			/// <summary>
			/// The values of a row, in the order of AllColumns.
			/// </summary>
			public object[] Values(AObject aObject)
			{
				return Values(aObject, ParentColumn != null ? aObject.Parent.Guid : Guid.Empty);
			}

			/// <summary>
			/// The values of a row, with the parent's GUID given rather than read from the object.
			/// </summary>
			public object[] Values(AObject aObject, Guid aParentGuid)
			{
				var values = new List<object>();
				values.Add(ToDb(Fields[0].GetValue(aObject)));
				if (ParentColumn != null)
				{
					values.Add(ToDb(aParentGuid));
				}
				for (int a = 1; a < Fields.Length; a++)
				{
					values.Add(ToDb(Fields[a].GetValue(aObject)));
				}
				return values.ToArray();
			}
		}

		// the order a batch inserts in: a parent before its children
		static readonly Table[] Tables =
		{
			new Table("server", typeof(Server), null, 0,
				"port", "_port"),
			new Table("channel", typeof(Channel), "server_guid", 1,
				"topic", "_topic",
				"user_count", "_userCount",
				"ask_for_version", "_askForVersion",
				"message_after_connect", "_messageAfterConnect"),
			new Table("bot", typeof(Bot), "channel_guid", 2,
				"last_message", "_lastMessage",
				"last_message_time", "_lastMessageTime",
				"last_contact", "_lastContact",
				"info_speed_max", "_infoSpeedMax",
				"info_speed_current", "_infoSpeedCurrent",
				"info_slot_total", "_infoSlotTotal",
				"info_slot_current", "_infoSlotCurrent",
				"info_queue_total", "_infoQueueTotal",
				"info_queue_current", "_infoQueueCurrent",
				"passive_dcc_time", "_passiveDccTime"),
			new Table("packet", typeof(Packet), "bot_guid", 3,
				"id", "_id",
				"size", "_size",
				"real_size", "_realSize",
				"real_name", "_realName",
				"last_updated", "_lastUpdated",
				"last_mentioned", "_lastMentioned"),
			new Table("file", typeof(File), null, 0,
				"tmp_name", "_tmpName",
				"size", "_size",
				"current_size", "_currentSize"),
			new Table("search", typeof(Search), null, 0,
				"size", "_size"),
			new Table("api_key", typeof(ApiKey), null, 0,
				"error_count", "_errorCount",
				"success_count", "_successCount")
		};

		static readonly Dictionary<Type, Table> TableOfType = Tables.ToDictionary(table => table.Type);

		static bool IsSupported(Type aType)
		{
			return aType == typeof(Guid) || aType == typeof(string) || aType == typeof(bool) || aType == typeof(int) || aType == typeof(long) || aType == typeof(DateTime);
		}

		// GUID as TEXT, dates as DateTime.ToBinary() (keeps the Kind), bools as 0/1
		static object ToDb(object aValue)
		{
			if (aValue == null)
			{
				return DBNull.Value;
			}
			if (aValue is Guid)
			{
				return ((Guid) aValue).ToString();
			}
			if (aValue is DateTime)
			{
				return ((DateTime) aValue).ToBinary();
			}
			if (aValue is bool)
			{
				return (bool) aValue ? 1L : 0L;
			}
			if (aValue is int)
			{
				return (long) (int) aValue;
			}
			return aValue;
		}

		static object FromDb(object aValue, Type aType)
		{
			if (aValue == null || aValue is DBNull)
			{
				return null;
			}
			if (aType == typeof(Guid))
			{
				return Guid.Parse((string) aValue);
			}
			if (aType == typeof(DateTime))
			{
				return DateTime.FromBinary((long) aValue);
			}
			if (aType == typeof(bool))
			{
				return (long) aValue != 0;
			}
			if (aType == typeof(int))
			{
				return checked((int) (long) aValue);
			}
			return aValue;
		}

		#endregion

		#region VARIABLES

		readonly SqliteConnection _connection;

		// the connection is used by one thread at a time: the writer, Flush(), Dispose() and the snapshots
		readonly object _dbLock = new object();

		sealed class Commands
		{
			public SqliteCommand Upsert;
			public SqliteCommand Update;
			public SqliteCommand Delete;
		}

		readonly Dictionary<Table, Commands> _commands = new Dictionary<Table, Commands>();

		// failed writes in a row; guarded by _dbLock
		int _failedWrites;

		// the connection is closed; guarded by _dbLock
		bool _disposed;

		enum Kind
		{
			Upsert,
			Update,
			Delete
		}

		sealed class Change
		{
			public Kind Kind;
			public Guid Guid;
			public AObject Object;
			public Table Table;
			// an add of an object removed in the same batch: its old row goes first
			public bool DeleteFirst;
		}

		// what changed since the last batch, by GUID; guarded by _lock, which is never held during I/O
		readonly object _lock = new object();
		Dictionary<Guid, Change> _pending = new Dictionary<Guid, Change>();

		readonly TimeSpan _batchDelay;
		readonly Thread _writer;
		readonly AutoResetEvent _wake = new AutoResetEvent(false);
		readonly ManualResetEvent _stop = new ManualResetEvent(false);
		// set under _lock by Dispose(): a change noted after it, by an event already under way, is dropped
		bool _closed;

		public Servers Servers { get; private set; }

		public Files Files { get; private set; }

		public Searches Searches { get; private set; }

		public ApiKeys ApiKeys { get; private set; }

		AObjects[] _roots;

		#endregion

		#region OPEN AND LOAD

		static SqliteStore()
		{
			// the e_sqlite3 library of the SQLitePCLRaw bundle, from runtimes/<rid>/native next to the assembly
			SQLitePCL.Batteries_V2.Init();
		}

		/// <summary>
		/// Opens the file, creates it with the schema if it is new, and loads all objects.
		/// </summary>
		/// <param name="aPath">the database file</param>
		/// <param name="aXgVersion">the version of XG that opens it, kept in the meta table</param>
		/// <param name="aBatchDelay">how long changes are collected before they are written; DefaultBatchDelay if null</param>
		public SqliteStore(string aPath, string aXgVersion, TimeSpan? aBatchDelay = null)
		{
			_batchDelay = aBatchDelay ?? DefaultBatchDelay;

			var builder = new SqliteConnectionStringBuilder
			{
				DataSource = aPath,
				Mode = SqliteOpenMode.ReadWriteCreate,
				Pooling = false
			};
			_connection = new SqliteConnection(builder.ToString());
			_connection.Open();
			try
			{
				Open(aXgVersion);
				Load();
			}
			catch
			{
				_connection.Dispose();
				throw;
			}

			foreach (var root in _roots)
			{
				root.OnAdded += ObjectAdded;
				root.OnRemoved += ObjectRemoved;
				root.OnWritten += ObjectWritten;
			}

			_writer = new Thread(WriteLoop) { Name = "SqliteStore", IsBackground = true };
			_writer.Start();
		}

		void Open(string aXgVersion)
		{
			// WAL: readers do not wait for the writer, and a commit costs one write; it is kept in the file
			string mode = (string) Scalar("PRAGMA journal_mode = WAL");
			if (!string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException("SQLite refused WAL mode (" + mode + ") for " + _connection.DataSource);
			}
			// NORMAL in WAL mode: a commit can be lost with the power, but never corrupts
			Execute("PRAGMA synchronous = NORMAL");
			Execute("PRAGMA foreign_keys = ON");

			long version = (long) Scalar("PRAGMA user_version");
			if (version > SchemaVersion)
			{
				throw new NotSupportedException(_connection.DataSource + " has schema version " + version + ", this XG knows up to " + SchemaVersion + ": it was written by a newer XG");
			}
			using (var transaction = _connection.BeginTransaction())
			{
				if (version == 0)
				{
					Execute(Schema, transaction);
					Execute("PRAGMA user_version = " + SchemaVersion, transaction);
					SetMeta("created_by", aXgVersion, transaction);
				}
				if ((long) Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'download'", transaction) == 0)
				{
					Execute(HistorySchema, transaction);
					HistoryIsNew = true;
				}
				SetMeta("schema_version", SchemaVersion.ToString(), transaction);
				SetMeta("xg_version", aXgVersion, transaction);
				transaction.Commit();
			}

			foreach (var table in Tables)
			{
				var columns = table.AllColumns.ToArray();
				var parameters = columns.Select((column, index) => "$" + index).ToArray();

				_commands.Add(table, new Commands
				{
					Upsert = Command(
						"INSERT INTO " + table.Name + " (" + string.Join(", ", columns) + ") VALUES (" + string.Join(", ", parameters) + ")" +
						" ON CONFLICT (guid) DO UPDATE SET " + string.Join(", ", columns.Skip(1).Select(column => column + " = excluded." + column)),
						columns.Length),
					// an update never changes the parent (moving is a remove and an add) and never inserts: a
					// removed object somebody still writes to must not come back
					Update = Command(
						"UPDATE " + table.Name + " SET " + string.Join(", ", columns.Select((column, index) => column + " = $" + index).Skip(table.ParentColumn == null ? 1 : 2)) +
						" WHERE guid = $0",
						columns.Length),
					Delete = Command("DELETE FROM " + table.Name + " WHERE guid = $0", 1)
				});
			}

			Log.Info("Open() " + _connection.DataSource + " SQLite " + _connection.ServerVersion + ", schema " + SchemaVersion);
		}

		void Load()
		{
			var started = DateTime.UtcNow;

			Servers = new Servers();
			Files = new Files();
			Searches = new Searches();
			ApiKeys = new ApiKeys();
			_roots = new AObjects[] { Servers, Files, Searches, ApiKeys };

			// the GUIDs of the four roots, so that ParentGuid stays what it was
			using (var transaction = _connection.BeginTransaction())
			{
				LoadRootGuid(Servers, "servers_guid", transaction);
				LoadRootGuid(Files, "files_guid", transaction);
				LoadRootGuid(Searches, "searches_guid", transaction);
				LoadRootGuid(ApiKeys, "api_keys_guid", transaction);
				transaction.Commit();
			}

			var servers = new Dictionary<Guid, AObjects>();
			var channels = new Dictionary<Guid, AObjects>();
			var bots = new Dictionary<Guid, AObjects>();

			int count = 0;
			count += LoadTable(Tables[0], () => new Server(), null, Servers, servers);
			count += LoadTable(Tables[1], () => new Channel(), servers, null, channels);
			count += LoadTable(Tables[2], () => new Bot(), channels, null, bots);
			count += LoadTable(Tables[3], () => new Packet(), bots, null, null);
			count += LoadTable(Tables[4], () => new File("", 0), null, Files, null);
			count += LoadTable(Tables[5], () => new Search(), null, Searches, null);
			count += LoadTable(Tables[6], () => new ApiKey(), null, ApiKeys, null);

			Log.Info("Load() " + count + " objects in " + (int) (DateTime.UtcNow - started).TotalMilliseconds + " ms");
		}

		void LoadRootGuid(AObject aRoot, string aName, SqliteTransaction aTransaction)
		{
			string value = GetMeta(aName, aTransaction);
			if (value != null)
			{
				aRoot.Guid = Guid.Parse(value);
			}
			else
			{
				SetMeta(aName, aRoot.Guid.ToString(), aTransaction);
			}
		}

		int LoadTable(Table aTable, Func<AObject> aCreate, Dictionary<Guid, AObjects> aParents, AObjects aRoot, Dictionary<Guid, AObjects> aLoaded)
		{
			int count = 0;
			using (var command = _connection.CreateCommand())
			{
				command.CommandText = "SELECT " + string.Join(", ", aTable.AllColumns) + " FROM " + aTable.Name + " ORDER BY rowid";
				using (var reader = command.ExecuteReader())
				{
					int first = aTable.ParentColumn == null ? 1 : 2;
					while (reader.Read())
					{
						AObject obj = aCreate();
						aTable.Fields[0].SetValue(obj, FromDb(reader.GetValue(0), typeof(Guid)));
						for (int a = 1; a < aTable.Fields.Length; a++)
						{
							FieldInfo field = aTable.Fields[a];
							field.SetValue(obj, FromDb(reader.GetValue(first + a - 1), field.FieldType));
						}

						AObjects parent = aRoot;
						if (aParents != null)
						{
							// the foreign key makes sure there is one
							parent = aParents[Guid.Parse(reader.GetString(1))];
						}
						parent.AddLoaded(obj);

						if (aLoaded != null)
						{
							aLoaded.Add(obj.Guid, (AObjects) obj);
						}
						count++;
					}
				}
			}
			return count;
		}

		#endregion

		#region CHANGES

		// Adding, removing and writing happen on whichever thread changes the model, IRC threads too:
		// only note the change here.

		void ObjectAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			// a channel or a bot may come with its children already attached
			var objects = new List<AObject>();
			Collect(aEventArgs.Value2, objects);
			lock (_lock)
			{
				foreach (var obj in objects)
				{
					Note(Kind.Upsert, obj);
				}
			}
		}

		static void Collect(AObject aObject, List<AObject> aObjects)
		{
			aObjects.Add(aObject);
			var children = aObject as AObjects;
			if (children != null)
			{
				foreach (var child in children.Children)
				{
					Collect(child, aObjects);
				}
			}
		}

		void ObjectRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			// the children go with it (ON DELETE CASCADE)
			lock (_lock)
			{
				Note(Kind.Delete, aEventArgs.Value2);
			}
		}

		void ObjectWritten(object aSender, EventArgs<AObject> aEventArgs)
		{
			lock (_lock)
			{
				Note(Kind.Update, aEventArgs.Value1);
			}
		}

		void Note(Kind aKind, AObject aObject)
		{
			Table table;
			if (_closed || !TableOfType.TryGetValue(aObject.GetType(), out table))
			{
				return;
			}
			Merge(_pending, new Change { Kind = aKind, Guid = aObject.Guid, Object = aObject, Table = table });
			if (_pending.Count == 1)
			{
				_wake.Set();
			}
		}

		/// <summary>
		/// Adds a change to the ones before it: an add or a removal replaces what was noted for the
		/// object, an update does not replace an add (the row is not there yet) nor a removal (the
		/// object is gone, whoever still writes to it). An add that replaces a removal keeps it as
		/// DeleteFirst: while the object hung nowhere, children may have left it without an event.
		/// </summary>
		static void Merge(Dictionary<Guid, Change> aChanges, Change aChange)
		{
			Change before;
			if (aChanges.TryGetValue(aChange.Guid, out before))
			{
				if (aChange.Kind == Kind.Update && before.Kind != Kind.Update)
				{
					return;
				}
				if (aChange.Kind == Kind.Upsert && (before.Kind == Kind.Delete || before.DeleteFirst))
				{
					aChange.DeleteFirst = true;
				}
			}
			aChanges[aChange.Guid] = aChange;
		}

		#endregion

		#region WRITER

		void WriteLoop()
		{
			var wakeOrStop = new WaitHandle[] { _wake, _stop };
			while (WaitHandle.WaitAny(wakeOrStop) == 0)
			{
				// collect what follows the first change; Dispose() writes the rest
				if (_stop.WaitOne(_batchDelay))
				{
					return;
				}
				if (!WritePending())
				{
					// try again after the next delay
					_wake.Set();
				}
			}
		}

		/// <summary>
		/// Writes what changed now, on the calling thread.
		/// </summary>
		public void Flush()
		{
			if (!WritePending())
			{
				throw new InvalidOperationException("SqliteStore.Flush() could not write, see the log");
			}
		}

		bool WritePending()
		{
			lock (_dbLock)
			{
				Dictionary<Guid, Change> batch;
				lock (_lock)
				{
					if (_pending.Count == 0)
					{
						return true;
					}
					batch = _pending;
					_pending = new Dictionary<Guid, Change>();
				}

				try
				{
					Write(batch.Values);
					if (_failedWrites > 0)
					{
						Log.Info("WritePending() written again after " + _failedWrites + " failed tries");
						_failedWrites = 0;
					}
					return true;
				}
				catch (Exception ex)
				{
					// the cause once; a lasting failure (a full disk) is only counted until a write works again
					if (_failedWrites++ == 0)
					{
						Log.Error("WritePending() " + batch.Count + " changes are kept and tried again with every batch", ex);
					}
					lock (_lock)
					{
						foreach (var change in _pending.Values)
						{
							Merge(batch, change);
						}
						_pending = batch;
					}
					return false;
				}
			}
		}

		void Write(ICollection<Change> aChanges)
		{
			using (var transaction = _connection.BeginTransaction())
			{
				// removals first, and the old row of an object removed and added back, with the children it
				// had then: it gets a new row below, with those it has now, at the end as in memory
				var deleted = new HashSet<Guid>();
				foreach (var change in aChanges.Where(change => change.Kind == Kind.Delete || change.DeleteFirst))
				{
					if (change.Kind == Kind.Delete)
					{
						deleted.Add(change.Guid);
					}
					Run(_commands[change.Table].Delete, transaction, change.Guid.ToString());
				}

				var written = new HashSet<Guid>();
				foreach (var change in aChanges.Where(change => change.Kind != Kind.Delete).OrderBy(change => change.Table.Level))
				{
					if (!IsInTree(change.Object, deleted))
					{
						continue;
					}
					var commands = _commands[change.Table];
					if (change.Kind == Kind.Upsert)
					{
						WriteParents(change.Object, written, transaction);
						written.Add(change.Guid);
					}
					Run(change.Kind == Kind.Upsert ? commands.Upsert : commands.Update, transaction, change.Table.Values(change.Object));
				}

				transaction.Commit();
			}
		}

		/// <summary>
		/// Writes the parents of an object about to be added that this batch has not written yet (a bot,
		/// a channel, a server at most): an add the store missed must not make every later batch fail on
		/// its foreign key.
		/// </summary>
		void WriteParents(AObject aObject, HashSet<Guid> aWritten, SqliteTransaction aTransaction)
		{
			AObject parent = aObject.Parent;
			Table table;
			if (parent == null || aWritten.Contains(parent.Guid) || !TableOfType.TryGetValue(parent.GetType(), out table))
			{
				return;
			}
			WriteParents(parent, aWritten, aTransaction);
			Run(_commands[table].Upsert, aTransaction, table.Values(parent));
			aWritten.Add(parent.Guid);
		}

		/// <summary>
		/// False for an object below one removed in this batch (the cascade took its row, or it never
		/// had one) and for one that does not hang from a root of this store.
		/// </summary>
		bool IsInTree(AObject aObject, HashSet<Guid> aDeleted)
		{
			AObject top = aObject;
			for (AObject parent = aObject.Parent; parent != null; parent = parent.Parent)
			{
				if (aDeleted.Contains(parent.Guid))
				{
					return false;
				}
				top = parent;
			}
			return _roots.Contains(top);
		}

		#endregion

		#region BACKUP

		/// <summary>the tables a store file must have to be one; the history came later, a backup may be without it</summary>
		public static readonly string[] StoreTables = { "meta", "server", "channel", "bot", "packet", "file", "search", "api_key", "snapshot", "snapshot_server", "snapshot_network" };

		// what XG's schema makes, as "type name": a store from elsewhere may hold nothing else
		// (a trigger or a view would run XG's own statements through code of someone else)
		static readonly Lazy<HashSet<string>> SchemaObjects = new Lazy<HashSet<string>>(() =>
		{
			using (var connection = new SqliteConnection("Data Source=:memory:"))
			{
				connection.Open();
				using (var command = connection.CreateCommand())
				{
					command.CommandText = Schema + HistorySchema;
					command.ExecuteNonQuery();
					return ReadSchemaObjects(command);
				}
			}
		});

		static HashSet<string> ReadSchemaObjects(SqliteCommand aCommand)
		{
			aCommand.CommandText = "SELECT type, name FROM sqlite_master WHERE name NOT LIKE 'sqlite\\_%' ESCAPE '\\'";
			var objects = new HashSet<string>(StringComparer.Ordinal);
			using (var reader = aCommand.ExecuteReader())
			{
				while (reader.Read())
				{
					objects.Add(reader.GetString(0) + " " + reader.GetString(1));
				}
			}
			return objects;
		}

		/// <summary>
		/// Writes a copy of the store to aPath with SQLite's online backup, through the store's own
		/// connection: what changed is written first, then the copy is taken under the store's lock,
		/// so it is consistent. The copy is a file of its own, without WAL.
		/// </summary>
		public void BackupTo(string aPath)
		{
			lock (_dbLock)
			{
				ThrowIfDisposed();
				// what is pending goes in too; a failed write is logged and the copy has what is on disk
				WritePending();
				var builder = new SqliteConnectionStringBuilder { DataSource = aPath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
				using (var target = new SqliteConnection(builder.ToString()))
				{
					target.Open();
					_connection.BackupDatabase(target);
					using (var command = target.CreateCommand())
					{
						command.CommandText = "PRAGMA journal_mode = DELETE";
						command.ExecuteScalar();
					}
				}
			}
		}

		/// <summary>
		/// Why aPath is no store this XG can open, null when it is one: opened read-only, SQLite's
		/// quick check, the tables, a schema version up to SchemaVersion.
		/// </summary>
		public static string Check(string aPath)
		{
			try
			{
				var header = new byte[16];
				using (var stream = System.IO.File.OpenRead(aPath))
				{
					if (stream.Read(header, 0, header.Length) != header.Length || Encoding.ASCII.GetString(header) != "SQLite format 3\0")
					{
						return "it is no SQLite database";
					}
				}
				var builder = new SqliteConnectionStringBuilder { DataSource = aPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
				using (var connection = new SqliteConnection(builder.ToString()))
				{
					connection.Open();
					using (var command = connection.CreateCommand())
					{
						// no function of the schema runs while it is read
						command.CommandText = "PRAGMA trusted_schema = OFF";
						command.ExecuteNonQuery();
						command.CommandText = "PRAGMA quick_check";
						string result = Convert.ToString(command.ExecuteScalar());
						if (result != "ok")
						{
							return "SQLite finds it damaged: " + result;
						}
						var objects = ReadSchemaObjects(command);
						var missing = StoreTables.Where(t => !objects.Contains("table " + t)).ToList();
						if (missing.Count > 0)
						{
							return "it is no XG store: no table " + string.Join(", ", missing);
						}
						var foreign = objects.Where(o => !SchemaObjects.Value.Contains(o)).OrderBy(o => o).ToList();
						if (foreign.Count > 0)
						{
							return "it holds what XG does not make: " + string.Join(", ", foreign.Take(5));
						}
						command.CommandText = "SELECT value FROM meta WHERE name = 'schema_version'";
						int version;
						if (!int.TryParse(Convert.ToString(command.ExecuteScalar()), out version))
						{
							return "it is no XG store: no schema version";
						}
						if (version > SchemaVersion)
						{
							return "it has schema version " + version + ", this XG knows up to " + SchemaVersion + ": it was written by a newer XG";
						}
					}
				}
				return null;
			}
			catch (Exception ex) when (ex is SqliteException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
			{
				return "it can not be read: " + ex.Message;
			}
		}

		#endregion

		#region META

		/// <summary>
		/// The meta table of a store file, without opening it as a store.
		/// </summary>
		public static Dictionary<string, string> ReadMeta(string aPath)
		{
			var meta = new Dictionary<string, string>();
			var builder = new SqliteConnectionStringBuilder { DataSource = aPath, Mode = SqliteOpenMode.ReadWrite, Pooling = false };
			using (var connection = new SqliteConnection(builder.ToString()))
			{
				connection.Open();
				using (var command = connection.CreateCommand())
				{
					command.CommandText = "SELECT name, value FROM meta";
					using (var reader = command.ExecuteReader())
					{
						while (reader.Read())
						{
							meta[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
						}
					}
				}
			}
			return meta;
		}

		#endregion

		#region SNAPSHOTS

		/// <summary>
		/// Appends a statistics sample. Its Time is stored in seconds, as UTC.
		/// </summary>
		public void AddSnapshot(Snapshot aSnapshot)
		{
			lock (_dbLock)
			{
				ThrowIfDisposed();
				using (var transaction = _connection.BeginTransaction())
				using (var command = _connection.CreateCommand())
				{
					command.Transaction = transaction;
					command.CommandText = "INSERT INTO snapshot (time, bytes_received, bots_online, packets) VALUES ($0, $1, $2, $3) RETURNING id";
					command.Parameters.AddWithValue("$0", ToUnixSeconds(aSnapshot.Time));
					command.Parameters.AddWithValue("$1", aSnapshot.BytesReceived);
					command.Parameters.AddWithValue("$2", aSnapshot.BotsOnline);
					command.Parameters.AddWithValue("$3", aSnapshot.Packets);
					long id = (long) command.ExecuteScalar();

					// a network's GUID and name are kept once, in snapshot_server, with the name it had last;
					// a sample's row per network is three integers
					using (var server = Command("INSERT INTO snapshot_server (server_guid, name) VALUES ($0, $1) ON CONFLICT (server_guid) DO UPDATE SET name = excluded.name RETURNING id", 2))
					using (var insert = Command("INSERT INTO snapshot_network (snapshot_id, server, connected) VALUES ($0, $1, $2)", 3))
					{
						foreach (var network in aSnapshot.Networks)
						{
							server.Transaction = transaction;
							server.Parameters[0].Value = network.Server.ToString();
							server.Parameters[1].Value = (object) network.Name ?? DBNull.Value;
							long serverId = (long) server.ExecuteScalar();
							Run(insert, transaction, id, serverId, network.Connected ? 1L : 0L);
						}
					}
					transaction.Commit();
				}
			}
		}

		/// <summary>
		/// The time of the oldest sample kept; null without any.
		/// </summary>
		public DateTime? FirstSnapshotTime()
		{
			lock (_dbLock)
			{
				ThrowIfDisposed();
				using (var command = _connection.CreateCommand())
				{
					command.CommandText = "SELECT MIN(time) FROM snapshot";
					object time = command.ExecuteScalar();
					return time is long seconds ? FromUnixSeconds(seconds) : (DateTime?) null;
				}
			}
		}

		/// <summary>
		/// The samples from aFrom to aTo, both included, oldest first.
		/// </summary>
		public IList<Snapshot> Snapshots(DateTime aFrom, DateTime aTo)
		{
			var snapshots = new List<Snapshot>();
			var byId = new Dictionary<long, Snapshot>();
			long from = ToUnixSeconds(aFrom);
			long to = ToUnixSeconds(aTo);

			lock (_dbLock)
			{
				ThrowIfDisposed();
				using (var command = _connection.CreateCommand())
				{
					command.CommandText = "SELECT id, time, bytes_received, bots_online, packets FROM snapshot WHERE time BETWEEN $0 AND $1 ORDER BY time, id";
					command.Parameters.AddWithValue("$0", from);
					command.Parameters.AddWithValue("$1", to);
					using (var reader = command.ExecuteReader())
					{
						while (reader.Read())
						{
							var snapshot = new Snapshot
							{
								Time = FromUnixSeconds(reader.GetInt64(1)),
								BytesReceived = reader.GetInt64(2),
								BotsOnline = reader.GetInt32(3),
								Packets = reader.GetInt32(4)
							};
							snapshots.Add(snapshot);
							byId.Add(reader.GetInt64(0), snapshot);
						}
					}
				}

				using (var command = _connection.CreateCommand())
				{
					// the networks of a sample in the order they were first sampled
					command.CommandText = "SELECT n.snapshot_id, v.server_guid, v.name, n.connected FROM snapshot_network n JOIN snapshot s ON s.id = n.snapshot_id JOIN snapshot_server v ON v.id = n.server" +
						" WHERE s.time BETWEEN $0 AND $1 ORDER BY n.snapshot_id, n.server";
					command.Parameters.AddWithValue("$0", from);
					command.Parameters.AddWithValue("$1", to);
					using (var reader = command.ExecuteReader())
					{
						while (reader.Read())
						{
							byId[reader.GetInt64(0)].Networks.Add(new NetworkSnapshot
							{
								Server = Guid.Parse(reader.GetString(1)),
								Name = reader.IsDBNull(2) ? null : reader.GetString(2),
								Connected = reader.GetInt64(3) != 0
							});
						}
					}
				}
			}
			return snapshots;
		}

		static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		static long ToUnixSeconds(DateTime aTime)
		{
			return (long) Math.Floor((aTime.ToUniversalTime() - Epoch).TotalSeconds);
		}

		static DateTime FromUnixSeconds(long aSeconds)
		{
			return Epoch.AddSeconds(aSeconds);
		}

		#endregion

		#region DOWNLOADS

		/// <summary>this start made the table of the history</summary>
		public bool HistoryIsNew { get; private set; }

		// what /history sorts by, as SQL: never a text of a request
		static readonly Dictionary<string, string> DownloadSortColumns = new Dictionary<string, string>
		{
			{ "completed", "finished" },
			{ "name", "name COLLATE NOCASE" },
			{ "client", "manual, client COLLATE NOCASE" },
			{ "bot", "bot COLLATE NOCASE" },
			{ "network", "network COLLATE NOCASE" },
			{ "size", "size" },
			{ "duration", "finished - started" }
		};

		static readonly Dictionary<string, string> DownloadFilters = new Dictionary<string, string>
		{
			{ "all", "" },
			{ "completed", " AND completed = 1" },
			{ "failed", " AND completed = 0" },
			{ "manual", " AND manual = 1" }
		};

		public static IEnumerable<string> DownloadSortKeys { get { return DownloadSortColumns.Keys; } }

		public static IEnumerable<string> DownloadFilterKeys { get { return DownloadFilters.Keys; } }

		/// <summary>
		/// Appends a download that ended, and removes those that ended before aOldest (UTC).
		/// </summary>
		public void AddDownload(DownloadRecord aDownload, DateTime aOldest)
		{
			lock (_dbLock)
			{
				ThrowIfDisposed();
				using (var transaction = _connection.BeginTransaction())
				using (var insert = Command("INSERT INTO download (nzo_id, name, manual, client, category, bot, network, size, started, finished, completed, message, path)" +
					" VALUES ($0, $1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12)", 13))
				using (var delete = Command("DELETE FROM download WHERE finished < $0", 1))
				{
					Run(insert, transaction, ToDb(aDownload.NzoId), ToDb(aDownload.Name), ToDb(aDownload.Manual), ToDb(aDownload.Client), ToDb(aDownload.Category),
						ToDb(aDownload.Bot), ToDb(aDownload.Network), aDownload.Size, aDownload.Started.HasValue ? aDownload.Started.Value.Ticks : (object) DBNull.Value,
						aDownload.Finished.Ticks, ToDb(aDownload.Completed), ToDb(aDownload.Message), ToDb(aDownload.Path));
					Run(delete, transaction, aOldest.Ticks);
					transaction.Commit();
				}
			}
		}

		/// <summary>
		/// The downloads that ended since aOldest (UTC) of one of DownloadFilterKeys, by one of
		/// DownloadSortKeys: aTake of them after the first aSkip, and how many there are in all.
		/// </summary>
		public IList<DownloadRecord> Downloads(DateTime aOldest, string aFilter, string aSortKey, bool aDescending, long aSkip, int aTake, out int aTotal)
		{
			string from = " FROM download WHERE finished >= $0" + DownloadFilters[aFilter];
			string direction = aDescending ? " DESC" : "";
			// the newest first among equals
			string order = string.Join(", ", DownloadSortColumns[aSortKey].Split(", ").Select(column => column + direction)) + ", finished DESC, id DESC";
			var downloads = new List<DownloadRecord>();
			lock (_dbLock)
			{
				ThrowIfDisposed();
				using (var count = Command("SELECT COUNT(*)" + from, 1))
				using (var select = Command("SELECT id, nzo_id, name, manual, client, category, bot, network, size, started, finished, completed, message, path" + from +
					" ORDER BY " + order + " LIMIT $1 OFFSET $2", 3))
				{
					count.Parameters[0].Value = aOldest.Ticks;
					aTotal = (int) (long) count.ExecuteScalar();
					select.Parameters[0].Value = aOldest.Ticks;
					select.Parameters[1].Value = aTake;
					select.Parameters[2].Value = aSkip;
					using (var reader = select.ExecuteReader())
					{
						while (reader.Read())
						{
							Func<int, string> text = column => reader.IsDBNull(column) ? null : reader.GetString(column);
							downloads.Add(new DownloadRecord
							{
								Id = reader.GetInt64(0),
								NzoId = text(1),
								Name = text(2),
								Manual = reader.GetInt64(3) != 0,
								Client = text(4),
								Category = text(5),
								Bot = text(6),
								Network = text(7),
								Size = reader.GetInt64(8),
								Started = reader.IsDBNull(9) ? (DateTime?) null : new DateTime(reader.GetInt64(9), DateTimeKind.Utc),
								Finished = new DateTime(reader.GetInt64(10), DateTimeKind.Utc),
								Completed = reader.GetInt64(11) != 0,
								Message = text(12),
								Path = text(13)
							});
						}
					}
				}
			}
			return downloads;
		}

		/// <summary>removes every download of the history</summary>
		/// <returns>how many there were</returns>
		public int ClearDownloads()
		{
			lock (_dbLock)
			{
				ThrowIfDisposed();
				using (var command = Command("DELETE FROM download", 0))
				{
					return command.ExecuteNonQuery();
				}
			}
		}

		#endregion

		#region HELPER

		SqliteCommand Command(string aSql, int aParameters)
		{
			var command = _connection.CreateCommand();
			command.CommandText = aSql;
			for (int a = 0; a < aParameters; a++)
			{
				command.Parameters.Add(new SqliteParameter { ParameterName = "$" + a });
			}
			return command;
		}

		static void Run(SqliteCommand aCommand, SqliteTransaction aTransaction, params object[] aValues)
		{
			aCommand.Transaction = aTransaction;
			for (int a = 0; a < aValues.Length; a++)
			{
				aCommand.Parameters[a].Value = aValues[a];
			}
			aCommand.ExecuteNonQuery();
		}

		void Execute(string aSql, SqliteTransaction aTransaction = null)
		{
			using (var command = _connection.CreateCommand())
			{
				command.Transaction = aTransaction;
				command.CommandText = aSql;
				command.ExecuteNonQuery();
			}
		}

		object Scalar(string aSql, SqliteTransaction aTransaction = null)
		{
			using (var command = _connection.CreateCommand())
			{
				command.Transaction = aTransaction;
				command.CommandText = aSql;
				return command.ExecuteScalar();
			}
		}

		string GetMeta(string aName, SqliteTransaction aTransaction)
		{
			using (var command = _connection.CreateCommand())
			{
				command.Transaction = aTransaction;
				command.CommandText = "SELECT value FROM meta WHERE name = $0";
				command.Parameters.AddWithValue("$0", aName);
				return command.ExecuteScalar() as string;
			}
		}

		void SetMeta(string aName, string aValue, SqliteTransaction aTransaction)
		{
			using (var command = _connection.CreateCommand())
			{
				command.Transaction = aTransaction;
				command.CommandText = "INSERT INTO meta (name, value) VALUES ($0, $1) ON CONFLICT (name) DO UPDATE SET value = excluded.value";
				command.Parameters.AddWithValue("$0", aName);
				command.Parameters.AddWithValue("$1", (object) aValue ?? DBNull.Value);
				command.ExecuteNonQuery();
			}
		}

		#endregion

		#region DISPOSE

		/// <summary>
		/// Stops following the model, writes what is left and closes the file.
		/// </summary>
		public void Dispose()
		{
			lock (_lock)
			{
				if (_closed)
				{
					return;
				}
				_closed = true;
			}
			foreach (var root in _roots)
			{
				root.OnAdded -= ObjectAdded;
				root.OnRemoved -= ObjectRemoved;
				root.OnWritten -= ObjectWritten;
			}
			_stop.Set();
			_writer.Join();

			if (!WritePending())
			{
				Log.Fatal("Dispose() the last changes are lost");
			}

			lock (_dbLock)
			{
				_disposed = true;
				foreach (var commands in _commands.Values)
				{
					commands.Upsert.Dispose();
					commands.Update.Dispose();
					commands.Delete.Dispose();
				}
				_connection.Dispose();
			}
			_wake.Dispose();
			_stop.Dispose();
		}

		// under _dbLock: a sample taken while XG stops comes after the file is closed
		void ThrowIfDisposed()
		{
			if (_disposed)
			{
				throw new ObjectDisposedException(GetType().Name);
			}
		}

		#endregion
	}
}
