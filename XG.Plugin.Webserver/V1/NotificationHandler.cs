//
//  NotificationHandler.cs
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
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using XG.Config.Properties;
using XG.Plugin.Webserver.Connect;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// Settings › Connect, as Sonarr's /api/v3/notification: the connections, the providers' schema,
	/// and a test message. A password, a Discord webhook's token and a URL's query are never
	/// answered whole (ConnectProvider.Masked); sent back masked, they keep their value.
	/// </summary>
	public class NotificationHandler : V1Handler
	{
		public const int MaxConnections = 50;

		// one change at a time: two at once could take the same id or lose one of them
		static readonly object SaveLock = new object();

		public const string PasswordNeeded = "The web password is needed to change the connections";

		readonly Func<TimeSpan, Task> _delay;

		public NotificationHandler(WebState aState, Func<TimeSpan, Task> aDelay = null) : base(aState)
		{
			_delay = aDelay ?? (d => Task.CompletedTask);
		}

		ConnectService Service
		{
			get { return State.Connect; }
		}

		public HttpResponseData ListNotifications(HttpRequestData aRequest)
		{
			return Ok(Service.Connections.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Select(Resource).ToList());
		}

		public HttpResponseData GetSchema(HttpRequestData aRequest)
		{
			return Ok(ConnectProvider.All.Select(p => Resource(new Connection
			{
				Implementation = p.Implementation,
				Name = p.ImplementationName,
				Fields = p.Fields.ToDictionary(f => f.Name, f => f.Default ?? "")
			})).ToList());
		}

		/// <summary>
		/// A connection sends what XG does, and a saved one its tokens, wherever its URL points:
		/// adding, changing, deleting one (and testing a saved one) asks the web password again, also
		/// of a logged in browser and of a client the login is skipped for, as the file handlers do.
		/// The second place XG asks more than Sonarr.
		/// </summary>
		Task<HttpResponseData> Denied(HttpRequestData aRequest, JObject aBody, List<string> aErrors, string aWhat)
		{
			string password = aBody != null ? new BodyReader(aBody, aErrors).String("password", PasswordChange.MaxLength) : null;
			return PasswordDenied(aRequest, password, _delay, aWhat, PasswordNeeded, "the connections stay");
		}

		public async Task<HttpResponseData> AddNotification(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var connection = errors.Count == 0 ? Parse(body, null, errors) : null;
			if (connection == null)
			{
				return Invalid(errors);
			}
			var denied = await Denied(aRequest, body, errors, "AddNotification");
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			if (denied != null)
			{
				return denied;
			}
			lock (SaveLock)
			{
				return Add(aRequest, connection);
			}
		}

		HttpResponseData Add(HttpRequestData aRequest, Connection connection)
		{
			var all = Service.Connections.ToList();
			if (all.Count >= MaxConnections)
			{
				return Error(HttpStatus.BadRequest, "At most " + MaxConnections + " connections");
			}
			if (all.Any(c => string.Equals(c.Name, connection.Name, StringComparison.OrdinalIgnoreCase)))
			{
				return Error(HttpStatus.BadRequest, "There is a connection with this name already");
			}
			connection.Id = all.Count == 0 ? 1 : all.Max(c => c.Id) + 1;
			all.Add(connection);
			Save(all);
			Log.Warn("AddNotification() " + aRequest.RemoteAddress + " added the " + connection.Implementation + " connection '" + connection.Name + "'");
			return Ok(Resource(connection), HttpStatus.Created);
		}

		public async Task<HttpResponseData> UpdateNotification(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			if (Find(aRequest.RouteValue("id")) == null)
			{
				return Error(HttpStatus.NotFound, "Unknown connection");
			}
			var denied = await Denied(aRequest, body, errors, "UpdateNotification");
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			if (denied != null)
			{
				return denied;
			}
			lock (SaveLock)
			{
				return Update(aRequest, body);
			}
		}

		HttpResponseData Update(HttpRequestData aRequest, JObject aBody)
		{
			var stored = Find(aRequest.RouteValue("id"));
			if (stored == null)
			{
				return Error(HttpStatus.NotFound, "Unknown connection");
			}
			var errors = new List<string>();
			var connection = Parse(aBody, stored, errors);
			if (connection == null)
			{
				return Invalid(errors);
			}
			var all = Service.Connections.ToList();
			if (all.Any(c => c.Id != stored.Id && string.Equals(c.Name, connection.Name, StringComparison.OrdinalIgnoreCase)))
			{
				return Error(HttpStatus.BadRequest, "There is a connection with this name already");
			}
			connection.Id = stored.Id;
			all[all.FindIndex(c => c.Id == stored.Id)] = connection;
			Save(all);
			Log.Warn("UpdateNotification() " + aRequest.RemoteAddress + " changed the connection '" + connection.Name + "'");
			return Ok(Resource(connection));
		}

		/// <summary>{password} in the body, as the file handlers' delete</summary>
		public async Task<HttpResponseData> DeleteNotification(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = aRequest.Body != null && aRequest.Body.Length > 0 ? ReadBody(aRequest, errors) : null;
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			if (Find(aRequest.RouteValue("id")) == null)
			{
				return Error(HttpStatus.NotFound, "Unknown connection");
			}
			var denied = await Denied(aRequest, body, errors, "DeleteNotification");
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			if (denied != null)
			{
				return denied;
			}
			Connection stored;
			lock (SaveLock)
			{
				stored = Find(aRequest.RouteValue("id"));
				if (stored == null)
				{
					return Error(HttpStatus.NotFound, "Unknown connection");
				}
				Save(Service.Connections.Where(c => c.Id != stored.Id).ToList());
			}
			Log.Warn("DeleteNotification() " + aRequest.RemoteAddress + " deleted the connection '" + stored.Name + "'");
			return NoContent();
		}

		/// <summary>
		/// a test message with the connection as sent, saved or not (Sonarr's test). With the id of a
		/// saved one its masked secrets are used: that asks the web password; a new one needs none.
		/// </summary>
		public async Task<HttpResponseData> TestNotification(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			Connection stored = null;
			if (errors.Count == 0)
			{
				int? id = new BodyReader(body, errors).Int("id", 0, int.MaxValue);
				stored = id.HasValue && id.Value > 0 ? Service.Connections.FirstOrDefault(c => c.Id == id.Value) : null;
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var connection = Parse(body, stored, errors);
			if (connection == null)
			{
				return Invalid(errors);
			}
			if (stored != null)
			{
				var denied = await Denied(aRequest, body, errors, "TestNotification");
				if (errors.Count > 0)
				{
					return Invalid(errors);
				}
				if (denied != null)
				{
					return denied;
				}
			}
			string error = Service.Test(connection);
			if (error != null)
			{
				Log.Warn("TestNotification() '" + connection.Name + "' failed: " + error);
				return Error(HttpStatus.BadRequest, error);
			}
			return Ok(new JObject());
		}

		Connection Find(string aId)
		{
			int id;
			return int.TryParse(aId, out id) ? Service.Connections.FirstOrDefault(c => c.Id == id) : null;
		}

		void Save(List<Connection> aConnections)
		{
			var settings = State.Settings;
			settings.Connections = Connection.Serialize(aConnections);
			settings.SaveOrUndo();
			Service.SetConnections(aConnections);
		}

		/// <param name="aStored">the saved connection whose values a masked field keeps; null for a new one</param>
		static Connection Parse(JObject aBody, Connection aStored, List<string> aErrors)
		{
			var reader = new BodyReader(aBody, aErrors);
			string name = reader.String("name", 100);
			string implementation = reader.String("implementation", 32);
			var connection = new Connection
			{
				Name = (name ?? "").Trim(),
				Implementation = implementation,
				OnGrab = reader.Bool("onGrab") ?? false,
				OnDownload = reader.Bool("onDownload") ?? false,
				OnFailure = reader.Bool("onFailure") ?? false,
				OnHealthIssue = reader.Bool("onHealthIssue") ?? false,
				OnHealthRestored = reader.Bool("onHealthRestored") ?? false,
				IncludeHealthWarnings = reader.Bool("includeHealthWarnings") ?? false
			};
			if (connection.Name.Length == 0)
			{
				aErrors.Add("name is required");
			}
			var provider = ConnectProvider.Of(implementation);
			if (provider == null)
			{
				aErrors.Add("implementation must be one of " + string.Join(", ", ConnectProvider.All.Select(p => p.Implementation)));
				return null;
			}
			connection.Implementation = provider.Implementation;
			if (aStored != null && !string.Equals(aStored.Implementation, provider.Implementation, StringComparison.OrdinalIgnoreCase))
			{
				// another provider: nothing of the old one's values is kept
				aStored = null;
			}

			var sent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			JToken fields;
			if (aBody != null && aBody.TryGetValue("fields", out fields))
			{
				if (fields.Type != JTokenType.Array)
				{
					aErrors.Add("fields must be a list of {name, value}");
					return null;
				}
				foreach (var field in fields.OfType<JObject>())
				{
					var fieldReader = new BodyReader(field, aErrors);
					string fieldName = fieldReader.String("name", 64);
					string value = fieldReader.String("value", 2048);
					if (fieldName != null)
					{
						sent[fieldName] = value ?? "";
					}
				}
			}
			var restored = new List<ConnectField>();
			foreach (var field in provider.Fields)
			{
				string value;
				sent.TryGetValue(field.Name, out value);
				value = (value ?? field.Default ?? "").Trim();
				// the masked value GET answered: the saved one stays
				if (aStored != null && value.Length > 0 && value == ConnectProvider.Masked(field, aStored.Field(field.Name)) && value != aStored.Field(field.Name))
				{
					value = aStored.Field(field.Name);
					restored.Add(field);
				}
				connection.Fields[field.Name] = value;
			}
			// a saved secret goes only where it went: another server must be given it again
			// (else "change the host, keep the token" would send it there)
			if (restored.Count > 0 && aStored != null && !SameServer(provider, connection, aStored))
			{
				foreach (var field in restored)
				{
					aErrors.Add("The URL is another server now: enter the " + field.Label + " again");
				}
				return null;
			}
			provider.Validate(connection, aErrors);
			return aErrors.Count > 0 ? null : connection;
		}

		// the scheme, host and port of every URL field: the same as saved
		static bool SameServer(ConnectProvider aProvider, Connection aConnection, Connection aStored)
		{
			foreach (var field in aProvider.Fields.Where(f => f.Type == "url"))
			{
				Uri now, before;
				bool hasNow = Uri.TryCreate(aConnection.Field(field.Name), UriKind.Absolute, out now);
				bool hasBefore = Uri.TryCreate(aStored.Field(field.Name), UriKind.Absolute, out before);
				if (hasNow != hasBefore || (hasNow && (now.Scheme != before.Scheme || !string.Equals(now.Authority, before.Authority, StringComparison.OrdinalIgnoreCase))))
				{
					return false;
				}
			}
			return true;
		}

		public static JObject Resource(Connection aConnection)
		{
			var provider = ConnectProvider.Of(aConnection.Implementation);
			var fields = new JArray();
			if (provider != null)
			{
				foreach (var field in provider.Fields)
				{
					var resource = new JObject
					{
						{ "name", field.Name },
						{ "label", field.Label },
						{ "helpText", field.HelpText },
						{ "type", field.Type },
						{ "privacy", field.Privacy },
						{ "required", field.Required },
						{ "value", ConnectProvider.Masked(field, aConnection.Field(field.Name)) }
					};
					if (field.SelectOptions != null)
					{
						resource["selectOptions"] = new JArray(field.SelectOptions);
					}
					fields.Add(resource);
				}
			}
			return new JObject
			{
				{ "id", aConnection.Id },
				{ "name", aConnection.Name },
				{ "implementation", aConnection.Implementation },
				{ "implementationName", provider != null ? provider.ImplementationName : aConnection.Implementation },
				{ "onGrab", aConnection.OnGrab },
				{ "onDownload", aConnection.OnDownload },
				{ "onFailure", aConnection.OnFailure },
				{ "onHealthIssue", aConnection.OnHealthIssue },
				{ "onHealthRestored", aConnection.OnHealthRestored },
				{ "includeHealthWarnings", aConnection.IncludeHealthWarnings },
				{ "fields", fields }
			};
		}
	}
}
