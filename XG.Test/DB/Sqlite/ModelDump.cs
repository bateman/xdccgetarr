//
//  ModelDump.cs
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
using System.Net;
using System.Reflection;
using Db4objects.Db4o;
using Db4objects.Db4o.Activation;
using XG.Model.Domain;

namespace XG.Test.DB.Sqlite
{
	/// <summary>
	/// Reads and writes the model's fields by reflection, independently of the store: the fields db4o
	/// stores are the ones without [Transient] (events and the tree itself aside), so a field added to
	/// the model later is checked without anybody adding it here.
	/// </summary>
	static class ModelDump
	{
		// the tree: the store keeps it as the parent GUID of a row
		static readonly string[] Structure = { "_parent", "_parentGuid", "_children" };

		// plumbing of db4o and of Commit(), neither state nor stored
		static readonly string[] Plumbing = { "_activator", "_modifiedFields" };

		static IEnumerable<FieldInfo> Fields(Type aType)
		{
			for (Type type = aType; type != null && type != typeof(object); type = type.BaseType)
			{
				foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				{
					if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
					{
						yield return field;
					}
				}
			}
		}

		public static FieldInfo[] StoredFields(Type aType)
		{
			return Fields(aType)
				.Where(field => !field.IsDefined(typeof(TransientAttribute), false) && !Structure.Contains(field.Name))
				.OrderBy(field => field.DeclaringType.Name + "." + field.Name)
				.ToArray();
		}

		public static FieldInfo[] TransientFields(Type aType)
		{
			return Fields(aType)
				.Where(field => field.IsDefined(typeof(TransientAttribute), false) && !Plumbing.Contains(field.Name))
				.ToArray();
		}

		/// <summary>
		/// One line per object, parents before children: type, GUID, parent GUID and every stored field.
		/// Only the GUID of the four roots is stored.
		/// </summary>
		public static List<string> Dump(Servers aServers, Files aFiles, Searches aSearches, ApiKeys aApiKeys)
		{
			var lines = new List<string>();
			foreach (AObjects root in new AObjects[] { aServers, aFiles, aSearches, aApiKeys })
			{
				lines.Add(root.GetType().Name + " " + root.Guid);
				foreach (var child in root.Children)
				{
					Dump(child, lines);
				}
			}
			return lines;
		}

		static void Dump(AObject aObject, List<string> aLines)
		{
			var values = StoredFields(aObject.GetType()).Select(field => field.Name + "=" + Format(field.GetValue(aObject)));
			aLines.Add(aObject.GetType().Name + " parent=" + aObject.ParentGuid + " " + string.Join(" ", values));

			var children = aObject as AObjects;
			if (children != null)
			{
				foreach (var child in children.Children)
				{
					Dump(child, aLines);
				}
			}
		}

		static string Format(object aValue)
		{
			if (aValue == null)
			{
				return "<null>";
			}
			if (aValue is DateTime)
			{
				var time = (DateTime) aValue;
				return time.Kind + ":" + time.Ticks;
			}
			return "'" + aValue + "'";
		}

		/// <summary>
		/// Gives every stored field of the object a value of its own, none of them the default, and
		/// every [Transient] field one that is not its default either.
		/// </summary>
		public static void Fill(AObject aObject, ref int aSeed)
		{
			var kinds = new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified };
			foreach (var field in StoredFields(aObject.GetType()))
			{
				int seed = ++aSeed;
				Type type = field.FieldType;
				object value;
				if (type == typeof(Guid))
				{
					value = Guid.NewGuid();
				}
				else if (type == typeof(string))
				{
					value = aObject.GetType().Name + field.Name + seed + " ü ✓";
				}
				else if (type == typeof(bool))
				{
					value = true;
				}
				else if (type == typeof(int))
				{
					value = 1000 + seed;
				}
				else if (type == typeof(long))
				{
					value = (seed + 1) * 10000000000L;
				}
				else if (type == typeof(DateTime))
				{
					// noon in the middle of a month, away from any change of daylight saving time
					value = new DateTime(2000 + seed % 30, 1 + seed % 12, 15, 12, seed % 60, seed % 60, kinds[seed % 3]).AddTicks(seed);
				}
				else
				{
					throw new NotSupportedException(aObject.GetType().Name + "." + field.Name + " is a " + type.Name + ": teach the test (and the store) about it");
				}
				field.SetValue(aObject, value);
			}

