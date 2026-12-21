//
//  PassiveDcc.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  This program is free software; you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation; either version 2 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program; if not, write to the Free Software
//  Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
//

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using log4net;
using XG.Config.Properties;

namespace XG.Business.Helper
{
	/// <summary>
	/// Passive (reverse) DCC: the bot asks XG to listen, XG answers with its public address
	/// and one of its ports, and the bot connects to XG. Configured in Settings › Downloads
	/// (xg.config), each setting overridden by its environment variable:
	///   XG_PASSIVE_DCC_PORTS       ports to listen on: "50000-50004", or "listen:public" pairs
	///                              like "50000:61234" when a router or VPN forwards another outside port
	///   XG_PASSIVE_DCC_PORTS_FILE  file with the port(s) to use, read before every transfer
	///                              (VPN containers like gluetun write their forwarded port there)
	///   XG_PASSIVE_DCC_IP          public IPv4 address to announce, detected when not set
	///   XG_PASSIVE_DCC_IP_URL      service which returns the public address as text
	/// </summary>
	public static class PassiveDcc
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string PortsVariable = "XG_PASSIVE_DCC_PORTS";
		public const string PortsFileVariable = "XG_PASSIVE_DCC_PORTS_FILE";
		public const string AddressVariable = "XG_PASSIVE_DCC_IP";
		public const string AddressUrlVariable = "XG_PASSIVE_DCC_IP_URL";

		public const int AcceptTimeoutSeconds = 90;
		const int UnclaimedTimeoutSeconds = 300;
		// more than any list of ports: a ports file pointed at /dev/zero is not read to the end
		const int MaxPortsFileBytes = 4096;
		// more than an IPv4 address and a line break: an address service is not read to its end either
		const int MaxAddressAnswerChars = 64;
		static readonly TimeSpan AddressLifetime = TimeSpan.FromMinutes(30);
		static readonly TimeSpan AddressRetry = TimeSpan.FromMinutes(1);
		static readonly string[] DefaultAddressUrls = { "https://api.ipify.org", "https://checkip.amazonaws.com", "https://icanhazip.com" };

		public class PortMapping
		{
			public int Listen { get; set; }
			public int Public { get; set; }
		}

		/// <summary>
		/// The four settings as text, as xg.config and the web API have them; null or empty for not set.
		/// </summary>
		public class Options
		{
			public string Ports { get; set; }
			public string PortsFile { get; set; }
			public string Address { get; set; }
			public string AddressUrl { get; set; }
		}

		/// <summary>
		/// A listening port waiting for one bot to connect.
		/// </summary>
		public class Reservation
		{
			public Guid Packet { get; internal set; }
			public TcpListener Listener { get; internal set; }
			public int ListenPort { get; internal set; }
			public int PublicPort { get; internal set; }
			/// <summary>
			/// The port is not listening any more.
			/// </summary>
			public bool Stopped { get; internal set; }
			internal DateTime Created { get; set; }
		}

		static readonly object _lock = new object();
		static List<PortMapping> _ports = new List<PortMapping>();
		static string _portsFile;
		static IPAddress _configuredAddress;
		static string[] _addressUrls = DefaultAddressUrls;
		static IPAddress _detectedAddress;
		static DateTime _addressChecked = DateTime.MinValue;
		static bool _detecting;
		// counts the changes of the address settings: a lookup of older settings drops its result
		static int _generation;
		static readonly Dictionary<Guid, Reservation> _unclaimed = new Dictionary<Guid, Reservation>();
		static readonly HashSet<int> _portsInUse = new HashSet<int>();
		static volatile Options _environment = new Options();

		#region CONFIGURATION

		/// <summary>
		/// What the variables set, read once by Load: null where one is not set, or is wrong.
		/// </summary>
		public static Options Environment
		{
			get { return _environment; }
		}

