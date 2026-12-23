//
//  LogFilesTest.cs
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
using log4net;
using log4net.Core;
using NUnit.Framework;
using XG.Business.Helper;

namespace XG.Test.Business.Helper
{
	[TestFixture]
	public class LogSecretsTest
	{
		[TearDown]
		public void Reset()
		{
			LogSecrets.Reset();
		}

		[Test]
		public void RedactsTheSecretsAndTheParameters()
		{
			LogSecrets.Set("nickserv", new[] { "hunter22", "abc", null });

			Assert.AreEqual("WriteLine(PRIVMSG Services :IDENTIFY [redacted])", LogSecrets.Redact("WriteLine(PRIVMSG Services :IDENTIFY hunter22)"));
			// a secret of fewer than 4 characters would hide ordinary words
			Assert.AreEqual("abc", LogSecrets.Redact("abc"));
			Assert.AreEqual("GET /api?t=search&apikey=[redacted]&q=x", LogSecrets.Redact("GET /api?t=search&apikey=0123-4567&q=x"));
			Assert.AreEqual("password=[redacted] Pass=[redacted]", LogSecrets.Redact("password=s3cret Pass=other"));

			// a new password replaces the old one of the same owner
			LogSecrets.Set("nickserv", new[] { "newpass1" });
			LogSecrets.Set("apikeys", new[] { "0f8fad5b-d9cb-469f-a165-70867728950e" });
			Assert.AreEqual("[redacted] hunter22 [redacted]", LogSecrets.Redact("newpass1 hunter22 0f8fad5b-d9cb-469f-a165-70867728950e"));
		}
	}