			foreach (var field in TransientFields(aObject.GetType()))
			{
				Type type = field.FieldType;
				object value;
				if (type == typeof(bool))
				{
					value = true;
				}
				else if (type == typeof(int) || type == typeof(long))
				{
					value = Convert.ChangeType(42, type);
				}
				else if (type.IsEnum)
				{
					value = Enum.GetValues(type).Cast<object>().Last();
				}
				else if (type == typeof(Guid))
				{
					value = Guid.NewGuid();
				}
				else if (type == typeof(IPAddress))
				{
					value = IPAddress.Loopback;
				}
				else if (type == typeof(Packet))
				{
					value = new Packet { Name = "transient" };
				}
				else if (type == typeof(File))
				{
					value = new File("transient", 1);
				}
				else
				{
					throw new NotSupportedException(aObject.GetType().Name + "." + field.Name + " is a " + type.Name + ": teach the test about it");
				}
				field.SetValue(aObject, value);
			}
		}

		/// <summary>
		/// The [Transient] fields of the object that do not have the value of a new object.
		/// </summary>
		public static IEnumerable<string> TransientFieldsSet(AObject aObject)
		{
			AObject fresh = aObject is File ? new File("x", 1) : (AObject) Activator.CreateInstance(aObject.GetType());
			foreach (var field in TransientFields(aObject.GetType()))
			{
				if (!Equals(field.GetValue(aObject), field.GetValue(fresh)))
				{
					yield return aObject.GetType().Name + "." + field.Name + "=" + field.GetValue(aObject);
				}
			}
		}

		public static IEnumerable<AObject> All(AObjects aRoot)
		{
			foreach (var child in aRoot.Children)
			{
				yield return child;
				var children = child as AObjects;
				if (children != null)
				{
					foreach (var grandChild in All(children))
					{
						yield return grandChild;
					}
				}
			}
		}

		/// <summary>
		/// Activates every object of a tree db4o loaded, as XG's getters do one at a time, so that its
		/// fields can be read.
		/// </summary>
		public static void ActivateAll(AObjects aRoot)
		{
			aRoot.Activate(ActivationPurpose.Read);
			foreach (var child in aRoot.Children)
			{
				child.Activate(ActivationPurpose.Read);
				var children = child as AObjects;
				if (children != null)
				{
					ActivateAll(children);
				}
			}
		}

		/// <summary>
		/// Like Dump(), but through the getters XG uses: for every stored field the public property that
		/// reads it (Size for _size), and ParentGuid. Fields without one are added to aMissing.
		/// </summary>
		public static List<string> PropertyDump(Servers aServers, Files aFiles, Searches aSearches, ApiKeys aApiKeys, ISet<string> aMissing)
		{
			var lines = new List<string>();
			foreach (AObjects root in new AObjects[] { aServers, aFiles, aSearches, aApiKeys })
			{
				lines.Add(root.GetType().Name + " " + root.Guid);
				foreach (var obj in All(root))
				{
					var values = new List<string> { "ParentGuid=" + obj.ParentGuid };
					foreach (var field in StoredFields(obj.GetType()))
					{
						string name = char.ToUpperInvariant(field.Name[1]) + field.Name.Substring(2);
						PropertyInfo property = null;
						for (Type type = obj.GetType(); type != null && property == null; type = type.BaseType)
						{
							property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
						}
						if (property == null)
						{
							aMissing.Add(field.DeclaringType.Name + "." + field.Name);
							continue;
						}
						values.Add(name + "=" + Format(property.GetValue(obj, null)));
					}
					lines.Add(obj.GetType().Name + " " + string.Join(" ", values));
				}
			}
			return lines;
		}
	}
}
