//
//  SecurityEnvironment.cs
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

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The security settings the environment sets, as Sonarr's SONARR__AUTH__* and
	/// SONARR__SERVER__*: they take precedence
	/// over xg.config and are never written to it, so removing a variable brings xg.config's value back.
	/// A variable that is not set changes nothing; one that is wrong in any part changes nothing
	/// either and is logged, so a typo never opens more than xg.config does. An empty value of the
	/// trusted lists means none (it can only narrow); the allowed lists open everything only with an
	/// explicit `*`, as an empty value is also what an unset ${VARIABLE} of a compose file gives.
	/// </summary>
	public sealed class SecurityEnvironment
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(SecurityEnvironment));

		public const string MethodVariable = "XG__AUTH__METHOD";
		public const string RequiredVariable = "XG__AUTH__REQUIRED";
		public const string TrustedNetworksVariable = "XG__AUTH__TRUSTEDNETWORKS";
		public const string TrustedHostNamesVariable = "XG__AUTH__TRUSTEDHOSTNAMES";
		public const string AllowedNetworksVariable = "XG__AUTH__ALLOWEDNETWORKS";
		public const string AllowedHostsVariable = "XG__SERVER__ALLOWEDHOSTS";

		// the variable of each field of the web API, in its order
		static readonly KeyValuePair<string, string>[] Variables =
		{
			new KeyValuePair<string, string>("authenticationMethod", MethodVariable),
			new KeyValuePair<string, string>("authenticationRequired", RequiredVariable),
			new KeyValuePair<string, string>("trustedNetworks", TrustedNetworksVariable),
			new KeyValuePair<string, string>("trustedHostNames", TrustedHostNamesVariable),
			new KeyValuePair<string, string>("allowedNetworks", AllowedNetworksVariable),
			new KeyValuePair<string, string>("allowedHosts", AllowedHostsVariable)
		};

		const int MaxNetworks = 100;

		/// <summary>nothing set by the environment</summary>
		public static readonly SecurityEnvironment None = new SecurityEnvironment();

		public AuthenticationMethod? Method { get; private set; }
		public AuthenticationRequired? Required { get; private set; }
		public List<IpNetwork> TrustedNetworks { get; private set; }
		public List<string> TrustedHostNames { get; private set; }
		public List<IpNetwork> AllowedNetworks { get; private set; }
		public List<string> AllowedHosts { get; private set; }

		SecurityEnvironment() {}

		/// <summary>
		/// The fields of the web API the environment sets, as authenticationRequired.
		/// </summary>
		public List<string> Fields
		{
			get
			{
				var fields = new List<string>();
				if (Method.HasValue) fields.Add("authenticationMethod");
				if (Required.HasValue) fields.Add("authenticationRequired");
				if (TrustedNetworks != null) fields.Add("trustedNetworks");
				if (TrustedHostNames != null) fields.Add("trustedHostNames");
				if (AllowedNetworks != null) fields.Add("allowedNetworks");
				if (AllowedHosts != null) fields.Add("allowedHosts");
				return fields;
			}
		}

		public bool Sets(string aField)
		{
			return Fields.Contains(aField);
		}

		/// <summary>the variable of a field of the web API, as XG__AUTH__REQUIRED</summary>
		public static string VariableOf(string aField)
		{
			return Variables.First(v => v.Key == aField).Value;
		}

		/// <summary>
		/// Reads the variables; logs each that is wrong, and once which settings they set.
		/// </summary>
		/// <param name="aGet">a variable's value, null when it is not set; Environment.GetEnvironmentVariable without one</param>
		public static SecurityEnvironment Read(Func<string, string> aGet = null)
		{
			var get = aGet ?? Environment.GetEnvironmentVariable;
			var env = new SecurityEnvironment();

			string text = get(MethodVariable);
			if (text != null)
			{
				AuthenticationMethod method;
				if (SecuritySettings.TryParseMethod(text, out method))
				{
					env.Method = method;
				}
				else
				{
					Rejected(MethodVariable, "'" + text + "' is not Forms, Basic or External");
				}
			}
			text = get(RequiredVariable);
			if (text != null)
			{
				AuthenticationRequired required;
				if (SecuritySettings.TryParseRequired(text, out required))
				{
					env.Required = required;
				}
				else
				{
					Rejected(RequiredVariable, "'" + text + "' is not Enabled or DisabledForTrustedNetworks");
				}
			}
			env.TrustedNetworks = Networks(get, TrustedNetworksVariable, false);
			env.AllowedNetworks = Networks(get, AllowedNetworksVariable, true);

			text = get(TrustedHostNamesVariable);
			if (text != null)
			{
				var invalid = new List<string>();
				var entries = IpNetwork.Split(text).ToList();
				var names = HostName.ParseList(entries, invalid);
				if (entries.Count > HostName.MaxNames)
				{
					Rejected(TrustedHostNamesVariable, "it has more than " + HostName.MaxNames + " names");
				}
				else if (invalid.Count > 0)
				{
					Rejected(TrustedHostNamesVariable, string.Join("; ", invalid));
				}
				else
				{
					env.TrustedHostNames = names;
				}
			}

			text = get(AllowedHostsVariable);
			if (text != null && IsAll(text))
			{
				env.AllowedHosts = new List<string>();
			}
			else if (text != null && IsEmpty(text))
			{
				Rejected(AllowedHostsVariable, "it is empty: write * to allow any host");
			}
			else if (text != null)
			{
				var invalid = new List<string>();
				var entries = IpNetwork.Split(text).ToList();
				var hosts = Security.AllowedHosts.ParseList(entries, invalid);
				if (entries.Count > Security.AllowedHosts.MaxEntries)
				{
					Rejected(AllowedHostsVariable, "it has more than " + Security.AllowedHosts.MaxEntries + " hosts");
				}
				else if (invalid.Count > 0)
				{
					Rejected(AllowedHostsVariable, string.Join("; ", invalid));
				}
				else
				{
					env.AllowedHosts = hosts;
				}
			}

			if (aGet == null)
			{
				WarnMisspelled();
			}
			if (env.Fields.Count > 0)
			{
				Log.Info("Read() security settings from the environment: " + env.Describe());
			}
			return env;
		}

		static bool IsAll(string aText)
		{
			return aText.Trim() == "*";
		}

		static bool IsEmpty(string aText)
		{
			return !IpNetwork.Split(aText).Any();
		}

		// the names are case-sensitive on Linux: xg__auth__required is not read, which is never wider
		// than xg.config but would leave the owner wondering
		static void WarnMisspelled()
		{
			foreach (string name in Environment.GetEnvironmentVariables().Keys.Cast<object>().Select(k => k.ToString()))
			{
				var variable = Variables.Select(v => v.Value).FirstOrDefault(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase));
				if (variable != null && variable != name)
				{
					Log.Warn("Read() " + name + " is not read: the name is " + variable);
				}
			}
		}

		// a list that is wrong in a single entry is not taken at all: dropping the entry could leave
		// Allowed Networks without the owner's own network
		static List<IpNetwork> Networks(Func<string, string> aGet, string aVariable, bool aStarIsAll)
		{
			string text = aGet(aVariable);
			if (text == null)
			{
				return null;
			}
			if (aStarIsAll)
			{
				if (IsAll(text))
				{
					return new List<IpNetwork>();
				}
				if (IsEmpty(text))
				{
					Rejected(aVariable, "it is empty: write * to allow every network");
					return null;
				}
			}
			var invalid = new List<string>();
			var entries = IpNetwork.Split(text).ToList();
			var networks = IpNetwork.ParseList(entries, invalid);
			if (entries.Count > MaxNetworks)
			{
				Rejected(aVariable, "it has more than " + MaxNetworks + " networks");
				return null;
			}
			if (invalid.Count > 0)
			{
				Rejected(aVariable, string.Join(", ", invalid.Select(e => "'" + e + "'")) + " is not a network like 192.168.0.0/16, fd00::/8 or a single address");
				return null;
			}
			return networks;
		}

		static void Rejected(string aVariable, string aWhy)
		{
			Log.Error("Read() " + aVariable + " is ignored, xg.config's value stays: " + aWhy);
		}

		/// <summary>
		/// The settings the environment sets and their values, as XG__AUTH__REQUIRED=DisabledForTrustedNetworks.
		/// </summary>
		public string Describe()
		{
			var parts = new List<string>();
			if (Method.HasValue) parts.Add(MethodVariable + "=" + Method.Value);
			if (Required.HasValue) parts.Add(RequiredVariable + "=" + Required.Value);
			if (TrustedNetworks != null) parts.Add(TrustedNetworksVariable + "=" + IpNetwork.Join(TrustedNetworks));
			if (TrustedHostNames != null) parts.Add(TrustedHostNamesVariable + "=" + string.Join(",", TrustedHostNames));
			if (AllowedNetworks != null) parts.Add(AllowedNetworksVariable + "=" + IpNetwork.Join(AllowedNetworks));
			if (AllowedHosts != null) parts.Add(AllowedHostsVariable + "=" + string.Join(",", AllowedHosts));
			return parts.Count > 0 ? string.Join(" ", parts) : "none";
		}

		/// <summary>
		/// The policy of xg.config with what the environment sets instead.
		/// </summary>
		public NetworkPolicy Over(NetworkPolicy aConfig)
		{
			return new NetworkPolicy(
				Method ?? aConfig.Method,
				Required ?? aConfig.Required,
				TrustedNetworks ?? aConfig.TrustedNetworks,
				AllowedNetworks ?? aConfig.AllowedNetworks,
				TrustedHostNames ?? aConfig.TrustedHostNames,
				AllowedHosts ?? aConfig.AllowedHosts);
		}
	}
}
