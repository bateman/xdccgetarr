//
//  Log4NetLogging.cs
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
using Microsoft.Extensions.Logging;

namespace XG.Plugin.Webserver.Kestrel
{
	/// <summary>
	/// What ASP.NET Core logs (Kestrel, SignalR), in XG's log4net log, by its category. KestrelHost
	/// lets only warnings and errors through: a bad request or a closed connection is no news.
	/// </summary>
	public sealed class Log4NetLoggerProvider : ILoggerProvider
	{
		public ILogger CreateLogger(string aCategoryName)
		{
			return new Log4NetLogger(log4net.LogManager.GetLogger(typeof(Log4NetLoggerProvider).Assembly, aCategoryName));
		}

		public void Dispose() {}

		sealed class Log4NetLogger : ILogger
		{
			readonly log4net.ILog _log;

			public Log4NetLogger(log4net.ILog aLog)
			{
				_log = aLog;
			}

			static log4net.Core.Level Level(LogLevel aLevel)
			{
				switch (aLevel)
				{
					case LogLevel.Trace:
					case LogLevel.Debug:
						return log4net.Core.Level.Debug;
					case LogLevel.Information:
						return log4net.Core.Level.Info;
					case LogLevel.Warning:
						return log4net.Core.Level.Warn;
					case LogLevel.Error:
						return log4net.Core.Level.Error;
					default:
						return log4net.Core.Level.Fatal;
				}
			}

			public IDisposable BeginScope<TState>(TState aState) where TState : notnull
			{
				return null;
			}

			public bool IsEnabled(LogLevel aLevel)
			{
				return aLevel != LogLevel.None && _log.Logger.IsEnabledFor(Level(aLevel));
			}

			public void Log<TState>(LogLevel aLevel, EventId aEventId, TState aState, Exception aException, Func<TState, Exception, string> aFormatter)
			{
				if (!IsEnabled(aLevel))
				{
					return;
				}
				_log.Logger.Log(typeof(Log4NetLogger), Level(aLevel), aFormatter(aState, aException), aException);
			}
		}
	}
}
