// 
//  AWorker.cs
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
using System.Reflection;
using System.Threading;
using log4net;
using System.Collections.Generic;

namespace XG.Plugin
{
	public abstract class AWorker : ANotificationSender
	{
		#region VARIABLES

		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		bool _allowRunning;
		protected bool AllowRunning
		{
			get { return _allowRunning; }
		}

		public Scheduler Scheduler { get; set; }

		// name and group of the jobs this worker added, removed again by Stop()
		readonly HashSet<Tuple<string, string>> _scheduledJobs = new HashSet<Tuple<string, string>>();

		#endregion

		#region FUNCTIONS

		// an unhandled exception in any thread ends the whole process under Mono
		void RunSafely()
		{
			try
			{
				StartRun();
			}
			catch (ThreadAbortException)
			{
				// this is ok
			}
			catch (Exception ex)
			{
				Log.Fatal("StartRun() " + Thread.CurrentThread.Name, ex);
			}
		}

		public void Start(string aName, bool aNewThread = true)
		{
			_allowRunning = true;
			try
			{
				if (aNewThread)
				{
					var thread = new Thread(RunSafely);
					thread.Name = aName;
					thread.Start();
				}
				else
				{
					StartRun();
				}
			}
			catch (ThreadAbortException)
			{
				// this is ok
			}
			catch (Exception ex)
			{
				Log.Fatal("Start()", ex);
			}
		}

		protected virtual void StartRun() {}

		public void Stop()
		{
			_allowRunning = false;
			try
			{
				StopRun();
			}
			catch (Exception ex)
			{
				Log.Fatal("Stop()", ex);
			}

			RemoveAllJobs();
		}

		protected virtual void StopRun() {}

		public void AddRepeatingJob(Type aType, string aName, string aGroup, int aSecondsToSleep, params JobItem[] aItems)
		{
			AddJob(aType, aName, aGroup, TimeSpan.Zero, TimeSpan.FromSeconds(aSecondsToSleep), aItems);
		}

		/// <summary>
		/// A job that runs first after aFirstRun, then every aInterval.
		/// </summary>
		public void AddRepeatingJob(Type aType, string aName, string aGroup, TimeSpan aFirstRun, TimeSpan aInterval, params JobItem[] aItems)
		{
			AddJob(aType, aName, aGroup, aFirstRun, aInterval, aItems);
		}

		public void AddFutureJob(Type aType, string aName, string aGroup, int aRunInSeconds, params JobItem[] aItems)
		{
			AddJob(aType, aName, aGroup, TimeSpan.FromSeconds(aRunInSeconds), null, aItems);
		}

		void AddJob(Type aType, string aName, string aGroup, TimeSpan aFirstRun, TimeSpan? aInterval, JobItem[] aItems)
		{
			if (!Scheduler.Add(aType, aName, aGroup, aFirstRun, aInterval, aItems))
			{
				if (Scheduler.IsShutdown)
				{
					// XG is stopping: a disconnect must not schedule its reconnect
					return;
				}
				Log.Error("AddJob(" + aType.Name + ", " + aName + ", " + aGroup + ") already exists");
				return;
			}
			Log.Info("AddJob(" + aType.Name + ", " + aName + ", " + aGroup + ")");

			lock (_scheduledJobs)
			{
				_scheduledJobs.Add(Tuple.Create(aName, aGroup));
			}
		}

		public void RemoveAllJobs()
		{
			lock (_scheduledJobs)
			{
				foreach (var job in _scheduledJobs)
				{
					Scheduler.Remove(job.Item1, job.Item2);
				}
				_scheduledJobs.Clear();
			}
		}

		#endregion
	}
}
