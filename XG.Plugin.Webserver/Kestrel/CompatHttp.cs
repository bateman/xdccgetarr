//
//  CompatHttp.cs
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using XG.Plugin.Webserver.Compat;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Nzb;
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Plugin.Webserver.Kestrel
{
	/// <summary>
	/// The Newznab indexer ({base}/newznab/api, for Prowlarr) and the SABnzbd download client
	/// ({base}/sabnzbd/api, for Sonarr, Radarr and Prowlarr) on Kestrel, as the Nancy modules
	/// answered them. They authenticate with the apikey parameter themselves and answer in their
	/// own protocol, not with the login of the web API v1.
	/// </summary>
	public static class CompatHttp
	{
		public const string NewznabPath = "/newznab";
		public const string SabnzbdPath = "/sabnzbd";

		/// <summary>
		/// The query and the form fields, also those of a multipart upload, with case insensitive
		/// names; the query wins. A name sent twice has its values joined by commas.
		/// </summary>
		public static IDictionary<string, string> Parameters(IQueryCollection aQuery, IFormCollection aForm)
		{
			var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var pair in aQuery)
			{
				parameters[pair.Key] = pair.Value.ToString();
			}
			if (aForm != null)
			{
				foreach (var pair in aForm)
				{
					if (!parameters.ContainsKey(pair.Key))
					{
						parameters.Add(pair.Key, pair.Value.ToString());
					}
				}
			}
			return parameters;
		}

		/// <summary>
		/// The absolute url of an api endpoint, as the client addressed it: the scheme XG answers
		/// with and the Host header, without a default port; no forwarded header is read.
		/// </summary>
		public static string ApiUrl(HttpRequest aRequest, string aBasePath)
		{
			string host = aRequest.Host.HasValue ? aRequest.Host.Value : Dns.GetHostName();
			Uri uri;
			string authority = Uri.TryCreate(aRequest.Scheme + "://" + host, UriKind.Absolute, out uri)
				? uri.GetLeftPart(UriPartial.Authority)
				: aRequest.Scheme + "://" + host;
			return authority + aRequest.PathBase.Value + aBasePath + "/api";
		}

		/// <summary>
		/// The nzb of an addfile, field "name" or "nzbfile" as SABnzbd takes it, else the first file;
		/// a synthetic nzb is tiny, a larger upload is cut one byte past the limit.
		/// </summary>
		public static async Task<byte[]> Upload(IFormCollection aForm)
		{
			if (aForm == null)
			{
				return null;
			}
			var file = aForm.Files.FirstOrDefault(f => f.Name == "name" || f.Name == "nzbfile") ?? aForm.Files.FirstOrDefault();
			if (file == null)
			{
				return null;
			}
			using (var stream = file.OpenReadStream())
			{
				var upload = await KestrelHttp.ReadBody(stream, SyntheticNzb.MaxLength);
				return upload.Length > SyntheticNzb.MaxLength ? new byte[SyntheticNzb.MaxLength + 1] : upload;
			}
		}

		static async Task<IFormCollection> Form(HttpRequest aRequest)
		{
			if (!aRequest.HasFormContentType)
			{
				return null;
			}
			try
			{
				return await aRequest.ReadFormAsync();
			}
			catch (Exception ex) when (ex is System.IO.InvalidDataException || ex is Microsoft.AspNetCore.Http.BadHttpRequestException)
			{
				// a broken or too large form: SABnzbd's and Newznab's own answer for a missing field, as on Nancy
				return null;
			}
		}

		public static async Task Sabnzbd(HttpContext aContext, SabnzbdHandler aHandler)
		{
			var form = await Form(aContext.Request);
			string json;
			if (aHandler != null)
			{
				var parameters = Parameters(aContext.Request.Query, form);
				var upload = await Upload(form);
				string client = CompatJob.ClientFromUserAgent(aContext.Request.Headers.UserAgent.ToString());
				// an addurl can wait for the bots as a search does, see Newznab
				json = await Task.Factory.StartNew(() => aHandler.Handle(parameters, upload, client), TaskCreationOptions.LongRunning);
			}
			else
			{
				json = SabnzbdHandler.Error("XG is starting");
			}
			await Answer(aContext, Encoding.UTF8.GetBytes(json), SabnzbdHandler.ContentType + "; charset=utf-8");
		}

		public static async Task Newznab(HttpContext aContext)
		{
			var form = await Form(aContext.Request);
			var parameters = Parameters(aContext.Request.Query, form);
			string apiUrl = ApiUrl(aContext.Request, NewznabPath);
			// a search can wait a minute for the bots: on a thread of its own, not one of Kestrel's
			var result = await Task.Factory.StartNew(() => new NewznabHandler(CompatApiKeys.IsValid).Handle(parameters, apiUrl), TaskCreationOptions.LongRunning);
			if (!string.IsNullOrEmpty(result.FileName))
			{
				// Latin-1, as Nowin wrote it (KestrelHost lets this header through)
				aContext.Response.Headers["Content-Disposition"] = "attachment; filename=\"" + result.FileName.Replace("\"", "") + "\"";
				await Answer(aContext, result.Body, result.ContentType, result.StatusCode);
			}
			else
			{
				await Answer(aContext, result.Body, result.ContentType + "; charset=utf-8", result.StatusCode);
			}
		}

		static Task Answer(HttpContext aContext, byte[] aBody, string aContentType, int aStatusCode = StatusCodes.Status200OK)
		{
			aContext.Response.StatusCode = aStatusCode;
			aContext.Response.ContentType = aContentType;
			return KestrelHttp.Body(aContext, aBody);
		}
	}
}
