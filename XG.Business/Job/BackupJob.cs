//
//  BackupJob.cs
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
using System.Linq;
using log4net;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Plugin;

namespace XG.Business.Job
{
	/// <summary>
	/// The scheduled backups, as Sonarr's: every Backup Interval days, the scheduled ones older than
	/// Backup Retention days deleted first; the first at the first check. Checked FirstCheck
	/// after the start, as Sonarr runs an overdue task at its start, then every CheckInterval,
	/// so a changed setting counts at once and a restart does not start the interval again.
	/// In System → Tasks it is Backup, with the Backup Interval; a run from there makes a
	/// manual backup, as Sonarr's.
	/// </summary>
	public class BackupJob : ITaskJob
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(BackupJob));

		public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

		// soon after the start, as Sonarr's overdue tasks, but after the start's own work
		public static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1);

		public Backups Backups { get; set; }

		public bool Executed { get; private set; }

		public void Execute()
		{
			Executed = Run(Backups, DateTime.UtcNow, Settings.Default.BackupInterval, Settings.Default.BackupRetention);
		}

		public void ExecuteOnDemand()
		{
			if (Backups == null)
			{
				throw new InvalidOperationException("XG has no store to back up");
			}
			var file = Backups.Create(BackupType.Manual);
			Log.Info("ExecuteOnDemand() made " + file.Name);
			Executed = true;
		}

		public static TimeSpan Interval(int aIntervalDays)
		{
			return TimeSpan.FromDays(Math.Clamp(aIntervalDays, 1, 7));
		}

		/// <summary>when the next scheduled backup is due, as IsDue decides it; null: now</summary>
		public static DateTime? DueUtc(Backups aBackups, int aIntervalDays)
		{
			if (aBackups == null)
			{
				return null;
			}
			var newest = aBackups.List().Where(f => f.Type == BackupType.Scheduled).Select(f => (DateTime?) f.Time).FirstOrDefault();
			return newest.HasValue ? newest.Value + Interval(aIntervalDays) : (DateTime?)null;
		}

		/// <returns>whether it made a backup</returns>
		public static bool Run(Backups aBackups, DateTime aNowUtc, int aIntervalDays, int aRetentionDays)
		{
			if (aBackups == null || !aBackups.IsDue(aNowUtc, Interval(aIntervalDays)))
			{
				return false;
			}
			int deleted = aBackups.CleanupOld(Math.Clamp(aRetentionDays, 1, 90), aNowUtc);
			if (deleted > 0)
			{
				Log.Info("Run() deleted " + deleted + " scheduled backups older than " + aRetentionDays + " days");
			}
			try
			{
				aBackups.Create(BackupType.Scheduled);
			}
			catch (ObjectDisposedException)
			{
				// XG is stopping
				return false;
			}
			return true;
		}
	}
}
