//
//  SilentBotCheck.cs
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
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Plugin.Webserver.Job
{
	/// <summary>
	/// The SABnzbd API's downloads whose bot stays silent fail after SilentBotTimeout
	/// (CompatJobTracker.CheckSilentBots).
	/// </summary>
	public class SilentBotCheck : IJob
	{
		public CompatJobTracker Tracker { get; set; }

		public void Execute()
		{
			Tracker.CheckSilentBots(DateTime.UtcNow);
		}
	}
}
