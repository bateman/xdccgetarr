//
//  Showcases.cs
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
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using log4net;

namespace XG.Business.Helper
{
	/// <summary>
	/// A channel whose bot listed a release.
	/// </summary>
	public class ShowcaseSource
	{
		/// <summary>the id of the network definition</summary>
		public string Network { get; set; }
		public string Host { get; set; }
		public string Channel { get; set; }
		/// <summary>the nick of the definition, a pattern</summary>
		public string Pattern { get; set; }
		/// <summary>the nick that spoke last</summary>
		public string Nick { get; set; }
		/// <summary>what the network is asked at a grab, in the spelling it was last listed with, see ReleaseLabel.Query</summary>
		public string Query { get; set; }

		/// <summary>the declared showcase it is</summary>
		[JsonIgnore]
		public string Id
		{
			get { return Network + " " + Channel + " " + Pattern; }
		}
	}

	/// <summary>
	/// A release a showcase bot listed: a name, but no packet yet.
	/// </summary>
	public class ShowcaseItem
	{
		public string Title { get; set; }

		/// <summary>tv, movies or music, see ReleaseLabel</summary>
		public string Label { get; set; }

		/// <summary>the newest day a bot wrote before the name, in the time zone of the machine</summary>
		public DateTime Posted { get; set; }

		public DateTime FirstHeard { get; set; }
		public DateTime LastHeard { get; set; }

		/// <summary>replaced and never changed, so a copy of the item can keep it</summary>
		public List<ShowcaseSource> Sources { get; set; }

		/// <summary>no pack was found: not offered until then</summary>
		public DateTime HiddenUntil { get; set; }

		/// <summary>the grabs in a row without a pack and without an answer of every network</summary>
		public int Attempts { get; set; }

		/// <summary>since when it is in the feed: first heard, or not hidden any more</summary>
		[JsonIgnore]
		public DateTime Since
		{
			get { return HiddenUntil > FirstHeard ? HiddenUntil : FirstHeard; }
		}

		/// <summary>the words of the title, one item for each (ReleaseLabel.KeyOf)</summary>
		[JsonIgnore]
		public string Key { get; internal set; }

		/// <summary>made from the key, so it stays the same over restarts and is no packet's</summary>
		[JsonIgnore]
		public Guid Guid { get; internal set; }

		/// <summary>held by the grab that looks for the pack</summary>
		[JsonIgnore]
		public object Gate { get; private set; }

		public ShowcaseItem()
		{
			Gate = new object();
			Sources = new List<ShowcaseSource>();
		}

		internal ShowcaseItem Copy()
		{
			return (ShowcaseItem) MemberwiseClone();
		}
	}

	/// <summary>
	/// What the showcase bots of the network definitions listed. The IRC plugin writes it, the
	/// webserver plugin offers it in the RSS feed. Kept in showcase.json, so that a restart
	/// neither changes the order of the feed nor offers again what no bot has. Thread safe.
	/// </summary>
	public class Showcases
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string FileName = "showcase.json";

		/// <summary>changes how many days after its date an item is offered</summary>
		public const string DaysVariable = "XG_SHOWCASE_DAYS";
		public const int DefaultDays = 7;

		/// <summary>anyone can take the nick of a bot and post lines</summary>
		public const int MaxItems = 20000;

		/// <summary>the new items of one showcase in an hour: more than a bot lists of its last days after a join</summary>
		public const int MaxNewPerHour = 500;

		/// <summary>a full store is a few MB</summary>
		const long MaxFileBytes = 100L * 1024 * 1024;

		/// <summary>a bot that does not list an item for this long has taken it off</summary>
		public static readonly TimeSpan Unheard = TimeSpan.FromDays(3);
		static readonly TimeSpan HiddenAfterAnswer = TimeSpan.FromHours(24);
		// the bots and xdcc.eu are not asked the same again for 6 hours, so asking earlier is no use
		static readonly TimeSpan HiddenAfterAttempts = TimeSpan.FromHours(6);
		public const int MaxAttempts = 3;
		static readonly TimeSpan SaveInterval = TimeSpan.FromMinutes(5);

		static readonly Guid Namespace = new Guid("6f0b7c0e-5f0e-4f43-9d0c-1a4c7f0f5b52");

		static volatile Showcases _current;

		/// <summary>
		/// Set by the IRC plugin while it runs and a network definition has showcases, else null.
		/// </summary>
		public static Showcases Current
		{
			get { return _current; }
			set { _current = value; }
		}

		readonly string _path;
		readonly int _days;
		readonly Func<DateTime> _now;
		readonly Dictionary<Guid, ShowcaseItem> _items = new Dictionary<Guid, ShowcaseItem>();
		readonly object _lock = new object();
		readonly object _saveLock = new object();
		DateTime _saved;

		class Hour
		{
			public DateTime Start;
			public int Items;
		}