	[TestFixture]
	public class FileLoggingTest
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(FileLoggingTest));
		string _folder;

		[SetUp]
		public void Start()
		{
			_folder = Path.Combine(Path.GetTempPath(), "xg-logs-" + Guid.NewGuid().ToString("N"));
		}

		[Test]
		public void ConsoleShowsInfoWithoutSecrets()
		{
			LogSecrets.Set("nickserv", new[] { "hunter22" });
			var written = new StringWriter();
			var before = System.Console.Out;
			System.Console.SetOut(written);
			try
			{
				var console = FileLogging.Console();
				console.DoAppend(new LoggingEvent(null, null, "XG.Test", Level.Info, "identify hunter22", null));
				console.DoAppend(new LoggingEvent(null, null, "XG.Test", Level.Debug, "details", null));
			}
			finally
			{
				System.Console.SetOut(before);
			}
			StringAssert.EndsWith("INFO  Test: identify [redacted]" + Environment.NewLine, written.ToString());
		}

		const string OwnLog = "<log4net><appender name='A' type='log4net.Appender.ConsoleAppender'><layout type='log4net.Layout.PatternLayout'><conversionPattern value='own: %message%newline' /></layout></appender><root><level value='INFO' /><appender-ref ref='A' /></root></log4net>";

		[TestCase(null, false)]
		[TestCase("", false)]
		[TestCase(" \n\t", false)]
		[TestCase("no xml", true)]
		[TestCase("<log4net threshold='OFF'><root><level value='OFF' /></root></log4net>", true)]
		public void TheOwnConsoleStartsWithoutAUsableFile(string aContent, bool aWarns)
		{
			string file = Path.Combine(_folder, "log4net.xml");
			string written = ConfigureAndLog(file, aContent);

			StringAssert.Contains("INFO  FileLoggingTest: identify [redacted]", written);
			StringAssert.DoesNotContain("a debug line", written);
			Assert.AreEqual(aWarns ? 1 : 0, written.Split('\n').Count(l => l.Contains("WARN ") && l.Contains(file)), written);
		}

		[Test]
		public void AFileWithAnAppenderReplacesTheOwnConsole()
		{
			string written = ConfigureAndLog(Path.Combine(_folder, "log4net.xml"), OwnLog);

			Assert.AreEqual("own: identify hunter22" + Environment.NewLine, written);
		}

		static string ConfigureAndLog(string aFile, string aContent)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(aFile));
			if (aContent != null)
			{
				File.WriteAllText(aFile, aContent);
			}
			LogSecrets.Set("nickserv", new[] { "hunter22" });
			var written = new StringWriter();
			var before = System.Console.Out;
			System.Console.SetOut(written);
			try
			{
				FileLogging.Configure(aFile);
				Log.Info("identify hunter22");
				Log.Debug("a debug line");
			}
			finally
			{
				LogManager.GetRepository().ResetConfiguration();
				System.Console.SetOut(before);
			}
			return written.ToString();
		}

		[TearDown]
		public void Stop()
		{
			FileLogging.Stop();
			LogSecrets.Reset();
			if (Directory.Exists(_folder))
			{
				Directory.Delete(_folder, true);
			}
		}

		string Read(string aName)
		{
			string path = Path.Combine(_folder, aName);
			using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			using (var reader = new StreamReader(stream))
			{
				return reader.ReadToEnd();
			}
		}

		string[] Names()
		{
			return FileLogging.List().Select(f => f.Name).OrderBy(n => n).ToArray();
		}

		[Test]
		public void TheFilesFollowTheLevel()
		{
			FileLogging.Start(_folder, "info", 1, 50);
			Log.Info("an info line");
			Log.Debug("a debug line");
			CollectionAssert.AreEqual(new[] { "xg.txt" }, Names());
			StringAssert.Contains("|INFO|XG.Test.Business.Helper.FileLoggingTest|an info line", Read("xg.txt"));
			StringAssert.DoesNotContain("a debug line", Read("xg.txt"));
			Assert.AreEqual("info", FileLogging.CurrentLevel);

			// at once, as the settings page saves it
			FileLogging.Apply("debug", 1, 50);
			Log.Debug("another debug line");
			CollectionAssert.AreEqual(new[] { "xg.debug.txt", "xg.txt" }, Names());
			StringAssert.Contains("another debug line", Read("xg.debug.txt"));
			StringAssert.DoesNotContain("another debug line", Read("xg.txt"));

			FileLogging.Apply("trace", 1, 50);
			Log.Info("at trace");
			CollectionAssert.AreEqual(new[] { "xg.debug.txt", "xg.trace.txt", "xg.txt" }, Names());

			// back to Info: no more debug lines; the files written stay until Clear
			FileLogging.Apply("info", 1, 50);
			Log.Debug("a hidden debug line");
			StringAssert.DoesNotContain("a hidden debug line", Read("xg.debug.txt"));
		}

		[Test]
		public void WithoutALevelLog4NetsOwnStays()
		{
			var root = ((log4net.Repository.Hierarchy.Hierarchy) LogManager.GetRepository()).Root;
			var before = root.Level;
			FileLogging.Start(_folder, null, 1, 50);
			Assert.AreEqual(before, root.Level);
			FileLogging.Apply("trace", 1, 50);
			Assert.AreEqual(log4net.Core.Level.Trace, root.Level);
			FileLogging.Apply(null, 1, 50);
			Assert.AreEqual(before, root.Level);
		}

		[Test]
		public void TheConsoleShowsNoMoreThanBefore()
		{
			var hierarchy = (log4net.Repository.Hierarchy.Hierarchy) LogManager.GetRepository();
			var before = hierarchy.Root.Level;
			var console = new log4net.Appender.MemoryAppender();
			console.ActivateOptions();
			hierarchy.Root.AddAppender(console);
			hierarchy.Root.Level = log4net.Core.Level.Warn;
			try
			{
				FileLogging.Start(_folder, "debug", 1, 50);
				Log.Debug("for the debug file");
				Log.Info("an info line");
				Log.Warn("a warning");
				CollectionAssert.AreEqual(new[] { "a warning" }, console.GetEvents().Select(e => e.RenderedMessage).ToArray());
				StringAssert.Contains("for the debug file", Read("xg.debug.txt"));
			}
			finally
			{
				FileLogging.Stop();
				hierarchy.Root.RemoveAppender(console);
				hierarchy.Root.Level = before;
			}
		}

		[Test]
		public void TheFilesHoldNoSecrets()
		{
			LogSecrets.Set("nickserv", new[] { "nickserv-pass" });
			FileLogging.Start(_folder, "info", 1, 50);
			Log.Info("WriteLine(PRIVMSG Services :IDENTIFY nickserv-pass)");
			Log.Error("failed", new InvalidOperationException("apikey=0123456789"));
			string text = Read("xg.txt");
			StringAssert.DoesNotContain("nickserv-pass", text);
			StringAssert.DoesNotContain("0123456789", text);
			StringAssert.Contains("IDENTIFY [redacted]", text);
			StringAssert.Contains("InvalidOperationException", text);
		}

		[Test]
		public void ClearDeletesTheFilesAndStartsAgain()
		{
			FileLogging.Start(_folder, "debug", 1, 50);
			Log.Debug("before");
			File.WriteAllText(Path.Combine(_folder, "xg.1.txt"), "an archive");
			Assert.AreEqual(3, FileLogging.Clear());
			Log.Info("after");
			CollectionAssert.AreEqual(new[] { "xg.debug.txt", "xg.txt" }, Names());
			StringAssert.DoesNotContain("before", Read("xg.debug.txt"));
			StringAssert.Contains("after", Read("xg.txt"));
		}

		[Test]
		public void OnlyTheFilesOfTheFolder()
		{
			FileLogging.Start(_folder, "info", 1, 50);
			Log.Info("x");
			File.WriteAllText(Path.Combine(_folder, "notes.md"), "not a log");
			Assert.IsNotNull(FileLogging.PathOf("xg.txt"));
			Assert.IsNull(FileLogging.PathOf("notes.md"));
			Assert.IsNull(FileLogging.PathOf("../xg.config"));
			Assert.IsNull(FileLogging.PathOf("..%2Fxg.txt"));
			Assert.IsNull(FileLogging.PathOf("sub/xg.txt"));
			Assert.IsNull(FileLogging.PathOf("missing.txt"));
			Assert.IsNull(FileLogging.PathOf(null));
			CollectionAssert.AreEqual(new[] { "xg.txt" }, Names());
		}

		[Test]
		public void TheEnvironmentTakesPrecedence()
		{
			string error;
			Assert.AreEqual("trace", FileLogging.LevelFrom(" Trace ", "info", out error));
			Assert.IsNull(error);
			Assert.AreEqual("debug", FileLogging.LevelFrom(null, "debug", out error));
			Assert.IsNull(FileLogging.LevelFrom(null, "", out error), "not saved: log4net's own");
			// a typo keeps the setting and says so
			Assert.AreEqual("info", FileLogging.LevelFrom("verbose", "info", out error));
			StringAssert.Contains("XG__LOG__LEVEL 'verbose'", error);
		}
	}
}
