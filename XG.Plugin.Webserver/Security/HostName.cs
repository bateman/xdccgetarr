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
using System.Linq;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The spelling of a host name, for the Allowed Hosts.
	/// </summary>
	public static class HostName
	{
		public const int MaxLength = 253;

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
				aError = "is not a host name like xg.example.com (letters, digits, hyphens and dots, without a port or a scheme, at most " + MaxLength + " characters)";
				return null;
			}
			var labels = name.Split('.');
			if (labels.Any(l => l.Length == 0 || l.Length > 63 || l.StartsWith("-", StringComparison.Ordinal) || l.EndsWith("-", StringComparison.Ordinal)))
			{
				aError = "is not a host name like xg.example.com (each part between the dots 1 to 63 letters, digits or hyphens, no hyphen at either end)";
				return null;
			}
			return name;
		}
	}
}
