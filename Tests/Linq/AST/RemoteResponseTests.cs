using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using NUnit.Framework;

using Shouldly;

namespace Tests.AST
{
	// what a remote client does with the server's response: the response is written by a server the client may not
	// control, so nothing in it may make the client allocate, load or construct more than the response itself carries
	[TestFixture]
	public class RemoteResponseTests : TestBase
	{
		static readonly Type _serializer = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer", throwOnError: true)!;

		static MappingSchema SerializationSchema =>
			(MappingSchema)typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.SerializationMappingSchema", throwOnError: true)!
				.GetField("Instance")!.GetValue(null)!;

		static string SerializeResult(LinqServiceResult result)
			=> (string)_serializer.GetMethod("Serialize", [typeof(MappingSchema), typeof(LinqServiceResult)])!.Invoke(null, [SerializationSchema, result])!;

		static LinqServiceResult DeserializeResult(string text, MappingSchema? contextSchema = null)
		{
			try
			{
				return (LinqServiceResult)_serializer.GetMethod("DeserializeResult")!.Invoke(null, [SerializationSchema, contextSchema ?? MappingSchema.Default, new DataOptions(), text])!;
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
				throw;
			}
		}

		static LinqServiceResult SmallResult(string fieldName = "Id") => new()
		{
			FieldCount = 2,
			RowCount   = 2,
			QueryID    = new Guid("8d5b7c1e-0d6a-4c4e-9a43-3f0e2b1d5a77"),
			FieldNames = [fieldName, "Name"],
			FieldTypes = [typeof(int), typeof(string)],
			Data       = [["1", "one"], ["2", null]],
		};

		// the header's first two numbers are the field and row counts
		static string WithCounts(string text, string fieldCount, string rowCount)
		{
			var newline = text.IndexOf('\n', StringComparison.Ordinal);
			var tokens  = text.Substring(0, newline).TrimStart(' ').Split(' ');

			tokens.Length.ShouldBe(3);

			return new StringBuilder()
				.Append(' ').Append(string.Join(" ", fieldCount, rowCount, tokens[2]))
				.Append(text, newline, text.Length - newline)
				.ToString();
		}

		[Test]
		public void WellFormedResponseIsReadAsWritten()
		{
			var expected = SmallResult();
			var result   = DeserializeResult(SerializeResult(expected));

			result.FieldCount.ShouldBe(expected.FieldCount);
			result.RowCount  .ShouldBe(expected.RowCount);
			result.QueryID   .ShouldBe(expected.QueryID);
			result.FieldNames.ShouldBe(expected.FieldNames);
			result.FieldTypes.ShouldBe(expected.FieldTypes);
			result.Data.Count.ShouldBe(2);
			result.Data[0]   .ShouldBe(expected.Data[0]);
			result.Data[1]   .ShouldBe(expected.Data[1]);
		}

		static readonly (string FieldCount, string RowCount)[] _malformedCounts =
		[
			("2000000000", "2"),
			("2", "2000000000"),
			("-1", "2"),
			("2", "-1"),
			// wraps to a small positive int when read without an overflow check
			("4294967298", "2"),
			("2", "4294967298"),
		];

		// a count the response text cannot hold is refused before anything is allocated by it
		[Test]
		public void ResponseCountsBeyondItsTextAreRefused([ValueSource(nameof(_malformedCounts))] (string FieldCount, string RowCount) counts)
		{
			var text = WithCounts(SerializeResult(SmallResult()), counts.FieldCount, counts.RowCount);

#if NET
			var allocated = GC.GetAllocatedBytesForCurrentThread();
#endif

			Shouldly.Should.Throw<LinqToDBException>(() => DeserializeResult(text))
				.Message.ShouldContain("Malformed remote response");

#if NET
			(GC.GetAllocatedBytesForCurrentThread() - allocated).ShouldBeLessThan(1024L * 1024);
#endif
		}

