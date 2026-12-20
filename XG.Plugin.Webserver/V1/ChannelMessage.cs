//
//  ChannelMessage.cs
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

using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The message XG sends to a channel after it joined it (Channel.MessageAfterConnect): IRC gets it
	/// as it is, in a PRIVMSG, so a line break would send a command of its own. Without the web server, to be testable.
	/// </summary>
	public static class ChannelMessage
	{
		/// <summary>
		/// Bytes in UTF-8: an IRC line has 512 with the command, the channel and the line break.
		/// </summary>
		public const int MaxBytes = 400;

		public const string Name = "messageAfterConnect";

		/// <summary>
		/// The message of a POST or a PUT of a channel.
		/// </summary>
		/// <param name="aHas">whether the body has it; a null value counts as missing</param>
		/// <returns>the message, null to send none (an empty one clears it)</returns>
		public static string Read(JObject aBody, List<string> aErrors, out bool aHas)
		{
			var reader = new BodyReader(aBody, aErrors);
			aHas = reader.Has(Name);
			// one line: BodyReader refuses control characters
			string message = reader.String(Name, MaxBytes);
			if (message != null && Encoding.UTF8.GetByteCount(message) > MaxBytes)
			{
				aErrors.Add(Name + " must be at most " + MaxBytes + " bytes in UTF-8");
				return null;
			}
			return message == null || message.Trim().Length == 0 ? null : message;
		}
	}
}
