//
//  AllowedHosts.cs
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
using System.Net;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The Allowed Hosts, as the *arr apps have them (ASP.NET's host filtering): the names and
	/// addresses XG answers under. A request with another Host header gets a 400, which stops DNS
	/// rebinding: a page whose name was pointed at XG sends its own name. Empty or * for any host;
	/// *.example.com for every name below example.com (not example.com itself).
	/// </summary>
	public static class AllowedHosts
	{
		public const int MaxEntries = 50;

		/// <summary>the entry that allows any host</summary>
		public const string Any = "*";

		const string Wildcard = "*.";

		/// <summary>
		/// An entry as it is compared: a name in lower case without a trailing dot (xg, localhost,
		/// xg.example.com) or an address as IPAddress writes it, IPv6 without brackets; null and the
		/// reason for anything else.
		/// </summary>
		public static string Normalize(string aEntry, out string aError)
		{
			aError = null;
			string entry = (aEntry ?? "").Trim();
			if (entry == Any)
			{
				return Any;
			}
			if (entry.StartsWith(Wildcard, StringComparison.Ordinal))
			{
				string below = Normalize(entry.Substring(Wildcard.Length), out aError);
				if (below == null || below == Any || Address(below) != null)
				{
					aError = "is not a wildcard like *.example.com";
					return null;
				}
				return Wildcard + below;
			}
			string address = Address(entry);
			if (address != null)
			{
				return address;
			}
			string name = HostName.Syntax(entry, out aError);
			if (name != null && name.Split('.').Last().All(char.IsDigit))
			{
				name = null;
			}
			if (name == null)
			{
				aError = "is not a host name like xg or xg.example.com, *.example.com, an IP address (without a port or a scheme) or *";
			}
			return name;
		}

		// an IPv4 or IPv6 literal, IPv6 bare or in brackets
		static string Address(string aText)
		{
			string text = aText;
			if (text.StartsWith("[", StringComparison.Ordinal) && text.EndsWith("]", StringComparison.Ordinal))
			{
				text = text.Substring(1, text.Length - 2);
				if (!text.Contains(":"))
				{
					return null;
				}
			}
			IPAddress address;
			return IpNetwork.TryParseAddress(text, out address) ? address.ToString() : null;
		}

		/// <summary>
		/// The entries of a list without repeats; aInvalid gets each that is wrong, with the reason.
		/// </summary>
		public static List<string> ParseList(IEnumerable<string> aEntries, List<string> aInvalid)
		{
			var hosts = new List<string>();
			foreach (string entry in aEntries.Select(e => (e ?? "").Trim()).Where(e => e.Length > 0))
			{
				string error;
				string host = Normalize(entry, out error);
				if (host == null)
				{
					aInvalid.Add("'" + entry + "' " + error);
				}
				else if (!hosts.Contains(host))
				{
					hosts.Add(host);
				}
			}
			return hosts;
		}

		/// <summary>
		/// The host of a Host header as the entries are written: without the port, in lower case,
		/// without a trailing dot; an IPv6 literal without its brackets. Null for an empty one.
		/// </summary>
		public static string OfHost(string aHost)
		{
			string host = (aHost ?? "").Trim();
			if (host.StartsWith("[", StringComparison.Ordinal))
			{
				int end = host.IndexOf(']');
				string rest = end > 0 ? host.Substring(end + 1) : null;
				// after the brackets only a port: [::1]x is no host
				if (rest == null || (rest.Length > 0 && (rest[0] != ':' || rest.Length == 1 || !rest.Skip(1).All(char.IsDigit))))
				{
					return null;
				}
				return Address(host.Substring(0, end + 1)) ?? host.Substring(0, end + 1).ToLowerInvariant();
			}
			int colon = host.LastIndexOf(':');
			if (colon >= 0)
			{
				host = host.Substring(0, colon);
			}
			host = host.TrimEnd('.').ToLowerInvariant();
			if (host.Length == 0)
			{
				return null;
			}
			return Address(host) ?? host;
		}

		/// <summary>whether the list allows any host: empty, or with *</summary>
		public static bool AllowsAny(ICollection<string> aAllowed)
		{
			return aAllowed == null || aAllowed.Count == 0 || aAllowed.Contains(Any);
		}

		/// <summary>
		/// Whether XG answers a request with this Host header. A request without one (HTTP/1.0) is
		/// answered, as ASP.NET's host filtering does.
		/// </summary>
		public static bool Allows(ICollection<string> aAllowed, string aHost)
		{
			if (AllowsAny(aAllowed) || string.IsNullOrWhiteSpace(aHost))
			{
				return true;
			}
			string host = OfHost(aHost);
			if (host == null)
			{
				return false;
			}
			return aAllowed.Any(entry => entry == host ||
				(entry.StartsWith(Wildcard, StringComparison.Ordinal) && host.EndsWith(entry.Substring(1), StringComparison.Ordinal) && host.Length > entry.Length - 1));
		}
	}
}
