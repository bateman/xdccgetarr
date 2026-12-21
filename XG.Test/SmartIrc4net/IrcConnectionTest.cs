//
//  IrcConnectionTest.cs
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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using Meebey.SmartIrc4net;
using NUnit.Framework;

namespace XG.Test.SmartIrc4net
{
	/// <summary>
	/// The read, write and idle worker threads of a SmartIrc4net connection stop without
	/// Thread.Abort(), against a server on the loopback interface.
	/// </summary>
	[TestFixture]
	public class IrcConnectionTest
	{
		// IrcConnection waits this long for a thread before leaving it behind
		const int StopTimeoutMs = 5000;

		TcpListener _server;
		int _port;

		[SetUp]
		public void SetUp()
		{
			_server = new TcpListener(IPAddress.Loopback, 0);
			_server.Start();
			_port = ((IPEndPoint) _server.LocalEndpoint).Port;
		}

		[TearDown]
		public void TearDown()
		{
			_server.Stop();
		}

		static Thread[] Threads(IrcConnection aConnection)
		{
			const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
			return new[] { "_ReadThread", "_WriteThread", "_IdleWorkerThread" }.Select(name =>
			{
				object worker = typeof(IrcConnection).GetField(name, flags).GetValue(aConnection);
				return (Thread) worker.GetType().GetField("_Thread", flags).GetValue(worker);
			}).ToArray();
		}

		static void Send(TcpClient aPeer, string aLine)
		{
			byte[] bytes = Encoding.ASCII.GetBytes(aLine + "\r\n");
			aPeer.GetStream().Write(bytes, 0, bytes.Length);
		}

		// reads what the client sends until it closes the connection; fails after 5 seconds
		static void ReadUntilClosed(TcpClient aPeer)
		{
			aPeer.ReceiveTimeout = 5000;
			var buffer = new byte[256];
			try
			{
				while (aPeer.GetStream().Read(buffer, 0, buffer.Length) > 0)
				{
				}
			}
			catch (IOException ex)
			{
				var socketError = ex.InnerException as SocketException;
				if (socketError == null || socketError.SocketErrorCode != SocketError.ConnectionReset)
				{
					throw;
				}
			}
		}

		[Test, HangTimeout(30000)]
		public void DisconnectStopsTheThreadsTest()
		{
			var connection = new IrcConnection();
			int disconnected = 0;
			connection.OnDisconnected += delegate { disconnected++; };
			connection.Connect("127.0.0.1", _port);
			// like XG when a server is disabled or XG stops: Disconnect() from another thread while Listen() blocks
			var listen = new Thread(() => connection.Listen()) { IsBackground = true };
			listen.Start();

			using (TcpClient peer = _server.AcceptTcpClient())
			{
				Thread[] threads = Threads(connection);
				Assert.IsTrue(threads.All(t => t.IsAlive), "the threads run");
				// the read thread blocks in its read, the others in their waits
				Thread.Sleep(300);

				var watch = Stopwatch.StartNew();
				connection.Disconnect();
				watch.Stop();

				Assert.IsFalse(connection.IsConnected);
				Assert.AreEqual(1, disconnected, "OnDisconnected");
				foreach (Thread thread in threads)
				{
					Assert.IsFalse(thread.IsAlive, thread.Name + " is still running");
				}
				Assert.Less(watch.ElapsedMilliseconds, StopTimeoutMs / 2, "no thread needed the stop timeout");
				Assert.IsTrue(listen.Join(StopTimeoutMs), "Listen() returns");
				ReadUntilClosed(peer);
			}
		}

		[Test, HangTimeout(30000)]
		public void ServerDropStopsTheThreadsTest()
		{
			var connection = new IrcConnection();
			int errors = 0, disconnected = 0;
			string read = null;
			connection.OnConnectionError += delegate { errors++; };
			connection.OnDisconnected += delegate { disconnected++; };
			connection.OnReadLine += (sender, e) => read = e.Line;
			connection.Connect("127.0.0.1", _port);
			Thread[] threads = Threads(connection);

			// like XG: Listen() blocks until the connection is gone
			var listen = new Thread(() => connection.Listen()) { IsBackground = true };
			listen.Start();
			using (TcpClient peer = _server.AcceptTcpClient())
			{
				Send(peer, ":lab.irc NOTICE * :hello");
				for (int i = 0; i < 50 && read == null; i++)
				{
					Thread.Sleep(100);
				}
				Assert.AreEqual(":lab.irc NOTICE * :hello", read);
			}

			// the server dropped the connection
			Assert.IsTrue(listen.Join(StopTimeoutMs * 2), "Listen() returns");
			Assert.AreEqual(1, errors, "OnConnectionError");
			Assert.AreEqual(1, disconnected, "OnDisconnected");
			Assert.IsFalse(connection.IsConnected);
			foreach (Thread thread in threads)
			{
				Assert.IsTrue(thread.Join(StopTimeoutMs), thread.Name + " is still running");
			}
		}

