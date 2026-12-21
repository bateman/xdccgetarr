//
//  SecuritySettings.cs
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
using log4net;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The security settings of xg.config as a NetworkPolicy, and their names in the web API
	/// (camelCase, as Sonarr's: forms, basic, external; enabled, disabledForTrustedNetworks).
	/// </summary>
	public static class SecuritySettings
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(SecuritySettings));

		// what XG answers when xg.config was edited into allowing no network at all: the host itself
		static readonly IpNetwork[] Loopback = { IpNetwork.Parse("127.0.0.0/8"), IpNetwork.Parse("::1/128") };
		static readonly string[] LocalHosts = { "localhost", "127.0.0.1", "::1" };

		/// <summary>
		/// The policy of the settings. xg.config is edited by hand to get out of a lock-out, so a
		/// mistake in it never opens more: an unknown method is Forms, an unknown requirement
		/// Enabled, a wrong network or host name is left out, and allowed networks or hosts that are all
		/// wrong allow the host itself only. Each mistake is logged.
		/// </summary>
		public static NetworkPolicy PolicyFrom(Settings aSettings)
		{
			return PolicyFrom(aSettings, SecurityEnvironment.None);
		}

		/// <summary>
		/// The policy of the settings with what the environment sets instead (SecurityEnvironment).
		/// </summary>
		public static NetworkPolicy PolicyFrom(Settings aSettings, SecurityEnvironment aEnvironment)
		{
			return (aEnvironment ?? SecurityEnvironment.None).Over(ConfigPolicy(aSettings));
		}

		static NetworkPolicy ConfigPolicy(Settings aSettings)
		{
			AuthenticationMethod method;
			if (!TryParseMethod(aSettings.AuthenticationMethod, out method))
			{
				Log.Error("PolicyFrom() AuthenticationMethod '" + aSettings.AuthenticationMethod + "' is not Forms, Basic or External: Forms");
				method = AuthenticationMethod.Forms;
			}
			AuthenticationRequired required;
			if (!TryParseRequired(aSettings.AuthenticationRequired, out required))
			{
				Log.Error("PolicyFrom() AuthenticationRequired '" + aSettings.AuthenticationRequired + "' is not Enabled or DisabledForTrustedNetworks: Enabled");
				required = AuthenticationRequired.Enabled;
			}
			var invalid = new List<string>();
			var trusted = IpNetwork.ParseList(aSettings.TrustedNetworks, invalid);
			if (invalid.Count > 0)
			{
				Log.Error("PolicyFrom() TrustedNetworks without what is no network: " + string.Join(", ", invalid));
			}
			invalid.Clear();
			var allowed = IpNetwork.ParseList(aSettings.AllowedNetworks, invalid);
			if (invalid.Count > 0)
			{
				Log.Error("PolicyFrom() AllowedNetworks without what is no network: " + string.Join(", ", invalid));
				if (allowed.Count == 0)
				{
					Log.Error("PolicyFrom() no allowed network is left: only this host may connect");
					allowed = Loopback.ToList();
				}
			}
			invalid.Clear();
			var hostNames = HostName.ParseList(IpNetwork.Split(aSettings.TrustedHostNames), invalid);
			if (invalid.Count > 0)
			{
				Log.Error("PolicyFrom() TrustedHostNames without what is no name: " + string.Join(", ", invalid));
			}
			invalid.Clear();
			var allowedHosts = AllowedHosts.ParseList(IpNetwork.Split(aSettings.AllowedHosts), invalid);
			if (invalid.Count > 0)
			{
				Log.Error("PolicyFrom() AllowedHosts without what is no host: " + string.Join(", ", invalid));
				if (allowedHosts.Count == 0)
				{
					Log.Error("PolicyFrom() no allowed host is left: only localhost may be used");
					allowedHosts = LocalHosts.ToList();
				}
			}
			return new NetworkPolicy(method, required, trusted, allowed, hostNames, allowedHosts);
		}

		/// <summary>
		/// Writes the policy to the settings, but for what the environment sets: xg.config keeps its
		/// own value of that. The caller saves them.
		/// </summary>
		public static void ApplyTo(NetworkPolicy aPolicy, Settings aSettings, SecurityEnvironment aEnvironment = null)
		{
			var env = aEnvironment ?? SecurityEnvironment.None;
			if (!env.Method.HasValue) aSettings.AuthenticationMethod = aPolicy.Method.ToString();
			if (!env.Required.HasValue) aSettings.AuthenticationRequired = aPolicy.Required.ToString();
			if (env.TrustedNetworks == null) aSettings.TrustedNetworks = IpNetwork.Join(aPolicy.TrustedNetworks);
			if (env.AllowedNetworks == null) aSettings.AllowedNetworks = IpNetwork.Join(aPolicy.AllowedNetworks);
			if (env.TrustedHostNames == null) aSettings.TrustedHostNames = string.Join(",", aPolicy.TrustedHostNames);
			if (env.AllowedHosts == null) aSettings.AllowedHosts = string.Join(",", aPolicy.AllowedHosts);
		}

		public static bool TryParseMethod(string aText, out AuthenticationMethod aMethod)
		{
			return TryParseName(aText, out aMethod);
		}

		public static bool TryParseRequired(string aText, out AuthenticationRequired aRequired)
		{
			return TryParseName(aText, out aRequired);
		}

		// only the names, in any case: Enum.TryParse would take "1" too
		static bool TryParseName<T>(string aText, out T aValue) where T : struct
		{
			aValue = default(T);
			string text = (aText ?? "").Trim();
			foreach (T value in Enum.GetValues(typeof(T)))
			{
				if (string.Equals(value.ToString(), text, StringComparison.OrdinalIgnoreCase))
				{
					aValue = value;
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// The name of a value in the web API: camelCase.
		/// </summary>
		public static string ApiName<T>(T aValue) where T : struct
		{
			string name = aValue.ToString();
			return char.ToLowerInvariant(name[0]) + name.Substring(1);
		}

		public static IEnumerable<string> ApiNames<T>() where T : struct
		{
			return Enum.GetValues(typeof(T)).Cast<T>().Select(ApiName);
		}
	}
}
