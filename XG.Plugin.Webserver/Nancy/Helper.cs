// 
//  Helper.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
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
using XG.Model.Domain;

namespace XG.Plugin.Webserver.Nancy
{
	internal static class Helper
	{
		public static Servers Servers { get; set; }
		public static Files Files { get; set; }
		public static Searches Searches { get; set; }
		public static ApiKeys ApiKeys { get; set; }
		public static string Salt { get; set; }
		public static string PasswortHash { get; set; }
		public static Notifications Notifications { get; set; }
		public static global::XG.Plugin.Webserver.Compat.Sabnzbd.CompatJobTracker CompatJobTracker { get; set; }
		public static DateTime StartTime { get; set; }
		/// <summary>the samples of the Stats page from, to; null without the store</summary>
		public static Func<DateTime, DateTime, IList<global::XG.DB.Snapshot>> StatsSamples { get; set; }
	}
}
