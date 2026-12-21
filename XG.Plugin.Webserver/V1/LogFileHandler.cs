//
//  LogFileHandler.cs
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
using System.IO;
using System.Linq;
using XG.Business.Helper;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// System → Log Files, as Sonarr's: the files of FileLogging, one of them as text, and Clear.
	/// </summary>
	public class LogFileHandler : V1Handler
	{
		public LogFileHandler(WebState aState) : base(aState) {}

		public HttpResponseData ListLogFiles(HttpRequestData aRequest)
		{
			return Ok(FileLogging.List().Select(f => new LogFileResource
			{
				Filename = f.Name,
				LastWriteTime = f.LastWriteTimeUtc,
				Size = f.Length
			}).ToList());
		}

		public HttpResponseData GetLogFile(HttpRequestData aRequest)
		{
			string path = FileLogging.PathOf(aRequest.RouteValue("filename"));
			if (path == null)
			{
				return Error(HttpStatus.NotFound, "no such log file");
			}
			byte[] content;
			try
			{
				// in memory: the file grows while it is sent; log4net writes it at most 10 MB
				using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
				using (var copy = new MemoryStream())
				{
					stream.CopyTo(copy);
					content = copy.ToArray();
				}
			}
			catch (FileNotFoundException)
			{
				return Error(HttpStatus.NotFound, "no such log file");
			}
			var response = new HttpResponseData(HttpStatus.OK)
			{
				ContentType = "text/plain; charset=utf-8",
				Body = content
			};
			response.Headers["Cache-Control"] = "no-store";
			return response;
		}

		public HttpResponseData ClearLogFiles(HttpRequestData aRequest)
		{
			int deleted = FileLogging.Clear();
			Log.Info("ClearLogFiles() " + aRequest.RemoteAddress + " deleted " + deleted + " log files");
			return NoContent();
		}
	}

	public class LogFileResource
	{
		public string Filename { get; set; }
		public DateTime LastWriteTime { get; set; }
		public long Size { get; set; }
	}
}
