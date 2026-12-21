//
//  CertificateValidationTest.cs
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
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using Meebey.SmartIrc4net;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Plugin.Webserver.Connect;

namespace XG.Test.Business.Helper
{
	/// <summary>
	/// Certificate Validation as in Sonarr: the rules, and the TLS connections of XG against a
	/// server on 127.0.0.2 (a local address, not one of Sonarr's two exceptions) with a self-signed
	/// certificate.
	/// </summary>
	[TestFixture]
	public class CertificateValidationTest
	{
		static readonly IPAddress Lab = IPAddress.Parse("127.0.0.2");

		const SslPolicyErrors NameMismatch = SslPolicyErrors.RemoteCertificateNameMismatch;
		const SslPolicyErrors ChainErrors = SslPolicyErrors.RemoteCertificateChainErrors;
		const SslPolicyErrors NotAvailable = SslPolicyErrors.RemoteCertificateNotAvailable;

		static readonly SslPolicyErrors[] Invalid = { NameMismatch, ChainErrors, NotAvailable, NameMismatch | ChainErrors };

		List<string> _resolved;
		IWebProxy _proxy;

		[SetUp]
		public void SetUp()
		{
			// straight to 127.0.0.2, also where the environment names a proxy
			_proxy = HttpClient.DefaultProxy;
			HttpClient.DefaultProxy = new WebProxy();
			_resolved = new List<string>();
			Resolve("irc.lab", "192.168.1.5", "fd00::5");
		}

		[TearDown]
		public void TearDown()
		{
			CertificateValidation.Mode = CertificateValidationType.Enabled;
			CertificateValidation.Resolver = Dns.GetHostAddresses;
			HttpClient.DefaultProxy = _proxy;
		}

		// aHost resolves to aAddresses, any other name fails as DNS does
		void Resolve(string aHost, params string[] aAddresses)
		{
			CertificateValidation.Resolver = aName =>
			{
				_resolved.Add(aName);
				if (aName != aHost)
				{
					throw new SocketException((int) SocketError.HostNotFound);
				}
				return Array.ConvertAll(aAddresses, IPAddress.Parse);
			};
		}

		static bool Validate(CertificateValidationType aMode, string aHost, SslPolicyErrors aErrors, IPAddress aConnected = null)
		{
			CertificateValidation.Mode = aMode;
			return CertificateValidation.Validate(aHost, aConnected, null, null, aErrors);
		}

		[Test]
		public void AValidCertificateAlwaysPasses()
		{
			foreach (CertificateValidationType mode in Enum.GetValues(typeof(CertificateValidationType)))
			{
				Assert.IsTrue(Validate(mode, "irc.public.example", SslPolicyErrors.None), mode.ToString());
				Assert.IsTrue(Validate(mode, null, SslPolicyErrors.None), mode.ToString());
			}
		}

		[Test]
		public void EveryModeWithEveryError()
		{
			foreach (var errors in Invalid)
			{
				// irc.lab resolves to local addresses only
				Assert.IsFalse(Validate(CertificateValidationType.Enabled, "irc.lab", errors), errors.ToString());
				Assert.IsTrue(Validate(CertificateValidationType.DisabledForLocalAddresses, "irc.lab", errors), errors.ToString());
				Assert.IsTrue(Validate(CertificateValidationType.Disabled, "irc.lab", errors), errors.ToString());
				// a name that does not resolve is not local
				Assert.IsFalse(Validate(CertificateValidationType.DisabledForLocalAddresses, "irc.public.example", errors), errors.ToString());
				Assert.IsTrue(Validate(CertificateValidationType.Disabled, "irc.public.example", errors), errors.ToString());
			}
		}