		// a remote context whose server runs in process on a shared in-memory SQLite database; Rewrite, when set, replaces
		// each reader response before the client reads it
		// a context with its own configuration name reads its own GetInfo: the client caches the info per configuration
		sealed class InProcessRemoteContext(DataOptions backend, MappingSchema schema, string configuration = "Test.RemoteResponse")
			: RemoteDataContextBase(new DataOptions().UseConfiguration(configuration).UseMappingSchema(schema))
		{
			public Func<string, string>?                   Rewrite      { get; set; }
			public Func<LinqServiceInfo, LinqServiceInfo>? RewriteInfo  { get; set; }
			public string?                                 LastResponse { get; private set; }

			protected override string ContextIDPrefix => configuration;

			protected override ILinqService GetClient() => new Client(this, new Backend(backend) { TrustedClient = true });

			sealed class Backend(DataOptions options) : LinqService
			{
				public override DataConnection CreateDataContext(string? configuration) => new(options);
			}

			sealed class Client(InProcessRemoteContext owner, ILinqService inner) : ILinqService
			{
				public string? RemoteClientTag { get => inner.RemoteClientTag; set => inner.RemoteClientTag = value; }

				public async Task<string> ExecuteReaderAsync(string? configuration, string queryData, CancellationToken cancellationToken = default)
				{
					var response = await inner.ExecuteReaderAsync(configuration, queryData, cancellationToken);

					owner.LastResponse = response;

					return owner.Rewrite?.Invoke(response) ?? response;
				}

				public async Task<LinqServiceInfo> GetInfoAsync(string? configuration, CancellationToken cancellationToken = default)
				{
					var info = await inner.GetInfoAsync(configuration, cancellationToken);

					return owner.RewriteInfo?.Invoke(info) ?? info;
				}

				public Task<int>             ExecuteNonQueryAsync(string? configuration, string queryData, CancellationToken cancellationToken = default) => inner.ExecuteNonQueryAsync(configuration, queryData, cancellationToken);
				public Task<string?>         ExecuteScalarAsync  (string? configuration, string queryData, CancellationToken cancellationToken = default) => inner.ExecuteScalarAsync(configuration, queryData, cancellationToken);
				public Task<int>             ExecuteBatchAsync   (string? configuration, string queryData, CancellationToken cancellationToken = default) => inner.ExecuteBatchAsync(configuration, queryData, cancellationToken);
			}
		}

		// a shared in-memory database lives while one connection to it is open
		static DataOptions SharedMemoryDatabase(MappingSchema schema)
			=> new DataOptions()
				.UseSQLite(FormattableString.Invariant($"Data Source=rr{Guid.NewGuid():N};Mode=Memory;Cache=Shared"), SQLiteProvider.Microsoft)
				.UseMappingSchema(schema);

		// a value class the schema maps through int converters only, not as a scalar: the client converts the response
		// text into it through a conversion built from its ctor(string)
		sealed class TextValue(string text)
		{
			public string Text { get; } = text;

			// the server writes the value as its ToString text
			public override string ToString() => Text;
		}

		sealed class TextValueRow
		{
			[Column, PrimaryKey]               public int        Id    { get; set; }
			[Column(DataType = DataType.Int32)] public TextValue? Value { get; set; }
		}

		static MappingSchema TextValueSchema()
		{
			var schema = new MappingSchema();

			schema.SetConverter<int, TextValue>(static v => new TextValue(v.ToString(CultureInfo.InvariantCulture)));
			// the SQLite driver reads an integer column as long
			schema.SetConverter<long, TextValue>(static v => new TextValue(v.ToString(CultureInfo.InvariantCulture)));
			schema.SetConverter<TextValue, int>(static v => int.Parse(v.Text, CultureInfo.InvariantCulture));
			schema.SetConverter<TextValue, DataParameter>(static v => new DataParameter { Value = int.Parse(v.Text, CultureInfo.InvariantCulture), DataType = DataType.Int32 });

			return schema;
		}

