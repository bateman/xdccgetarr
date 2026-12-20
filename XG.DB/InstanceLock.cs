//
//  InstanceLock.cs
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
using Microsoft.Data.Sqlite;

namespace XG.DB
{
	/// <summary>
	/// Keeps a second XG off the same data folder while this one runs. db4o locked xgobjects.db4o;
	/// SQLite lets several processes write to one file in turn, and two XGs would each write their
	/// own copy of the objects over the other's. The lock is an empty SQLite file of its own with an
	/// exclusive transaction open on it (BEGIN EXCLUSIVE) for as long as XG runs: nothing is ever
	/// written to it, so it can not be left damaged, and the system drops the lock with the process,
	/// however it ends. xgobjects.sqlite itself stays readable by other programs (sqlite3) while XG
	/// runs.
	/// </summary>
	public sealed class InstanceLock : IDisposable
	{
		readonly SqliteConnection _connection;

		InstanceLock(SqliteConnection aConnection)
		{
			_connection = aConnection;
		}

		/// <summary>
		/// Takes the lock, waiting a moment for an XG that is just ending.
		/// </summary>
		/// <returns>null if another process holds it</returns>
		/// <exception cref="StorageException">the file can not be locked for another reason</exception>
		public static InstanceLock TryAcquire(string aPath)
		{
			SQLitePCL.Batteries_V2.Init();
			var builder = new SqliteConnectionStringBuilder
			{
				DataSource = aPath,
				Mode = SqliteOpenMode.ReadWriteCreate,
				Pooling = false,
				// seconds Microsoft.Data.Sqlite tries again while the file is locked
				DefaultTimeout = 3
			};
			var connection = new SqliteConnection(builder.ToString());
			try
			{
				connection.Open();
				// the journal in memory: BEGIN EXCLUSIVE would otherwise leave an empty xg.lock-journal
				// next to the lock while XG runs. One statement per command (see Storage).
				using (var command = connection.CreateCommand())
				{
					command.CommandText = "PRAGMA journal_mode = MEMORY";
					command.ExecuteNonQuery();
				}
				// takes the exclusive lock without writing anything, and keeps it until the connection
				// closes (rolled back then)
				using (var command = connection.CreateCommand())
				{
					command.CommandText = "BEGIN EXCLUSIVE";
					command.ExecuteNonQuery();
				}
				return new InstanceLock(connection);
			}
			catch (SqliteException ex) when (ex.SqliteErrorCode == 5 || ex.SqliteErrorCode == 6)
			{
				// SQLITE_BUSY, SQLITE_LOCKED
				connection.Dispose();
				return null;
			}
			catch (Exception ex)
			{
				connection.Dispose();
				throw new StorageException("XG can not lock " + aPath + " and stops: " + ex.Message + ". The file holds no data: if no other XG runs on this folder, delete it", ex);
			}
		}

		public void Dispose()
		{
			_connection.Dispose();
		}
	}
}
