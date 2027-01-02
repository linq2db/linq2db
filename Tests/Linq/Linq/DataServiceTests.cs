#if NETFRAMEWORK
using System;
using System.Data.Services.Providers;
using System.IO;
using System.Text;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class DataServiceTests
	{
		[Test]
		public void Test1()
		{
			var ds = new DataService<NorthwindDB>();
			var mp = ds.GetService(typeof(IDataServiceMetadataProvider));
		}

		public sealed class VersionDetails
		{
			public int Version { get; set; }
		}

		[Table("NestedVersionRow")]
		[Column("V", "Details.Version")]
		public sealed class NestedVersionRow
		{
			[PrimaryKey, Column] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }

			public VersionDetails Details { get; set; } = new();
		}

		public sealed class NestedVersionContext : DataConnection
		{
			public NestedVersionContext()
				: base(new DataOptions().UseSQLite("Data Source=:memory:", SQLiteProvider.Microsoft))
			{
				this.CreateTable<NestedVersionRow>();
				this.Insert(new NestedVersionRow { Id = 1, Name = "first" });
			}

			public ITable<NestedVersionRow> Rows => this.GetTable<NestedVersionRow>();
		}

		[ActiveIssue(6794, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "Unable to find property 'Details.Version' on type",
			Details = "$metadata answers 500 for a table with a nested column; measured on .NET Framework 4.7. The checks after that one, the Rows request included, were not reached")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6794")]
		public void MetadataSucceedsWithNestedColumn()
		{
			AssertServiceReadsRows<NestedVersionContext>();
		}

		public interface IVersionedRow
		{
			int Version { get; set; }
		}

		[Table("ExplicitVersionRow")]
		public sealed class ExplicitVersionRow : IVersionedRow
		{
			[PrimaryKey, Column] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }

			[Column("V")] int IVersionedRow.Version { get; set; }
		}

		public sealed class ExplicitVersionContext : DataConnection
		{
			public ExplicitVersionContext()
				: base(new DataOptions().UseSQLite("Data Source=:memory:", SQLiteProvider.Microsoft))
			{
				this.CreateTable<ExplicitVersionRow>();
				this.Insert(new ExplicitVersionRow { Id = 1, Name = "first" });
			}

			public ITable<ExplicitVersionRow> Rows => this.GetTable<ExplicitVersionRow>();
		}

		[ActiveIssue(6794, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "Unable to find property 'Tests.Linq.DataServiceTests.IVersionedRow.Version' on type",
			Details = "$metadata answers 500 for a table with an explicit interface column; measured on .NET Framework 4.7. The checks after that one, the Rows request included, were not reached")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6794")]
		public void MetadataSucceedsWithExplicitInterfaceColumn()
		{
			AssertServiceReadsRows<ExplicitVersionContext>();
		}

		static void AssertServiceReadsRows<T>()
			where T : IDataContext
		{
			// control: the service root lists the set
			var root = Get<T>("");

			root.ResponseStatusCode.ShouldBe(200);
			root.Body.ShouldContain("Rows");

			var metadata      = Get<T>("$metadata");
			var metadataError = metadata.Error?.Message;

			metadataError.ShouldBeNull();
			metadata.ResponseStatusCode.ShouldBe(200);
			metadata.Body.ShouldContain("Name=\"Rows\"");
			metadata.Body.ShouldContain("Name=\"Name\"");

			var rows      = Get<T>("Rows");
			var rowsError = rows.Error?.Message;

			rowsError.ShouldBeNull();
			rows.ResponseStatusCode.ShouldBe(200);
			rows.Body.ShouldContain(">first</d:Name>");
		}

		static ServiceHost Get<T>(string path)
			where T : IDataContext
		{
			var service = new ReadOnlyDataService<T>();
			var host    = new ServiceHost(path);

			service.AttachHost(host);
			service.ProcessRequest();

			return host;
		}

		public sealed class ReadOnlyDataService<T> : DataService<T>
			where T : IDataContext
		{
			public static void InitializeService(System.Data.Services.DataServiceConfiguration config)
			{
				config.SetEntitySetAccessRule("*", System.Data.Services.EntitySetRights.AllRead);
			}
		}

		sealed class ServiceHost : System.Data.Services.IDataServiceHost
		{
			const string ServiceUri = "http://localhost/Data.svc/";

			readonly MemoryStream _response = new();

			public ServiceHost(string path)
			{
				AbsoluteRequestUri = new Uri(ServiceUri + path);
			}

			public Exception? Error { get; private set; }

			public string Body => Encoding.UTF8.GetString(_response.ToArray());

			public Uri    AbsoluteRequestUri   { get; }
			public Uri    AbsoluteServiceUri   { get; } = new(ServiceUri);
			public string RequestAccept        => "*/*";
			public string RequestAcceptCharSet => "utf-8";
			public string RequestContentType   => null!;
			public string RequestHttpMethod    => "GET";
			public string RequestIfMatch       => null!;
			public string RequestIfNoneMatch   => null!;
			public string RequestMaxVersion    => "2.0";
			public string RequestVersion       => null!;
			public Stream RequestStream        => Stream.Null;
			public Stream ResponseStream       => _response;
			public string ResponseCacheControl { get; set; } = null!;
			public string ResponseContentType  { get; set; } = null!;
			public string ResponseETag         { get; set; } = null!;
			public string ResponseLocation     { get; set; } = null!;
			public string ResponseVersion      { get; set; } = null!;
			public int    ResponseStatusCode   { get; set; } = 200;

			public string GetQueryStringItem(string item) => null!;

			public void ProcessException(System.Data.Services.HandleExceptionArgs args)
			{
				Error                 = args.Exception;
				args.UseVerboseErrors = true;
			}
		}
	}
}
#endif
