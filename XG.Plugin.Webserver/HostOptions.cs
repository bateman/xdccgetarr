//
//  HostOptions.cs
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
using System.Net;
using log4net;
using XG.Config.Properties;
using XG.Plugin.Webserver.Security;

namespace XG.Plugin.Webserver
{
	/// <summary>
	/// Where the web server listens and what it calls itself, as Sonarr's Host settings: the bind
	/// address, the port, the URL base (for a reverse proxy that serves XG below a path) and the
	/// instance name. Read when the web server starts: a change waits for the next start. The
	/// Application URL is checked here too, but Connect reads it when it sends.
	/// </summary>
	public sealed class HostOptions
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(HostOptions));

		public const string AnyAddress = "*";
		public const string DefaultInstanceName = "XDCCGetarr";
		public const int MaxInstanceNameLength = 64;

		public HostOptions()
		{
			BindAddress = AnyAddress;
			UrlBase = "";
			InstanceName = DefaultInstanceName;
		}

		/// <summary>* for every interface, localhost, or an IPv4 or IPv6 address</summary>
		public string BindAddress { get; set; }

		public int Port { get; set; }

		/// <summary>empty, or a path like /xg without a slash at its end</summary>
		public string UrlBase { get; set; }

		public string InstanceName { get; set; }

		/// <summary>
		/// The options of the settings; a value edited into xg.config that is not one is logged and left at its default.
		/// </summary>
		public static HostOptions From(Settings aSettings)
		{
			var options = new HostOptions { Port = aSettings.WebserverPort };
			string error;
			string bind = NormalizeBindAddress(aSettings.BindAddress, out error);
			if (error != null)
			{
				Log.Error("From() BindAddress: " + error + ", listening on every interface");
			}
			else
			{
				options.BindAddress = bind;
			}
			string urlBase = NormalizeUrlBase(aSettings.UrlBase, out error);
			if (error != null)
			{
				Log.Error("From() UrlBase: " + error + ", serving at /");
			}
			else
			{
				options.UrlBase = urlBase;
			}
			string name = NormalizeInstanceName(aSettings.InstanceName, out error);
			if (error != null)
			{
				Log.Error("From() InstanceName: " + error);
			}
			else
			{
				options.InstanceName = name;
			}
			return options;
		}

		/// <summary>
		/// * (or empty), localhost, or an address; aError says what is wrong otherwise.
		/// </summary>
		public static string NormalizeBindAddress(string aText, out string aError)
		{
			aError = null;
			string text = (aText ?? "").Trim();
			if (text.Length == 0 || text == AnyAddress)
			{
				return AnyAddress;
			}
			if (string.Equals(text, "localhost", StringComparison.OrdinalIgnoreCase))
			{
				return "localhost";
			}
			IPAddress address;
			if (!IpNetwork.TryParseAddress(text.Trim('[', ']'), out address))
			{
				aError = "'" + Clip(text) + "' is not an IP address, localhost or *";
				return null;
			}
			return address.ToString();
		}

		/// <summary>
		/// Empty for /, else /a/path: a slash before it, none after it, only letters, digits and - . _ ~
		/// in its parts (it goes into pages and redirects unescaped).
		/// </summary>
		public static string NormalizeUrlBase(string aText, out string aError)
		{
			aError = null;
			string text = (aText ?? "").Trim().Trim('/');
			if (text.Length == 0)
			{
				return "";
			}
			var parts = text.Split('/');
			if (text.Length > 200 || parts.Any(p => p.Length == 0 || p == "." || p == ".." || !p.All(IsUnreserved)))
			{
				aError = "'" + Clip(aText.Trim()) + "' is not a path like /xg: letters, digits and - . _ ~ between its slashes";
				return null;
			}
			return "/" + text;
		}

		static bool IsUnreserved(char aChar)
		{
			return (aChar >= 'a' && aChar <= 'z') || (aChar >= 'A' && aChar <= 'Z') || (aChar >= '0' && aChar <= '9') || aChar == '-' || aChar == '.' || aChar == '_' || aChar == '~';
		}

		public static string NormalizeInstanceName(string aText, out string aError)
		{
			aError = null;
			string text = (aText ?? "").Trim();
			if (text.Length == 0 || text.Length > MaxInstanceNameLength || text.Any(char.IsControl))
			{
				aError = "the instance name must have 1 to " + MaxInstanceNameLength + " characters, without control characters";
				return null;
			}
			return text;
		}

		public const int MaxApplicationUrlLength = 1024;

		/// <summary>
		/// Sonarr's Application URL, the address XG is reached at from outside (Connect links to it).
		/// Empty, or an absolute http or https URL with a host and no user name or password; Sonarr
		/// takes any text. Not read at the start: Connect reads it when it sends.
		/// </summary>
		public static string NormalizeApplicationUrl(string aText, out string aError)
		{
			aError = null;
			string text = (aText ?? "").Trim();
			if (text.Length == 0)
			{
				return "";
			}
			Uri uri;
			if (text.Length > MaxApplicationUrlLength || text.Any(char.IsControl) || !Uri.TryCreate(text, UriKind.Absolute, out uri)
				|| (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.Host.Length == 0 || uri.UserInfo.Length > 0
				|| uri.Query.Length > 0 || uri.Fragment.Length > 0)
			{
				aError = "'" + Clip(text) + "' is not a URL like https://xg.example.com:5556/xg: http(s)://, a host, an optional port and URL base, without a user name, password, query or fragment";
				return null;
			}
			return text;
		}

		static string Clip(string aText)
		{
			string text = new string(aText.Where(c => !char.IsControl(c)).ToArray());
			return text.Length > 64 ? text.Substring(0, 64) + "…" : text;
		}
	}
}
