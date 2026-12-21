//
//  HostName.cs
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
	/// The Trusted Host Names: names XG is opened under (xg.home.lan) for which the trusted networks
	/// skip the login as for an address, localhost or a name without dots. Exact names only, no
	/// wildcards: each one is a name whose DNS the owner controls.
	/// </summary>
	public static class HostName
	{
		public const int MaxNames = 20;
		public const int MaxLength = 253;

		/// <summary>
		/// The name of an entry, in lower case and without a trailing dot; null and the reason
		/// when it is no host name with a dot, or one that passes anyway (an address, localhost).
		/// </summary>
		public static string Normalize(string aEntry, out string aError)
		{
			string name = Syntax(aEntry, out aError);
			if (name == null)
			{
				return null;
			}
			if (name.Split('.').Last().All(c => c >= '0' && c <= '9'))
			{
				aError = "is an address, which skips the login already";
				return null;
			}
			if (Caller.IsLocalHostName(name))
			{
				aError = "has no dot or is localhost, which skips the login already";
				return null;
			}
			return name;
		}

		/// <summary>
		/// The name of an entry, in lower case and without a trailing dot, when it is spelled as a
		/// host name (a name without dots and an address like 10.0.0.1 too); null and the reason when not.
		/// </summary>
		public static string Syntax(string aEntry, out string aError)
		{
			aError = null;
			string name = (aEntry ?? "").Trim();
			if (name.EndsWith(".", StringComparison.Ordinal))
			{
				name = name.Substring(0, name.Length - 1);
			}
			name = name.ToLowerInvariant();
			if (name.Length == 0 || name.Length > MaxLength || !name.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '.'))
			{
				aError = "is not a host name like xg.home.lan (letters, digits, hyphens and dots, without a port or a scheme, at most " + MaxLength + " characters)";
				return null;
			}
			var labels = name.Split('.');
			if (labels.Any(l => l.Length == 0 || l.Length > 63 || l.StartsWith("-", StringComparison.Ordinal) || l.EndsWith("-", StringComparison.Ordinal)))
			{
				aError = "is not a host name like xg.home.lan (each part between the dots 1 to 63 letters, digits or hyphens, no hyphen at either end)";
				return null;
			}
			return name;
		}

		/// <summary>
		/// The names of a list, without repeats; aInvalid gets each entry that is no name, with the reason.
		/// </summary>
		public static List<string> ParseList(IEnumerable<string> aEntries, List<string> aInvalid)
		{
			var names = new List<string>();
			foreach (string entry in aEntries.Select(e => (e ?? "").Trim()).Where(e => e.Length > 0))
			{
				string error;
				string name = Normalize(entry, out error);
				if (name == null)
				{
					aInvalid.Add("'" + entry + "' " + error);
				}
				else if (!names.Contains(name))
				{
					names.Add(name);
				}
			}
			return names;
		}

		/// <summary>
		/// The name of a Host header, without the port and a trailing dot; null for an IPv6 literal
		/// or an empty one.
		/// </summary>
		public static string OfHost(string aHost)
		{
			string host = (aHost ?? "").Trim();
			if (host.Length == 0 || host.StartsWith("[", StringComparison.Ordinal))
			{
				return null;
			}
			int colon = host.LastIndexOf(':');
			if (colon >= 0)
			{
				host = host.Substring(0, colon);
			}
			host = host.TrimEnd('.');
			return host.Length == 0 ? null : host;
		}
	}
}