		// by ShowcaseSource.Id, so only as many as the definitions declare
		readonly Dictionary<string, Hour> _hours = new Dictionary<string, Hour>();

		/// <param name="aPath">the file the items are kept in, read now</param>
		/// <param name="aDays">how many days after its date an item is offered</param>
		/// <param name="aNow">the UTC time</param>
		public Showcases(string aPath, int aDays, Func<DateTime> aNow = null)
		{
			_path = aPath;
			_days = aDays;
			_now = aNow ?? (() => DateTime.UtcNow);
			_saved = _now();
			Load();
		}

		/// <summary>
		/// The days of XG_SHOWCASE_DAYS, 7 when it is not set or no number from 1 to 90.
		/// </summary>
		public static int DaysFrom(string aValue)
		{
			int days;
			if (int.TryParse(aValue, out days) && days >= 1 && days <= 90)
			{
				return days;
			}
			if (!string.IsNullOrWhiteSpace(aValue))
			{
				Log.Warn(DaysVariable + " must be a number from 1 to 90, using " + DefaultDays);
			}
			return DefaultDays;
		}

		public static Guid GuidOf(string aKey)
		{
			// a version 5 UUID; those of the packets are version 4
			var bytes = SHA1.HashData(Namespace.ToByteArray(true).Concat(Encoding.UTF8.GetBytes(aKey)).ToArray());
			bytes[6] = (byte) ((bytes[6] & 0x0f) | 0x50);
			bytes[8] = (byte) ((bytes[8] & 0x3f) | 0x80);
			return new Guid(bytes.AsSpan(0, 16), true);
		}

		DateTime Today
		{
			get { return _now().ToLocalTime().Date; }
		}

		/// <summary>
		/// A date too long ago to be offered.
		/// </summary>
		public bool IsOld(DateTime aPosted)
		{
			return aPosted < Today.AddDays(-_days);
		}

		/// <summary>
		/// A bot listed a release; the same one of another channel or network is one item.
		/// </summary>
		/// <param name="aPosted">the day the bot named, null when it names none</param>
		/// <returns>true for a new item</returns>
		public bool Heard(string aTitle, string aLabel, DateTime? aPosted, ShowcaseSource aSource)
		{
			string key = ReleaseLabel.KeyOf(aTitle);
			var guid = GuidOf(key);
			DateTime now = _now();
			bool added = false;
			bool save;
			lock (_lock)
			{
				ShowcaseItem item;
				if (!_items.TryGetValue(guid, out item))
				{
					if (!MayAdd(aSource, now))
					{
						return false;
					}
					MakeRoom(now);
					item = new ShowcaseItem { Key = key, Guid = guid, Title = aTitle, Label = aLabel, Posted = aPosted ?? Today, FirstHeard = now };
					_items.Add(guid, item);
					added = true;
				}
				if (aPosted > item.Posted)
				{
					if (IsOld(item.Posted))
					{
						// posted again after it had left the feed: new there
						item.FirstHeard = now;
					}
					item.Posted = aPosted.Value;
				}
				item.LastHeard = now;
				// the last spelling and not the first: one posted with the bot's nick must not decide for good how the bots are asked.
				// One per declared showcase, or a pattern of many nicks would make the list grow
				if (!item.Sources.Any(s => s.Id == aSource.Id && s.Nick == aSource.Nick && s.Query == aSource.Query))
				{
					int known = item.Sources.FindIndex(s => s.Id == aSource.Id);
					item.Sources = known < 0 ? item.Sources.Append(aSource).ToList() : item.Sources.Select((s, i) => i == known ? aSource : s).ToList();
				}
				save = now - _saved >= SaveInterval;
				if (save)
				{
					_saved = now;
				}
			}
			if (save)
			{
				Save();
			}
			return added;
		}

		// anyone can take the nick of the bot: whatever is posted then must not push everything else out of the feed
		bool MayAdd(ShowcaseSource aSource, DateTime aNow)
		{
			Hour hour;
			if (!_hours.TryGetValue(aSource.Id, out hour) || aNow - hour.Start >= TimeSpan.FromHours(1))
			{
				hour = _hours[aSource.Id] = new Hour { Start = aNow };
			}
			hour.Items++;
			if (hour.Items == MaxNewPerHour + 1)
			{
				Log.Warn("Showcase: more than " + MaxNewPerHour + " new releases in an hour from " + aSource.Id + ", the others are left out until " + hour.Start.AddHours(1).ToLocalTime().ToString("HH:mm"));
			}
			return hour.Items <= MaxNewPerHour;
		}

		void MakeRoom(DateTime aNow)
		{
			if (_items.Count < MaxItems)
			{
				return;
			}
			RemoveUnheard(aNow);
			if (_items.Count >= MaxItems)
			{
				// of the showcase with the most, so that a flood of one only replaces its own
				_items.Remove(_items.Values.GroupBy(i => i.Sources[0].Id).MaxBy(g => g.Count()).MinBy(i => i.FirstHeard).Guid);
			}
		}

