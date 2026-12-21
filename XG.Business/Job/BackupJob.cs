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
using log4net;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Plugin;

namespace XG.Business.Job
{
	/// <summary>
	/// The scheduled backups, as Sonarr's: every Backup Interval days, the scheduled ones older than
	/// Backup Retention days deleted first. Checked every CheckInterval, so a changed setting counts
	/// at once and a restart does not start the interval again.
	/// </summary>
	public class BackupJob : IJob
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(BackupJob));

		public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

		public Backups Backups { get; set; }

		public DateTime StartTime { get; set; }

		public void Execute()
		{
			Run(Backups, DateTime.UtcNow, StartTime, Settings.Default.BackupInterval, Settings.Default.BackupRetention);
		}

		/// <returns>whether it made a backup</returns>
		public static bool Run(Backups aBackups, DateTime aNowUtc, DateTime aStartUtc, int aIntervalDays, int aRetentionDays)
		{
			if (aBackups == null || !aBackups.IsDue(aNowUtc, TimeSpan.FromDays(Math.Clamp(aIntervalDays, 1, 7)), aStartUtc))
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
