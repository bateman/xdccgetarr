//
//  CompatHttpTest.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using NUnit.Framework;
using XG.Plugin.Webserver.Kestrel;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// How the Newznab and SABnzbd APIs read a request on Kestrel, as the Nancy modules did.
	/// </summary>
	[TestFixture]
	public class CompatHttpTest
	{
		static IFormFile File(string aField, string aText)
		{
			var bytes = Encoding.UTF8.GetBytes(aText);
			return new FormFile(new MemoryStream(bytes), 0, bytes.Length, aField, aField + ".nzb");
		}

		static FormCollection Form(Dictionary<string, StringValues> aFields, params IFormFile[] aFiles)
		{
			var files = new FormFileCollection();
			files.AddRange(aFiles);
			return new FormCollection(aFields, files);
		}

		[Test]
		public void TheQueryWinsOverTheFormAndNamesAreCaseInsensitive()
		{
			var query = new QueryCollection(new Dictionary<string, StringValues> { { "Mode", "addfile" }, { "cat", new StringValues(new[] { "tv", "movies" }) } });
			var form = Form(new Dictionary<string, StringValues> { { "mode", "queue" }, { "APIKEY", "key" } });

			var parameters = CompatHttp.Parameters(query, form);

			Assert.AreEqual("addfile", parameters["mode"]);
			Assert.AreEqual("key", parameters["apikey"]);
			Assert.AreEqual("tv,movies", parameters["CAT"]);
			Assert.AreEqual(3, parameters.Count);
			Assert.AreEqual(2, CompatHttp.Parameters(query, null).Count);
		}

		[Test]
		public void TheUploadIsNameOrNzbfileElseTheFirstFile()
		{
			var none = new Dictionary<string, StringValues>();
			Assert.AreEqual("b", Encoding.UTF8.GetString(CompatHttp.Upload(Form(none, File("other", "a"), File("nzbfile", "b"))).Result));
			Assert.AreEqual("c", Encoding.UTF8.GetString(CompatHttp.Upload(Form(none, File("other", "a"), File("name", "c"))).Result));
			Assert.AreEqual("a", Encoding.UTF8.GetString(CompatHttp.Upload(Form(none, File("other", "a"))).Result));
			Assert.IsNull(CompatHttp.Upload(Form(none)).Result);
			Assert.IsNull(CompatHttp.Upload(null).Result);
			// a large upload is cut one byte past the limit: the handler says it is too large
			var large = CompatHttp.Upload(Form(none, File("name", new string('x', XG.Plugin.Webserver.Compat.Nzb.SyntheticNzb.MaxLength * 2)))).Result;
			Assert.AreEqual(XG.Plugin.Webserver.Compat.Nzb.SyntheticNzb.MaxLength + 1, large.Length);
		}

		[Test]
		public void TheApiUrlIsBuiltFromTheHostHeader()
		{
			var context = new DefaultHttpContext();
			context.Request.Scheme = "http";
			context.Request.Host = new HostString("xg.example.com:5556");
			Assert.AreEqual("http://xg.example.com:5556/newznab/api", CompatHttp.ApiUrl(context.Request, CompatHttp.NewznabPath));

			// no default port, no forwarded header
			context.Request.Host = new HostString("xg.example.com:80");
			context.Request.Headers["X-Forwarded-Host"] = "proxy.example";
			Assert.AreEqual("http://xg.example.com/newznab/api", CompatHttp.ApiUrl(context.Request, CompatHttp.NewznabPath));
		}
	}
}
