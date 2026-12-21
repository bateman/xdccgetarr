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
using System.Threading;
using System.Threading.Tasks;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// How many password hashes run at once. Anyone who reaches the login or Basic can make XG hash
	/// (220,000 iterations each): without a limit a flood of guesses takes every core. A check waits
	/// for a slot without holding a thread, and one that gets none in time fails as a wrong password.
	/// </summary>
	public sealed class HashGate
	{
		/// <summary>the one every check of the web password goes through</summary>
		public static readonly HashGate Default = new HashGate(2, TimeSpan.FromSeconds(5));

		readonly SemaphoreSlim _slots;

		public HashGate(int aSlots, TimeSpan aTimeout)
		{
			_slots = new SemaphoreSlim(aSlots, aSlots);
			Timeout = aTimeout;
		}

		/// <summary>how long a check waits for a slot; tests shorten it</summary>
		public TimeSpan Timeout { get; set; }

		/// <summary>
		/// aHash in a slot, on the caller's thread once it has one; false without a slot in time.
		/// </summary>
		public async Task<bool> Run(Func<bool> aHash)
		{
			if (!await _slots.WaitAsync(Timeout).ConfigureAwait(false))
			{
				return false;
			}
			try
			{
				return aHash();
			}
			finally
			{
				_slots.Release();
			}
		}
	}
}
