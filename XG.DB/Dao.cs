// 
//  Dao.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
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
using System.Reflection;
using System.Threading;
using Db4objects.Db4o;
using Db4objects.Db4o.Activation;
using Db4objects.Db4o.Config;
using Db4objects.Db4o.Config.Encoding;
using Db4objects.Db4o.Ext;
using Db4objects.Db4o.TA;
using XG.Config.Properties;
using XG.Extensions;
using XG.Model.Domain;
using XG.Plugin;
using log4net;

namespace XG.DB
{
	/// <summary>
	/// XG 3.3's store, xgobjects.db4o. XG 3.4 keeps its objects in SQLite (SqliteStore) and opens a
	/// copy of this file to import it (Db4oImport), or the file itself as 3.3 did while
	/// XG_DB_IMPORT=dry-run keeps it there (Storage).
	/// </summary>
	public class Dao : APlugin
	{
		#region VARIABLES

		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		IObjectContainer _db;

		readonly object _lock = new object();

		readonly string _path;

		readonly bool _readOnly;

		// every change used to commit right away; a commit stores every modified list completely,
		// so a bot with 100,000 packets cost a whole list write for each packet it announced
		const int CommitDelayMilliseconds = 2000;
		Timer _commitTimer;
		bool _commitPending;

		#endregion

		public Dao() : this(Settings.Default.GetAppDataPath() + "xgobjects.db4o", false) {}

		/// <param name="aPath">the db4o file</param>
		/// <param name="aReadOnly">only read it: nothing is written, not even the roots of a file without them</param>
		public Dao(string aPath, bool aReadOnly)
		{
			_path = aPath;
			_readOnly = aReadOnly;
		}

		#region AWorker

		protected override void StartRun()
		{
			Open();
		}

		/// <summary>
		/// Opens the file and loads the roots. Start() logs what goes wrong, this throws it.
		/// </summary>
		public void Open()
		{
			IEmbeddedConfiguration config = Db4oEmbedded.NewConfiguration();
			config.Common.StringEncoding = StringEncodings.Utf8();
			config.Common.Add(new TransparentActivationSupport());
			config.Common.Add(new TransparentPersistenceSupport());
			config.File.ReadOnly = _readOnly;

			_db = Db4oEmbedded.OpenFile(config, _path);
			if (!_readOnly)
			{
				_commitTimer = new Timer(CommitPending, null, Timeout.Infinite, Timeout.Infinite);
			}

			Load();
		}

		protected override void StopRun()
		{
			Servers = null;
			Files = null;
			Searches = null;
			ApiKeys = null;

			lock (_lock)
			{
				if (_commitTimer != null)
				{
					_commitTimer.Dispose();
				}
				_commitPending = false;
				if (_db == null)
				{
					return;
				}
				if (!_readOnly)
				{
					_db.Commit();
				}
				_db.Close();
			}
		}

		#endregion

		#region EVENTHANDLER

		protected override void ObjectAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void ObjectRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void ObjectChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			TryCommit();
		}

		protected override void ObjectEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void FileAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void FileRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void FileChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			TryCommit();
		}

		protected override void SearchAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void SearchRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void ApiKeyChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			TryCommit();
		}

		protected override void ApiKeyAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void ApiKeyRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			TryCommit();
		}

		protected override void ApiKeyEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			TryCommit();
		}

		#endregion

		#region FUNCTIONS

		void Load()
		{
			Servers = LoadRoot<Servers>();
			Files = LoadRoot<Files>();
			Searches = LoadRoot<Searches>();
			ApiKeys = LoadRoot<ApiKeys>();

			TryCommit();
		}

		/// <summary>
		/// The first stored object of a root type, as 3.3 took it, or a new one, stored unless the file is
		/// only read, if the file has none.
		/// </summary>
		T LoadRoot<T>() where T : AObjects, new()
		{
			T root = FirstRoot(_db.Query<T>(typeof(T)), _path);
			if (root == null)
			{
				root = new T();
				if (!_readOnly)
				{
					_db.Store(root);
				}
			}
			// a root db4o loads is not activated: its list of children stays null until a getter
			// activates it, and Add() locks that list first (3.3 got away with it because App and the
			// web interface read every root at start)
			root.Activate(ActivationPurpose.Read);
			return root;
		}

		/// <summary>
		/// The first object a root query found, or null if the file has none. A root that is there but
		/// can not be read throws: 3.3 replaced it with an empty one (it caught db4o's errors, which also
		/// say "no object"), and the import would keep that empty list as XG's data.
		/// </summary>
		internal static T FirstRoot<T>(IList<T> aFound, string aPath) where T : class
		{
			if (aFound.Count == 0)
			{
				return null;
			}
			T root = aFound[0];
			if (root == null)
			{
				throw new InvalidOperationException(aPath + " has a " + typeof(T).Name + " that db4o can not read");
			}
			return root;
		}

		/// <summary>
		/// Commits shortly after a change, so that a burst of changes is stored with one commit.
		/// </summary>
		void TryCommit()
		{
			lock (_lock)
			{
				if (_readOnly)
				{
					return;
				}
				if (!_commitPending)
				{
					_commitPending = true;
					_commitTimer.Change(CommitDelayMilliseconds, Timeout.Infinite);
				}
			}
		}

		void CommitPending(object aState)
		{
			// an exception escaping a timer thread would end XG
			try
			{
				lock (_lock)
				{
					if (!_commitPending)
					{
						return;
					}
					_commitPending = false;
					_db.Commit();
				}
			}
			catch (DatabaseClosedException) {}
			catch (ObjectDisposedException) {}
			catch (Exception ex)
			{
				Log.Error("CommitPending()", ex);
			}
		}

		#endregion
	}
}
