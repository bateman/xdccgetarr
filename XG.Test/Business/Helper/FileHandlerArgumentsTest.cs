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
using System.Text;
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
		static bool IsSpace(char c)
		{
			return c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r';
		}

		/// <summary>
		/// eglib's split_cmdline (mono/eglib/gshell.c), with which Mono 6.12 splits the arguments of
		/// a process it starts without a shell.
		/// </summary>
		static List<string> SplitLikeMono(string aLine)
		{
			var args = new List<string>();
			var current = new StringBuilder();
			bool escaped = false, fresh = true;
			char quote = '\0';
			for (int i = 0; i < aLine.Length; i++)
			{
				char c = aLine[i];
				if (escaped)
				{
					if (quote == '"')
					{
						if (!(c == '$' || c == '`' || c == '"' || c == '\\'))
						{
							current.Append('\\');
						}
						current.Append(c);
					}
					else if (!IsSpace(c))
					{
						current.Append(c);
					}
					escaped = false;
				}
				else if (quote != '\0')
				{
					if (c == quote)
					{
						quote = '\0';
						if (fresh && (i + 1 == aLine.Length || IsSpace(aLine[i + 1])))
						{
							args.Add(current.ToString());
							current.Clear();
						}
					}
					else if (c == '\\')
					{
						escaped = true;
					}
					else
					{
						current.Append(c);
					}
				}
				else if (IsSpace(c))
				{
					if (current.Length > 0)
					{
						args.Add(current.ToString());
						current.Clear();
					}
				}
				else if (c == '\\')
				{
					escaped = true;
				}
				else if (c == '\'' || c == '"')
				{
					fresh = current.Length == 0;
					quote = c;
				}
				else
				{
					current.Append(c);
				}
			}
			if (escaped || quote != '\0')
			{
				// Mono refuses to start the process
				throw new FormatException("unfinished escape or quote: " + aLine);
			}
			if (current.Length > 0)
			{
				args.Add(current.ToString());
			}
			return args;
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
		public void TheSplitterSplitsAsMonoDoes()
		{
			CollectionAssert.AreEqual(new[] { "x", "/a b/c d", "e" }, SplitLikeMono("x \"/a b/c d\" e"));
			CollectionAssert.AreEqual(new[] { "x", "a", "b" }, SplitLikeMono("x a\tb"));
			Assert.Throws<FormatException>(() => SplitLikeMono("x a\"b"));
		}

		[Test]
		public void ANameABotChoseIsOneArgument()
		{
			foreach (string sent in Names)
			{
				string path = "/downloads/tv/" + new XG.Model.Domain.File(sent, 1).Name;
				Assert.AreNotEqual(0, System.IO.Path.GetFileName(path).Trim('.').Length, sent + ": a file, not the folder");

				var quoted = SplitLikeMono(XG.Business.Helper.FileActions.FillPlaceholders("x \"%PATH%\" \"%FOLDER%/\"", path));
				CollectionAssert.AreEqual(new[] { "x", path, "/downloads/tv/" }, quoted, sent);

				var unquoted = SplitLikeMono(XG.Business.Helper.FileActions.FillPlaceholders("x %PATH% %FOLDER%/", path));
				CollectionAssert.AreEqual(new[] { "x", path, "/downloads/tv/" }, unquoted, sent);

				foreach (string placeholder in new[] { "%FILE%", "%FILENAME%" })
				{
					var name = SplitLikeMono(XG.Business.Helper.FileActions.FillPlaceholders(placeholder, path));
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
			CollectionAssert.AreEqual(new[] { "x", path, "/downloads/my tv/" }, SplitLikeMono(XG.Business.Helper.FileActions.FillPlaceholders("x \"%PATH%\" \"%FOLDER%/\"", path)));
			Assert.AreEqual(5, SplitLikeMono(XG.Business.Helper.FileActions.FillPlaceholders("x %PATH% %FOLDER%/", path)).Count);
			CollectionAssert.AreEqual(new[] { "x", "/downloads/tv/Some.Show.S01E01_(1).mkv" }, SplitLikeMono(XG.Business.Helper.FileActions.FillPlaceholders("x %PATH%", "/downloads/tv/Some.Show.S01E01_(1).mkv")));
		}
	}
}