		/// <summary>
		/// Reads the variables, then uses xg.config's values for the rest (Apply). A wrong value,
		/// of a variable or of xg.config, is logged and left out: the others still work.
		/// </summary>
		/// <param name="aGet">a variable's value; Environment.GetEnvironmentVariable without one</param>
		public static void Load(Options aSaved, Func<string, string> aGet = null)
		{
			var get = aGet ?? System.Environment.GetEnvironmentVariable;
			_environment = new Options
			{
				Ports = Valid(PortsVariable, get(PortsVariable), PortsError),
				PortsFile = Valid(PortsFileVariable, get(PortsFileVariable), PortsFileError),
				Address = Valid(AddressVariable, get(AddressVariable), AddressError),
				AddressUrl = Valid(AddressUrlVariable, get(AddressUrlVariable), AddressUrlError)
			};
			Apply(aSaved);
		}

		/// <summary>
		/// Puts xg.config's values in effect, under those of the variables; at once, also while
		/// transfers run (a port listening keeps listening until its transfer is done).
		/// </summary>
		public static void Apply(Options aSaved)
		{
			var env = _environment;
			var saved = aSaved ?? new Options();
			Configure(env.Ports ?? Valid("PassiveDccPorts", saved.Ports, PortsError),
			          env.PortsFile ?? Valid("PassiveDccPortsFile", saved.PortsFile, PortsFileError),
			          env.Address ?? Valid("PassiveDccAddress", saved.Address, AddressError),
			          env.AddressUrl ?? Valid("PassiveDccAddressUrl", saved.AddressUrl, AddressUrlError));
		}

		/// <summary>the values of xg.config</summary>
		public static Options SavedIn(Settings aSettings)
		{
			return new Options
			{
				Ports = aSettings.PassiveDccPorts,
				PortsFile = aSettings.PassiveDccPortsFile,
				Address = aSettings.PassiveDccAddress,
				AddressUrl = aSettings.PassiveDccAddressUrl
			};
		}

		// the value, null when it is empty (not set) or wrong (logged)
		static string Valid(string aName, string aValue, Func<string, string> aError)
		{
			if (string.IsNullOrWhiteSpace(aValue))
			{
				return null;
			}
			string error = aError(aValue);
			if (error != null)
			{
				Log.Error("Load() " + aName + " is ignored: " + error);
				return null;
			}
			return aValue.Trim();
		}

		/// <summary>what is wrong with a list of ports, null when nothing is</summary>
		public static string PortsError(string aPorts)
		{
			try
			{
				ParsePorts(aPorts);
				return null;
			}
			catch (FormatException ex)
			{
				return ex.Message;
			}
		}

		/// <summary>what is wrong with the name of a ports file, null when nothing is; the file is not read</summary>
		public static string PortsFileError(string aFile)
		{
			return aFile.Any(char.IsControl) ? "The ports file must not hold control characters" : null;
		}

		public static string AddressError(string aAddress)
		{
			return ParseIPv4(aAddress) != null ? null : "The public address must be an IPv4 address of four dotted numbers: " + aAddress.Trim();
		}

		static readonly System.Text.RegularExpressions.Regex DottedQuad =
			new System.Text.RegularExpressions.Regex(@"^(0|[1-9][0-9]{0,2})(\.(0|[1-9][0-9]{0,2})){3}$");

		/// <summary>
		/// Four dotted decimal numbers of 0 to 255, null for anything else: IPAddress also takes "1234",
		/// "192.168.1", "0x7f.1" and octal parts, which are not what the owner or the service meant.
		/// </summary>
		static IPAddress ParseIPv4(string aText)
		{
			string text = (aText ?? "").Trim();
			if (!DottedQuad.IsMatch(text) || text.Split('.').Any(p => int.Parse(p) > 255))
			{
				return null;
			}
			return IPAddress.Parse(text);
		}

