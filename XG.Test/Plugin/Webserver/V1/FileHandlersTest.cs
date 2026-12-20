//
//  FileHandlersTest.cs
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
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Config.Properties;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class FileHandlersTest
	{
		static List<FileHandler> Parse(string aJson, List<string> aErrors)
		{
			return FileHandlerUpdate.Parse((JObject)Json.Parse(aJson), aErrors);
		}

		const string Unrar = "{\"regex\":\"\\\\.(rar|zip)$\",\"process\":{\"command\":\" /usr/bin/unrar \",\"arguments\":\"x %PATH% %FOLDER%\"," +
			"\"next\":{\"command\":\"/bin/rm\",\"arguments\":\"%PATH%\",\"next\":null}}}";

		[Test]
		public void ReadsTheShapeOfGetConfig()
		{
			var errors = new List<string>();
			var handlers = Parse("{\"fileHandlers\":[" + Unrar + "]}", errors);
			CollectionAssert.IsEmpty(errors);
			Assert.AreEqual(1, handlers.Count);
			Assert.AreEqual("\\.(rar|zip)$", handlers[0].Regex);
			Assert.AreEqual("/usr/bin/unrar", handlers[0].Process.Command);
			Assert.AreEqual("x %PATH% %FOLDER%", handlers[0].Process.Arguments);
			Assert.AreEqual("/bin/rm", handlers[0].Process.Next.Command);
			Assert.IsNull(handlers[0].Process.Next.Next);

			// what GET /config sends back is what was saved
			var settings = new Settings();
			settings.SetFileHandlers(handlers);
			var config = (JObject)Json.Parse(Json.Serialize(ConfigResource.From(settings)));
			var again = Parse(new JObject { { "fileHandlers", config["fileHandlers"] } }.ToString(), errors);
			CollectionAssert.IsEmpty(errors);
			Assert.AreEqual("/bin/rm", again[0].Process.Next.Command);

			// none at all is allowed: XG runs nothing
			CollectionAssert.IsEmpty(Parse("{\"fileHandlers\":[]}", errors));
			CollectionAssert.IsEmpty(errors);
		}

		[Test]
		public void RefusesWhatIsWrong()
		{
			string process = "\"process\":{\"command\":\"/bin/true\",\"arguments\":\"%PATH%\"}";
			foreach (string body in new[]
			{
				"{}",
				"{\"fileHandlers\":{}}",
				"{\"fileHandlers\":[5]}",
				"{\"fileHandlers\":[{" + process + "}]}",
				"{\"fileHandlers\":[{\"regex\":\" \"," + process + "}]}",
				"{\"fileHandlers\":[{\"regex\":\"(unclosed\"," + process + "}]}",
				"{\"fileHandlers\":[{\"regex\":\"a\\nb\"," + process + "}]}",
				"{\"fileHandlers\":[{\"regex\":\".*\"}]}",
				"{\"fileHandlers\":[{\"regex\":\".*\",\"process\":5}]}",
				"{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\"/bin/true\"}}]}",
				"{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"arguments\":\"%PATH%\"}}]}",
				"{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\" \",\"arguments\":\"%PATH%\"}}]}",
				// a line break would end a line of the log that names the command
				"{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\"/bin/true\",\"arguments\":\"%PATH%\\r\\nrm -rf /\"}}]}",
				"{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\"/bin/true\",\"arguments\":\"%PATH%\",\"next\":{\"command\":\"/bin/rm\"}}}]}"
			})
			{
				var errors = new List<string>();
				Assert.IsNull(Parse(body, errors), body);
				Assert.IsNotEmpty(errors, body);
			}
			// one error for a value that is no string
			var wrongType = new List<string>();
			Parse("{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":5,\"arguments\":\"%PATH%\"}}]}", wrongType);
			Assert.AreEqual(1, wrongType.Count, string.Join("; ", wrongType));
		}

		[Test]
		public void CapsHandlersAndCommands()
		{
			string handler = "{\"regex\":\".*\",\"process\":{\"command\":\"/bin/true\",\"arguments\":\"%PATH%\"}}";
			var errors = new List<string>();
			Assert.IsNotNull(Parse("{\"fileHandlers\":[" + string.Join(",", Enumerable.Repeat(handler, FileHandlerUpdate.MaxHandlers)) + "]}", errors));
			Assert.IsNull(Parse("{\"fileHandlers\":[" + string.Join(",", Enumerable.Repeat(handler, FileHandlerUpdate.MaxHandlers + 1)) + "]}", errors));

			// a chain one longer than allowed
			var process = new JObject { { "command", "/bin/true" }, { "arguments", "%PATH%" } };
			var first = process;
			for (int a = 1; a <= FileHandlerUpdate.MaxProcesses; a++)
			{
				var next = new JObject { { "command", "/bin/true" }, { "arguments", "%PATH%" } };
				process["next"] = next;
				process = next;
			}
			var body = new JObject { { "fileHandlers", new JArray(new JObject { { "regex", ".*" }, { "process", first } }) } };
			errors.Clear();
			Assert.IsNull(Parse(body.ToString(), errors));
			StringAssert.Contains("at most " + FileHandlerUpdate.MaxProcesses + " commands", string.Join("; ", errors));
		}
	}
}
