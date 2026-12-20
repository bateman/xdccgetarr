//
//  FileHandlers.cs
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
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The file handlers of a PUT /config/filehandlers, in the shape GET /config sends them: XG runs
	/// their commands on every finished file whose full path matches (FileActions). They replace all of them.
	/// Without the web server, to be testable.
	/// </summary>
	public static class FileHandlerUpdate
	{
		public const int MaxHandlers = 50;

		/// <summary>
		/// The processes of a handler, a list linked by next.
		/// </summary>
		public const int MaxProcesses = 20;

		/// <param name="aErrors">gets what is wrong; nothing may be applied then</param>
		/// <returns>the handlers, null when something is wrong</returns>
		public static List<FileHandler> Parse(JObject aBody, List<string> aErrors)
		{
			JToken token;
			if (aBody == null || !aBody.TryGetValue("fileHandlers", out token) || token.Type != JTokenType.Array)
			{
				aErrors.Add("fileHandlers is required, a list");
				return null;
			}
			var items = (JArray)token;
			if (items.Count > MaxHandlers)
			{
				aErrors.Add("fileHandlers must be at most " + MaxHandlers);
				return null;
			}

			var handlers = new List<FileHandler>();
			for (int a = 0; a < items.Count; a++)
			{
				string name = "fileHandlers[" + a + "]";
				if (items[a].Type != JTokenType.Object)
				{
					aErrors.Add(name + " must be an object");
					continue;
				}
				var item = (JObject)items[a];
				var reader = new BodyReader(item, aErrors);
				string regex = reader.String("regex");
				if (regex == null)
				{
					// a regex that is no string has its error already
					if (!reader.Has("regex"))
					{
						aErrors.Add(name + ".regex is required");
					}
				}
				else if (regex.Trim().Length == 0)
				{
					aErrors.Add(name + ".regex is required");
				}
				else if (!IsRegex(regex))
				{
					aErrors.Add(name + ".regex is not a valid regular expression");
				}
				handlers.Add(new FileHandler { Regex = regex, Process = ParseProcesses(item, name, aErrors) });
			}
			return aErrors.Count == 0 ? handlers : null;
		}

		// as FileActions matches it
		static bool IsRegex(string aRegex)
		{
			try
			{
				new Regex(aRegex, RegexOptions.IgnoreCase);
				return true;
			}
			catch (ArgumentException)
			{
				return false;
			}
		}

		static FileHandlerProcess ParseProcesses(JObject aHandler, string aName, List<string> aErrors)
		{
			FileHandlerProcess first = null, last = null;
			JToken token = aHandler["process"];
			string name = aName + ".process";
			for (int count = 1; token != null && token.Type != JTokenType.Null; count++)
			{
				if (token.Type != JTokenType.Object)
				{
					aErrors.Add(name + " must be an object");
					return null;
				}
				if (count > MaxProcesses)
				{
					aErrors.Add(aName + " must have at most " + MaxProcesses + " commands");
					return null;
				}
				var item = (JObject)token;
				var reader = new BodyReader(item, aErrors);
				string command = reader.String("command");
				string arguments = reader.String("arguments", 4096);
				// missing or blank: FileActions runs no command without arguments, nor the ones after it;
				// a value that is no string has its error already
				if (reader.Has("command") == (command != null) && string.IsNullOrWhiteSpace(command))
				{
					aErrors.Add(name + ".command is required");
				}
				if (reader.Has("arguments") == (arguments != null) && string.IsNullOrWhiteSpace(arguments))
				{
					aErrors.Add(name + ".arguments is required");
				}
				var process = new FileHandlerProcess { Command = Trim(command), Arguments = Trim(arguments) };
				if (last == null)
				{
					first = process;
				}
				else
				{
					last.Next = process;
				}
				last = process;
				token = item["next"];
				name += ".next";
			}
			if (first == null)
			{
				aErrors.Add(aName + ".process is required: a handler needs a command");
			}
			return first;
		}

		static string Trim(string aValue)
		{
			return aValue == null ? null : aValue.Trim();
		}
	}
}