		/// <summary>http or https only, and no user name or password: the URL is shown in the settings and the log</summary>
		public static string AddressUrlError(string aUrl)
		{
			Uri uri;
			if (!Uri.TryCreate(aUrl.Trim(), UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || string.IsNullOrEmpty(uri.Host))
			{
				return "The address service must be an http or https URL";
			}
			return string.IsNullOrEmpty(uri.UserInfo) ? null : "The address service must not hold a user name or password";
		}

		public static void Configure(string aPorts, string aPortsFile, string aAddress, string aAddressUrl)
		{
			if (!string.IsNullOrWhiteSpace(aAddress) && AddressError(aAddress) != null)
			{
				throw new FormatException(AddressError(aAddress));
			}
			if (!string.IsNullOrWhiteSpace(aAddressUrl) && AddressUrlError(aAddressUrl) != null)
			{
				throw new FormatException(AddressUrlError(aAddressUrl));
			}
			var ports = ParsePorts(aPorts);
			var configured = string.IsNullOrWhiteSpace(aAddress) ? null : ParseIPv4(aAddress);
			var urls = string.IsNullOrWhiteSpace(aAddressUrl) ? DefaultAddressUrls : new[] { aAddressUrl.Trim() };
			lock (_lock)
			{
				_ports = ports;
				_portsFile = string.IsNullOrWhiteSpace(aPortsFile) ? null : aPortsFile.Trim();
				// a change of the ports keeps the address found; one of where it comes from looks again
				if (!Equals(configured, _configuredAddress) || !urls.SequenceEqual(_addressUrls))
				{
					_configuredAddress = configured;
					_addressUrls = urls;
					_detectedAddress = null;
					_addressChecked = DateTime.MinValue;
					_detecting = false;
					_generation++;
				}
			}
			if (Enabled)
			{
				Log.Info("Configure() passive DCC on ports " + (_portsFile != null ? "from " + _portsFile : string.Join(", ", _ports.Select(Describe))) +
				         ", public address " + (_configuredAddress != null ? _configuredAddress.ToString() : "detected automatically"));
			}
		}

		public static bool Enabled
		{
			get
			{
				lock (_lock)
				{
					return _ports.Count > 0 || _portsFile != null;
				}
			}
		}

		/// <summary>
		/// Parses "50000-50004", "50000:61234" and comma, space or line separated lists of both.
		/// </summary>
		public static List<PortMapping> ParsePorts(string aPorts)
		{
			var result = new List<PortMapping>();
			if (string.IsNullOrWhiteSpace(aPorts))
			{
				return result;
			}
			foreach (string part in aPorts.Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
			{
				if (part.Contains(":"))
				{
					var pair = part.Split(':');
					if (pair.Length != 2)
					{
						throw new FormatException("Invalid passive DCC port: " + part);
					}
					result.Add(new PortMapping { Listen = ParsePort(pair[0]), Public = ParsePort(pair[1]) });
				}
				else if (part.Contains("-"))
				{
					var range = part.Split('-');
					if (range.Length != 2)
					{
						throw new FormatException("Invalid passive DCC port range: " + part);
					}
					int first = ParsePort(range[0]), last = ParsePort(range[1]);
					if (last < first || last - first > 1000)
					{
						throw new FormatException("Invalid passive DCC port range: " + part);
					}
					for (int port = first; port <= last; port++)
					{
						result.Add(new PortMapping { Listen = port, Public = port });
					}
				}
				else
				{
					int port = ParsePort(part);
					result.Add(new PortMapping { Listen = port, Public = port });
				}
			}
			return result.GroupBy(p => p.Listen).Select(g => g.First()).ToList();
		}

		static int ParsePort(string aPort)
		{
			int port;
			if (!int.TryParse(aPort.Trim(), out port) || port < 1 || port > 65535)
			{
				throw new FormatException("Invalid passive DCC port: " + aPort);
			}
			return port;
		}

		static string Describe(PortMapping aMapping)
		{
			return aMapping.Listen == aMapping.Public ? "" + aMapping.Listen : aMapping.Listen + " (public " + aMapping.Public + ")";
		}

		/// <summary>
		/// The ports to use now: the ports file is read without the lock held, as a FIFO or a
		/// network share that hangs would stop every offer and every look at the settings.
		/// </summary>
		static List<PortMapping> Ports()
		{
			string file;
			lock (_lock)
			{
				if (_portsFile == null)
				{
					return _ports;
				}
				file = _portsFile;
			}
			return ReadPortsFile(file);
		}

		static List<PortMapping> ReadPortsFile(string aFile)
		{
			string text;
			try
			{
				using (var reader = new StreamReader(aFile))
				{
					var buffer = new char[MaxPortsFileBytes];
					text = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
				}
			}
			catch (Exception ex)
			{
				Log.Error("Ports() can not read passive DCC ports from " + aFile + ": " + ex.Message);
				return new List<PortMapping>();
			}
			try
			{
				return ParsePorts(text);
			}
			catch (FormatException)
			{
				// never what the file holds: it may be any file XG can read
				Log.Error("Ports() " + aFile + " holds no passive DCC ports: it should hold ports like 50000, 50000-50004 or 50000:61234");
				return new List<PortMapping>();
			}
		}

		#endregion

		#region PUBLIC ADDRESS

		/// <summary>
		/// The IPv4 address bots have to connect to, null if it is not known (yet).
		/// </summary>
		public static IPAddress PublicAddress
		{
			get
			{
				IPAddress address;
				bool refresh;
				lock (_lock)
				{
					if (_configuredAddress != null)
					{
						return _configuredAddress;
					}
					address = _detectedAddress;
					refresh = !_detecting && DateTime.Now - _addressChecked > (address != null ? AddressLifetime : AddressRetry);
				}
				if (refresh)
				{
					if (address == null)
					{
						// nothing to answer with yet, so wait for the first detection
						DetectAddress();
						lock (_lock)
						{
							address = _detectedAddress;
						}
					}
					else
					{
						new Thread(DetectAddress) { IsBackground = true, Name = "PassiveDcc.DetectAddress" }.Start();
					}
				}
				return address;
			}
		}

		/// <summary>
		/// Whether the public address is set or was detected, without looking it up.
		/// </summary>
		public static bool HasPublicAddress
		{
			get
			{
				lock (_lock)
				{
					return _configuredAddress != null || _detectedAddress != null;
				}
			}
		}

		/// <summary>
		/// The address the last lookup found, without looking it up; null before one found it.
		/// </summary>
		public static string DetectedAddress
		{
			get
			{
				lock (_lock)
				{
					return _detectedAddress != null ? _detectedAddress.ToString() : null;
				}
			}
		}

		/// <summary>
		/// Looks up the public address in the background, so it is known before the first passive offer.
		/// </summary>
		public static void Prepare()
		{
			if (Enabled)
			{
				new Thread(() => { var address = PublicAddress; }) { IsBackground = true, Name = "PassiveDcc.Prepare" }.Start();
			}
		}

		static void DetectAddress()
		{
			string[] urls;
			int generation;
			lock (_lock)
			{
				if (_detecting)
				{
					return;
				}
				_detecting = true;
				urls = _addressUrls;
				generation = _generation;
			}

			IPAddress found = null;
			foreach (string url in urls)
			{
				try
				{
					var request = (HttpWebRequest) WebRequest.Create(url);
					request.Timeout = 5000;
					request.ReadWriteTimeout = 5000;
					// a redirect would be checked under the first host's name
					request.AllowAutoRedirect = false;
					request.ServerCertificateValidationCallback = CertificateValidation.For(request.RequestUri.Host);
					using (var response = request.GetResponse())
					using (var reader = new StreamReader(response.GetResponseStream()))
					{
						var buffer = new char[MaxAddressAnswerChars];
						var address = ParseIPv4(new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length)));
						if (address != null)
						{
							found = address;
							break;
						}
						Log.Warn("DetectAddress() " + url + " did not return an IPv4 address");
					}
				}
				catch (Exception ex)
				{
					Log.Warn("DetectAddress() " + url + " failed: " + ex.Message);
				}
			}

			lock (_lock)
			{
				if (generation != _generation)
				{
					// the settings changed while it looked: their own lookup decides
					return;
				}
				_detecting = false;
				_addressChecked = DateTime.Now;
				if (found != null)
				{
					if (!found.Equals(_detectedAddress))
					{
						Log.Info("DetectAddress() public address is " + found);
					}
					_detectedAddress = found;
				}
				else if (_detectedAddress == null)
				{
					Log.Error("DetectAddress() the public address is unknown, set the Public Address in Settings › Downloads (or XG_PASSIVE_DCC_IP) to receive passive DCC transfers");
				}
			}
		}