		void RemoveUnheard(DateTime aNow)
		{
			foreach (var guid in _items.Values.Where(i => aNow - i.LastHeard > Unheard).Select(i => i.Guid).ToList())
			{
				_items.Remove(guid);
			}
		}

		bool IsCurrent(ShowcaseItem aItem)
		{
			return !IsOld(aItem.Posted) && _now() - aItem.LastHeard <= Unheard;
		}

		/// <summary>
		/// Copies of the items to offer now, newest first.
		/// </summary>
		public List<ShowcaseItem> Offered()
		{
			lock (_lock)
			{
				DateTime now = _now();
				return _items.Values.Where(i => IsCurrent(i) && i.HiddenUntil <= now).Select(i => i.Copy()).OrderByDescending(i => i.Since).ToList();
			}
		}

		/// <summary>
		/// A copy of an item still in the feed, or only hidden from it; else null.
		/// </summary>
		public ShowcaseItem Find(Guid aGuid)
		{
			lock (_lock)
			{
				ShowcaseItem item;
				return _items.TryGetValue(aGuid, out item) && IsCurrent(item) ? item.Copy() : null;
			}
		}

		/// <summary>
		/// A grab found no pack: the item is hidden for a day when every network answered, else
		/// for the third time in a row for 6 hours.
		/// </summary>
		public void NotFound(Guid aGuid, bool aAnswered)
		{
			lock (_lock)
			{
				ShowcaseItem item;
				if (!_items.TryGetValue(aGuid, out item))
				{
					return;
				}
				item.Attempts++;
				if (aAnswered || item.Attempts >= MaxAttempts)
				{
					item.HiddenUntil = _now() + (aAnswered ? HiddenAfterAnswer : HiddenAfterAttempts);
					item.Attempts = 0;
				}
			}
		}

		/// <summary>
		/// A grab found the pack.
		/// </summary>
		public void Found(Guid aGuid)
		{
			lock (_lock)
			{
				ShowcaseItem item;
				if (_items.TryGetValue(aGuid, out item))
				{
					item.Attempts = 0;
					item.HiddenUntil = DateTime.MinValue;
				}
			}
		}

		public bool IsHidden(Guid aGuid)
		{
			lock (_lock)
			{
				ShowcaseItem item;
				return _items.TryGetValue(aGuid, out item) && item.HiddenUntil > _now();
			}
		}

		void Load()
		{
			if (!File.Exists(_path))
			{
				return;
			}
			try
			{
				if (new FileInfo(_path).Length > MaxFileBytes)
				{
					Log.Warn("Load() " + _path + " is larger than " + MaxFileBytes / 1024 / 1024 + " MB, starting without showcase items");
					return;
				}
				foreach (var element in JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(_path)).Take(MaxItems))
				{
					var item = Read(element);
					if (item != null)
					{
						_items[item.Guid] = item;
					}
				}
				RemoveUnheard(_now());
				Log.Info("Load() " + _items.Count + " showcase items");
			}
			catch (Exception ex)
			{
				// the bots list everything again
				Log.Warn("Load() can not read " + _path + ", starting without showcase items: " + ex.Message);
			}
		}

		// null for an item that is not whole, which must not break the feed or cost the others
		ShowcaseItem Read(JsonElement aElement)
		{
			ShowcaseItem item;
			try
			{
				item = aElement.Deserialize<ShowcaseItem>();
			}
			catch (JsonException)
			{
				return null;
			}
			if (item == null || item.Title == null || item.Sources == null
				|| (item.Label != ReleaseLabel.Tv && item.Label != ReleaseLabel.Movies && item.Label != ReleaseLabel.Music))
			{
				return null;
			}
			item.Sources = item.Sources.Where(s => s != null && s.Network != null && s.Host != null && s.Channel != null && s.Nick != null && s.Query != null).ToList();
			DateTime tomorrow = _now().AddDays(1);
			if (item.Sources.Count == 0 || item.Posted > Today.AddDays(1) || item.FirstHeard > tomorrow || item.LastHeard > tomorrow || item.HiddenUntil > tomorrow)
			{
				return null;
			}
			item.Key = ReleaseLabel.KeyOf(item.Title);
			item.Guid = GuidOf(item.Key);
			return item;
		}

		/// <summary>
		/// Writes a temporary file first and swaps it in, so an interrupted write leaves the old one.
		/// </summary>
		public void Save()
		{
			lock (_saveLock)
			{
				List<ShowcaseItem> items;
				lock (_lock)
				{
					RemoveUnheard(_now());
					items = _items.Values.Select(i => i.Copy()).ToList();
				}
				try
				{
					File.WriteAllBytes(_path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(items));
					File.Move(_path + ".tmp", _path, true);
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					Log.Warn("Save() can not write " + _path + ": " + ex.Message);
				}
			}
		}
	}
}
