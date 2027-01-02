#if !NETFRAMEWORK
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using ProtoBuf.Grpc.Server;

using Tests.Model;
using Tests.Model.Remote;
using Tests.Model.Remote.Grpc;

namespace Tests.Remote.ServerContainer
{
	internal sealed class GrpcServerContainer : ServerContainerBase<TestGrpcLinqService>
	{
		private static string GetServiceUrl(int port) => $"https://{RemoteHost.Loopback}:{port}";

		// MTP runs tests as a bare executable, so the ASP.NET Core HTTPS development certificate
		// that `dotnet test` used to provision is unavailable. Bind Kestrel to a throwaway self-signed
		// cert instead — the gRPC client accepts any server cert (DangerousAcceptAnyServerCertificateValidator).
		private static readonly X509Certificate2 _certificate = CreateServerCertificate();

		// Shared by every test context: GrpcChannel does not dispose a caller-supplied HttpClient, so one
		// per context kept its handler and HTTP/2 connection open until finalization.
#pragma warning disable MA0039 // Do not write your own certificate validation method
		private static readonly HttpClient _httpClient = new(HungRequestDumpHandler.Watch(new HttpClientHandler()
		{
			ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
		}));
#pragma warning restore MA0039 // Do not write your own certificate validation method

		private static X509Certificate2 CreateServerCertificate()
		{
			using var rsa = RSA.Create(2048);

			var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
			request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));

			var san = new SubjectAlternativeNameBuilder();
			san.AddDnsName("localhost");
			request.CertificateExtensions.Add(san.Build());

			using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));

			// Round-trip through PKCS#12 so Kestrel's TLS stack can use the private key (required on Windows).
			var pfx = cert.Export(X509ContentType.Pkcs12);
#if NET9_0_OR_GREATER
			return X509CertificateLoader.LoadPkcs12(pfx, null);
#else
			return new X509Certificate2(pfx);
#endif
		}

		protected override TestGrpcLinqService StartHost(int port, Func<string?, MappingSchema?, DataConnection> connectionFactory)
		{
			var service = new TestGrpcLinqService(
				new TestLinqService((c, ms) => connectionFactory(c, ms))
				{
					AllowUpdates    = true,
					RemoteClientTag = "Grpc",
				});

			Startup.GrpcLinqService = service;

			var host = Host.CreateDefaultBuilder().ConfigureLogging(logging => logging.ClearProviders()).ConfigureWebHostDefaults(
				webBuilder =>
				{
					webBuilder.UseStartup<Startup>();
					webBuilder.ConfigureKestrel(o =>
					{
						o.ConfigureHttpsDefaults(h => h.ServerCertificate = _certificate);
						o.ConfigureEndpointDefaults(l => l.Use(next => connection =>
						{
							GrpcServerConnections.OnAccepted(connection);
							return next(connection);
						}));
					});
					webBuilder.UseUrls(GetServiceUrl(port));
				}).Build();

			host.Start();

			TestExternals.Log("gRCP host opened");

			return service;
		}

		protected override ITestDataContext CreateClientContext(TestGrpcLinqService service, int port, Func<ITestLinqService, DataOptions, DataOptions> optionBuilder)
		{
			return new TestGrpcDataContext(GetServiceUrl(port), _httpClient, o => optionBuilder(service, o));
		}

		public class Startup
		{
			internal static TestGrpcLinqService? GrpcLinqService;

			public void ConfigureServices(IServiceCollection services)
			{
				if (GrpcLinqService == null)
				{
					throw new InvalidOperationException("Grpc service should be created first");
				}

				services.AddGrpc();
				services.AddCodeFirstGrpc();
				services.AddSingleton(GrpcLinqService);
			}

			public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
			{
				app.UseDeveloperExceptionPage();

				app.UseRouting();

				app.UseEndpoints(endpoints =>
				{
					endpoints.MapGrpcService<TestGrpcLinqService>();
				});
			}
		}
	}

	/// <summary>
	/// Counts the TCP connections the gRPC test host has accepted and closed, so tests can check how many
	/// connections a client opens and when it closes them.
	/// </summary>
	public static class GrpcServerConnections
	{
		static int _accepted;

		static readonly ConcurrentDictionary<int, bool> _closed = new();

		/// <summary>
		/// Connections accepted since the process started, by every gRPC test host.
		/// </summary>
		public static int Accepted => Volatile.Read(ref _accepted);

		/// <summary>
		/// How many of the connections accepted after the <paramref name="accepted"/> reading of <see cref="Accepted"/>
		/// have been closed.
		/// </summary>
		public static int ClosedSince(int accepted)
		{
			return _closed.Keys.Count(id => id > accepted);
		}

		internal static void OnAccepted(ConnectionContext connection)
		{
			var id = Interlocked.Increment(ref _accepted);

			connection.ConnectionClosed.Register(() => _closed.TryAdd(id, true));
		}
	}
}
#endif
