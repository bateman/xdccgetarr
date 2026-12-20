//
//  FolderProbe.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// A look at a folder with a time limit, for /health and /diskspace: a folder on a network share
	/// that is gone can hang the call in the kernel, and the page asking would hang with it. The look
	/// runs on a thread of its own; while one for the same folder still hangs, no other is started.
	/// </summary>
	public static class FolderProbe
	{
		public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

		public const string NoAnswer = "The folder does not answer";

		static readonly ConcurrentDictionary<string, Task> Running = new ConcurrentDictionary<string, Task>();

		/// <summary>
		/// The result of aLook, false when it did not finish within aTimeout (or one with the same key
		/// still hangs). aLook must not throw.
		/// </summary>
		public static bool TryLook<T>(string aKey, Func<T> aLook, TimeSpan aTimeout, out T aResult)
		{
			aResult = default(T);
			Task running;
			if (Running.TryGetValue(aKey, out running) && !running.IsCompleted)
			{
				return false;
			}
			var task = Task.Factory.StartNew(aLook, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			Running[aKey] = task;
			task.ContinueWith(t => Running.TryRemove(new KeyValuePair<string, Task>(aKey, t)), TaskScheduler.Default);
			if (!task.Wait(aTimeout))
			{
				return false;
			}
			aResult = task.Result;
			return true;
		}

		public static bool TryLook<T>(string aKey, Func<T> aLook, out T aResult)
		{
			return TryLook(aKey, aLook, Timeout, out aResult);
		}
	}
}
