//
//  HashGate.cs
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
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>What a check of the web password found.</summary>
	public enum PasswordCheck
	{
		/// <summary>right, as the hash says: clears the address's failures</summary>
		Right,
		/// <summary>right, as a Basic header verified before: neither hashed nor clearing the failures</summary>
		Remembered,
		/// <summary>wrong: counted against the address</summary>
		Wrong,
		/// <summary>no slot in time, because of the others' checks: failed, but not counted</summary>
		Busy,
		/// <summary>a second check of an address while its first one is still going (a double submit): failed, not counted</summary>
		Repeated
	}

	public static class PasswordChecks
	{
		/// <summary>whether the password may be taken: Right or Remembered</summary>
		public static bool IsRight(this PasswordCheck aCheck)
		{
			return aCheck == PasswordCheck.Right || aCheck == PasswordCheck.Remembered;
		}
	}

	/// <summary>
	/// How many password hashes run at once. Anyone who reaches the login or Basic can make XG hash
	/// (220,000 iterations each): without a limit a flood of guesses takes every core. A check waits
	/// for a slot without holding a thread, and one that gets none in time fails. One address has one
	/// check at a time: a second one fails at once (not as a wrong password), so one address can not
	/// fill the gate.
	/// </summary>
	public sealed class HashGate
	{
		/// <summary>the one every check of the web password goes through</summary>
		public static readonly HashGate Default = new HashGate(2, TimeSpan.FromSeconds(5));

		readonly SemaphoreSlim _slots;
		readonly HashSet<string> _checking = new HashSet<string>();

		public HashGate(int aSlots, TimeSpan aTimeout)
		{
			_slots = new SemaphoreSlim(aSlots, aSlots);
			Timeout = aTimeout;
		}

		/// <summary>how long a check waits for a slot; tests shorten it</summary>
		public TimeSpan Timeout { get; set; }

		/// <summary>
		/// aHash in a slot, on the caller's thread once it has one: Right or Wrong as it answers; Repeated
		/// at once while aClient has a check going; Busy without a slot in time.
		/// </summary>
		/// <param name="aClient">the address the check is for (LoginLockout.ClientOf); null for none</param>
		public async Task<PasswordCheck> Run(string aClient, Func<bool> aHash)
		{
			if (aClient != null)
			{
				lock (_checking)
				{
					if (!_checking.Add(aClient))
					{
						return PasswordCheck.Repeated;
					}
				}
			}
			try
			{
				if (!await _slots.WaitAsync(Timeout).ConfigureAwait(false))
				{
					return PasswordCheck.Busy;
				}
				try
				{
					return aHash() ? PasswordCheck.Right : PasswordCheck.Wrong;
				}
				finally
				{
					_slots.Release();
				}
			}
			finally
			{
				if (aClient != null)
				{
					lock (_checking)
					{
						_checking.Remove(aClient);
					}
				}
			}
		}
	}
}
