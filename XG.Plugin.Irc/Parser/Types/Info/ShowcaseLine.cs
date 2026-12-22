//
//  ShowcaseLine.cs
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
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Irc.Networks;

namespace XG.Plugin.Irc.Parser.Types.Info
{
	/// <summary>
	/// Hands the lines of the declared showcase bots to the RSS feed. What else such a bot says,
	/// like the packets it may offer itself, goes on to the other parsers.
	/// </summary>
	public class ShowcaseLine : AParser
	{
		/// <summary>
		/// The showcases of a server, null if its network has none.
		/// </summary>
		public Func<Server, List<Showcase>> FindShowcases { get; set; }

		public override bool Parse(Message aMessage)
		{
			var find = FindShowcases;
			var showcases = Showcases.Current;
			if (find == null || showcases == null || aMessage.Channel == null || aMessage.Private)
			{
				return false;
			}
			var declared = find(aMessage.Channel.Parent);
			var showcase = declared != null ? declared.FirstOrDefault(s => s.IsFrom(aMessage.Channel.Name, aMessage.Nick)) : null;
			ShowcaseRelease release;
			if (showcase == null || !showcase.Read(aMessage.Nick, aMessage.Text, DateTime.Today, out release))
			{
				return false;
			}
			if (release != null && (release.Posted == null || !showcases.IsOld(release.Posted.Value)))
			{
				var source = new ShowcaseSource { Network = showcase.Network.Id, Host = aMessage.Channel.Parent.Name, Channel = aMessage.Channel.Name, Pattern = showcase.Definition.Nick, Nick = aMessage.Nick, Query = release.Query };
				if (showcases.Heard(release.Title, release.Label, release.Posted, source))
				{
					// the title has no control characters any more
					Log.Info("Showcase: heard " + source.Network + " " + release.Title + " (" + release.Label + ")");
				}
			}
			return true;
		}
	}
}