		[Test]
		public void LocalhostAnd127001AreTakenAsInSonarrButNoOtherLoopback()
		{
			foreach (var errors in Invalid)
			{
				Assert.IsTrue(Validate(CertificateValidationType.Enabled, "localhost", errors));
				Assert.IsTrue(Validate(CertificateValidationType.Enabled, "127.0.0.1", errors));
				Assert.IsFalse(Validate(CertificateValidationType.Enabled, "127.0.0.2", errors));
				Assert.IsFalse(Validate(CertificateValidationType.Enabled, "::1", errors));
			}
		}

		[Test]
		public void ANameIsLocalWhenAllItsAddressesAre()
		{
			const CertificateValidationType local = CertificateValidationType.DisabledForLocalAddresses;
			Resolve("irc.lab", "10.0.0.5", "172.16.0.1", "169.254.1.1", "fe80::1");
			Assert.IsTrue(Validate(local, "irc.lab", ChainErrors));
			Resolve("irc.lab", "192.168.1.5", "203.0.113.5");
			Assert.IsFalse(Validate(local, "irc.lab", ChainErrors), "mixed");
			Resolve("irc.lab");
			Assert.IsFalse(Validate(local, "irc.lab", ChainErrors), "no address");
			CertificateValidation.Resolver = aName => null;
			Assert.IsFalse(Validate(local, "irc.lab", ChainErrors), "null");
			CertificateValidation.Resolver = aName => { throw new InvalidOperationException("broken"); };
			Assert.IsFalse(Validate(local, "irc.lab", ChainErrors), "throwing resolver");
		}

		[Test]
		public void AnAddressIsNotResolved()
		{
			const CertificateValidationType local = CertificateValidationType.DisabledForLocalAddresses;
			Assert.IsTrue(Validate(local, "192.168.1.5", ChainErrors));
			Assert.IsTrue(Validate(local, "[fd00::5]", ChainErrors));
			Assert.IsTrue(Validate(local, "127.0.0.2", ChainErrors));
			Assert.IsFalse(Validate(local, "203.0.113.5", ChainErrors));
			// CGNAT is no local address here
			Assert.IsFalse(Validate(local, "100.64.1.1", ChainErrors));
			CollectionAssert.IsEmpty(_resolved);
		}

		[Test]
		public void TheConnectedAddressWins()
		{
			const CertificateValidationType local = CertificateValidationType.DisabledForLocalAddresses;
			// the name resolves to local addresses, but the connection went elsewhere
			Assert.IsFalse(Validate(local, "irc.lab", ChainErrors, IPAddress.Parse("203.0.113.5")));
			Assert.IsTrue(Validate(local, "irc.public.example", ChainErrors, IPAddress.Parse("10.0.0.5")));
			Assert.IsTrue(Validate(local, "irc.public.example", ChainErrors, IPAddress.Parse("::ffff:192.168.1.5")));
			CollectionAssert.IsEmpty(_resolved);
			// Disabled resolves nothing either
			Assert.IsTrue(Validate(CertificateValidationType.Disabled, "irc.lab", ChainErrors));
			Assert.IsFalse(Validate(CertificateValidationType.Enabled, "irc.lab", ChainErrors));
			CollectionAssert.IsEmpty(_resolved);
		}

		[Test]
		public void AnUnknownHostIsCheckedStrictly()
		{
			CertificateValidation.Mode = CertificateValidationType.Disabled;
			Assert.IsFalse(CertificateValidation.OfSslStream(new object(), null, null, ChainErrors));
			Assert.IsTrue(CertificateValidation.OfSslStream(new object(), null, null, SslPolicyErrors.None));
			Assert.IsFalse(CertificateValidation.Validate("", null, null, null, ChainErrors));
			// For() closes over the host: the sender of HttpWebRequest is the request
			CertificateValidation.Mode = CertificateValidationType.Enabled;
			Assert.IsTrue(CertificateValidation.For("localhost")(new object(), null, null, ChainErrors));
			Assert.IsFalse(CertificateValidation.For("irc.lab")(new object(), null, null, ChainErrors));
		}

