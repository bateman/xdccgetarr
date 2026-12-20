//
//  ReceivedBytes.cs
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

using System.Threading;

namespace XG.Business.Helper
{
	/// <summary>
	/// The bytes XG received over DCC (downloads and XDCC lists) since the last statistics sample took
	/// them (Job.StatsSampler).
	/// </summary>
	public static class ReceivedBytes
	{
		static long _sinceTaken;

		/// <summary>
		/// Called by every DCC connection for what it read, on its own thread.
		/// </summary>
		public static void Add(long aBytes)
		{
			Interlocked.Add(ref _sinceTaken, aBytes);
		}

		/// <summary>
		/// The bytes since the last call, and starts counting again from zero.
		/// </summary>
		public static long Take()
		{
			return Interlocked.Exchange(ref _sinceTaken, 0);
		}
	}
}
