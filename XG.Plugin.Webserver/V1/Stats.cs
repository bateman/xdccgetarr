//
//  Stats.cs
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
using System.Globalization;
using System.Linq;
using XG.DB;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// GET /stats: the samples Job.StatsSampler keeps, for a range of at most MaxRange.
	/// </summary>
	public static class Stats
	{
		/// <summary>
		/// The month view (30 days) and a bit: 35 days are about 10,000 samples, a few MB of JSON.
		/// </summary>
		public static readonly TimeSpan MaxRange = TimeSpan.FromDays(35);

		public static readonly TimeSpan DefaultRange = TimeSpan.FromDays(1);

		// 9999-12-31T23:59:59Z, the last second a DateTime holds
		const long MaxUnixSeconds = 253402300799L;

		static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		/// <summary>
		/// Reads from and to, unix seconds or ISO 8601 (UTC unless it says otherwise). Without to it is
		/// aNow, without from a day before to.
		/// </summary>
		/// <returns>the error, null if the range is fine</returns>
		public static string ParseRange(string aFrom, string aTo, DateTime aNow, out DateTime aFromTime, out DateTime aToTime)
		{
			aFromTime = DateTime.MinValue;
			aToTime = aNow.ToUniversalTime();
			if (!string.IsNullOrWhiteSpace(aTo) && !ParseTime(aTo, out aToTime))
			{
				return "to must be unix seconds or an ISO 8601 date";
			}
			if (string.IsNullOrWhiteSpace(aFrom))
			{
				aFromTime = aToTime - DefaultRange;
			}
			else if (!ParseTime(aFrom, out aFromTime))
			{
				return "from must be unix seconds or an ISO 8601 date";
			}
			if (aFromTime > aToTime)
			{
				return "from must not be after to";
			}
			if (aToTime - aFromTime > MaxRange)
			{
				return "the range must not be longer than " + MaxRange.TotalDays + " days";
			}
			return null;
		}

		static bool ParseTime(string aValue, out DateTime aTime)
		{
			aTime = DateTime.MinValue;
			string value = aValue.Trim();
			long seconds;
			if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out seconds))
			{
				if (seconds < 0 || seconds > MaxUnixSeconds)
				{
					return false;
				}
				aTime = Epoch.AddSeconds(seconds);
				return true;
			}
			// a date needs at least yyyy-MM-dd: DateTime would read "5" or "May" too
			if (value.Length < 10 || !char.IsDigit(value[0]))
			{
				return false;
			}
			// nothing before 1970: there are no samples, and a default range before it would not exist
			return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out aTime) && aTime >= Epoch;
		}

		public static StatsResource Create(IEnumerable<Snapshot> aSnapshots, DateTime aFrom, DateTime aTo, DateTime? aFirstSample = null)
		{
			return new StatsResource
			{
				From = aFrom,
				To = aTo,
				FirstSample = aFirstSample,
				IntervalSeconds = (int)global::XG.Business.Job.StatsSampler.Interval.TotalSeconds,
				Samples = aSnapshots.Select(s => new StatsSampleResource
				{
					Time = s.Time,
					BytesReceived = s.BytesReceived,
					BotsOnline = s.BotsOnline,
					Packets = s.Packets,
					Networks = s.Networks.Select(n => new StatsNetworkResource { Guid = n.Server, Name = n.Name, Connected = n.Connected }).ToList()
				}).ToList()
			};
		}
	}

	public class StatsResource
	{
		public DateTime From { get; set; }
		public DateTime To { get; set; }
		/// <summary>seconds between two samples while XG runs; a longer gap is time XG was off</summary>
		public int IntervalSeconds { get; set; }
		/// <summary>the oldest sample kept, in any range; null without any: XG was not off before it, it did not sample yet</summary>
		public DateTime? FirstSample { get; set; }
		public List<StatsSampleResource> Samples { get; set; }
	}

	public class StatsSampleResource
	{
		public DateTime Time { get; set; }
		/// <summary>bytes received since the sample before</summary>
		public Int64 BytesReceived { get; set; }
		public int BotsOnline { get; set; }
		public int Packets { get; set; }
		/// <summary>the networks enabled at the time; a disabled one is missing</summary>
		public List<StatsNetworkResource> Networks { get; set; }
	}

	public class StatsNetworkResource
	{
		public Guid Guid { get; set; }
		public string Name { get; set; }
		public bool Connected { get; set; }
	}
}
