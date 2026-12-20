//
//  ApiV1Module.cs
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
using System.Threading;
using System.Threading.Tasks;
using Nancy;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.V1;

namespace XG.Plugin.Webserver.Nancy
{
	/// <summary>
	/// The web API v1 of the new web interface on Nancy: its routes, login check and handlers
	/// are V1Router's; this only turns Nancy's request into the request model and back.
	/// </summary>
	public class ApiV1Module : NancyModule
	{
		public const string BasePath = V1Router.BasePath;

		// one for all requests (Nancy creates a module for each): it keeps no state of a request
		static readonly V1Router Router = new V1Router(WebState.Current);

		public ApiV1Module() : base(BasePath)
		{
			// Nancy matches the routes itself, so HEAD, OPTIONS and 405 stay its own
			foreach (var route in Router.Routes)
			{
				var current = route;
				Func<dynamic, CancellationToken, Task<dynamic>> action = async (p, ct) =>
				{
					object parameters = p;
					return await Answer(current, parameters as DynamicDictionary);
				};
				switch (route.Method)
				{
					case "GET":
						Get[route.Pattern, true] = action;
						break;
					case "POST":
						Post[route.Pattern, true] = action;
						break;
					case "PUT":
						Put[route.Pattern, true] = action;
						break;
					case "DELETE":
						Delete[route.Pattern, true] = action;
						break;
					default:
						throw new InvalidOperationException("No Nancy route for " + route.Method);
				}
			}
		}

		async Task<Response> Answer(V1Route aRoute, DynamicDictionary aParameters)
		{
			HttpRequestData request;
			try
			{
				request = NancyHttp.ToData(Request, V1Handler.MaxBodyBytes);
				NancyHttp.Copy(aParameters, request.RouteValues);
			}
			catch (Exception ex)
			{
				// a body that can not be read (the client went away): the API's 500, as for a handler
				V1Handler.Log.Error("api v1 request failed", ex);
				return NancyHttp.ToNancy(V1Handler.Error(HttpStatus.InternalServerError, "Internal error"));
			}
			return NancyHttp.ToNancy(await Router.Invoke(aRoute, request));
		}
	}
}
