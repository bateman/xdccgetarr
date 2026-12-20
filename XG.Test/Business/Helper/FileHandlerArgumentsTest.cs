//
//  FileHandlerArgumentsTest.cs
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
using System.Diagnostics;
using NUnit.Framework;

namespace XG.Test.Business.Helper
{
	/// <summary>
	/// The command line of a file handler for a file whose name a bot chose: the owner's arguments,
	/// as many as the owner wrote, whatever the name.
	/// </summary>
	[TestFixture]
	public class FileHandlerArgumentsTest
	{
		/// <summary>
		/// The arguments a command gets from XG: .NET splits the one arguments string of a file handler
		/// itself (at spaces and tabs, with double quotes and backslashes before them), so the test
		/// starts printf the same way and reads back what it got, one argument per NUL.
		/// </summary>
		static List<string> SplitArguments(string aLine)
		{
			var info = new ProcessStartInfo("printf", "%s\\0 " + aLine)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true
			};
			using (var process = System.Diagnostics.Process.Start(info))
			{
				string output = process.StandardOutput.ReadToEnd();
				process.WaitForExit();
				var args = new List<string>(output.Split('\0'));
				// after the last NUL
				args.RemoveAt(args.Count - 1);
				return args;
			}
		}

		static readonly string[] Names =
		{
			"Some Show S01E01.mkv",
			"a\tb.mkv",
			"a\u000bb\u000cc d.mkv",
			"a\"b.mkv",
			"it's.mkv",
			"a\\b.mkv",
			"-x.mkv",
			"\"\"",
			"?",
			"..",
			".",
			""
		};

		[Test]
		public void DotNetSplitsAtSpacesAndQuotes()
		{
			CollectionAssert.AreEqual(new[] { "x", "/a b/c d", "e" }, SplitArguments("x \"/a b/c d\" e"));
			CollectionAssert.AreEqual(new[] { "x", "a", "b" }, SplitArguments("x a\tb"));
			// a lone quote runs to the end, a newline or a single quote splits nothing
			CollectionAssert.AreEqual(new[] { "x", "ab c" }, SplitArguments("x a\"b c"));
			CollectionAssert.AreEqual(new[] { "x", "a\nb'c" }, SplitArguments("x a\nb'c"));
		}

		[Test]
		public void ANameABotChoseIsOneArgument()
		{
			foreach (string sent in Names)
			{
				string path = "/downloads/tv/" + new XG.Model.Domain.File(sent, 1).Name;
				Assert.AreNotEqual(0, System.IO.Path.GetFileName(path).Trim('.').Length, sent + ": a file, not the folder");

				var quoted = SplitArguments(XG.Business.Helper.FileActions.FillPlaceholders("x \"%PATH%\" \"%FOLDER%/\"", path));
				CollectionAssert.AreEqual(new[] { "x", path, "/downloads/tv/" }, quoted, sent);

				var unquoted = SplitArguments(XG.Business.Helper.FileActions.FillPlaceholders("x %PATH% %FOLDER%/", path));
				CollectionAssert.AreEqual(new[] { "x", path, "/downloads/tv/" }, unquoted, sent);

				foreach (string placeholder in new[] { "%FILE%", "%FILENAME%" })
				{
					var name = SplitArguments(XG.Business.Helper.FileActions.FillPlaceholders(placeholder, path));
					Assert.AreEqual(1, name.Count, sent);
					Assert.IsFalse(name[0].StartsWith("-", StringComparison.Ordinal), sent + ": no option");
				}
			}
		}

		[Test]
		public void AFolderWithSpacesNeedsTheQuotes()
		{
			// the owner's folders may have spaces; a renamed file ends in "_(1)", without one
			const string path = "/downloads/my tv/Some.Show.S01E01_(1).mkv";
			CollectionAssert.AreEqual(new[] { "x", path, "/downloads/my tv/" }, SplitArguments(XG.Business.Helper.FileActions.FillPlaceholders("x \"%PATH%\" \"%FOLDER%/\"", path)));
			Assert.AreEqual(5, SplitArguments(XG.Business.Helper.FileActions.FillPlaceholders("x %PATH% %FOLDER%/", path)).Count);
			CollectionAssert.AreEqual(new[] { "x", "/downloads/tv/Some.Show.S01E01_(1).mkv" }, SplitArguments(XG.Business.Helper.FileActions.FillPlaceholders("x %PATH%", "/downloads/tv/Some.Show.S01E01_(1).mkv")));
		}
	}
}
