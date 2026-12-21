//
//  ScheduledTask.cs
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

namespace XG.Plugin
{
	/// <summary>
	/// A job of System → Tasks that does more than Execute: what a run from the page does, and
	/// whether a scheduled run did anything (BackupJob checks every hour whether a backup is due).
	/// </summary>
	public interface ITaskJob : IJob
	{
		/// <summary>a run from System → Tasks</summary>
		void ExecuteOnDemand();

		/// <summary>false when a scheduled run found nothing to do: it is no execution of the task then</summary>
		bool Executed { get; }
	}

	/// <summary>
	/// How a listed task is shown when its job only checks whether the task is due (the backup):
	/// the task's own interval, and when it is due next; the job's next check at or after it is its
	/// next execution.
	/// </summary>
	public sealed class TaskSchedule
	{
		public Func<TimeSpan> Interval { get; set; }

		/// <summary>null: due at the next check</summary>
		public Func<DateTime?> DueUtc { get; set; }
	}

	/// <summary>
	/// A recurring job of System → Tasks, as Sonarr's ScheduledTask: what it is, how often it runs
	/// and when it ran and runs next. A copy: it does not change.
	/// </summary>
	public sealed class ScheduledTask
	{
		public int Id { get; set; }

		/// <summary>the name its runs have in the queue and that a run asks for, like Sonarr's command names</summary>
		public string TaskName { get; set; }

		public string Name { get; set; }

		public TimeSpan Interval { get; set; }

		/// <summary>when the last run started and ended, null before the first in this run of XG</summary>
		public DateTime? LastStartUtc { get; set; }
		public DateTime? LastEndUtc { get; set; }

		public TimeSpan? LastDuration
		{
			get { return LastStartUtc.HasValue && LastEndUtc.HasValue ? LastEndUtc - LastStartUtc : null; }
		}

		public DateTime? NextRunUtc { get; set; }

		/// <summary>whether it may run out of its schedule, from System → Tasks</summary>
		public bool OnDemand { get; set; }

		public bool Running { get; set; }
	}

	public enum CommandTrigger
	{
		Manual,
		Scheduled
	}

	public enum CommandStatus
	{
		Queued,
		Started,
		Completed,
		Failed
	}

	/// <summary>
	/// A run of a task, as a command of Sonarr's queue. A copy: it does not change.
	/// </summary>
	public sealed class TaskCommand
	{
		public int Id { get; set; }
		public string TaskName { get; set; }
		public string Name { get; set; }
		public CommandTrigger Trigger { get; set; }
		public CommandStatus Status { get; set; }

		/// <summary>Completed, or the error of a failed run</summary>
		public string Message { get; set; }

		public DateTime QueuedUtc { get; set; }
		public DateTime? StartedUtc { get; set; }
		public DateTime? EndedUtc { get; set; }

		public TimeSpan? Duration
		{
			get { return StartedUtc.HasValue && EndedUtc.HasValue ? EndedUtc - StartedUtc : null; }
		}

		internal TaskCommand Copy()
		{
			return (TaskCommand)MemberwiseClone();
		}
	}

	public enum RunNowResult
	{
		/// <summary>it runs in the background now</summary>
		Started,
		/// <summary>a run is going: nothing more, as Sonarr does not queue a command twice</summary>
		AlreadyRunning,
		/// <summary>the task does not run out of its schedule</summary>
		NotOnDemand,
		/// <summary>no such task</summary>
		Unknown,
		/// <summary>the scheduler did not start yet or is shut down</summary>
		Unavailable
	}
}
