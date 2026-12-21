//
//  AuthHandler.cs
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
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The login, the logout and the change of the web password.
	/// </summary>
	public class AuthHandler : V1Handler
	{
		readonly Func<TimeSpan, Task> _delay;

		/// <param name="aDelay">waits after a wrong password (Auth.FailedLoginDelay)</param>
		public AuthHandler(WebState aState, Func<TimeSpan, Task> aDelay) : base(aState)
		{
			_delay = aDelay;
		}

		public async Task<HttpResponseData> Login(HttpRequestData aRequest)
		{
			string password = null;
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (body != null)
			{
				password = new BodyReader(body, errors).String("password", 4096);
			}
			if (errors.Count > 0 || password == null)
			{
				return Error(HttpStatus.BadRequest, "password is required");
			}

			string hash = Auth.HashPassword(State.Salt, password);
			if (!Auth.FixedTimeEquals(hash, State.PasswortHash))
			{
				Log.Warn("Login() wrong password from " + aRequest.RemoteAddress);
				await _delay(Auth.FailedLoginDelay);
				return Error(HttpStatus.Unauthorized, "Wrong password");
			}

			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LoginCookie(State.PasswortHash, aRequest.Header("X-Forwarded-Proto")));
			return response;
		}

		public HttpResponseData Logout(HttpRequestData aRequest)
		{
			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LogoutCookie(aRequest.Header("X-Forwarded-Proto")));
			return response;
		}

		/// <summary>
		/// Whether the browser may use XG, how it logs in, and whether it needs the login page at all:
		/// not when the security settings let it in (the interface shows no logout then).
		/// </summary>
		public HttpResponseData LoggedIn(HttpRequestData aRequest)
		{
			bool cookie = Auth.IsLoggedIn(aRequest.Cookie(Auth.CookieName), State.PasswortHash);
			bool loggedIn = cookie || aRequest.Authenticated;
			var auth = new JObject
			{
				{ "loggedIn", loggedIn },
				{ "authenticationMethod", Security.SecuritySettings.ApiName(State.Security.Method) },
				{ "loginRequired", !aRequest.Authenticated }
			};
			// for whom is in only: a stranger learns nothing of the password
			if (loggedIn)
			{
				auth["passwordIsDefault"] = Auth.IsDefaultPassword(State.Salt, State.PasswortHash);
			}
			return Ok(auth);
		}

		/// <summary>
		/// Takes effect at once: this browser gets the cookie of the new password, every other
		/// session (other browsers, the messages hub's connections) has to log in again.
		/// </summary>
		public async Task<HttpResponseData> ChangePassword(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var change = errors.Count == 0 ? PasswordChange.Parse(body, errors) : null;
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			// a 400, not a 401: the browser is still logged in. Slow, as a wrong login
			if (!change.IsCurrent(State.Salt, State.PasswortHash))
			{
				Log.Warn("ChangePassword() wrong current password from " + aRequest.RemoteAddress);
				await _delay(Auth.FailedLoginDelay);
				return Error(HttpStatus.BadRequest, PasswordChange.WrongCurrent);
			}

			var settings = State.Settings;
			string hash = change.ApplyTo(settings, State.Salt, settings.Save);
			State.PasswortHash = hash;
			Log.Warn("ChangePassword() " + aRequest.RemoteAddress + " changed the web password");

			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LoginCookie(hash, aRequest.Header("X-Forwarded-Proto")));
			return response;
		}
	}
}
