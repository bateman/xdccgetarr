// 
//  AObject.cs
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
using XG.Extensions;

namespace XG.Model.Domain
{
	public abstract class AObject
	{
		#region EVENTS

		public event EventHandler<EventArgs<AObject>> OnEnabledChanged = delegate {};

		protected void FireEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			OnEnabledChanged(aSender, aEventArgs);
		}

		public event EventHandler<EventArgs<AObject, string[]>> OnChanged = delegate {};

		protected void FireChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			OnChanged(aSender, aEventArgs);
		}

		#endregion

		#region PROPERTIES

		protected T GetProperty<T>(ref T field)
		{
			return field;
		}

		protected bool SetProperty<T>(ref T field, T value, string aName)
		{
			if (!EqualityComparer<T>.Default.Equals(field, value))
			{
				if (_modifiedFields == null)
				{
					_modifiedFields = new List<string>();
				}
				_modifiedFields.Add(aName);
				field = value;
				MarkDirty();
				return true;
			}
			return false;
		}

		Guid _parentGuid;

		public Guid ParentGuid
		{
			get { return GetProperty(ref _parentGuid); }
		}

		AObject _parent;

		public AObject Parent
		{
			get { return GetProperty(ref _parent); }
			set
			{
				if (_parent != value)
				{
					_parent = value;
					_parentGuid = _parent != null ? _parent.Guid : Guid.Empty;
				}
			}
		}

		Guid _guid;

		public Guid Guid
		{
			get
			{
				return _guid;
			}
			set
			{
				_guid = value;
			}
		}

		string _name;

		public virtual string Name
		{
			get { return GetProperty(ref _name); }
			set { SetProperty(ref _name, value, "Name"); }
		}

		[Transient]
		List<string> _modifiedFields;

		public bool Commit()
		{
			try
			{
				if (_modifiedFields != null && _modifiedFields.Count > 0)
				{
					FireChanged(this, new EventArgs<AObject, string[]>(this, _modifiedFields.ToArray()));
					_modifiedFields = new List<string>();
					return true;
				}
			}
			catch(Exception)
			{
				return false;
			}
			return false;
		}

		[Transient]
		bool _connected;

		public virtual bool Connected
		{
			get { return GetProperty(ref _connected); }
			set
			{
				SetProperty(ref _connected, value, "Connected");

				if (_connected)
				{
					_connectedTime = DateTime.Now;
					MarkDirty();
				}
			}
		}

		DateTime _connectedTime = DateTime.MinValue.ToUniversalTime();

		public DateTime ConnectedTime
		{
			get { return GetProperty(ref _connectedTime); }
		}

		bool _enabled;

		public bool Enabled
		{
			get { return GetProperty(ref _enabled); }
			set
			{
				if (_enabled != value)
				{
					_enabled = value;

					if (_enabled)
					{
						_enabledTime = DateTime.Now;
					}
					MarkDirty();
					FireEnabledChanged(this, new EventArgs<AObject>(this));
				}
			}
		}

		DateTime _enabledTime = DateTime.MinValue.ToUniversalTime();

		public DateTime EnabledTime
		{
			get { return GetProperty(ref _enabledTime); }
		}

		#endregion

		#region CONSTRUCTOR

		protected AObject()
		{
			Guid = Guid.NewGuid();
			Name = "";
			Connected = false;
			Enabled = false;
			_modifiedFields = new List<string>();
		}

		#endregion

		#region HELPER

		public override string ToString()
		{
			return GetType().Name + "|" + Name;
		}

		public override int GetHashCode()
		{
			return Guid.GetHashCode();
		}

		#endregion

		#region STORE

		/// <summary>
		/// Tells the root of the tree (Servers, Files, Searches, ApiKeys) that a field of this object was
		/// written, Commit() or not, for the SQLite store (XG.DB.SqliteStore) to write it. Called after
		/// the write, never before it.
		/// </summary>
		protected void MarkDirty()
		{
			AObject root = this;
			while (root._parent != null)
			{
				root = root._parent;
			}
			var objects = root as AObjects;
			if (objects != null)
			{
				objects.FireWritten(this);
			}
		}

		#endregion
	}
}