		// the server names the column by the type the client's query gave it, and the client builds the value from its text:
		// a class the request named is read, scalar or not
		[Test]
		public void NonScalarValueClassIsReadRemotely()
		{
			var schema  = TextValueSchema();
			var backend = SharedMemoryDatabase(schema);

			using var keepAlive = new DataConnection(backend);

			keepAlive.CreateTable<TextValueRow>();
			keepAlive.Insert(new TextValueRow { Id = 1, Value = new TextValue("42") });

			using var remote = new InProcessRemoteContext(backend, schema);

			var rows = remote.GetTable<TextValueRow>().ToList();

			remote.LastResponse.ShouldNotBeNull().ShouldContain(typeof(TextValue).FullName!);

			rows.Count.ShouldBe(1);
			rows[0].Value.ShouldNotBeNull().Text.ShouldBe("42");

			// without the request, the response's type is not admitted
			Shouldly.Should.Throw<LinqToDBException>(() => DeserializeResult(remote.LastResponse!, schema))
				.Message.ShouldContain(typeof(TextValue).FullName!);
		}

		sealed class PlainRow
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }
		}

		// a remote context over one PlainRow (1, text)
		static (DataConnection KeepAlive, InProcessRemoteContext Remote) PlainRowContext(string text)
		{
			var schema    = new MappingSchema();
			var backend   = SharedMemoryDatabase(schema);
			var keepAlive = new DataConnection(backend);

			keepAlive.CreateTable<PlainRow>();
			keepAlive.Insert(new PlainRow { Id = 1, Name = text });

			return (keepAlive, new InProcessRemoteContext(backend, schema));
		}

		// rewrites the type line of field `field` in a serialized response, and optionally the cell of the first row
		static string Retype(string response, int field, string typeName, string? cell = null, MappingSchema? schema = null)
		{
			var result = DeserializeResult(response, schema);

			if (cell != null)
				result.Data[0][field] = cell;

			var lines = SerializeResult(result).Split('\n');
			var line  = 1 + result.FieldCount + field;

			var cr = lines[line].Length > 0 && lines[line][lines[line].Length - 1] == '\r';

			lines[line] = FormattableString.Invariant($" {typeName.Length}:{typeName}") + (cr ? "\r" : "");

			return string.Join("\n", lines);
		}

		// a hostile server names a type with a ctor(string) that touches the client: the client must not construct it
		[Test]
		public void ResponseTypeTheQueryDidNotNameIsNotConstructed()
		{
			var path = Path.Combine(Path.GetTempPath(), FormattableString.Invariant($"l2db-{Guid.NewGuid():N}.txt"));

			var (keepAlive, remote) = PlainRowContext("text");

			using (keepAlive)
			using (remote)
			{
				remote.Rewrite = response => Retype(response, 1, typeof(StreamWriter).FullName!, path);

				try
				{
					var exception = Shouldly.Should.Throw<LinqToDBException>(() => remote.GetTable<PlainRow>().ToList());

					exception.Message.ShouldContain(typeof(StreamWriter).FullName!);
					File.Exists(path).ShouldBeFalse();
				}
				finally
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();

					if (File.Exists(path))
						File.Delete(path);
				}
			}
		}

		// the XML types are read through the client's own converters, DTD prohibited
		[Test]
		public void XmlElementResponseValueWithADtdIsRefused()
		{
			var (keepAlive, remote) = PlainRowContext("text");

			using (keepAlive)
			using (remote)
			{
				remote.Rewrite = response => Retype(response, 1, typeof(System.Xml.Linq.XElement).FullName!, "<!DOCTYPE r [<!ENTITY e \"inert\">]><r>&e;</r>");

				var exception = Shouldly.Should.Throw<Exception>(() => remote.GetTable<PlainRow>().ToList());

				for (Exception? e = exception; ; e = e.InnerException)
				{
					e.ShouldNotBeNull(exception.ToString());

					if (e is System.Xml.XmlException)
						break;
				}
			}
		}

		// a response naming a type of an assembly the client has not loaded does not make the client load it, by name or
		// as a generic argument
		[Test]
		public void ResponseTypeOfAnAssemblyNotLoadedIsNotLoaded([Values] bool asArgument)
		{
			var assemblyName = FormattableString.Invariant($"L2DbNoSuchAssembly_{Guid.NewGuid():N}");
			var typeName     = asArgument
				? FormattableString.Invariant($"System.Collections.Generic.List`1[[Some.Type, {assemblyName}]]")
				: FormattableString.Invariant($"Some.Type, {assemblyName}");

			var requested = 0;

			Assembly? OnResolve(object? sender, ResolveEventArgs args)
			{
				if (args.Name.StartsWith(assemblyName, StringComparison.Ordinal))
					Interlocked.Increment(ref requested);

				return null;
			}

			var (keepAlive, remote) = PlainRowContext("text");

			AppDomain.CurrentDomain.AssemblyResolve += OnResolve;

			try
			{
				using (keepAlive)
				using (remote)
				{
					remote.Rewrite = response => Retype(response, 1, typeName);

					var exception = Shouldly.Should.Throw<LinqToDBException>(() => remote.GetTable<PlainRow>().ToList());

					exception.Message.ShouldContain(typeName);
				}
			}
			finally
			{
				AppDomain.CurrentDomain.AssemblyResolve -= OnResolve;
			}

			requested.ShouldBe(0);
		}

		static object? DeserializeValue(Type type, string text)
		{
			var deserialize = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.SerializationConverter", throwOnError: true)!.GetMethod("Deserialize")!;

			try
			{
				return deserialize.Invoke(null, [SerializationSchema, type, text]);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
				throw;
			}
		}

		// a BigInteger in a response is parsed by the client, in time quadratic in its digits on .NET Framework
		[Test]
		public void ResponseBigIntegerBeyondTheDigitLimitIsRefused()
		{
			var (keepAlive, remote) = PlainRowContext("text");

			using (keepAlive)
			using (remote)
			{
				remote.Rewrite = response => Retype(response, 1, typeof(System.Numerics.BigInteger).FullName!, "-" + new string('9', 4097));

				Shouldly.Should.Throw<LinqToDBException>(() => remote.GetTable<PlainRow>().ToList())
					.Message.ShouldContain(nameof(LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits));
			}
		}

		[Test]
		public void ResponseBigIntegerWithinTheDigitLimitIsRead()
		{
			var text = "-" + new string('9', 4096);

			DeserializeValue(typeof(System.Numerics.BigInteger), text)
				.ShouldBe(System.Numerics.BigInteger.Parse(text, CultureInfo.InvariantCulture));
		}

		static string NestedNamespaceText(int count)
		{
			var text = new StringBuilder();

			for (var i = 0; i < count; i++)
				text.Append(FormattableString.Invariant($"<p{i}:e xmlns:p{i}=\"u{i}\">"));
			for (var i = count - 1; i >= 0; i--)
				text.Append(FormattableString.Invariant($"</p{i}:e>"));

			return text.ToString();
		}

		// nested namespace scopes in an XML response value: the client parses it in time that grows faster than the text
		[Test]
		public void ResponseXmlWithManyNamespacesIsRefused([Values("System.Xml.Linq.XDocument", "System.Xml.Linq.XElement", "System.Xml.XmlDocument")] string type)
		{
			var (keepAlive, remote) = PlainRowContext("text");

			using (keepAlive)
			using (remote)
			{
				remote.Rewrite = response => Retype(response, 1, type, NestedNamespaceText(1025));

				var exception = Shouldly.Should.Throw<Exception>(() => remote.GetTable<PlainRow>().ToList());

				for (Exception? e = exception; ; e = e.InnerException)
				{
					e.ShouldNotBeNull(exception.ToString());

					if (e is LinqToDBException && e.Message.Contains(nameof(LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations), StringComparison.Ordinal))
						break;
				}
			}
		}

		[Test]
		public void ResponseXmlWithinTheNamespaceLimitIsRead()
		{
			DeserializeValue(typeof(System.Xml.Linq.XDocument), NestedNamespaceText(1024)).ShouldNotBeNull();
		}

		[Test]
		public void LocalXmlConversionIsNotLimited()
		{
			LinqToDB.Common.ConvertTo<System.Xml.Linq.XDocument>.From(NestedNamespaceText(2000)).ShouldNotBeNull();
		}

		// a value read from a database is not limited
		[Test]
		public void LocalBigIntegerConversionIsNotLimited()
		{
			var text = new string('9', 20_000);

			LinqToDB.Common.ConvertTo<System.Numerics.BigInteger>.From(text)
				.ShouldBe(System.Numerics.BigInteger.Parse(text, CultureInfo.InvariantCulture));
		}

		// the server's GetInfo names the provider's types the client builds: they resolve as response types do
		static readonly string[] _infoTypes = ["MappingSchemaType", "SqlBuilderType", "SqlOptimizerType", "MethodCallTranslatorType", "MemberConverterType"];

		static Func<LinqServiceInfo, LinqServiceInfo> WithInfoType(string property, string typeName)
			=> info =>
			{
				typeof(LinqServiceInfo).GetProperty(property)!.SetValue(info, typeName);
				return info;
			};

		[Test]
		public void InfoTypeOfAnAssemblyNotLoadedIsNotLoaded([ValueSource(nameof(_infoTypes))] string property)
		{
			var assemblyName = FormattableString.Invariant($"L2DbNoSuchAssembly_{Guid.NewGuid():N}");
			var typeName     = FormattableString.Invariant($"Some.Type, {assemblyName}");
			var requested    = 0;

			Assembly? OnResolve(object? sender, ResolveEventArgs args)
			{
				if (args.Name.StartsWith(assemblyName, StringComparison.Ordinal))
					Interlocked.Increment(ref requested);

				return null;
			}

			var schema  = new MappingSchema();
			var backend = SharedMemoryDatabase(schema);

			using var keepAlive = new DataConnection(backend);

			keepAlive.CreateTable<PlainRow>();

			AppDomain.CurrentDomain.AssemblyResolve += OnResolve;

			try
			{
				using var remote = new InProcessRemoteContext(backend, schema, FormattableString.Invariant($"Test.RemoteInfo.{Guid.NewGuid():N}"))
				{
					RewriteInfo = WithInfoType(property, typeName),
				};

				var exception = Shouldly.Should.Throw<LinqToDBException>(() => remote.GetTable<PlainRow>().ToList());

				exception.Message.ShouldContain(typeName);
			}
			finally
			{
				AppDomain.CurrentDomain.AssemblyResolve -= OnResolve;
			}

			requested.ShouldBe(0);
		}

		sealed class NotAProviderType
		{
			public static int Constructed;

			public NotAProviderType()
			{
				Interlocked.Increment(ref Constructed);
			}
		}

		// a loaded type of another kind is refused before its constructor runs
		[Test, NonParallelizable]
		public void InfoTypeOfAnotherKindIsNotConstructed([ValueSource(nameof(_infoTypes))] string property)
		{
			var schema  = new MappingSchema();
			var backend = SharedMemoryDatabase(schema);

			using var keepAlive = new DataConnection(backend);

			keepAlive.CreateTable<PlainRow>();

			var before = NotAProviderType.Constructed;

			using var remote = new InProcessRemoteContext(backend, schema, FormattableString.Invariant($"Test.RemoteInfo.{Guid.NewGuid():N}"))
			{
				RewriteInfo = WithInfoType(property, typeof(NotAProviderType).AssemblyQualifiedName!),
			};

			Shouldly.Should.Throw<Exception>(() => remote.GetTable<PlainRow>().ToList());

			NotAProviderType.Constructed.ShouldBe(before);
		}

		// LinqService.TypeResolver is the client's opt-in for a type its schema does not map
		[Test, NonParallelizable]
		public void ResponseTypeTheResolverReturnsIsRead()
		{
			var previous = LinqService.TypeResolver;

			LinqService.TypeResolver = name => string.Equals(name, "Opt.In.Text", StringComparison.Ordinal) ? typeof(TextValue) : previous(name);

			try
			{
				var text   = Retype(SerializeResult(SmallResult()), 1, "Opt.In.Text");
				var result = DeserializeResult(text);

				result.FieldTypes[1].ShouldBe(typeof(TextValue));
			}
			finally
			{
				LinqService.TypeResolver = previous;
			}
		}

		// each count fits the text, their product does not: every cell takes at least one character
		[Test]
		public void ResponseCellCountBeyondItsTextIsRefused()
		{
			var text = WithCounts(SerializeResult(SmallResult(new string('x', 10_000))), "1000", "1000");

			Shouldly.Should.Throw<LinqToDBException>(() => DeserializeResult(text))
				.Message.ShouldContain("Malformed remote response");
		}
	}
}
