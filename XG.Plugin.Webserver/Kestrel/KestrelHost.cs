//
//  KestrelHost.cs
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
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using XG.Business.Helper;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Ui;
using XG.Plugin.Webserver.V1;

namespace XG.Plugin.Webserver.Kestrel
{
	/// <summary>
	/// XG's web server: Kestrel with FrameGuard in front of every answer, then SecurityGate (the
	/// Allowed Hosts, the URL base, Basic and the login bypass), the messages hub on SignalR
	/// behind the login (HubAuthorize), then the web API v1 (V1Router), the Newznab and SABnzbd
	/// APIs (CompatHttp) and the web interface (its files, then UiHandler) at the URL base.
	/// </summary>
	public class KestrelHost : IDisposable
	{
		static readonly log4net.ILog Log = log4net.LogManager.GetLogger(typeof(KestrelHost));

		readonly HostOptions _host;
		readonly WebState _state;
		readonly V1Router _router;
		readonly UiHandler _ui;
		readonly StaticFiles _files;
		WebApplication _app;

		/// <summary>
		/// The messages hub's clients, once started.
		/// </summary>
		public IHubContext<MessagesHub> Messages { get; private set; }

		public KestrelHost(HostOptions aHost, WebState aState) : this(aHost, aState, Path.Combine(AppContext.BaseDirectory, UiHandler.Folder)) {}

		/// <param name="aUiFolder">the full path of the ui folder</param>
		public KestrelHost(HostOptions aHost, WebState aState, string aUiFolder)
		{
			_host = aHost;
			_state = aState;
			_state.Host = aHost;
			_router = new V1Router(aState);
			_ui = new UiHandler(aUiFolder, aHost.UrlBase, aHost.InstanceName);
			_files = new StaticFiles(aUiFolder);
			Gate = new SecurityGate(aState, aHost.UrlBase);
		}

		/// <summary>
		/// The middleware of the security settings; tests set its Delay.
		/// </summary>
		public SecurityGate Gate { get; private set; }

		/// <summary>
		/// The port Kestrel listens on, once started (the one asked for, or the one it took for 0).
		/// </summary>
		public int Port { get; private set; }

		public void Start()
		{
			// nothing of ASP.NET Core's defaults: no appsettings.json, no ASPNETCORE_ variables, no
			// console log; XG's settings choose the port
			var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
			builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
			{
				options.AddServerHeader = false;
				Listen(options);
				// the file name of an nzb, as Nowin sent it; every other header stays ASCII
				options.ResponseHeaderEncodingSelector = name => string.Equals(name, "Content-Disposition", StringComparison.OrdinalIgnoreCase) ? Encoding.Latin1 : null;
			});
			// XG stops the web server: a SIGTERM is App.Shutdown's (Program), not the host's
			builder.Services.AddSingleton<IHostLifetime, NoHostLifetime>();
			builder.Services.AddRoutingCore();
			var hubAuthorize = new HubAuthorize(_state);
			builder.Services.AddSignalR(options => options.AddFilter(hubAuthorize));
			builder.Logging.ClearProviders();
			builder.Logging.AddProvider(new Log4NetLoggerProvider());
			builder.Logging.SetMinimumLevel(LogLevel.Warning);

			_app = builder.Build();
			_app.Use(FrameGuard.Middleware);
			_app.Use(Gate.Middleware);
			_app.Use(hubAuthorize.Middleware);
			_app.UseWebSockets();
			_app.UseRouting();
			_app.UseEndpoints(endpoints => endpoints.MapHub<MessagesHub>(MessagesHub.Path));
			_app.Run(Answer);
			try
			{
				_app.StartAsync().GetAwaiter().GetResult();
			}
			catch (Exception ex) when ((ex is IOException || ex is System.Net.Sockets.SocketException) && _host.BindAddress != HostOptions.AnyAddress && _host.BindAddress != "localhost" && _host.BindAddress != "127.0.0.1")
			{
				// an address this host does not have (yet: a VPN that is not up): on this host only, never
				// on more interfaces than the owner chose
				Log.Error("Start() can not listen on " + _host.BindAddress + ", listening on 127.0.0.1 only", ex);
				((IDisposable)_app).Dispose();
				_host.BindAddress = "127.0.0.1";
				Start();
				return;
			}
			Messages = _app.Services.GetRequiredService<IHubContext<MessagesHub>>();

			var addresses = _app.Urls.ToList();
			Port = addresses.Count > 0 ? new Uri(addresses[0].Replace("[::]", "localhost").Replace("0.0.0.0", "localhost")).Port : _host.Port;
			Log.Info("Start() listening on " + _host.BindAddress + " port " + Port + (_host.UrlBase.Length > 0 ? " below " + _host.UrlBase : ""));
		}

		void Listen(Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions aOptions)
		{
			string bind = _host.BindAddress;
			if (bind == HostOptions.AnyAddress)
			{
				aOptions.ListenAnyIP(_host.Port);
			}
			else if (bind == "localhost")
			{
				aOptions.ListenLocalhost(_host.Port);
			}
			else
			{
				aOptions.Listen(IPAddress.Parse(bind), _host.Port);
			}
		}

		public void Stop()
		{
			var app = _app;
			_app = null;
			if (app == null)
			{
				return;
			}
			try
			{
				// a long poll or a download in progress gets a few seconds
				using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
				{
					app.StopAsync(timeout.Token).GetAwaiter().GetResult();
				}
			}
			catch (Exception ex)
			{
				Log.Warn("Stop()", ex);
			}
			((IDisposable)app).Dispose();
		}

