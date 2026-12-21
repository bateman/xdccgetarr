//
//  IpNetwork.cs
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
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// A network in CIDR notation, IPv4 (192.168.0.0/16) or IPv6 (fd00::/8); a single address is
	/// a network of one (/32, /128). The address is kept with the host bits cleared, so
	/// 192.168.1.7/16 is 192.168.0.0/16. IPv4-mapped IPv6 addresses (::ffff:10.0.0.1) are IPv4
	/// addresses: a dual-stack socket reports IPv4 clients that way.
	/// </summary>
	public sealed class IpNetwork
	{
		// IPAddress.TryParse takes "10" as 0.0.0.10, "10.1" as 10.0.0.1 and "010.0.0.1" (octal) as
		// 8.0.0.1: four decimal parts, without leading zeros
		static readonly Regex DottedQuad = new Regex(@"^(0|[1-9]\d{0,2})(\.(0|[1-9]\d{0,2})){3}$", RegexOptions.CultureInvariant);

		readonly byte[] _bytes;

		IpNetwork(IPAddress aAddress, int aPrefixLength)
		{
			PrefixLength = aPrefixLength;
			_bytes = aAddress.GetAddressBytes();
			for (int bit = aPrefixLength; bit < _bytes.Length * 8; bit++)
			{
				_bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
			}
			Address = new IPAddress(_bytes);
		}

		/// <summary>the first address of the network</summary>
		public IPAddress Address { get; private set; }

		public int PrefixLength { get; private set; }

		public AddressFamily AddressFamily
		{
			get { return Address.AddressFamily; }
		}

		public override string ToString()
		{
			return Address + "/" + PrefixLength;
		}

		public override bool Equals(object aOther)
		{
			var other = aOther as IpNetwork;
			return other != null && other.PrefixLength == PrefixLength && other.Address.Equals(Address);
		}

		public override int GetHashCode()
		{
			return Address.GetHashCode() ^ PrefixLength;
		}

		/// <summary>
		/// The address as the networks compare it: IPv4-mapped IPv6 as IPv4, without an IPv6 scope.
		/// </summary>
		public static IPAddress Normalize(IPAddress aAddress)
		{
			if (aAddress == null)
			{
				return null;
			}
			if (aAddress.IsIPv4MappedToIPv6)
			{
				return aAddress.MapToIPv4();
			}
			if (aAddress.AddressFamily == AddressFamily.InterNetworkV6 && aAddress.ScopeId != 0)
			{
				return new IPAddress(aAddress.GetAddressBytes());
			}
			return aAddress;
		}

		public bool Contains(IPAddress aAddress)
		{
			var address = Normalize(aAddress);
			if (address == null || address.AddressFamily != AddressFamily)
			{
				return false;
			}
			var bytes = address.GetAddressBytes();
			int full = PrefixLength / 8;
			for (int i = 0; i < full; i++)
			{
				if (bytes[i] != _bytes[i])
				{
					return false;
				}
			}
			int rest = PrefixLength % 8;
			if (rest == 0)
			{
				return true;
			}
			byte mask = (byte)(0xFF << (8 - rest));
			return (bytes[full] & mask) == _bytes[full];
		}

		/// <summary>
		/// An address alone, IPv4 in its four dotted parts or IPv6 without a scope; IPv4-mapped IPv6 as IPv4.
		/// </summary>
		public static bool TryParseAddress(string aText, out IPAddress aAddress)
		{
			aAddress = null;
			string text = (aText ?? "").Trim();
			if (text.Length == 0 || text.Contains("%"))
			{
				return false;
			}
			IPAddress address;
			if (text.Contains(":"))
			{
				if (!IPAddress.TryParse(text, out address) || address.AddressFamily != AddressFamily.InterNetworkV6)
				{
					return false;
				}
			}
			else if (!DottedQuad.IsMatch(text) || !IPAddress.TryParse(text, out address) || address.AddressFamily != AddressFamily.InterNetwork)
			{
				return false;
			}
			aAddress = Normalize(address);
			return true;
		}

		/// <summary>
		/// 192.168.0.0/16, fd00::/8 or a single address. ::ffff:10.0.0.0/104 is 10.0.0.0/8.
		/// </summary>
		public static bool TryParse(string aText, out IpNetwork aNetwork)
		{
			aNetwork = null;
			string text = (aText ?? "").Trim();
			int slash = text.IndexOf('/');
			string addressText = slash < 0 ? text : text.Substring(0, slash);
			IPAddress raw;
			if (addressText.Contains("%") || !(addressText.Contains(":") ? IPAddress.TryParse(addressText, out raw) : TryParseAddress(addressText, out raw)))
			{
				return false;
			}
			bool mapped = raw.IsIPv4MappedToIPv6;
			int max = raw.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
			int prefix = max;
			if (slash >= 0)
			{
				string prefixText = text.Substring(slash + 1);
				if (prefixText.Length == 0 || prefixText.Length > 3 || !prefixText.All(c => c >= '0' && c <= '9') || !int.TryParse(prefixText, out prefix) || prefix > max)
				{
					return false;
				}
			}
			if (mapped)
			{
				// a mapped network shorter than the mapping prefix would cover IPv6 addresses
				if (prefix < 96)
				{
					return false;
				}
				aNetwork = new IpNetwork(raw.MapToIPv4(), prefix - 96);
				return true;
			}
			aNetwork = new IpNetwork(raw, prefix);
			return true;
		}

		public static IpNetwork Parse(string aText)
		{
			IpNetwork network;
			if (!TryParse(aText, out network))
			{
				throw new FormatException("'" + aText + "' is not a network");
			}
			return network;
		}

		/// <summary>
		/// The networks of a list, separated by commas, semicolons or white space; aInvalid gets
		/// each entry that is not one.
		/// </summary>
		public static List<IpNetwork> ParseList(string aText, List<string> aInvalid)
		{
			return ParseList(Split(aText), aInvalid);
		}

		public static List<IpNetwork> ParseList(IEnumerable<string> aEntries, List<string> aInvalid)
		{
			var networks = new List<IpNetwork>();
			foreach (string entry in aEntries.Select(e => (e ?? "").Trim()).Where(e => e.Length > 0))
			{
				IpNetwork network;
				if (TryParse(entry, out network))
				{
					if (!networks.Contains(network))
					{
						networks.Add(network);
					}
				}
				else
				{
					aInvalid.Add(entry);
				}
			}
			return networks;
		}

		/// <summary>
		/// The Trusted Networks of a list: as ParseList, but a network of every address (0.0.0.0/0,
		/// ::/0) is wrong too, as it would believe X-Forwarded-For from anyone. aErrors gets each
		/// entry that is wrong, with the reason.
		/// </summary>
		public static List<IpNetwork> ParseTrusted(IEnumerable<string> aEntries, List<string> aErrors)
		{
			var invalid = new List<string>();
			var networks = ParseList(aEntries, invalid);
			aErrors.AddRange(invalid.Select(e => "'" + e + "' is not a network like 172.18.0.0/16, fd00::/8 or a single address"));
			foreach (var every in networks.Where(n => n.PrefixLength == 0).ToList())
			{
				aErrors.Add("'" + every + "' is every address, not a reverse proxy: name the network your proxy is on");
				networks.Remove(every);
			}
			return networks;
		}

		public static IEnumerable<string> Split(string aText)
		{
			return (aText ?? "").Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
		}

		/// <summary>
		/// The list as xg.config keeps it.
		/// </summary>
		public static string Join(IEnumerable<IpNetwork> aNetworks)
		{
			return string.Join(",", aNetworks.Select(n => n.ToString()));
		}
	}
}
