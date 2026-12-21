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
	/// The login (with Sonarr's lockout and Remember Me), the logout, the change of the username and
	/// the web password, and Sonarr's reset of a lost password with a token of the log.
	/// </summary>
	public class AuthHandler : V1Handler
	{
		readonly Func<TimeSpan, Task> _delay;

		/// <summary>Sonarr's: it does not tell which of the two is wrong</summary>
		public const string LoginFailed = "Incorrect Username or Password";

		/// <summary>Sonarr's texts of the reset</summary>
		public const string ResetFailed = "Invalid or expired reset token";
		public const string ResetInvalid = "Username and password are required, and the passwords must match";

		/// <param name="aDelay">waits after a wrong password (Auth.FailedLoginDelay)</param>
		public AuthHandler(WebState aState, Func<TimeSpan, Task> aDelay) : base(aState)
		{
			_delay = aDelay;
		}

		bool IsForms
		{
			get { return State.Security.Method == AuthenticationMethod.Forms; }
		}

		public async Task<HttpResponseData> Login(HttpRequestData aRequest)
		{
			string username = null, password = null;
			bool? rememberMe = null;
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (body != null)
			{
				var reader = new BodyReader(body, errors);
				username = reader.String("username", WebCredentials.MaxUsernameLength);
				password = reader.String("password", PasswordChange.MaxLength);
				rememberMe = reader.Bool("rememberMe");
			}
			// not counted: nothing was guessed
			if (errors.Count > 0 || username == null || password == null)
			{
				return Error(HttpStatus.BadRequest, "username and password are required");
			}

			string client = ClientOf(aRequest);
			var locked = State.Lockout.IsLockedOut(client);
			if (locked != null)
			{
				return await Refused(_delay, HttpStatus.Unauthorized, LoginFailed, locked);
			}
			var credentials = State.Credentials;
			var check = credentials != null ? await credentials.CheckAsync(username, password, client) : PasswordCheck.Wrong;
			if (check != PasswordCheck.Right)
			{
				// Busy and Repeated: the others' guesses, or a double submit, not counted; the 5th failure says until when
				return await Refused(_delay, HttpStatus.Unauthorized, LoginFailed, check == PasswordCheck.Wrong ? State.Lockout.RecordFailure(client) : null);
			}
			State.Lockout.RecordSuccess(client);
			LoginLockout.Log.Debug("Auth-Success ip " + client + " username '" + credentials.Username + "'");
			if (credentials.NeedsRehash && Rehash(credentials, password))
			{
				credentials = State.Credentials;
			}

			bool persistent = rememberMe ?? false;
			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LoginCookie(credentials.IssueTicket(State.Clock(), persistent), persistent, aRequest.Header("X-Forwarded-Proto")));
			return response;
		}

		/// <summary>
		/// A hash of other iterations (typed into xg.config) becomes Sonarr's, as Sonarr's login does:
		/// only while aVerified, the credentials the login was checked with, are still XG's, so a change
		/// of the password in between is never undone. True when it saved; the cookies sign the hash, so
		/// the other logins end.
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
			var credentials = State.Credentials;
			var ticket = State.ReadTicket(aRequest.Cookie(Auth.CookieName));
			if (ticket != null)
			{
				// a copy of the cookie logs in no more
				State.LoggedOut.Add(ticket, State.Clock());
				LoginLockout.Log.Info("Auth-Logout ip " + ClientOf(aRequest) + " username '" + credentials.Username + "'");
			}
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
			bool cookie = State.IsLoggedIn(aRequest.Cookie(Auth.CookieName));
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
			// a 400, not a 401: the browser is still logged in. Slow, as a wrong login; counted as one
			string client = ClientOf(aRequest);
			DateTime? locked = State.Lockout.IsLockedOut(client);
			var check = locked == null ? await change.CheckCurrentAsync(credentials, client) : PasswordCheck.Wrong;
			if (check != PasswordCheck.Right)
			{
				if (locked == null && check == PasswordCheck.Wrong && !string.IsNullOrEmpty(change.Current))
				{
					locked = State.Lockout.RecordFailure(client);
				}
				Log.Warn("ChangePassword() " + (locked != null ? "a lockout of " : "a wrong current password from ") + aRequest.RemoteAddress);
				return await Refused(_delay, HttpStatus.BadRequest, PasswordChange.WrongCurrent, locked);
			}
			State.Lockout.RecordSuccess(client);

			var settings = State.Settings;
			bool username = change.ChangesUsername(credentials);
			WebCredentials next;
			// with a re-hash of a login (Rehash) and a reset: one after the other
			lock (State.CredentialsLock)
			{
				next = change.ApplyTo(settings, credentials, settings.Save);
				State.Credentials = next;
			}
			string what = username && change.New != null ? "the username and the web password" : username ? "the username" : change.New != null ? "the web password" : "nothing";
			Log.Warn("ChangePassword() " + aRequest.RemoteAddress + " changed " + what);

			// as long as this browser's login was to last, a new one with Remember Me
			var now = State.Clock();
			var ticket = State.ReadTicket(aRequest.Cookie(Auth.CookieName));
			bool persistent = ticket == null || ticket.Persistent;
			var response = new HttpResponseData(HttpStatus.NoContent);
			response.SetCookies.Add(Auth.LoginCookie(next.IssueTicket(now, persistent), persistent, aRequest.Header("X-Forwarded-Proto")));
			return response;
		}

		/// <summary>
		/// Sonarr's "Write a reset token to the log": the token goes to the log only, never into the
		/// answer, which says whether one was written.
		/// </summary>
		public HttpResponseData RequestReset(HttpRequestData aRequest)
		{
			string token = IsForms ? State.Reset.Request(ClientOf(aRequest), State.Host.InstanceName ?? "XDCCGetarr") : null;
			return Ok(new JObject { { "tokenUnavailable", token == null } });
		}

		/// <summary>
		/// Sonarr's reset: the token of the log (or of XG__AUTH__RESETTOKEN), a username and a new
		/// password. A wrong token counts for the lockout; a right one sets both as PUT /password does,
		/// is used up, and ends every login, this browser's too: it then signs in with the new password.
		/// </summary>
		public async Task<HttpResponseData> ResetPassword(HttpRequestData aRequest)
		{
			string token = null, username = null, password = null, confirmation = null;
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (body != null)
			{
				var reader = new BodyReader(body, errors);
				token = reader.String("token", 1024);
				username = reader.String("username", WebCredentials.MaxUsernameLength);
				password = reader.String("password", PasswordChange.MaxLength);
				confirmation = reader.String("passwordConfirmation", PasswordChange.MaxLength);
			}
			// as Sonarr's: refused before the token is looked at, and not counted
			if (errors.Count > 0 || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || password != confirmation)
			{
				return Ok(new JObject { { "message", ResetInvalid }, { "resetInvalid", true } }, HttpStatus.BadRequest);
			}
			// what XG refuses of any username and password: nothing of its own settings is told yet
			var environment = State.SecurityEnvironment.Username;
			var change = PasswordChange.ForReset(environment != null ? null : username, password, errors);
			if (change == null)
			{
				return Ok(new JObject { { "message", string.Join("; ", errors) }, { "resetInvalid", true } }, HttpStatus.BadRequest);
			}

			string client = ClientOf(aRequest);
			DateTime? locked = null;
			string refused = null;
			WebCredentials next = null;
			if (IsForms)
			{
				// the lockout, the token and the change at once: a change or a reset in between is no mix
				lock (State.CredentialsLock)
				{
					var credentials = State.Credentials;
					locked = State.Lockout.IsLockedOut(client);
					if (locked != null || credentials == null)
					{
						// refused, not counted again
					}
					else if (!State.Reset.IsValid(token))
					{
						locked = State.Lockout.RecordFailure(client);
					}
					else if (environment != null && WebCredentials.Canonical(username) != environment)
					{
						// told only to whom has a token: the token stays for a reset with that username
						refused = "username is set from the environment (" + SecurityEnvironment.UsernameVariable + "): reset it with that username";
					}
					else
					{
						next = change.ApplyTo(State.Settings, credentials, State.Settings.Save);
						State.Credentials = next;
						// used up once saved: a reset that could not be saved keeps it
						State.Reset.Use(token, client);
					}
				}
			}
			if (refused != null)
			{
				return Ok(new JObject { { "message", refused }, { "resetInvalid", true } }, HttpStatus.BadRequest);
			}
			if (next != null)
			{
				State.Lockout.RecordSuccess(client);
				LoginLockout.Log.Warn("Auth-PasswordReset ip " + client + " username '" + next.Username + "'");
				return NoContent();
			}
			return await Refused(_delay, HttpStatus.Unauthorized, ResetFailed, locked, new JObject { { "resetFailed", true } });
		}
	}
}