		public void Dispose()
		{
			Stop();
		}

		#region ROUTES

		async Task Answer(HttpContext aContext)
		{
			string path = KestrelHttp.RawPath(aContext);
			string method = aContext.Request.Method;
			bool get = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);

			if (UiPaths.Below(path, V1Router.BasePath))
			{
				await V1(aContext);
			}
			else if (IsApi(path, CompatHttp.SabnzbdPath))
			{
				if (get || HttpMethods.IsPost(method))
				{
					await CompatHttp.Sabnzbd(aContext, _state.Sabnzbd);
				}
				else
				{
					aContext.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
				}
			}
			else if (IsApi(path, CompatHttp.NewznabPath))
			{
				if (get)
				{
					await CompatHttp.Newznab(aContext);
				}
				else
				{
					aContext.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
				}
			}
			else if (!get)
			{
				aContext.Response.StatusCode = UiPaths.IsPage(path) ? StatusCodes.Status405MethodNotAllowed : StatusCodes.Status404NotFound;
			}
			else if (path == "/")
			{
				await KestrelHttp.Write(aContext, _ui.Index());
			}
			else
			{
				string file = _files.Find(path);
				if (file != null)
				{
					await StaticFiles.Send(aContext, file, null);
				}
				else
				{
					// only the path and the query: a page never needs the body
					await KestrelHttp.Write(aContext, _ui.Page(await KestrelHttp.ToData(aContext, 0)));
				}
			}
		}

		/// <summary>
		/// Whether the path is the api of /newznab or /sabnzbd, with or without a slash at its end.
		/// </summary>
		static bool IsApi(string aPath, string aBasePath)
		{
			return string.Equals(aPath.TrimEnd('/'), aBasePath + "/api", StringComparison.OrdinalIgnoreCase);
		}

		async Task V1(HttpContext aContext)
		{
			if (HttpMethods.IsPost(aContext.Request.Method) &&
				string.Equals(KestrelHttp.RawPath(aContext).TrimEnd('/'), V1Router.BasePath + BackupHandler.UploadPath, StringComparison.OrdinalIgnoreCase))
			{
				await Upload(aContext);
				return;
			}
			HttpRequestData request;
			try
			{
				request = await KestrelHttp.ToData(aContext, V1Handler.MaxBodyBytes);
			}
			catch (Exception ex)
			{
				// a body that can not be read (the client went away): the API's 500, as for a handler
				V1Handler.Log.Error("api v1 request failed", ex);
				await KestrelHttp.Write(aContext, V1Handler.Error(HttpStatus.InternalServerError, "Internal error"));
				return;
			}
			var response = await _router.Dispatch(request);
			if (response == null)
			{
				// no route: a path of another method is a 405, any other a 404, neither asks for the login
				aContext.Response.StatusCode = _router.HasPath(request.Path) ? StatusCodes.Status405MethodNotAllowed : StatusCodes.Status404NotFound;
				return;
			}
			await KestrelHttp.Write(aContext, response);
		}

		/// <summary>
		/// A backup to restore, up to Backups.MaxUploadBytes: the login and the web password first, then the body to a file
		/// of its own, not into memory; the file is gone once the route has answered.
		/// </summary>
		async Task Upload(HttpContext aContext)
		{
			var request = await KestrelHttp.ToData(aContext, 0);
			// the login and the web password before a byte of the body
			var denied = await _router.UploadDenied(request);
			if (denied != null)
			{
				await KestrelHttp.Write(aContext, denied);
				return;
			}
			var limit = aContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
			if (limit != null && !limit.IsReadOnly)
			{
				limit.MaxRequestBodySize = Backups.MaxUploadBytes + 1;
			}
			string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-upload-" + Guid.NewGuid().ToString("N") + ".zip");
			try
			{
				long total = 0;
				using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
				{
					var buffer = new byte[81920];
					int read;
					while ((read = await aContext.Request.Body.ReadAsync(buffer, 0, buffer.Length)) > 0)
					{
						total += read;
						if (total > Backups.MaxUploadBytes)
						{
							break;
						}
						await file.WriteAsync(buffer, 0, read);
					}
				}
				HttpResponseData response;
				if (total > Backups.MaxUploadBytes)
				{
					response = V1Handler.Error(413, "A backup to restore may have at most " + Backups.MaxUploadBytes / (1024 * 1024) + " MB");
				}
				else
				{
					request.UploadPath = path;
					response = await _router.Dispatch(request) ?? V1Handler.Error(HttpStatus.NotFound, "Not found");
				}
				await KestrelHttp.Write(aContext, response);
			}
			catch (Exception ex) when (ex is IOException || ex is BadHttpRequestException)
			{
				V1Handler.Log.Warn("Upload() " + request.RemoteAddress + ": " + ex.Message);
				await KestrelHttp.Write(aContext, V1Handler.Error(HttpStatus.BadRequest, "The upload failed: " + ex.Message));
			}
			finally
			{
				try
				{
					File.Delete(path);
				}
				catch (IOException)
				{
				}
			}
		}

		#endregion

		/// <summary>
		/// The host's lifetime without its signal handlers.
		/// </summary>
		class NoHostLifetime : IHostLifetime
		{
			public Task WaitForStartAsync(CancellationToken aCancellationToken)
			{
				return Task.CompletedTask;
			}

			public Task StopAsync(CancellationToken aCancellationToken)
			{
				return Task.CompletedTask;
			}
		}
	}
}