		/// <summary>
		/// The address as DCC writes it: the IPv4 address as one unsigned number.
		/// </summary>
		public static string ToDccAddress(IPAddress aAddress)
		{
			byte[] bytes = aAddress.GetAddressBytes();
			return "" + ((uint) bytes[0] << 24 | (uint) bytes[1] << 16 | (uint) bytes[2] << 8 | bytes[3]);
		}

		#endregion

		#region PORTS

		/// <summary>
		/// Starts listening on a free port for the packet. Returns null if no port is free.
		/// </summary>
		public static Reservation Reserve(Guid aPacket)
		{
			// before the lock: it may read the ports file
			var ports = Ports();
			lock (_lock)
			{
				// offers which were answered but never turned into a download
				foreach (var stale in _unclaimed.Values.Where(r => r.Packet == aPacket || (DateTime.Now - r.Created).TotalSeconds > UnclaimedTimeoutSeconds).ToList())
				{
					_unclaimed.Remove(stale.Packet);
					Stop(stale);
				}

				foreach (var mapping in ports)
				{
					if (_portsInUse.Contains(mapping.Listen))
					{
						continue;
					}
					try
					{
						var listener = new TcpListener(IPAddress.Any, mapping.Listen);
						listener.Start(1);
						var reservation = new Reservation
						{
							Packet = aPacket,
							Listener = listener,
							ListenPort = mapping.Listen,
							PublicPort = mapping.Public,
							Created = DateTime.Now
						};
						_portsInUse.Add(mapping.Listen);
						_unclaimed[aPacket] = reservation;
						Log.Info("Reserve() listening on port " + Describe(mapping) + " for packet " + aPacket);
						return reservation;
					}
					catch (SocketException ex)
					{
						Log.Warn("Reserve() port " + mapping.Listen + " is not available: " + ex.Message);
					}
				}
				Log.Error("Reserve() no passive DCC port is free");
				return null;
			}
		}

		/// <summary>
		/// Hands the reservation of the packet over to its download, null if there is none.
		/// </summary>
		public static Reservation Claim(Guid aPacket)
		{
			lock (_lock)
			{
				Reservation reservation;
				if (_unclaimed.TryGetValue(aPacket, out reservation))
				{
					_unclaimed.Remove(aPacket);
				}
				return reservation;
			}
		}

		public static void Release(Reservation aReservation)
		{
			if (aReservation == null)
			{
				return;
			}
			lock (_lock)
			{
				Reservation current;
				if (_unclaimed.TryGetValue(aReservation.Packet, out current) && current == aReservation)
				{
					_unclaimed.Remove(aReservation.Packet);
				}
				Stop(aReservation);
			}
		}

		static void Stop(Reservation aReservation)
		{
			aReservation.Stopped = true;
			try
			{
				aReservation.Listener.Stop();
			}
			catch (Exception) {}
			_portsInUse.Remove(aReservation.ListenPort);
		}

		#endregion
	}
}