		[Test, HangTimeout(30000)]
		public void ConnectAgainTest()
		{
			var connection = new IrcConnection();
			connection.Connect("127.0.0.1", _port);
			Thread[] first = Threads(connection);
			using (TcpClient peer = _server.AcceptTcpClient())
			{
				connection.Disconnect();
				ReadUntilClosed(peer);
			}

			// the stop requests of the first connection do not stop the second
			connection.Connect("127.0.0.1", _port);
			Thread[] second = Threads(connection);
			using (TcpClient peer = _server.AcceptTcpClient())
			{
				Assert.IsTrue(second.All(t => t.IsAlive), "the second connection's threads run");
				Assert.IsTrue(first.All(t => !t.IsAlive), "the first connection's threads stopped");
				Assert.IsTrue(first.All(t => !second.Contains(t)));

				Send(peer, ":lab.irc NOTICE * :again");
				Assert.AreEqual(":lab.irc NOTICE * :again", connection.ReadLine(true));
				connection.Disconnect();
				ReadUntilClosed(peer);
			}
			foreach (Thread thread in second)
			{
				Assert.IsFalse(thread.IsAlive, thread.Name + " is still running");
			}
		}
	
		[Test, HangTimeout(30000)]
		public void ConnectSaysWhatItWaitsForTest()
		{
			var connection = new IrcConnection { UseSsl = true, ValidateServerCertificate = false };
			Exception failed = null;
			var connect = new Thread(() =>
			{
				try
				{
					connection.Connect("127.0.0.1", _port);
				}
				catch (Exception ex)
				{
					failed = ex;
				}
			});
			connect.Start();

			// the server takes the connection and never answers the TLS handshake
			using (TcpClient peer = _server.AcceptTcpClient())
			{
				var stopwatch = Stopwatch.StartNew();
				while (!connection.ConnectPhase.StartsWith("TLS", StringComparison.Ordinal) && stopwatch.ElapsedMilliseconds < 5000)
				{
					Thread.Sleep(20);
				}
				Assert.AreEqual("TLS handshake with 127.0.0.1:" + _port, connection.ConnectPhase);
				Assert.AreEqual("127.0.0.1:" + _port, connection.RemoteEndPoint);
			}

			Assert.IsTrue(connect.Join(10000), "Connect() returns once the server hangs up");
			Assert.IsInstanceOf<CouldNotConnectException>(failed);
			Assert.IsFalse(connection.IsConnected);
		}
	
		static TcpClient ConnectToOneOf(IrcConnection aConnection, IPAddress[] aAddresses, int aPort)
		{
			var method = typeof(IrcConnection).GetMethod("ConnectToOneOf", BindingFlags.NonPublic | BindingFlags.Instance);
			try
			{
				return (TcpClient) method.Invoke(aConnection, new object[] { aAddresses, aPort });
			}
			catch (TargetInvocationException ex)
			{
				throw ex.InnerException;
			}
		}

		[Test, HangTimeout(30000)]
		public void AnAddressThatDoesNotAnswerIsLeftForTheNextOne()
		{
			var before = IrcConnection.AddressConnectTimeout;
			IrcConnection.AddressConnectTimeout = TimeSpan.FromSeconds(1);
			// 127.0.0.2, the same port: a server whose queue of connections is full never answers a connect
			var full = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			var queued = new System.Collections.Generic.List<TcpClient>();
			try
			{
				full.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"), _port));
				full.Listen(0);
				for (int a = 0; a < 4; a++)
				{
					var waiting = new TcpClient();
					waiting.ConnectAsync(IPAddress.Parse("127.0.0.2"), _port);
					queued.Add(waiting);
				}
				Thread.Sleep(200);

				var connection = new IrcConnection();
				var stopwatch = Stopwatch.StartNew();
				using (TcpClient client = ConnectToOneOf(connection, new[] { IPAddress.Parse("127.0.0.2"), IPAddress.Loopback }, _port))
				using (TcpClient peer = _server.AcceptTcpClient())
				{
					Assert.IsTrue(client.Connected);
					Assert.GreaterOrEqual(stopwatch.Elapsed, TimeSpan.FromSeconds(0.9), "the first address was waited for");
					Assert.Less(stopwatch.Elapsed, TimeSpan.FromSeconds(10), "not the system's TCP timeout");
				}
			}
			finally
			{
				queued.ForEach(c => c.Close());
				full.Close();
				IrcConnection.AddressConnectTimeout = before;
			}
		}

		[Test, HangTimeout(30000)]
		public void AnAddressOfAnotherFamilyOrRefusedIsLeftForTheNextOne()
		{
			var connection = new IrcConnection();
			// ::1 is refused, or of a family this host can't use: either way the next one
			using (TcpClient client = ConnectToOneOf(connection, new[] { IPAddress.IPv6Loopback, IPAddress.Loopback }, _port))
			using (TcpClient peer = _server.AcceptTcpClient())
			{
				Assert.IsTrue(client.Connected);
			}
			_server.Stop();
			Assert.Throws<SocketException>(() => ConnectToOneOf(connection, new[] { IPAddress.Loopback }, _port));
		}
	}
}
