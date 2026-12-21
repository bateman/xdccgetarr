//
//  V1Handler.cs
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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using log4net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XG.Model.Domain;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Security;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// What the handlers of the web API v1 share: reading the request, the JSON answers,
	/// finding an object by the guid of the url.
	/// </summary>
	public abstract class V1Handler
	{
		// the logger the API always logged with, so that log filters keep working
		internal static readonly ILog Log = LogManager.GetLogger(typeof(V1Handler).Assembly, "XG.Plugin.Webserver.V1.ApiV1Module");

		/// <summary>
		/// The largest body a request may have; the host reads one byte more.
		/// </summary>
		public const int MaxBodyBytes = 64 * 1024;

		protected readonly WebState State;

		protected V1Handler(WebState aState)
		{
			State = aState;
		}

		#region REQUEST

		protected static string Param(HttpRequestData aRequest, string aName)
		{
			string value;
			return aRequest.Query.TryGetValue(aName, out value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
		}

		// a line break in a search term would forge lines in the log and reach the IRC search
		internal static bool HasControl(string aValue)
		{
			return aValue != null && aValue.Any(char.IsControl);
		}

		protected static bool ParseBool(string aValue, bool aDefault, out bool aResult)
		{
			aResult = aDefault;
			if (aValue == null)
			{
				return true;
			}
			switch (aValue.Trim().ToLowerInvariant())
			{
				case "true":
				case "1":
					aResult = true;
					return true;
				case "false":
				case "0":
					aResult = false;
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// The JSON object of the body; an empty body is an empty object.
		/// </summary>
		protected static JObject ReadBody(HttpRequestData aRequest, List<string> aErrors)
		{
			try
			{
				if (aRequest.Body == null)
				{
					return new JObject();
				}
				if (aRequest.Body.Length > MaxBodyBytes)
				{
					aErrors.Add("The body is too large");
					return null;
				}
				string text = Encoding.UTF8.GetString(aRequest.Body);
				if (string.IsNullOrWhiteSpace(text))
				{
					return new JObject();
				}
				var token = Json.Parse(text);
				if (token.Type != JTokenType.Object)
				{
					aErrors.Add("The body must be a JSON object");
					return null;
				}
				return (JObject)token;
			}
			catch (JsonException)
			{
				aErrors.Add("The body is not valid JSON");
				return null;
			}
		}

		/// <summary>
		/// The required enabled field of a PUT.
		/// </summary>
		protected static bool ReadEnabled(HttpRequestData aRequest, out bool? aEnabled, out HttpResponseData aError)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			aEnabled = new BodyReader(body, errors).Bool("enabled");
			if (errors.Count == 0 && aEnabled == null)
			{
				errors.Add("enabled is required");
			}
			aError = errors.Count > 0 ? Invalid(errors) : null;
			return aError == null;
		}

		#endregion

		#region LOOKUP

		protected Server FindServer(Guid aGuid)
		{
			return State.Servers.All.FirstOrDefault(s => s.Guid == aGuid);
		}

		protected Channel FindChannel(Guid aGuid)
		{
			return State.Servers.All.SelectMany(s => s.Channels).FirstOrDefault(c => c.Guid == aGuid);
		}

		protected Bot FindBot(Guid aGuid)
		{
			return State.Servers.All.SelectMany(s => s.Channels).SelectMany(c => c.Bots).FirstOrDefault(b => b.Guid == aGuid);
		}

		/// <summary>
		/// The object of a guid of the url; error is 400 for something that is no guid and 404 for an unknown one.
		/// </summary>
		protected static T Find<T>(string aGuid, Func<Guid, T> aLookup, out HttpResponseData aError) where T : class
		{
			Guid guid;
			if (aGuid == null || !Guid.TryParse(aGuid.Trim(), out guid))
			{
				aError = Error(HttpStatus.BadRequest, "Invalid guid");
				return null;
			}
			var obj = aLookup(guid);
			aError = obj == null ? Error(HttpStatus.NotFound, "Unknown guid") : null;
			return obj;
		}

		#endregion

		#region RESPONSE

		public static HttpResponseData Ok(object aObject, int aStatus = HttpStatus.OK)
		{
			return new HttpResponseData(aStatus)
			{
				ContentType = "application/json; charset=utf-8",
				Body = Encoding.UTF8.GetBytes(Json.Serialize(aObject))
			};
		}

		public static HttpResponseData NoContent()
		{
			return new HttpResponseData(HttpStatus.NoContent);
		}

		public static HttpResponseData Error(int aStatus, string aMessage)
		{
			return Ok(new JObject { { "message", aMessage } }, aStatus);
		}

		public const string PasswordWrong = "The password is wrong";

		/// <summary>the address the lockout counts the request by</summary>
		protected string ClientOf(HttpRequestData aRequest)
		{
			return LoginLockout.ClientOf(aRequest, State.Security);
		}

		/// <summary>
		/// The answer of a failed check of the web password, after the delay of a wrong login: aMessage,
		/// or Sonarr's text of a lockout and lockoutUntil (Unix ms) while the address is locked out,
		/// with the fields of aAnswer. The time left is the one when the answer is made, before the delay.
		/// </summary>
		protected async Task<HttpResponseData> Refused(Func<TimeSpan, Task> aDelay, int aStatus, string aMessage, DateTime? aLockedUntil, JObject aAnswer = null)
		{
			var answer = aAnswer ?? new JObject();
			answer["message"] = aLockedUntil != null ? LoginLockout.LockoutMessage(aLockedUntil.Value, State.Clock()) : aMessage;
			if (aLockedUntil != null)
			{
				answer["lockoutUntil"] = LoginLockout.UnixMilliseconds(aLockedUntil.Value);
			}
			// slow, as a wrong login
			await aDelay(Auth.FailedLoginDelay);
			return Ok(answer, aStatus);
		}

		/// <summary>
		/// What changes the commands XG runs (the file handlers, a restore, which replaces them) asks
		/// the web password again, also of a logged in browser and of a client the login is skipped
		/// for, the password alone, checked against its hash: null when aPassword is it; else, after the delay of a wrong login, a 401 with
		/// passwordRequired (the browser stays logged in) and one WARN, "aWhat() no or a wrong password
		/// from ...: aUnchanged", without the password. A wrong one counts for the lockout of the
		/// address (LoginLockout), and while it is locked out the password is refused without a check.
		/// </summary>
		protected async Task<HttpResponseData> PasswordDenied(HttpRequestData aRequest, string aPassword, Func<TimeSpan, Task> aDelay,
			string aWhat, string aNeeded, string aUnchanged)
		{
			string client = ClientOf(aRequest);
			DateTime? locked = State.Lockout.IsLockedOut(client);
			string why;
			if (locked != null)
			{
				why = "a password during a lockout";
			}
			else if (string.IsNullOrEmpty(aPassword))
			{
				// a question for it, not a guess: neither hashed nor counted
				why = "no password";
			}
			else
			{
				var credentials = State.Credentials;
				var check = credentials != null ? await credentials.CheckPasswordAsync(aPassword, client) : PasswordCheck.Wrong;
				if (check == PasswordCheck.Right)
				{
					State.Lockout.RecordSuccess(client);
					return null;
				}
				if (check == PasswordCheck.Wrong)
				{
					locked = State.Lockout.RecordFailure(client);
					why = "a wrong password";
				}
				else
				{
					why = "no time to check the password";
				}
			}
			Log.Warn(aWhat + "() " + why + " from " + aRequest.RemoteAddress + ": " + aUnchanged);
			return await Refused(aDelay, HttpStatus.Unauthorized, string.IsNullOrEmpty(aPassword) ? aNeeded : PasswordWrong, locked,
				new JObject { { "passwordRequired", true } });
		}

		public static HttpResponseData Invalid(List<string> aErrors)
		{
			return Error(HttpStatus.BadRequest, string.Join("; ", aErrors));
		}

		#endregion
	}
}