		[Test]
		public void TheSettingIsANameAndAnUnknownOneIsEnabled()
		{
			CertificateValidation.Load("disabledforlocaladdresses");
			Assert.AreEqual(CertificateValidationType.DisabledForLocalAddresses, CertificateValidation.Mode);
			CertificateValidation.Load(" Disabled ");
			Assert.AreEqual(CertificateValidationType.Disabled, CertificateValidation.Mode);
			foreach (string wrong in new[] { "bogus", "2", "", null })
			{
				CertificateValidation.Mode = CertificateValidationType.Disabled;
				CertificateValidation.Load(wrong);
				Assert.AreEqual(CertificateValidationType.Enabled, CertificateValidation.Mode, wrong);
			}
		}

		// the TLS connections, against a server with a self-signed certificate

		static X509Certificate2 SelfSigned()
		{
			using (var rsa = RSA.Create(2048))
			{
				var request = new CertificateRequest("CN=lab.irc", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
				using (var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)))
				{
					// an ephemeral key does not serve TLS everywhere: through PKCS#12
					return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
				}
			}
		}

		/// <summary>
		/// Takes one connection after the other on 127.0.0.2; aServe gets each after the handshake
		/// with its raw stream, without the TLS one when the handshake failed. With TLS 1.3 the
		/// server is done before the client checks the certificate.
		/// </summary>
		sealed class TlsServer : IDisposable
		{
			readonly TcpListener _listener = new TcpListener(Lab, 0);
			readonly X509Certificate2 _certificate = SelfSigned();

			public TlsServer(Action<SslStream, NetworkStream> aServe)
			{
				_listener.Start();
				new Thread(() =>
				{
					while (true)
					{
						TcpClient client;
						try
						{
							client = _listener.AcceptTcpClient();
						}
						catch (Exception)
						{
							return;
						}
						using (client)
						{
							client.ReceiveTimeout = 3000;
							client.SendTimeout = 3000;
							var stream = client.GetStream();
							using (var ssl = new SslStream(stream, true))
							{
								bool shaken;
								try
								{
									ssl.AuthenticateAsServer(_certificate);
									shaken = true;
								}
								catch (Exception)
								{
									shaken = false;
								}
								try
								{
									aServe(shaken ? ssl : null, stream);
								}
								catch (Exception)
								{
									// the client went away
								}
							}
						}
					}
				}) { IsBackground = true, Name = "TlsServer" }.Start();
			}

			public int Port
			{
				get { return ((IPEndPoint) _listener.LocalEndpoint).Port; }
			}

			public void Dispose()
			{
				_listener.Stop();
				_certificate.Dispose();
			}
		}

		static void Write(Stream aStream, string aText)
		{
			byte[] bytes = Encoding.ASCII.GetBytes(aText);
			aStream.Write(bytes, 0, bytes.Length);
			aStream.Flush();
		}

		// reads until the peer closes; false when it did not within the receive timeout
		static bool ClosedByPeer(Stream aStream)
		{
			var buffer = new byte[1024];
			try
			{
				while (aStream.Read(buffer, 0, buffer.Length) > 0)
				{
				}
				return true;
			}
			catch (IOException ex)
			{
				var socket = ex.InnerException as SocketException;
				return socket != null && socket.SocketErrorCode == SocketError.ConnectionReset;
			}
		}

		// an HTTPS server that answers 200 to every request
		static TlsServer Https()
		{
			return new TlsServer((ssl, raw) =>
			{
				if (ssl == null)
				{
					return;
				}
				var head = new StringBuilder();
				int b;
				while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && (b = ssl.ReadByte()) >= 0)
				{
					head.Append((char) b);
				}
				Write(ssl, "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
			});
		}

		static IrcConnection TlsConnection()
		{
			return new IrcConnection { UseSsl = true, ValidateServerCertificate = true, CertificateValidator = CertificateValidation.Validate };
		}

