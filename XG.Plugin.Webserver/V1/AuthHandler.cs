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
using XG.Plugin.Webserver.Security;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The login, the logout and the change of the username and the web password.
	/// </summary>
	public class AuthHandler : V1Handler
	{
		readonly Func<TimeSpan, Task> _delay;

		/// <summary>Sonarr's: it does not tell which of the two is wrong</summary>
		public const string LoginFailed = "Incorrect Username or Password";

		/// <param name="aDelay">waits after a wrong password (Auth.FailedLoginDelay)</param>
		public AuthHandler(WebState aState, Func<TimeSpan, Task> aDelay) : base(aState)
		{
			_delay = aDelay;
		}

		public async Task<HttpResponseData> Login(HttpRequestData aRequest)
		{
			string username = null, password = null;
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (body != null)
			{
				var reader = new BodyReader(body, errors);
				username = reader.String("username", WebCredentials.MaxUsernameLength);
				password = reader.String("password", PasswordChange.MaxLength);
			}
			if (errors.Count > 0 || username == null || password == null)
			{
				return Error(HttpStatus.BadRequest, "username and password are required");
			}

			var credentials = State.Credentials;
			if (credentials == null || !await credentials.VerifyAsync(username, password))
			{
				// neither the username nor the password in the log: one is often typed into the other's field
				Log.Warn("Login() wrong username or password from " + aRequest.RemoteAddress);
				await _delay(Auth.FailedLoginDelay);
				return Error(HttpStatus.Unauthorized, LoginFailed);
			}
			if (credentials.NeedsRehash)
			{
				Rehash(credentials, password);
			}

			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LoginCookie(credentials.SessionToken, aRequest.Header("X-Forwarded-Proto")));
			return response;
		}

		/// <summary>
		/// A hash of other iterations (typed into xg.config) becomes Sonarr's, as Sonarr's login does:
		/// only while aVerified, the credentials the login was checked with, are still XG's, so a change
		/// of the password in between is never undone. True when it saved.
		/// </summary>
		public bool Rehash(WebCredentials aVerified, string aPassword)
		{
			// hashed outside the lock, which a change of the password waits for
			var next = aVerified.Rehashed(aPassword);
			lock (State.CredentialsLock)
			{
				if (!ReferenceEquals(State.Credentials, aVerified))
				{
					return false;
				}
				var settings = State.Settings;
				string oldPassword = settings.Password, oldSalt = settings.PasswordSalt;
				int oldIterations = settings.PasswordIterations;
				next.WriteTo(settings, false);
				try
				{
					settings.Save();
				}
				catch (Exception ex)
				{
					// the login itself worked; the next one tries again
					settings.Password = oldPassword;
					settings.PasswordSalt = oldSalt;
					settings.PasswordIterations = oldIterations;
					Log.Warn("Login() can not save the web password hashed again", ex);
					return false;
				}
				State.Credentials = next;
			}
			Log.Info("Login() hashed the web password again with " + WebCredentials.Iterations + " iterations, it had " + aVerified.HashIterations);
			return true;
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
			// one snapshot: a change in between does not mix two credentials
			var credentials = State.Credentials;
			bool cookie = credentials != null && Auth.IsLoggedIn(aRequest.Cookie(Auth.CookieName), credentials.SessionToken);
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
				auth["passwordIsDefault"] = credentials != null && credentials.IsDefaultPassword;
			}
			return Ok(auth);
		}

		/// <summary>
		/// Takes effect at once: this browser gets the cookie of the new credentials, every other
		/// session (other browsers, the messages hub's connections, Basic clients) has to log in again.
		/// </summary>
		public async Task<HttpResponseData> ChangePassword(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var change = errors.Count == 0 ? PasswordChange.Parse(body, errors) : null;
			var credentials = State.Credentials;
			if (errors.Count == 0 && credentials == null)
			{
				errors.Add("XG has no credentials yet");
			}
			// as PUT /config refuses a field the environment sets
			if (errors.Count == 0 && State.SecurityEnvironment.Username != null && change.ChangesUsername(credentials))
			{
				errors.Add("username is set from the environment (" + SecurityEnvironment.UsernameVariable + "): change it there");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			// a 400, not a 401: the browser is still logged in. Slow, as a wrong login
			if (!await change.IsCurrentAsync(credentials))
			{
				Log.Warn("ChangePassword() wrong current password from " + aRequest.RemoteAddress);
				await _delay(Auth.FailedLoginDelay);
				return Error(HttpStatus.BadRequest, PasswordChange.WrongCurrent);
			}

			var settings = State.Settings;
			bool username = change.ChangesUsername(credentials);
			WebCredentials next;
			// with a re-hash of a login (Rehash): one after the other
			lock (State.CredentialsLock)
			{
				next = change.ApplyTo(settings, credentials, settings.Save);
				State.Credentials = next;
			}
			string what = username && change.New != null ? "the username and the web password" : username ? "the username" : change.New != null ? "the web password" : "nothing";
			Log.Warn("ChangePassword() " + aRequest.RemoteAddress + " changed " + what);

			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LoginCookie(next.SessionToken, aRequest.Header("X-Forwarded-Proto")));
			return response;
		}
	}
}
