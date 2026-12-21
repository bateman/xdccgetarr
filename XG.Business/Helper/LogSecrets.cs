//
//  LogSecrets.cs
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
using System.Linq;
using System.Text.RegularExpressions;

namespace XG.Business.Helper
{
	/// <summary>
	/// What the log files must never hold, as Sonarr's CleanseLogMessage: the current secrets
	/// (the NickServ password, the API keys) wherever they appear, and the value of a password or
	/// API key parameter of a URL or form.
	/// </summary>
	public static class LogSecrets
	{
		public const string Mask = "[redacted]";

		// a shorter secret would hide ordinary words of the log
		const int MinLength = 4;

		static readonly Regex Parameter = new Regex(@"(?<=\b(?:apikey|api_key|password|passwort|pass|token)=)[^&\s""']+",
			RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

		static readonly object Lock = new object();
		static readonly List<Func<IEnumerable<string>>> Sources = new List<Func<IEnumerable<string>>>();

		/// <summary>a source of secrets, read at every message: they change with the settings</summary>
		public static void Add(Func<IEnumerable<string>> aSource)
		{
			lock (Lock)
			{
				Sources.Add(aSource);
			}
		}

		/// <summary>for the tests</summary>
		public static void Reset()
		{
			lock (Lock)
			{
				Sources.Clear();
			}
		}

		public static string Redact(string aText)
		{
			if (string.IsNullOrEmpty(aText))
			{
				return aText;
			}
			string text = Parameter.Replace(aText, Mask);
			foreach (string secret in Secrets())
			{
				text = text.Replace(secret, Mask, StringComparison.Ordinal);
			}
			return text;
		}

		static IEnumerable<string> Secrets()
		{
			Func<IEnumerable<string>>[] sources;
			lock (Lock)
			{
				sources = Sources.ToArray();
			}
			var secrets = new List<string>();
			foreach (var source in sources)
			{
				try
				{
					secrets.AddRange((source() ?? new string[0]).Where(s => s != null && s.Length >= MinLength));
				}
				catch (Exception)
				{
					// a source that fails (the store closing) hides nothing; the others still do
				}
			}
			// the longest first: a secret that contains another is masked whole
			return secrets.Distinct().OrderByDescending(s => s.Length);
		}
	}
}
