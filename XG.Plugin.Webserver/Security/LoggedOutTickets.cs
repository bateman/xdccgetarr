//
//  LoggedOutTickets.cs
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
using System.Linq;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The logins of a logout, by the id of their ticket, until the last renewal of it made before the
	/// logout could have expired (the logout + TicketLifetime): a copy of the cookie, renewed or not,
	/// logs in no more. In memory, as XG keeps no sessions: a restart forgets them (a copy kept by
	/// then works again until its 7 days are over). At most MaxEntries: the expired go first, then
	/// the soonest to expire.
	/// </summary>
	public sealed class LoggedOutTickets
	{
		public const int MaxEntries = 10000;

		readonly Dictionary<string, long> _expires = new Dictionary<string, long>();

		public void Add(Ticket aTicket, DateTime aNow)
		{
			long now = new DateTimeOffset(DateTime.SpecifyKind(aNow, DateTimeKind.Utc)).ToUnixTimeSeconds();
			lock (_expires)
			{
				if (_expires.Count >= MaxEntries)
				{
					foreach (var expired in _expires.Where(e => e.Value <= now).Select(e => e.Key).ToList())
					{
						_expires.Remove(expired);
					}
					if (_expires.Count >= MaxEntries)
					{
						_expires.Remove(_expires.MinBy(e => e.Value).Key);
					}
				}
				// a copy renewed before the logout expires by then at the latest
				_expires[aTicket.Id] = now + (long)WebCredentials.TicketLifetime.TotalSeconds;
			}
		}

		public bool Contains(Ticket aTicket)
		{
			lock (_expires)
			{
				return _expires.ContainsKey(aTicket.Id);
			}
		}

		public int Count
		{
			get { lock (_expires) { return _expires.Count; } }
		}
	}
}
