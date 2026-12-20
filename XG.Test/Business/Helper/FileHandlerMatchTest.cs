//
//  FileHandlerMatchTest.cs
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

using System.Diagnostics;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace XG.Test.Business.Helper
{
	/// <summary>
	/// Which file a handler runs on: its regex against the full path, and never for long, as the
	/// owner writes the regex and a bot the file name.
	/// </summary>
	[TestFixture]
	public class FileHandlerMatchTest
	{
		[Test]
		public void TheRegexSeesTheFullPathIgnoringCase()
		{
			Assert.IsTrue(XG.Business.Helper.FileActions.HandlerMatches("/downloads/tv/Some.Show.S01E01.RAR", @"^/downloads/tv/.*\.rar$"));
			Assert.IsFalse(XG.Business.Helper.FileActions.HandlerMatches("/downloads/movies/Some.Movie.rar", @"^/downloads/tv/"));
		}

		[Test]
		public void ACatastrophicRegexStopsInTime()
		{
			// about 2^32 steps without the limit: long enough to hit it, short enough to fail if it is ignored
			var watch = Stopwatch.StartNew();
			Assert.Throws<RegexMatchTimeoutException>(() => XG.Business.Helper.FileActions.HandlerMatches("/downloads/" + new string('a', 32) + "!", "^/downloads/(a+)+$"));
			Assert.Less(watch.Elapsed.TotalSeconds, 10);
		}
	}
}