		[Test, HangTimeout(30000)]
		public void IrcOnTlsIsRefusedWhenEnabledAndTheSocketIsClosed()
		{
			bool? closed = null;
			// the raw stream: whether the client closed its socket, after its alert if it sent one
			using (var server = new TlsServer((ssl, raw) => closed = ClosedByPeer(raw)))
			{
				var connection = TlsConnection();
				var ex = Assert.Throws<CouldNotConnectException>(() => connection.Connect("127.0.0.2", server.Port));
				Assert.IsInstanceOf<AuthenticationException>(ex.InnerException);
				Assert.AreEqual("", connection.ConnectPhase, "the connect phase is reset");
				Assert.IsFalse(connection.IsConnected);
				for (int i = 0; i < 100 && closed == null; i++)
				{
					Thread.Sleep(50);
				}
				Assert.AreEqual(true, closed, "the socket is closed at once");
			}
		}

		[TestCase(CertificateValidationType.DisabledForLocalAddresses)]
		[TestCase(CertificateValidationType.Disabled)]
		[HangTimeout(30000)]
		public void IrcOnTlsReachesTheGreetingWhenNotEnabled(CertificateValidationType aMode)
		{
			CertificateValidation.Mode = aMode;
			using (var server = new TlsServer((ssl, raw) =>
			{
				Write(ssl, ":lab.irc NOTICE * :hello\r\n");
				ClosedByPeer(ssl);
			}))
			{
				var connection = TlsConnection();
				connection.Connect("127.0.0.2", server.Port);
				Assert.AreEqual(":lab.irc NOTICE * :hello", connection.ReadLine(true));
				connection.Disconnect();
			}
		}

		[Test, HangTimeout(30000)]
		public void TheWebhooksFollowTheSetting()
		{
			using (var server = Https())
			using (var service = new ConnectService(() => new ConnectContext { InstanceName = "XG" }))
			{
				var hook = new Connection
				{
					Id = 1, Name = "Hook", Implementation = "Webhook",
					Fields = new Dictionary<string, string> { { "url", "https://127.0.0.2:" + server.Port + "/in?token=abc123" }, { "method", "POST" }, { "username", "" }, { "password", "" } }
				};
				string error = service.Test(hook);
				StringAssert.StartsWith("The certificate of 127.0.0.2 is not valid (Settings › General › Security › Certificate Validation)", error);
				StringAssert.DoesNotContain("abc123", error);

				CertificateValidation.Mode = CertificateValidationType.DisabledForLocalAddresses;
				// a new connection: the refused one is not kept
				Assert.IsNull(service.Test(hook));
			}
		}

#pragma warning disable SYSLIB0014 // XG's xdcc.eu and IP lookup still use HttpWebRequest
		static HttpStatusCode Get(string aUrl)
		{
			var request = (HttpWebRequest) WebRequest.Create(aUrl);
			request.Timeout = 5000;
			request.ServerCertificateValidationCallback = CertificateValidation.For(request.RequestUri.Host);
			using (var response = (HttpWebResponse) request.GetResponse())
			{
				return response.StatusCode;
			}
		}
#pragma warning restore SYSLIB0014

		[Test, HangTimeout(30000)]
		public void XdccEuAndTheIpLookupFollowTheSetting()
		{
			using (var server = Https())
			{
				string url = "https://127.0.0.2:" + server.Port + "/";
				var ex = Assert.Throws<WebException>(() => Get(url));
				Assert.IsInstanceOf<AuthenticationException>(ex.GetBaseException(), ex.ToString());

				CertificateValidation.Mode = CertificateValidationType.DisabledForLocalAddresses;
				Assert.AreEqual(HttpStatusCode.OK, Get(url));
				CertificateValidation.Mode = CertificateValidationType.Disabled;
				Assert.AreEqual(HttpStatusCode.OK, Get(url));
			}
		}
	}
}
