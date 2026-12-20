//
//  KestrelHttp.cs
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

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.Kestrel
{
	/// <summary>
	/// Kestrel's request as the request model of the handlers, and their answer as Kestrel's response.
	/// </summary>
	public static class KestrelHttp
	{
		/// <summary>
		/// The path as the client sent it below the URL base (SecurityGate), without the query: escaped
		/// characters stay escaped, as Nowin passed them, so that UiPaths sees what the browser will see
		/// in a Location. Kestrel's own Path is decoded; it is taken for a request in another form (an
		/// absolute URL) and for a URL base the client sent escaped.
		/// </summary>
		public static string RawPath(HttpContext aContext)
		{
			var feature = aContext.Features.Get<IHttpRequestFeature>();
			string target = feature != null ? feature.RawTarget : null;
			string decoded = aContext.Request.Path.Value;
			if (string.IsNullOrEmpty(decoded))
			{
				decoded = "/";
			}
			if (string.IsNullOrEmpty(target) || target[0] != '/')
			{
				return decoded;
			}
			int query = target.IndexOf('?');
			string path = query < 0 ? target : target.Substring(0, query);
			string pathBase = aContext.Request.PathBase.Value;
			if (!string.IsNullOrEmpty(pathBase))
			{
				if (!path.StartsWith(pathBase, StringComparison.OrdinalIgnoreCase) || (path.Length > pathBase.Length && path[pathBase.Length] != '/'))
				{
					return decoded;
				}
				path = path.Substring(pathBase.Length);
				return path.Length == 0 ? "/" : path;
			}
			return path;
		}

		/// <summary>
		/// The address of the client's TCP connection, IPv4 as IPv4 also on a dual-stack socket;
		/// no header of the request can change it.
		/// </summary>
		public static IPAddress RemoteIp(HttpContext aContext)
		{
			var address = aContext.Connection.RemoteIpAddress;
			return address != null && address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
		}

		/// <param name="aMaxBodyBytes">reads one byte more, so the handler can tell the body is too large; 0 reads none</param>
		public static async Task<HttpRequestData> ToData(HttpContext aContext, int aMaxBodyBytes)
		{
			var request = aContext.Request;
			var remote = RemoteIp(aContext);
			var data = new HttpRequestData
			{
				Method = request.Method.ToUpperInvariant(),
				Path = RawPath(aContext),
				QueryString = request.QueryString.Value ?? "",
				RemoteIp = remote,
				RemoteAddress = remote != null ? remote.ToString() : null,
				ForwardedFor = SecurityGate.ForwardedFor(request),
				Authenticated = SecurityGate.IsAuthenticated(aContext),
				PathBase = request.PathBase.Value ?? ""
			};
			var caller = SecurityGate.CallerOf(aContext);
			if (caller != null)
			{
				data.Caller = caller;
				// the log names the client, also behind a proxy
				data.RemoteAddress = caller.ToString();
			}
			// a name sent twice: its values joined by commas, as Nancy had them
			foreach (var pair in request.Query)
			{
				data.Query[pair.Key] = pair.Value.ToString();
			}
			foreach (var header in request.Headers)
			{
				string first = header.Value.FirstOrDefault();
				if (first != null)
				{
					data.Headers[header.Key] = first;
				}
			}
			foreach (var cookie in request.Cookies)
			{
				if (!data.Cookies.ContainsKey(cookie.Key))
				{
					data.Cookies[cookie.Key] = cookie.Value;
				}
			}
			if (aMaxBodyBytes > 0)
			{
				data.Body = await ReadBody(request.Body, aMaxBodyBytes);
			}
			return data;
		}

		/// <summary>
		/// Reads a body up to one byte more than aMaxBytes, without blocking a thread (Kestrel
		/// allows no synchronous reads).
		/// </summary>
		public static async Task<byte[]> ReadBody(Stream aStream, int aMaxBytes)
		{
			using (var memory = new MemoryStream())
			{
				var buffer = new byte[8192];
				int read;
				while (memory.Length <= aMaxBytes && (read = await aStream.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, (long)aMaxBytes + 1 - memory.Length))) > 0)
				{
					memory.Write(buffer, 0, read);
				}
				return memory.ToArray();
			}
		}

		public static Task Write(HttpContext aContext, HttpResponseData aData)
		{
			var response = aContext.Response;
			response.StatusCode = aData.StatusCode;
			foreach (var header in aData.Headers)
			{
				response.Headers[header.Key] = header.Value;
			}
			foreach (var cookie in aData.SetCookies)
			{
				response.Headers.Append("Set-Cookie", cookie);
			}
			if (aData.FilePath != null)
			{
				return StaticFiles.Send(aContext, aData.FilePath, aData.ContentType);
			}
			if (aData.ContentType != null)
			{
				response.ContentType = aData.ContentType;
			}
			return Body(aContext, aData.Body);
		}

		/// <summary>
		/// The body with its length; none for HEAD, which only gets the headers.
		/// </summary>
		public static Task Body(HttpContext aContext, byte[] aBody)
		{
			if (aBody == null)
			{
				return Task.CompletedTask;
			}
			aContext.Response.ContentLength = aBody.Length;
			if (HttpMethods.IsHead(aContext.Request.Method) || aBody.Length == 0)
			{
				return Task.CompletedTask;
			}
			return aContext.Response.Body.WriteAsync(aBody, 0, aBody.Length);
		}
	}
}
