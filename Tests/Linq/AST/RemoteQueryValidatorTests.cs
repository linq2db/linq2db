using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider.Access;
using LinqToDB.DataProvider.MySql;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Remote;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Remote;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

[assembly: SqlTextCatalog(typeof(Tests.AST.RemoteQueryValidatorTests.MappingAssemblyCatalog))]
[assembly: SqlTextCatalog(typeof(Tests.AST.RemoteQueryValidatorTests.SecondMappingAssemblyCatalog))]
[assembly: SqlTextCatalog(typeof(Tests.AST.RemoteQueryValidatorTests.BuilderRoles))]

namespace Tests.AST
{
	[TestFixture]
	public class RemoteQueryValidatorTests : TestBase
	{
		sealed class RecordingValue
		{
			// per test: tests run in parallel and the deserializer constructs instances on the test's flow
			static readonly AsyncLocal<StrongBox<int>?> _constructed = new();

			public static int Constructed => _constructed.Value?.Value ?? 0;

			public static void StartCounting() => _constructed.Value = new StrongBox<int>();

			readonly string _value;

			public RecordingValue(string value)
			{
				if (_constructed.Value is { } counter)
					Interlocked.Increment(ref counter.Value);

				_value = value;
			}

			public override string ToString() => _value;
		}

		struct UnregisteredStruct
		{
			public int Value;

			public UnregisteredStruct(string value)
			{
				Value = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
			}

			public override readonly string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
		}

		enum LocalEnum
		{
			One = 1,
		}

		sealed class LocalEntity
		{
			public int Id { get; set; }
		}

		sealed class SequenceRow
		{
			[Column, SequenceName("SEQ_ROW")] public int Id { get; set; }
		}

		sealed class IdentitySequenceRow
		{
			[Column, PrimaryKey, Identity, SequenceName("SEQ_IDENTITY_ROW")] public int Id    { get; set; }
			[Column]                                                       public int Value { get; set; }
		}

		// no [Table]: the hierarchy is stored in the root's table, named after the root
		[InheritanceMapping(Code = 1, Type = typeof(DerivedRow))]
		[InheritanceMapping(Code = 2, Type = typeof(OtherRow))]
		abstract class RootRow
		{
			[PrimaryKey]                       public int Id       { get; set; }
			[Column(IsDiscriminator = true)]   public int Code     { get; set; }
			[Column]                           public int ParentId { get; set; }
		}

		sealed class DerivedRow : RootRow
		{
			[Column] public string? Name { get; set; }
		}

		sealed class OtherRow : RootRow;

		sealed class DateRow
		{
			[PrimaryKey] public int      Id    { get; set; }
			[Column]     public DateTime Start { get; set; }
			[Column]     public DateTime End   { get; set; }
		}

		sealed class ParentRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(RootRow.ParentId))]
			public List<RootRow> Children { get; set; } = null!;
		}

		sealed class LocalBuilder : ISqlQueryExtensionBuilder
		{
			public void Build(NullabilityContext nullability, ISqlBuilder sqlBuilder, System.Text.StringBuilder stringBuilder, SqlQueryExtension sqlQueryExtension)
			{
			}
		}

		static readonly Assembly _thisAssembly = typeof(RemoteQueryValidatorTests).Assembly;
		static readonly Type     _hintBuilder  = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.SqlProvider.HintExtensionBuilder", throwOnError: true)!;

		static DataConnection CreateConnection(MappingSchema? schema = null)
		{
			var options = new DataOptions()
				.UseSQLite("Data Source=:memory:", SQLiteProvider.Microsoft);

			return schema == null ? new DataConnection(options) : new DataConnection(options.UseMappingSchema(schema));
		}

		static (MethodInfo Serialize, MethodInfo Deserialize, MappingSchema Schema) GetSerializer()
		{
			var assembly   = typeof(DataOptions).Assembly;
			var serializer = assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer", throwOnError: true)!;
			var schema     = (MappingSchema)assembly.GetType("LinqToDB.Internal.Remote.SerializationMappingSchema", throwOnError: true)!.GetField("Instance")!.GetValue(null)!;

			var serialize   = serializer.GetMethod("Serialize", [typeof(MappingSchema), typeof(SqlStatement), typeof(IReadOnlyParameterValues), typeof(IReadOnlyCollection<string>), typeof(DataOptions)])!;
			var deserialize = serializer.GetMethod("Deserialize", [typeof(MappingSchema), typeof(MappingSchema), typeof(DataOptions), typeof(string), typeof(RemoteQueryPolicy)])!;

			return (serialize, deserialize, schema);
		}

		static LinqServiceQuery RoundTrip(DataConnection db, SqlStatement statement, RemoteQueryPolicy? policy)
		{
			var (serialize, deserialize, schema) = GetSerializer();

			var data = (string)serialize.Invoke(null, [schema, statement, null, null, db.Options])!;

			try
			{
				return (LinqServiceQuery)deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, policy])!;
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo
					.Capture(ex.InnerException!)
					.Throw();
				throw;
			}
		}

		static SqlSelectStatement SelectOf(params ISqlExpression[] expressions)
		{
			var query = new SelectQuery();

			foreach (var expression in expressions)
				query.Select.Add(expression);

			return new SqlSelectStatement(query);
		}

		static RemoteQueryPolicy Untrusted(DataConnection db, params Assembly[] mappingAssemblies)
		{
			return RemoteQueryPolicy.Create(db, mappingAssemblies, null);
		}

		// TO-15: what an untrusted client is refused, a trusted client (no policy) still sends
		static RemoteRequestRejectedException RejectedUnlessTrusted(DataConnection db, SqlStatement statement, RemoteQueryPolicy policy)
		{
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, policy));

			RoundTrip(db, statement, null);

			return exception;
		}

		static RemoteRejection RejectedSingle(DataConnection db, SqlStatement statement, SqlTextCatalog? catalog = null)
		{
			var policy    = RemoteQueryPolicy.Create(db, [], null, catalog);
			var exception = RejectedUnlessTrusted(db, statement, policy)!;

			return exception.Rejections[0];
		}

		const string InertText = "NOT_IN_CATALOG({0})";

		static SqlValue One => new(1);

		[Test]
		public void ExpressionTextOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),InertText, One)));

			rejection.Reason.ShouldBe(RemoteRejectionReason.TextNotInCatalog);
			rejection.Kind.ShouldBe(SqlTextKind.Expression);
		}

		static DataConnection OfflineConnection(string provider) => provider switch
		{
			"MySql"      => new DataConnection(new DataOptions()
				.UseMySql("Server=offline", MySqlVersion.MySql80, MySqlProvider.MySqlConnector)),
			"Oracle"     => new DataConnection(new DataOptions()
				.UseOracle("Data Source=offline", OracleVersion.v12, OracleProvider.Managed)),
			"PostgreSQL" => new DataConnection(new DataOptions()
				.UsePostgreSQL("Server=offline", LinqToDB.DataProvider.PostgreSQL.PostgreSQLVersion.v15)),
			_            => CreateConnection(),
		};

		// a host text is checked against the quoting contexts of the provider that renders it
		[TestCase("MySql",      "MARK({0}) # {1}",           true,  Description = "hash line comment")]
		[TestCase("SQLite",     "MARK({0}) # {1}",           false, Description = "no hash comment in SQLite")]
		[TestCase("Oracle",     "MARK(q'[a' {0} 'b]', {1})", true,  Description = "Oracle q-quoted literal")]
		[TestCase("SQLite",     "MARK(q'[a' {0} 'b]', {1})", false, Description = "no q-quote in SQLite")]
		[TestCase("PostgreSQL", "MARK(/* /* */ {0} */ {1})", true,  Description = "nested block comment")]
		[TestCase("PostgreSQL", "MARK(/* x */ {0}, {1})",    false, Description = "closed block comment")]
		public void HostTextQuotingFollowsTheProvider(string provider, string text, bool refused)
		{
			using var db = OfflineConnection(provider);

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, text);

			var statement = SelectOf(new SqlExpression(new DbDataType(typeof(int)), text, One, One));
			var policy    = RemoteQueryPolicy.Create(db, [], null, catalog);

			if (refused)
				RejectedUnlessTrusted(db, statement, policy).Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TextNotInCatalog);
			else
				RoundTrip(db, statement, policy);
		}

		[Test]
		public void FragmentTextOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),"{0}", new SqlFragment(InertText, One))));

			rejection.Kind.ShouldBe(SqlTextKind.Fragment);
		}

		[Test]
		public void FunctionNameOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var rejection = RejectedSingle(db, SelectOf(new SqlFunction(new DbDataType(typeof(int)), "NOT_IN_CATALOG", One)));

			rejection.Kind.ShouldBe(SqlTextKind.Function);
		}

		[Test]
		public void ExpressionInCatalogIsAcceptedWithRenumberedPlaceholder()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, "IN_CATALOG({1})");

			var statement = SelectOf(new SqlExpression(new DbDataType(typeof(int)),"IN_CATALOG({0})", One));

			RoundTrip(db, statement, RemoteQueryPolicy.Create(db, [], null, catalog));
		}

		[Test]
		public void PlaceholderBeyondArgumentsIsRejected()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, "IN_CATALOG({0})");

			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),"IN_CATALOG({3})", One)), catalog);

			rejection.Reason.ShouldBe(RemoteRejectionReason.PlaceholderOutOfRange);
		}

		[Test]
		public void PlaceholderIndexTooLargeToCountIsRejected()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, "IN_CATALOG({0})");

			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),"IN_CATALOG({1000000})", One)), catalog);

			rejection.Reason.ShouldBe(RemoteRejectionReason.PlaceholderOutOfRange);
		}

		[Test]
		public void NonAsciiDigitIsNotAPlaceholder()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, "IN_CATALOG({0})");

			// ARABIC-INDIC DIGIT ZERO: char.IsDigit accepts it, String.Format does not
			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),"IN_CATALOG({٠})", One)), catalog);

			rejection.Reason.ShouldBe(RemoteRejectionReason.TextNotInCatalog);
		}

		[Test]
		public void TextApprovedForOtherKindIsRejected()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.QueryHint, InertText);

			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),InertText, One)), catalog);

			rejection.Reason.ShouldBe(RemoteRejectionReason.TextAllowedForOtherKind);
		}

		[Test]
		public void RemovalWinsOverAddition()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, InertText);
			catalog.Remove(SqlTextKind.Expression, InertText);

			var rejection = RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)),InertText, One)), catalog);

			rejection.Reason.ShouldBe(RemoteRejectionReason.TextRemovedFromCatalog);
		}

		[Test]
		public void UnknownOperatorIsRejected()
		{
			using var db = CreateConnection();

			var rejection = RejectedSingle(db, SelectOf(new SqlBinaryExpression(typeof(int), One, "NOT_AN_OPERATOR", One)));

			rejection.Kind.ShouldBe(SqlTextKind.Operator);
		}

		[Test]
		public void QueryNameOutsideShapeIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(One);

			statement.SelectQuery!.QueryName = "not a name";

			var rejection = RejectedSingle(db, statement);

			rejection.Reason.ShouldBe(RemoteRejectionReason.IdentifierNotMapped);
		}

		[Test]
		public void QueryNameInShapeIsAccepted()
		{
			using var db = CreateConnection();

			var statement = SelectOf(One);

			statement.SelectQuery!.QueryName = "query_1";

			RoundTrip(db, statement, Untrusted(db));
		}

		[Test]
		public void DbTypeOutsideShapeIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(int), DataType.Int32, "not a type"), 1));

			var rejection = RejectedSingle(db, statement);

			rejection.Reason.ShouldBe(RemoteRejectionReason.TextNotInCatalog);
			rejection.Kind.ShouldBe(SqlTextKind.DbType);
		}

		const string MappedDbType = "MARKER TYPE(1 UNIT)";

		sealed class DbTypeEntity
		{
			[Column(DbType = MappedDbType)] public string? Value { get; set; }
		}

		[Test]
		public void DbTypeOfTheRequestTablesMappingIsAccepted()
		{
			using var db = CreateConnection();

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(DbTypeEntity)));
			var value = new SqlValue(new DbDataType(typeof(string), DataType.NVarChar, MappedDbType), "MARKER");

			// control: without the mapped table in the request, the same type is neither mapped nor in the grammar
			Rejected(db, SelectOf(value))
				.Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.DbType && r.Text == MappedDbType);

			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(table, "t"));
			query.Select.Add(value);

			RoundTrip(db, new SqlSelectStatement(query), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		[Test]
		public void CataloguedDbTypeIsAccepted()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.DbType, MappedDbType);

			RoundTrip(db, SelectOf(new SqlValue(new DbDataType(typeof(string), DataType.NVarChar, MappedDbType), "MARKER")), RemoteQueryPolicy.Create(db, [], null, catalog));
		}

		[Test]
		public void DbTypeInShapeIsAccepted([Values("int", "varchar(10)", "decimal(18, 4)", "double precision", "nvarchar(max)", "varchar(MAX)", "text[]", "int [ ] [ ]")] string dbType)
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(int), DataType.Int32, dbType), 1));

			RoundTrip(db, statement, Untrusted(db));
		}

		[Test]
		public void EveryQueryElementTypeIsClassified([Values] QueryElementType type)
		{
			var notOnWire = type is QueryElementType.SqlObjectExpression
				or QueryElementType.SqlExtension
				or QueryElementType.SqlInlinedExpression
				or QueryElementType.SqlInlinedToSqlExpression
				or QueryElementType.SqlObjectNameExpression
				or QueryElementType.SqlRawStatement;

			var isClassified = RemoteQueryValidator.IsClassified(type);

			isClassified.ShouldBe(!notOnWire);
		}

		[Test]
		public void TagIsKept()
		{
			using var db = CreateConnection();

			var statement = SelectOf(One);

			var comment = new SqlComment();

			comment.Lines.Add("inert");

			typeof(SqlStatement).GetProperty(nameof(SqlStatement.Tag))!.SetValue(statement, comment);

			// BuildSqlComment removes every delimiter, so the text renders inert, as for a direct query
			var result = RoundTrip(db, statement, Untrusted(db));

			result.Statement.Tag!.Lines.ShouldBe(["inert"]);
		}

		[Test]
		public void QueryHintOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var (serialize, deserialize, schema) = GetSerializer();

			var data = (string)serialize.Invoke(null, [schema, SelectOf(One), null, new[] { "NOT_IN_CATALOG" }, db.Options])!;

			var exception = Shouldly.Should.Throw<TargetInvocationException>(() => deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, Untrusted(db)]));

			exception.InnerException.ShouldBeOfType<RemoteRequestRejectedException>();
		}

		[Test]
		public void ExtensionArgumentKeyOutsideTableIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(One);

			statement.SelectQuery!.SqlQueryExtensions =
			[
				new SqlQueryExtension
				{
					Scope       = Sql.QueryExtensionScope.QueryHint,
					BuilderType = _hintBuilder,
					Arguments   = new(StringComparer.Ordinal) { ["unknown"] = One },
				},
			];

			var rejection = RejectedSingle(db, statement);

			rejection.Reason.ShouldBe(RemoteRejectionReason.NodeNotAllowed);
		}

		[Test]
		public void HintTextOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(One);

			statement.SelectQuery!.SqlQueryExtensions =
			[
				new SqlQueryExtension
				{
					Scope       = Sql.QueryExtensionScope.QueryHint,
					BuilderType = _hintBuilder,
					Arguments   = new(StringComparer.Ordinal) { ["hint"] = new SqlValue(InertText) },
				},
			];

			var rejection = RejectedSingle(db, statement);

			rejection.Kind.ShouldBe(SqlTextKind.ExtensionArgument);
		}

		[Test]
		public void ResultColumnTypeIsRejected()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, InertText);

			var statement = SelectOf(new SqlExpression(new DbDataType(typeof(LocalEntity)), InertText, One));

			var policy    = RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog);
			var exception = RejectedUnlessTrusted(db, statement, policy)!;

			exception.Rejections[0].NodeType.ShouldBe("ResultColumn");
		}

		[Test]
		public void ValueTypeOutsideAllowlistIsRejectedBeforeConversion()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(string)), new RecordingValue("x")));

			RecordingValue.StartCounting();

			// not RejectedUnlessTrusted: its trusted run constructs the value; ValueTypeIsConvertedWhenTrusted is the control
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db)));

			RecordingValue.Constructed.ShouldBe(0);
			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		[Test]
		public void ValueTypeInMappedAssemblyIsRejectedBeforeConversion()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(string)), new RecordingValue("x")));
			var policy    = Untrusted(db, _thisAssembly);

			// the name resolves, so the rejection below comes from the value role, not from an unknown assembly
			policy
				.TryResolveName(typeof(RecordingValue).AssemblyQualifiedName!, out var resolved)
				.ShouldBeTrue();
			resolved.ShouldBe(typeof(RecordingValue));

			RecordingValue.StartCounting();

			// not RejectedUnlessTrusted: its trusted run constructs the value; ValueTypeIsConvertedWhenTrusted is the control
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, policy));

			RecordingValue.Constructed.ShouldBe(0);
			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		// a scalar value is converted while the request is read, before it is validated, so the XML converter must not process a DTD
		[Test]
		public void XmlDocumentTypeIsNotProcessed([Values] bool trusted)
		{
			using var db = CreateConnection();

			var document  = XDocument.Parse("<!DOCTYPE r [<!ENTITY e \"inert\">]><r>&e;</r>");
			var statement = SelectOf(new SqlValue(new DbDataType(typeof(XDocument), DataType.Xml), document));

			var exception = Shouldly.Should.Throw<Exception>(() => RoundTrip(db, statement, trusted ? null : Untrusted(db)));

			for (Exception? e = exception; ; e = e.InnerException)
			{
				e.ShouldNotBeNull(exception.ToString());

				if (e is XmlException)
					break;
			}
		}

		// nested namespace scopes: parsing takes time that grows faster than the text (tens of seconds at about a megabyte)
		static XDocument NestedNamespaces(int count)
		{
			var text = new StringBuilder();

			for (var i = 0; i < count; i++)
				text.Append(FormattableString.Invariant($"<p{i}:e xmlns:p{i}=\"u{i}\">"));
			for (var i = count - 1; i >= 0; i--)
				text.Append(FormattableString.Invariant($"</p{i}:e>"));

			return XDocument.Parse(text.ToString());
		}

		// on one element: nested, they would pass the depth limit for untrusted clients first
		static XDocument FlatNamespaces(int count)
		{
			var text = new StringBuilder("<e");

			for (var i = 0; i < count; i++)
				text.Append(FormattableString.Invariant($" xmlns:p{i}=\"u{i}\""));

			return XDocument.Parse(text.Append("/>").ToString());
		}

		[Test]
		public void XmlValueWithManyNamespacesIsRefusedWhenUntrusted([Values(1024, 1025)] int declarations)
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(XDocument), DataType.Xml), FlatNamespaces(declarations)));

			if (declarations <= 1024)
				RoundTrip(db, statement, Untrusted(db));
			else
				Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db)))
					.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.RequestTooComplex);
		}

		[Test]
		public void XmlValueWithManyNamespacesIsRefusedWhenTrusted([Values(1024, 1025)] int declarations)
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(XDocument), DataType.Xml), NestedNamespaces(declarations)));

			if (declarations <= 1024)
				RoundTrip(db, statement, null);
			else
			{
				var exception = Shouldly.Should.Throw<Exception>(() => RoundTrip(db, statement, null));

				for (Exception? e = exception; ; e = e.InnerException)
				{
					e.ShouldNotBeNull(exception.ToString());

					if (e is LinqToDBException && e.Message.Contains(nameof(LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations), StringComparison.Ordinal))
						break;
				}
			}
		}

		[Test, NonParallelizable]
		public void XmlNamespaceLimitCanBeLiftedWhenTrusted()
		{
			using var db = CreateConnection();

			var previous = LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations;

			LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations = 0;

			try
			{
				RoundTrip(db, SelectOf(new SqlValue(new DbDataType(typeof(XDocument), DataType.Xml), NestedNamespaces(2000))), null);
			}
			finally
			{
				LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations = previous;
			}
		}

		[Test]
		public void XmlDocumentIsAccepted()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(XDocument), DataType.Xml), XDocument.Parse("<r>inert</r>")));
			var query     = RoundTrip(db, statement, Untrusted(db));

			var value = ((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlValue>().Value;

			value.ShouldBeOfType<XDocument>().Root!.Value.ShouldBe("inert");
		}

		static string NestedElementText(int depth)
		{
			var text = new StringBuilder(depth * 7);

			for (var i = 0; i < depth; i++) text.Append("<a>");
			for (var i = 0; i < depth; i++) text.Append("</a>");

			return text.ToString();
		}

		// indented, a nested document's text grows with the square of its depth: the wire carries XML values as they parse
		[Test]
		public void XmlValuesCrossTheWireCompact([Values(typeof(XDocument), typeof(XElement))] Type type)
		{
			var text  = NestedElementText(200);
			var value = (XNode)(type == typeof(XDocument) ? XDocument.Parse(text) : XElement.Parse(text));

			var assembly    = typeof(DataOptions).Assembly;
			var converter   = assembly.GetType("LinqToDB.Internal.Remote.SerializationConverter", throwOnError: true)!;
			var schema      = GetSerializer().Schema;
			var wire        = (string)converter.GetMethod("Serialize")!.Invoke(null, [schema, value])!;

			wire.ShouldBe(text);

			XNode.DeepEquals((XNode)converter.GetMethod("Deserialize")!.Invoke(null, [schema, type, wire])!, value).ShouldBeTrue();
		}

		// the wire used to carry an XElement's text content only, which a server could not read back
		[Test]
		public void XmlElementReachesATrustedServerWhole()
		{
			using var db = CreateConnection();

			var element = XElement.Parse("<a k=\"v\">x<b>y</b></a>");
			var query   = RoundTrip(db, SelectOf(new SqlValue(new DbDataType(typeof(XElement), DataType.Xml), element)), null);
			var value   = ((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlValue>().Value;

			XNode.DeepEquals(value.ShouldBeOfType<XElement>(), element).ShouldBeTrue();
		}

		[Test]
		public void XmlValueNestedDeeperThanTheLimitIsRefusedWhenUntrusted([Values(128, 129)] int depth, [Values] bool asParameter)
		{
			using var db = CreateConnection();

			var type     = new DbDataType(typeof(XDocument), DataType.Xml);
			var document = XDocument.Parse(NestedElementText(depth));

			var statement = SelectOf(asParameter ? new SqlParameter(type, "p", document) : new SqlValue(type, document));

			if (depth <= 128)
				RoundTrip(db, statement, Untrusted(db));
			else
				Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db)))
					.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.RequestTooComplex);
		}

		[Test]
		public void XmlNestingIsNotLimitedWhenTrusted()
		{
			using var db = CreateConnection();

			RoundTrip(db, SelectOf(new SqlValue(new DbDataType(typeof(XDocument), DataType.Xml), XDocument.Parse(NestedElementText(1000)))), null);
		}

		sealed class GenericColumnRow
		{
			[Column] public int        Id     { get; set; }
			[Column] public List<int>? Values { get; set; }
		}

		static Type GenericColumnType => typeof(List<int>);

		// the typed value is an operand, so the column's own type (int) is not what the result-type check sees
		static SqlSelectStatement SelectOperandOf(Type dataType)
			=> SelectOf(new SqlBinaryExpression(typeof(int), new SqlValue(new DbDataType(dataType), 1), "+", new SqlValue(1), Precedence.Additive));

		// a closed generic type is built only for a role that admits it: a DataType may be a value type or a type an entity
		// member already has, nothing else an untrusted client names
		[Test]
		public void ConstructedDataTypeOutsideTheRulesIsRefused([Values("ListOfList", "ValueTuple")] string shape)
		{
			using var db = CreateConnection();

			var type = shape == "ListOfList" ? typeof(List<List<int>>) : typeof(ValueTuple<int, int>);

			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() =>
				RoundTrip(db, SelectOperandOf(type), Untrusted(db, _thisAssembly)));

			exception.Rejections.ShouldContain(r => r.Reason == RemoteRejectionReason.TypeNotAllowed && r.NodeType == nameof(RemoteTypeRole.DataType));
		}

		// the DataType role is closed for plain types too: a type that is neither a value nor an entity's or its members' type
		[Test]
		public void PlainDataTypeOutsideTheRulesIsRefused()
		{
			using var db = CreateConnection();

			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() =>
				RoundTrip(db, SelectOperandOf(typeof(System.IO.FileInfo)), Untrusted(db, _thisAssembly)));

			exception.Rejections.ShouldContain(r => r.Reason == RemoteRejectionReason.TypeNotAllowed && r.NodeType == nameof(RemoteTypeRole.DataType));
		}

		[Test]
		public void ConstructedDataTypeWithinTheRulesIsAccepted([Values("Nullable", "Array", "EntityMember")] string shape)
		{
			using var db = CreateConnection();

			var type = shape switch
			{
				"Nullable" => typeof(int?),
				"Array"    => typeof(int[]),
				_          => GenericColumnType,
			};

			var query = RoundTrip(db, SelectOperandOf(type), Untrusted(db, _thisAssembly));

			((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlBinaryExpression>()
				.Expr1.ShouldBeOfType<SqlValue>().ValueType.SystemType.ShouldBe(type);
		}

		// PostgreSQL registers List<ulong> as a scalar, and NpgsqlRange<T> is a driver struct: both stay values
		[Test]
		public void RegisteredGenericScalarsAreAccepted([Values("ListOfULong", "NpgsqlRange")] string shape)
		{
			using var db = new DataConnection(new DataOptions().UsePostgreSQL("Server=offline", PostgreSQLVersion.v15));

			var value = shape == "ListOfULong"
				? new SqlValue(new DbDataType(typeof(List<ulong>)), null)
				: new SqlValue(new DbDataType(typeof(NpgsqlTypes.NpgsqlRange<int>?)), null);

			RoundTrip(db, SelectOf(value), Untrusted(db));
		}

		static async Task<bool> IsRejectedFor(LinqService service, Type dataType, string position)
		{
			return await ExecuteScalarFailure(service, Serialize(SelectOperandOf(dataType))) is RemoteRequestRejectedException rejected
				&& rejected.Rejections.Any(r => r.NodeType == position);
		}

		// built row types are never unloaded and their combinations have no bound: the process admits a limited number of
		// them for untrusted clients. The set is process-wide, so the test lowers the limit below what it already holds.
		[Test, NonParallelizable]
		public async Task ConstructedRowTypesAreCapped()
		{
			var position = nameof(LinqService.MaxUntrustedConstructedTypes);

			// admitted with the cap removed, so the set holds at least this one
			(await IsRejectedFor(new SchemaService(null) { MaxUntrustedConstructedTypes = 0 }, typeof(Sql.SqlRow<string, int>), position))
				.ShouldBeFalse();

			var capped = new SchemaService(null) { MaxUntrustedConstructedTypes = 1 };

			// a row type the set holds is accepted; a new one is not
			(await IsRejectedFor(capped, typeof(Sql.SqlRow<string, int>), position)).ShouldBeFalse();
			(await IsRejectedFor(capped, typeof(Sql.SqlRow<sbyte, ushort>), position)).ShouldBeTrue();

			// finite shapes are never capped
			(await IsRejectedFor(capped, typeof(int?),  position)).ShouldBeFalse();
			(await IsRejectedFor(capped, typeof(int[]), position)).ShouldBeFalse();
		}

		sealed class GenericEntity<T>
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public T?  Value { get; set; }
		}

		static SqlSelectStatement SelectFromTableOf(MappingSchema schema, Type entityType, string member = "Id")
		{
			var table = new SqlTable(schema.GetEntityDescriptor(entityType));
			var query = new SelectQuery();

			query.From.Table(table, "t");
			query.Select.Add(table.FindFieldByMemberName(member)!);

			return new SqlSelectStatement(query);
		}

		// a table over a generic entity keeps its mapping: the definition is in a mapping assembly and every argument is
		// admitted, or the server schema defines the closed type itself (here over a definition the server resolves by name
		// but no mapping assembly declares)
		[Test]
		public void ConstructedEntityTypeKeepsItsMapping([Values("ValueArgument", "EnumArgument", "NestedEntity", "SchemaDefined")] string shape)
		{
			var schemaDefined = shape == "SchemaDefined";
			var schema        = new MappingSchema();

			if (schemaDefined)
				new FluentMappingBuilder(schema).Entity<Tuple<int, string>>().HasTableName("SchemaGeneric").Property(static t => t.Item1).HasColumnName("Id").IsPrimaryKey().Build();

			using var db = CreateConnection(schema);

			var type = shape switch
			{
				"ValueArgument" => typeof(GenericEntity<int>),
				"EnumArgument"  => typeof(GenericEntity<LocalEnum>),
				"NestedEntity"  => typeof(GenericEntity<GenericEntity<int>>),
				_               => typeof(Tuple<int, string>),
			};

			var query = RoundTrip(db, SelectFromTableOf(db.MappingSchema, type, schemaDefined ? "Item1" : "Id"), schemaDefined ? Untrusted(db) : Untrusted(db, _thisAssembly));

			((SqlSelectStatement)query.Statement).SelectQuery.From.Tables[0].Source.ShouldBeOfType<SqlTable>().ObjectType.ShouldBe(type);
		}

		// the definition outside every mapping assembly and not defined by the schema: not built, so the table is unmapped and
		// its name is client text
		[Test]
		public void ConstructedEntityTypeOutsideTheMappingIsRefused()
		{
			using var db = CreateConnection();

			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() =>
				RoundTrip(db, SelectFromTableOf(db.MappingSchema, typeof(GenericEntity<int>)), Untrusted(db)));

			exception.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.TableName);
		}

		// generic entity types are counted with the row types: their arguments nest without bound
		[Test, NonParallelizable]
		public async Task ConstructedEntityTypesAreCapped()
		{
			var position = nameof(LinqService.MaxUntrustedConstructedTypes);

			async Task<bool> IsRejected(LinqService service, Type entityType)
			{
				using var db = CreateConnection();

				return await ExecuteScalarFailure(service, Serialize(SelectFromTableOf(db.MappingSchema, entityType))) is RemoteRequestRejectedException rejected
					&& rejected.Rejections.Any(r => r.NodeType == position);
			}

			var uncapped = new SchemaService(null) { MaxUntrustedConstructedTypes = 0 };
			uncapped.MappingAssemblies.Add(_thisAssembly);

			(await IsRejected(uncapped, typeof(GenericEntity<int>))).ShouldBeFalse();

			var capped = new SchemaService(null) { MaxUntrustedConstructedTypes = 1 };
			capped.MappingAssemblies.Add(_thisAssembly);

			// a type the set holds is accepted; a new one is not
			(await IsRejected(capped, typeof(GenericEntity<int>))).ShouldBeFalse();
			(await IsRejected(capped, typeof(GenericEntity<GenericEntity<short>>))).ShouldBeTrue();
		}

		// a per-type static cache of the deserializer grows with every element type a request names, and its generic helper
		// types are never unloaded; only the client-side converter cache stays
		[Test]
		public void DeserializerKeepsNoPerTypeStaticCaches()
		{
			static IEnumerable<Type> WithNested(Type type) => new[] { type }.Concat(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(WithNested));

			var serializer = typeof(LinqService).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer", true)!;

			var caches = WithNested(serializer)
				.SelectMany(static t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				.Where(static f => f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(Dictionary<,>) && f.FieldType.GetGenericArguments()[0] == typeof(Type))
				.Select(static f => f.Name);

			caches.ShouldBe(["_arrayConverters"]);
		}

		[Test]
		public void ArrayValuesRoundTrip([Values("Int", "String", "NullableGuid", "XDocument")] string shape, [Values] bool trusted)
		{
			using var db = CreateConnection();

			var guid = Guid.NewGuid();

			(Type type, Array value) = shape switch
			{
				"Int"          => (typeof(int[]),       (Array)new[] { 1, 2 }),
				"String"       => (typeof(string[]),    new[] { "a", null }),
				"NullableGuid" => (typeof(Guid?[]),     new Guid?[] { guid, null }),
				_              => (typeof(XDocument[]), new[] { XDocument.Parse("<r>inert</r>") }),
			};

			var query = RoundTrip(db, SelectOf(new SqlValue(new DbDataType(type), value)), trusted ? null : Untrusted(db));

			var read = ((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlValue>().Value.ShouldBeAssignableTo<Array>()!;

			read.GetType().ShouldBe(type);
			read.Cast<object?>().Select(static v => v?.ToString()).ShouldBe(value.Cast<object?>().Select(static v => v?.ToString()));
		}

		enum ElementEnum { A, B }

		static LinqServiceQuery DeserializeWire(DataConnection db, string wire, RemoteQueryPolicy? policy = null)
		{
			var (_, deserialize, schema) = GetSerializer();

			try
			{
				return (LinqServiceQuery)deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, wire, policy])!;
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
				throw;
			}
		}

		// the index of each type record on the wire: "index -2 length:name"
		static int WireTypeIndex(string wire, string name)
			=> int.Parse(Regex.Match(wire, @"(?m)^(\d+) -2 \d+:" + Regex.Escape(name) + @"\r?$").Groups[1].Value, CultureInfo.InvariantCulture);

		// an XElement value is refused by its type before its text is parsed: a client that writes its own request can send
		// a DTD whose entities expand exponentially, which the stock client never does
		[Test]
		public void XmlElementWithEntitiesIsRefusedBeforeParsing()
		{
			using var db = CreateConnection();

			var wire = Serialize(SelectOf(new SqlValue(new DbDataType(typeof(XElement), DataType.Xml), new XElement("r", "inert"))));

			// ten levels of ten references each: 10^10 characters once expanded
			var dtd     = new StringBuilder("<!DOCTYPE r [<!ENTITY e0 \"x\">");
			for (var i = 1; i <= 10; i++)
				dtd.Append(FormattableString.Invariant($"<!ENTITY e{i} \"{string.Concat(Enumerable.Repeat(FormattableString.Invariant($"&e{i - 1};"), 10))}\">"));
			var payload = dtd.Append("]><r>&e10;</r>").ToString();

			// the stock client writes an XElement's markup; a hostile one writes a document with a DTD there
			var element = "<r>inert</r>";
			var hostile = wire.Replace(
				FormattableString.Invariant($"{element.Length}:{element}"),
				FormattableString.Invariant($"{payload.Length}:{payload}"));

			hostile.ShouldNotBe(wire);

#if NET
			var allocated = GC.GetAllocatedBytesForCurrentThread();
#endif

			var exception = Shouldly.Should.Throw<Exception>(() => DeserializeWire(db, hostile, Untrusted(db)));

#if NET
			(GC.GetAllocatedBytesForCurrentThread() - allocated).ShouldBeLessThan(16L * 1024 * 1024);
#endif

			for (var e = (Exception?)exception; e != null; e = e.InnerException)
				e.ShouldNotBeOfType<XmlException>();

			exception.ShouldBeOfType<RemoteRequestRejectedException>()
				.Rejections.ShouldContain(r => r.Reason == RemoteRejectionReason.TypeNotAllowed);
		}

		// a trusted server reads an XElement value: its text is parsed with a DTD prohibited, so nothing is expanded
		[Test]
		public void XmlElementWithEntitiesIsNotExpandedWhenTrusted([Values] bool expanding)
		{
			using var db = CreateConnection();

			var wire = Serialize(SelectOf(new SqlValue(new DbDataType(typeof(XElement), DataType.Xml), new XElement("r", "inert"))));

			string payload;

			if (expanding)
			{
				// ten levels of ten references each: 10^10 characters once expanded
				var dtd = new StringBuilder("<!DOCTYPE r [<!ENTITY e0 \"x\">");
				for (var i = 1; i <= 10; i++)
					dtd.Append(FormattableString.Invariant($"<!ENTITY e{i} \"{string.Concat(Enumerable.Repeat(FormattableString.Invariant($"&e{i - 1};"), 10))}\">"));
				payload = dtd.Append("]><r>&e10;</r>").ToString();
			}
			else
				payload = "<!DOCTYPE r [<!ENTITY e \"inert\">]><r>&e;</r>";

			var element = "<r>inert</r>";
			var hostile = wire.Replace(
				FormattableString.Invariant($"{element.Length}:{element}"),
				FormattableString.Invariant($"{payload.Length}:{payload}"));

			hostile.ShouldNotBe(wire);

#if NET
			var allocated = GC.GetAllocatedBytesForCurrentThread();
#endif

			var exception = Shouldly.Should.Throw<Exception>(() => DeserializeWire(db, hostile));

#if NET
			(GC.GetAllocatedBytesForCurrentThread() - allocated).ShouldBeLessThan(16L * 1024 * 1024);
#endif

			for (Exception? e = exception; ; e = e.InnerException)
			{
				e.ShouldNotBeNull(exception.ToString());

				if (e is XmlException)
					break;
			}
		}

		// written on the wire: an array whose element record names another type than the array's element type. Recorded on
		// the source that converted each element with (T) unboxing (U-28): the element check keeps that behaviour, except that
		// a null into a non-nullable value type, a NullReferenceException there, is a SerializationException as other
		// malformed requests are.
		[TestCase("BoxedIntIntoLongArray", typeof(InvalidCastException))]
		[TestCase("NullIntoIntArray",      typeof(SerializationException))]
		[TestCase("EnumIntoIntArray",      null)]
		[TestCase("IntIntoEnumArray",      null)]
		public void MalformedArrayElementsBehaveAsUnboxing(string shape, Type? exceptionType)
		{
			using var db = CreateConnection();

			var enumName = typeof(ElementEnum).FullName!;

			var original = Serialize(shape switch
			{
				"BoxedIntIntoLongArray" => SelectOf(new SqlValue(1),             new SqlValue(new DbDataType(typeof(long[])),        new long[] { 7 })),
				"NullIntoIntArray"      => SelectOf(new SqlValue(1),             new SqlValue(new DbDataType(typeof(int?[])),        new int?[] { null })),
				"EnumIntoIntArray"      => SelectOf(new SqlValue(ElementEnum.B), new SqlValue(new DbDataType(typeof(int[])),         new[] { 1 })),
				_                       => SelectOf(new SqlValue(1),             new SqlValue(new DbDataType(typeof(ElementEnum[])), new[] { ElementEnum.B })),
			});

			var wire = original;

			switch (shape)
			{
				case "BoxedIntIntoLongArray":
					wire = wire.Replace(
						FormattableString.Invariant($" 1 {WireTypeIndex(wire, "System.Int64")} 1:7"),
						FormattableString.Invariant($" 1 {WireTypeIndex(wire, "System.Int32")} 1:7"));
					break;

				case "NullIntoIntArray":
				{
					var nullable = int.Parse(Regex.Match(wire, @"(?m)^(\d+) -2 \d+:System\.Nullable`1\[\[System\.Int32,").Groups[1].Value, CultureInfo.InvariantCulture);

					wire = Regex.Replace(wire, FormattableString.Invariant($@"(?m)^(\d+) -3 {nullable}\r?$"), m => FormattableString.Invariant($"{m.Groups[1].Value} -3 {WireTypeIndex(wire, "System.Int32")}"));
					break;
				}

				case "EnumIntoIntArray":
					wire = wire.Replace(
						FormattableString.Invariant($" 1 {WireTypeIndex(wire, "System.Int32")} 1:1"),
						FormattableString.Invariant($" 1 {WireTypeIndex(wire, enumName)} 1:1"));
					break;

				default:
					wire = wire.Replace(
						FormattableString.Invariant($" 1 {WireTypeIndex(wire, enumName)} 1:1"),
						FormattableString.Invariant($" 1 {WireTypeIndex(wire, "System.Int32")} 1:1"));
					break;
			}

			// the rewrite found its element record
			wire.ShouldNotBe(original);

			if (exceptionType != null)
			{
				Assert.That(() => DeserializeWire(db, wire), Throws.TypeOf(exceptionType));
				return;
			}

			var array = ((SqlSelectStatement)DeserializeWire(db, wire).Statement).SelectQuery.Select.Columns[1].Expression
				.ShouldBeOfType<SqlValue>().Value.ShouldBeAssignableTo<Array>()!;

			Convert.ToInt32(array.GetValue(0), CultureInfo.InvariantCulture).ShouldBe(1);
		}

		[TestCase("System.Collections.Generic.List`1[[System.Int32, System.Private.CoreLib]]",                                          true)]
		[TestCase("System.Collections.Generic.List`1[[System.Int32]]",                                                                   true)]
		[TestCase("System.Collections.Generic.List`1[System.Int32]",                                                                     true)]
		[TestCase("System.Collections.Generic.Dictionary`2[[System.Int32],[System.Collections.Generic.List`1[[System.String]]]]",        true)]
		[TestCase("System.Collections.Generic.List`1[[System.Int32[]]][]",                                                               true)]
		[TestCase("System.Int32[,]",                                                                                                     true)]
		[TestCase("System.Collections.Generic.List`1[[System.Int32]], System.Private.CoreLib",                                           true)]
		[TestCase("System.Int32[*]",                                                                                                     false)]
		[TestCase("System.Int32*",                                                                                                       false)]
		[TestCase("System.Collections.Generic.List`1[[System.Int32]",                                                                    false)]
		[TestCase("System.Collections.Generic.List`1[[System.Int32],[System.String]]",                                                   false)]
		public void ConstructedTypeNamesAreSplit(string name, bool resolves)
		{
			using var db = CreateConnection();

			Untrusted(db).TryResolveName(name, out _).ShouldBe(resolves);
		}

		[Test]
		public void XmlElementIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(XElement), DataType.Xml), new XElement("r", "inert")));

			// an untrusted client is refused the type; a trusted server reads it (XmlElementReachesATrustedServerWhole)
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db)));

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		// an XmlDocument is parsed as it is read, quadratically in its size: an untrusted client may not send one. XDocument,
		// parsed linearly, stays accepted (XmlDocumentIsAccepted).
		[Test]
		public void XmlDocumentValueIsRefusedWhenUntrusted([Values] bool asArray)
		{
			using var db = CreateConnection();

			var document = new XmlDocument();
			document.LoadXml("<r>inert</r>");

			var statement = SelectOf(asArray
				? new SqlValue(new DbDataType(typeof(XmlDocument[])), new[] { document })
				: new SqlValue(new DbDataType(typeof(XmlDocument), DataType.Xml), document));

			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db)));

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		// recorded: the stock client sends no text for an XmlDocument value, so the server reads null; only a client that
		// writes its own requests sends a document to parse
		[Test]
		public void XmlDocumentValueReachesATrustedServerAsNull()
		{
			using var db = CreateConnection();

			var document = new XmlDocument();
			document.LoadXml("<r>inert</r>");

			var query = RoundTrip(db, SelectOf(new SqlValue(new DbDataType(typeof(XmlDocument), DataType.Xml), document)), null);

			((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlValue>()
				.Value.ShouldBeNull();
		}

		static SqlValue BigIntegerValue(string shape, BigInteger value) => shape switch
		{
			"BigInteger"    => new SqlValue(new DbDataType(typeof(BigInteger)),    value),
			"Nullable"      => new SqlValue(new DbDataType(typeof(BigInteger?)),   (BigInteger?)value),
			"Array"         => new SqlValue(new DbDataType(typeof(BigInteger[])),  new[] { value }),
			"NullableArray" => new SqlValue(new DbDataType(typeof(BigInteger?[])), new BigInteger?[] { value }),
			_               => new SqlValue(new DbDataType(typeof(object[])),      new object[] { value }),
		};

		// BigInteger parsing is quadratic in the digits on .NET Framework; 4096 digits cover every provider's widest integer
		[Test]
		public void LongBigIntegerValueIsRefusedWhenUntrusted([Values("BigInteger", "Nullable", "Array", "NullableArray", "ObjectArray")] string shape)
		{
			using var db = CreateConnection();

			var value     = BigInteger.Parse(new string('9', 5000), CultureInfo.InvariantCulture);
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, SelectOf(BigIntegerValue(shape, value)), Untrusted(db)));

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.RequestTooComplex);
		}

		[Test]
		public void WideBigIntegerValueIsAccepted([Values("BigInteger", "Nullable", "Array", "NullableArray", "ObjectArray")] string shape, [Values] bool trusted)
		{
			using var db = CreateConnection();

			// ClickHouse Int256: 78 digits
			var value = BigInteger.Parse(new string('9', 78), CultureInfo.InvariantCulture);

			RoundTrip(db, SelectOf(BigIntegerValue(shape, value)), trusted ? null : Untrusted(db));
		}

		// a trusted client is held to Configuration.LinqService.MaxBigIntegerDigits: its text is parsed on the server too
		[Test]
		public void BigIntegerValueBeyondTheDigitLimitIsRefusedWhenTrusted([Values("BigInteger", "Nullable", "Array", "NullableArray", "ObjectArray")] string shape, [Values(4096, 4097)] int digits)
		{
			using var db = CreateConnection();

			var value = BigInteger.Parse("-" + new string('9', digits), CultureInfo.InvariantCulture);

			// the default limit: 4096 digits, the sign not counted
			if (digits == 4096)
				RoundTrip(db, SelectOf(BigIntegerValue(shape, value)), null);
			else
			{
				var exception = Shouldly.Should.Throw<Exception>(() => RoundTrip(db, SelectOf(BigIntegerValue(shape, value)), null));

				for (Exception? e = exception; ; e = e.InnerException)
				{
					e.ShouldNotBeNull(exception.ToString());

					if (e is LinqToDBException && e.Message.Contains(nameof(LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits), StringComparison.Ordinal))
						break;
				}
			}
		}

		[Test, NonParallelizable]
		public void BigIntegerDigitLimitCanBeLifted()
		{
			using var db = CreateConnection();

			var previous = LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits;

			LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits = 0;

			try
			{
				RoundTrip(db, SelectOf(BigIntegerValue("BigInteger", BigInteger.Parse(new string('9', 20_000), CultureInfo.InvariantCulture))), null);
			}
			finally
			{
				LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits = previous;
			}
		}

		[Test]
		public void DerivedTypeOfInheritanceHierarchyIsAccepted([Values] bool derived)
		{
			using var db = CreateConnection();

			var statement = derived
				? db
					.GetTable<RootRow>()
					.OfType<DerivedRow>()
					.GetStatement()
				: db
					.GetTable<RootRow>()
					.GetStatement();

			RoundTrip(db, statement, Untrusted(db, _thisAssembly));
		}

		// an association to a hierarchy builds the derived type's table under the root's name
		[Test]
		public void DerivedTypeTableNamedAfterTheRootIsAccepted()
		{
			using var db = CreateConnection();

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(DerivedRow))) { TableName = new SqlObjectName(nameof(RootRow)) };

			RoundTrip(db, SelectFrom(table), Untrusted(db, _thisAssembly));
		}

		// Sql.DateDiff on MySQL: DateDiffBuilder renders TIMESTAMPDIFF as a function
		[Test]
		public void LibraryDateDiffIsAccepted()
		{
			using var db = new DataConnection(new DataOptions()
				.UseMySql("Server=offline", MySqlVersion.MySql80, MySqlProvider.MySqlConnector));

			var statement = db
				.GetTable<DateRow>()
				.Select(r => Sql.DateDiff(Sql.DateParts.Day, r.Start, r.End))
				.GetStatement();

			RoundTrip(db, statement, Untrusted(db, _thisAssembly));
		}

		// a tag is a short label; an untrusted client's is bounded, so its sanitizing and the host's command log stay small
		[Test]
		public void LongTagIsRejected()
		{
			using var db = CreateConnection();

			// control
			RoundTrip(db, db.GetTable<DateRow>().TagQuery("request 17").GetStatement(), Untrusted(db, _thisAssembly));

			var statement = db
				.GetTable<DateRow>()
				.TagQuery(new string('x', 5000))
				.GetStatement();

			RejectedUnlessTrusted(db, statement, Untrusted(db, _thisAssembly))
				.Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text == "SqlComment");
		}

		// OracleHints.ParallelDefaultHint / ParallelAutoHint / ParallelManualHint send a fixed hint text
		[Test]
		public void LibraryOracleParallelHintIsAccepted([Values("DEFAULT", "AUTO", "MANUAL")] string degree)
		{
			using var db = new DataConnection(new DataOptions()
				.UseOracle("Data Source=offline", OracleVersion.v12, OracleProvider.Managed));

			var query  = db
				.GetTable<DateRow>()
				.AsQueryable()
				.AsOracle();
			var hinted = degree switch
			{
				"DEFAULT" => query.ParallelDefaultHint(),
				"AUTO"    => query.ParallelAutoHint(),
				_         => query.ParallelManualHint(),
			};

			RoundTrip(db, hinted.GetStatement(), Untrusted(db, _thisAssembly));
		}

		[Test]
		public void DerivedTypeTableWithOtherNameIsRejected()
		{
			using var db = CreateConnection();

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(DerivedRow))) { TableName = new SqlObjectName("NOT_A_MAPPED_NAME") };

			Rejected(db, SelectFrom(table))
				.Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.TableName && r.Text == "NOT_A_MAPPED_NAME");
		}

		[Test]
		public void FSharpOptionOfAllowedTypeResolves()
		{
			using var db = CreateConnection();

			var policy = Untrusted(db);

			policy
				.TryResolveName(typeof(Microsoft.FSharp.Core.FSharpOption<int>).AssemblyQualifiedName!, out var option)
				.ShouldBeTrue();
			option.ShouldBe(typeof(Microsoft.FSharp.Core.FSharpOption<int>));

			policy
				.TryResolveName(typeof(Microsoft.FSharp.Core.FSharpValueOption<string>).AssemblyQualifiedName!, out _)
				.ShouldBeTrue();

			// the serializer writes a generic type's full name, which qualifies only its arguments
			policy
				.TryResolveName(typeof(Microsoft.FSharp.Core.FSharpOption<int>).FullName!, out _)
				.ShouldBeTrue();
		}

		[Test]
		public void FSharpOptionOfUnmappedTypeIsNotResolved()
		{
			using var db = CreateConnection();

			Untrusted(db)
				.TryResolveName(typeof(Microsoft.FSharp.Core.FSharpOption<LocalEntity>).AssemblyQualifiedName!, out _)
				.ShouldBeFalse();
		}

		[Test]
		public void OtherFSharpCoreTypeIsNotResolved()
		{
			using var db = CreateConnection();

			Untrusted(db)
				.TryResolveName(typeof(Microsoft.FSharp.Collections.FSharpList<int>).AssemblyQualifiedName!, out _)
				.ShouldBeFalse();
		}

		[Test]
		public void ValueTypeIsConvertedWhenTrusted()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(string)), new RecordingValue("x")));

			RecordingValue.StartCounting();

			RoundTrip(db, statement, null);

			RecordingValue.Constructed.ShouldBe(1);
		}

		[Test]
		public void ScalarValuesAreAccepted()
		{
			using var db = CreateConnection();

			var statement = SelectOf(
				new SqlValue(1),
				new SqlValue("text"),
				new SqlValue(typeof(int?), null),
				new SqlValue(new byte[] { 1 }));

			RoundTrip(db, statement, Untrusted(db));
		}

		// a driver struct is a value type only when its type arguments are values too
		[Test]
		public void DriverGenericValueTypeChecksItsTypeArguments()
		{
			using var db = new DataConnection(new DataOptions()
				.UsePostgreSQL("Server=offline", LinqToDB.DataProvider.PostgreSQL.PostgreSQLVersion.v15));

			RoundTrip(db, SelectOf(new SqlValue(typeof(NpgsqlTypes.NpgsqlRange<int>?), null)), Untrusted(db, _thisAssembly));

			var exception = RejectedUnlessTrusted(db, SelectOf(new SqlValue(typeof(NpgsqlTypes.NpgsqlRange<LocalEntity>?), null)), Untrusted(db, _thisAssembly));

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		[Test]
		public void EnumValueFromMappingAssemblyIsAccepted()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(LocalEnum.One));

			RoundTrip(db, statement, Untrusted(db, _thisAssembly));
		}

		[Test]
		public void BuilderOutsideKnownSetIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(1));

			statement.SelectQuery!.SqlQueryExtensions = [new SqlQueryExtension { Scope = Sql.QueryExtensionScope.QueryHint, BuilderType = typeof(LocalBuilder), Arguments = new(StringComparer.Ordinal) }];

			var exception = RejectedUnlessTrusted(db, statement, Untrusted(db))!;

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.BuilderNotAllowed);
		}

		[Test]
		public void TypeAllowedAsObjectIsRejectedAsValue()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(int)), new LocalEntity()));

			// not RejectedUnlessTrusted: a trusted server cannot convert an entity value from its text either
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db, _thisAssembly)));

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		// sequence names are not validated, so an untrusted client's are not kept
		[Test]
		public void SequenceAttributesAreDroppedWhenUntrusted([Values] bool trusted)
		{
			using var db = CreateConnection();

			var query = new SelectQuery();
			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(SequenceRow)));

			table.SequenceAttributes.ShouldNotBeEmpty();

			query.From.Tables.Add(new SqlTableSource(table, "t"));
			query.Select.Add(new SqlValue(1));

			var result = RoundTrip(db, new SqlSelectStatement(query), trusted ? null : Untrusted(db, _thisAssembly));
			var source = (SqlTable)result.Statement.SelectQuery!.From.Tables[0].Source;

			if (trusted)
				source.SequenceAttributes.ShouldNotBeEmpty();
			else
				source.SequenceAttributes.ShouldBeNull();
		}

		[Test]
		public void CoreClassUsedAsObjectIsNulled()
		{
			using var db = CreateConnection();

			var query = new SelectQuery();
			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(Version)));

			query.From.Tables.Add(new SqlTableSource(table, "t"));
			query.Select.Add(new SqlValue(1));

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableName, "Version");

			var result = RoundTrip(db, new SqlSelectStatement(query), RemoteQueryPolicy.Create(db, [], null, catalog));
			var source = (SqlTable)result.Statement.SelectQuery!.From.Tables[0].Source;

			source.ObjectType.ShouldBeNull();
		}

		static SqlSelectStatement SelectFrom(SqlTable table)
		{
			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(table, "t"));
			query.Select.Add(new SqlValue(1));

			return new SqlSelectStatement(query);
		}

		static DataConnection IdentityConnection(string provider) => provider switch
		{
			"Firebird" => new DataConnection(new DataOptions()
				.UseConnectionString(LinqToDB.DataProvider.Firebird.FirebirdTools.GetDataProvider(LinqToDB.DataProvider.Firebird.FirebirdVersion.v5), "Database=offline")),
			"DuckDB"   => new DataConnection(new DataOptions()
				.UseConnectionString(LinqToDB.DataProvider.DuckDB.DuckDBTools.GetDataProvider(), "Data Source=:memory:")),
			_          => OfflineConnection(provider),
		};

		// the insert a client sends for a sequence identity (QueryRunner.Insert): the identity column is set to the expression
		// its own SQL builder writes, sent as a fragment
		static SqlInsertStatement InsertWithIdentity(DataConnection db, Func<string, string>? editText = null)
		{
			var table    = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(IdentitySequenceRow)));
			var identity = ((IDataContext)db).CreateSqlBuilder().GetIdentityExpression(table).ShouldBeOfType<SqlFragment>();
#pragma warning disable LINQ2DB0007 // the test edits the text a client builder wrote
			var fragment = editText == null ? identity : new SqlFragment(editText(identity.Expr));
#pragma warning restore LINQ2DB0007
			var insert   = new SqlInsertStatement { Insert = { Into = table } };

			insert.Insert.Items.Add(new SqlSetExpression(table.Fields.First(static f => f.PhysicalName == nameof(IdentitySequenceRow.Id)), fragment));

			return insert;
		}

		[TestCase("Firebird")]
		[TestCase("Oracle")]
		[TestCase("PostgreSQL")]
#if !NETFRAMEWORK
		[TestCase("DuckDB")]
#endif
		public void IdentityExpressionOfMappedSequenceIsAccepted(string provider)
		{
			using var db = IdentityConnection(provider);

			RoundTrip(db, InsertWithIdentity(db), Untrusted(db, _thisAssembly));
		}

		[TestCase("Firebird")]
		[TestCase("Oracle")]
		[TestCase("PostgreSQL")]
#if !NETFRAMEWORK
		[TestCase("DuckDB")]
#endif
		public void IdentityExpressionOfOtherSequenceIsRejected(string provider)
		{
			using var db = IdentityConnection(provider);

			var statement = InsertWithIdentity(db, static text => text.Replace("SEQ_IDENTITY_ROW", "OTHER_SEQUENCE", StringComparison.Ordinal));

			RejectedUnlessTrusted(db, statement, Untrusted(db, _thisAssembly))
				.Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.Fragment && r.Text.Contains("OTHER_SEQUENCE", StringComparison.Ordinal));
		}

		const string TableExpression = "{0} {1}";

		static SqlTable MappedTable(DataConnection db) => new(db.MappingSchema.GetEntityDescriptor(typeof(LocalEntity)));

		[Test]
		public void MappedTableWithCatalogedExpressionIsAccepted()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableExpression, TableExpression);

			var table = MappedTable(db);

			table.SqlTableType = SqlTableType.Expression;
			table.Expression   = TableExpression;

			RoundTrip(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog));
		}

		[Test]
		public void TableNameIsCheckedWhenTableExpressionIsSet()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableExpression, TableExpression);

			var table = MappedTable(db);

			// the expression renders the table name into {0}, so an unmapped name must not ride along with a catalogued expression
			table.SqlTableType = SqlTableType.Expression;
			table.Expression   = TableExpression;
			table.TableName    = new SqlObjectName("NOT_A_MAPPED_NAME");

			var exception = RejectedUnlessTrusted(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog))!;

			exception.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.TableName && r.Text == "NOT_A_MAPPED_NAME");
		}

		[Test]
		public void TableNameIsNotCheckedWhenTableExpressionDoesNotRenderIt()
		{
			using var db = CreateConnection();

			const string expression = "NOT_THE_NAME({2}) {1}";

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableExpression, expression);

			var table = MappedTable(db);

			// like SqlFn.OpenJson: the expression has no {0}, so the table name never reaches the SQL
			table.SqlTableType   = SqlTableType.Expression;
			table.Expression     = expression;
			table.TableName      = new SqlObjectName("NOT_A_MAPPED_NAME");
			table.TableArguments = [One];

			RoundTrip(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog));
		}

		[Test]
		public void TableNameIsCheckedWhenTableExpressionRendersItWithSpaces([Values("{0 } {1}", "{ 0} {1}", "{0,5} {1}")] string expression)
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableExpression, expression);

			var table = MappedTable(db);

			table.SqlTableType = SqlTableType.Expression;
			table.Expression   = expression;
			table.TableName    = new SqlObjectName("NOT_A_MAPPED_NAME");

			var exception = RejectedUnlessTrusted(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog))!;

			exception.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.TableName && r.Text == "NOT_A_MAPPED_NAME");
		}

		[Test]
		public void EveryPartOfAnOverriddenTableNameIsChecked([Values("Schema", "Database", "Server")] string part)
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableName, "Allowed_Name");

			var table = MappedTable(db);

			table.TableName = part switch
			{
				"Schema"   => new SqlObjectName("Allowed_Name", Schema  : "NOT_ALLOWED"),
				"Database" => new SqlObjectName("Allowed_Name", Database: "NOT_ALLOWED"),
				_          => new SqlObjectName("Allowed_Name", Server  : "NOT_ALLOWED"),
			};

			var exception = RejectedUnlessTrusted(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog))!;

			exception.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.TableName && r.Text == "NOT_ALLOWED");
		}

		[Test]
		public void AllowedTableNameOverrideIsAccepted()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableName, "Allowed_Name");
			catalog.Add(SqlTextKind.TableName, "Allowed_Schema");

			var table = MappedTable(db);

			table.TableName = new SqlObjectName("Allowed_Name", Schema: "Allowed_Schema");

			RoundTrip(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog));
		}

		static RemoteRequestRejectedException Rejected(DataConnection db, SqlStatement statement)
		{
			return RejectedUnlessTrusted(db, statement, RemoteQueryPolicy.Create(db, [_thisAssembly], null))!;
		}

		[Test]
		public void RawSqlTableTextOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var raw   = new SqlRawSqlTable(db.MappingSchema.GetEntityDescriptor(typeof(LocalEntity)), InertText, false, [One]);
			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(raw, "r"));
			query.Select.Add(One);

			Rejected(db, new SqlSelectStatement(query))
				.Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.RawSqlTable && r.Text == InertText);
		}

		static SqlSelectStatement CteStatement(string shape)
		{
			CteClause Clause(string name, bool isRecursive = false)
			{
				var body = new SelectQuery();
				body.Select.Add(One);
				return new CteClause(body, typeof(LocalEntity), isRecursive, name);
			}

			static SelectQuery From(CteClause cte)
			{
				var query = new SelectQuery();
				query.From.Tables.Add(new SqlTableSource(new SqlCteTable(cte, typeof(LocalEntity)), "c"));
				query.Select.Add(One);
				return query;
			}

			var first  = Clause("CTE_FIRST", isRecursive: shape is "RecursiveBranch" or "RecursiveAnchor" or "RecursiveExceptBranch" or "RecursiveFirstOfTwo" or "RecursiveLastOfTwo");
			var second = Clause("CTE_SECOND");
			var with   = new SqlWithClause();

			switch (shape)
			{
				case "Declared"        : with.Clauses.Add(first);                                                    break;
				case "Undeclared"      :                                                                             break;
				case "Backward"        : with.Clauses.Add(second); with.Clauses.Add(first); first.Body = From(second); break;
				case "Forward"         : with.Clauses.Add(first);  with.Clauses.Add(second); first.Body = From(second); break;
				case "SelfNonRecursive": with.Clauses.Add(first);  first.Body = From(first);                         break;
				case "RecursiveAnchor" : with.Clauses.Add(first);  first.Body = From(first);                         break;
				case "RecursiveBranch" : with.Clauses.Add(first);  first.Body!.SetOperators.Add(new SqlSetOperator(From(first), SetOperation.UnionAll)); break;
				case "RecursiveExceptBranch":
					with.Clauses.Add(first);
					first.Body!.SetOperators.Add(new SqlSetOperator(From(first), SetOperation.Except));
					break;
				case "RecursiveFirstOfTwo":
					with.Clauses.Add(first);
					first.Body!.SetOperators.Add(new SqlSetOperator(From(first), SetOperation.UnionAll));
					first.Body!.SetOperators.Add(new SqlSetOperator(Clause("CTE_PLAIN").Body!, SetOperation.UnionAll));
					break;
				case "RecursiveLastOfTwo":
					with.Clauses.Add(first);
					first.Body!.SetOperators.Add(new SqlSetOperator(Clause("CTE_PLAIN").Body!, SetOperation.UnionAll));
					first.Body!.SetOperators.Add(new SqlSetOperator(From(first), SetOperation.UnionAll));
					break;
			}

			return new SqlSelectStatement(From(first)) { With = shape == "Undeclared" ? null : with };
		}

		// a CTE reference renders as the bare CTE name, so one outside the scope of its WITH clause would read a real table
		[Test]
		public void CteReferenceOutsideItsScopeIsRejected(
			[Values("Undeclared", "Forward", "SelfNonRecursive", "RecursiveAnchor", "RecursiveExceptBranch")] string shape,
			[Values] bool trusted)
		{
			using var db = CreateConnection();

			// the client serializer only writes a CTE its WITH clause declares, so an undeclared reference is the declared
			// statement with the clause list of its WITH line emptied, as a hand-edited request would send it
			var data = Serialize(CteStatement(shape == "Undeclared" ? "Declared" : shape));

			if (shape == "Undeclared")
				data = Regex.Replace(data, $@"(?m)^(\d+) {(int)QueryElementType.WithClause} 1 \d+(\r?)$", $"$1 {(int)QueryElementType.WithClause} 0$2");

			var (_, deserialize, schema) = GetSerializer();

			void Deserialize(RemoteQueryPolicy? policy)
			{
				try
				{
					deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, policy]);
				}
				catch (TargetInvocationException ex)
				{
					ExceptionDispatchInfo
						.Capture(ex.InnerException!)
						.Throw();
				}
			}

			if (trusted)
				Assert.That(() => Deserialize(null), Throws.TypeOf<LinqToDBException>().With.Message.Contains("CTE"));
			else
				Assert.That(() => Deserialize(Untrusted(db, _thisAssembly)), Throws.TypeOf<RemoteRequestRejectedException>());
		}

		[Test]
		public void CteReferenceInScopeIsAccepted([Values("Declared", "Backward", "RecursiveBranch")] string shape, [Values] bool trusted)
		{
			using var db = CreateConnection();

			RoundTrip(db, CteStatement(shape), trusted ? null : Untrusted(db, _thisAssembly));
		}

		// as LinqService deserializes: with the serving connection's provider, whose dialect some checks depend on
		static void DeserializeOnServer(DataConnection db, string data, RemoteQueryPolicy? policy)
		{
			var (_, deserialize, schema) = GetSerializer();

			var withProvider = deserialize.DeclaringType!.GetMethod("Deserialize",
				[typeof(MappingSchema), typeof(MappingSchema), typeof(DataOptions), typeof(string), typeof(RemoteQueryPolicy), typeof(LinqToDB.DataProvider.IDataProvider)]);

			try
			{
				if (withProvider != null)
					withProvider.Invoke(null, [schema, db.MappingSchema, db.Options, data, policy, db.DataProvider]);
				else
					deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, policy]);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo
					.Capture(ex.InnerException!)
					.Throw();
			}
		}

#if !NETFRAMEWORK
		// DuckDB reads every UNION ALL branch of a recursive body but the last as an anchor, where the CTE's own name binds to a
		// real table of that name; other providers take the recursive members after the anchor
		[Test]
		public void CteSelfReferenceOutsideTheLastBranchIsRejectedOnDuckDB([Values] bool trusted)
		{
			using var duckDB = IdentityConnection("DuckDB");
			using var sqlite = CreateConnection();

			var firstOfTwo = Serialize(CteStatement("RecursiveFirstOfTwo"));

			// controls: the self-reference in the last branch on DuckDB, and in either branch elsewhere
			DeserializeOnServer(duckDB, Serialize(CteStatement("RecursiveLastOfTwo")), trusted ? null : Untrusted(duckDB, _thisAssembly));
			DeserializeOnServer(sqlite, firstOfTwo, trusted ? null : Untrusted(sqlite, _thisAssembly));

			if (trusted)
				Assert.That(() => DeserializeOnServer(duckDB, firstOfTwo, null), Throws.TypeOf<LinqToDBException>().With.Message.Contains("CTE"));
			else
				Assert.That(() => DeserializeOnServer(duckDB, firstOfTwo, Untrusted(duckDB, _thisAssembly)), Throws.TypeOf<RemoteRequestRejectedException>());
		}
#endif

		static void Deserialize(DataConnection db, string data, RemoteQueryPolicy? policy)
		{
			var (_, deserialize, schema) = GetSerializer();

			try
			{
				deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, policy]);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo
					.Capture(ex.InnerException!)
					.Throw();
			}
		}

		// forward references to one object were kept as delegates wrapped around each other, so resolving them recursed once
		// per reference; on a small stack the unfixed deserializer ends the process
		[Test]
		public void ForwardReferencesToOneObjectDoNotNest()
		{
			using var db = CreateConnection();

			var statement = db
				.GetTable<RootRow>()
				.GetStatement();

			var data  = Serialize(statement);
			var table = Regex.Match(data, $@"(?m)^(\d+) {(int)QueryElementType.SqlTable} ");
			var next  = Regex
				.Matches(data, @"(?m)^(\d+) ")
				.Cast<Match>()
				.Max(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)) + 1;
			var nl    = data.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
			var lines = new StringBuilder();

			table.Success.ShouldBeTrue();

			// a CTE table field line is two delayed references and nothing else
			for (var i = 0; i < 100_000; i++)
				lines.Append(FormattableString.Invariant($"{next + i} {(int)QueryElementType.SqlCteTableField} {table.Groups[1].Value} {table.Groups[1].Value}{nl}"));

			data = data.Insert(table.Index, lines.ToString());

			Exception? error  = null;
			var        thread = new Thread(() =>
			{
				try
				{
					Deserialize(db, data, null);
				}
				catch (Exception ex)
				{
					error = ex;
				}
			}, 256 * 1024);

			thread.Start();
			thread.Join();

			error.ShouldBeNull();
		}

		// object[] items carry their own type, so an object[] may hold an object[] at any depth
		[Test]
		public void ArrayValueNestingIsLimited([Values(10, 100)] int depth, [Values] bool trusted)
		{
			using var db = CreateConnection();

			object value = Array.Empty<object>();

			for (var i = 1; i < depth; i++)
				value = new[] { value };

			var data = Serialize(SelectOf(new SqlValue(typeof(object[]), value)));

			if (depth > 64)
				Assert.That(() => Deserialize(db, data, trusted ? null : Untrusted(db)), Throws.Exception.With.Message.Contains("nest"));
			else if (trusted)
				Deserialize(db, data, null);
		}

		// an array type entry may define its element type entry inline, which may be another inline array type entry; the
		// client writes each entry on a line of its own, so only a hand-written request nests them
		[Test]
		public void ArrayTypeNestingIsLimited([Values(4, 40)] int depth, [Values] bool trusted)
		{
			using var db = CreateConnection();

			var data = new StringBuilder();

			for (var i = 1; i <= depth; i++)
				data.Append(FormattableString.Invariant($"{i} -3 "));

			data.Append(FormattableString.Invariant($"{depth + 1} -2 12:System.Int32"));

			for (var i = depth + 1; i >= 1; i--)
				data.Append(FormattableString.Invariant($"\n{i}"));

			data.Append('\n');

			var type         = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer+QueryDeserializer", throwOnError: true)!;
			var deserializer = Activator.CreateInstance(type, GetSerializer().Schema, db.MappingSchema, db.Options, trusted ? null : Untrusted(db))!;
			var flags        = BindingFlags.NonPublic | BindingFlags.Instance;

			type.BaseType!.GetField("Str", flags)!.SetValue(deserializer, data.ToString());
			type.BaseType!.GetField("Pos", flags)!.SetValue(deserializer, 0);

			void Read()
			{
				try
				{
					type.BaseType!.GetMethod("ReadTypeEntry", flags)!.Invoke(deserializer, null);
				}
				catch (TargetInvocationException ex)
				{
					ExceptionDispatchInfo
						.Capture(ex.InnerException!)
						.Throw();
				}
			}

			if (depth > 32)
				Assert.That(Read, Throws.Exception.With.Message.Contains("nest"));
			else
				Read();
		}

		// SQLiteExtensions.MatchTable: "{0}({1})" names the table in its leading placeholder, so only a table goes there
		[Test]
		public void RawSqlTableLeadingPlaceholderTakesOnlyATable([Values] bool table)
		{
			using var db = CreateConnection();

			ISqlExpression first = table ? new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(LocalEntity))) : new SqlValue("inert");

			var raw   = new SqlRawSqlTable(db.MappingSchema.GetEntityDescriptor(typeof(LocalEntity)), "{0}({1})", false, [first, new SqlValue("match")]);
			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(raw, "r"));
			query.Select.Add(One);

			var statement = new SqlSelectStatement(query);
			var policy    = Untrusted(db, _thisAssembly);

			if (table)
				RoundTrip(db, statement, policy);
			else
				RejectedUnlessTrusted(db, statement, policy)
					.Rejections
					.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed);
		}

		[Test]
		public void CreateTableTextOutsideCatalogIsRejected([Values("Header", "Footer")] string position)
		{
			using var db = CreateConnection();

			var statement = new SqlCreateTableStatement(MappedTable(db));

			if (position == "Header")
				statement.StatementHeader = "NOT_IN_CATALOG {0}";
			else
				statement.StatementFooter = "NOT_IN_CATALOG";

			var kind = position == "Header" ? SqlTextKind.StatementHeader : SqlTextKind.StatementFooter;

			Rejected(db, statement)
				.Rejections
				.ShouldContain(r => r.Kind == kind);
		}

		[Test]
		public void FieldCreateFormatIsRejected()
		{
			using var db = CreateConnection();

			var table = MappedTable(db);

			table.Fields[0].CreateFormat = "NOT_IN_CATALOG";

			Rejected(db, new SqlCreateTableStatement(table))
				.Rejections
				.ShouldContain(static r => r.NodeType == "SqlField.CreateFormat");
		}

		[Test]
		public void MergeHintOutsideCatalogIsRejected()
		{
			using var db = CreateConnection();

			var statement = new SqlMergeStatement(MappedTable(db));

			typeof(SqlMergeStatement).GetProperty(nameof(SqlMergeStatement.Hint))!.SetValue(statement, "NOT_IN_CATALOG");

			Rejected(db, statement)
				.Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.MergeHint);
		}

		[Test]
		public void UnmappedFieldOfMappedTableIsRejected()
		{
			using var db = CreateConnection();

			var table = MappedTable(db);
			var field = new SqlField(new DbDataType(typeof(int)), "Unmapped", true) { PhysicalName = "NOT_MAPPED" };

			table.Add(field);

			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(table, "t"));
			query.Select.Add(field);

			Rejected(db, new SqlSelectStatement(query))
				.Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.IdentifierNotMapped && r.Text == "NOT_MAPPED");
		}

		[Test]
		public void UndefinedRenderedEnumValueIsRejected()
		{
			using var db = CreateConnection();

			var query  = new SelectQuery();
			var source = new SqlTableSource(MappedTable(db), "t");
			var joined = new SqlTableSource(MappedTable(db), "u");

			source.Joins.Add(new SqlJoinedTable((JoinType)999, joined, false));
			query.From.Tables.Add(source);
			query.Select.Add(One);

			Rejected(db, new SqlSelectStatement(query))
				.Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.InvalidEnumValue);
		}

		[Test]
		public void RejectionsAreCappedAndMarkedTruncated()
		{
			using var db = CreateConnection();

			var expressions = new ISqlExpression[150];

			for (var i = 0; i < expressions.Length; i++)
				expressions[i] = new SqlExpression(new DbDataType(typeof(int)), $"NOT_IN_CATALOG_{i}({{0}})", One);

			var exception = Rejected(db, SelectOf(expressions));

			exception.Rejections.Count.ShouldBe(100);
			exception.IsTruncated.ShouldBeTrue();
		}

		[Test]
		public void MessageEscapesTextAndListsNoCatalogEntry()
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, "CATALOG_ONLY_TEXT({0})");

			// newline, bidi override and line separator would split or spoof a log line
			var text      = "NOT_IN_CATALOG\n\u202E\u2028({0})" + new string('x', 600);
			var policy    = RemoteQueryPolicy.Create(db, [], null, catalog);
			var exception = RejectedUnlessTrusted(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)), text, One)), policy)!;

			exception.Message.ShouldContain("\\u000a");
			exception.Message.ShouldContain("\\u202e");
			exception.Message.ShouldContain("\\u2028");
			exception.Message.ShouldNotContain("\u202E");
			exception.Message.ShouldNotContain("\u2028");
			exception.Message.ShouldContain("...");
			exception.Message.ShouldNotContain(new string('x', 600));
			exception.Message.ShouldNotContain("CATALOG_ONLY_TEXT");
		}

		static object? ReadCount(DataConnection db, string data) => ReadCounts(db, data, 1)[0];

		// reads several counts with one deserializer, as one request does
		static object?[] ReadCounts(DataConnection db, string data, int count)
		{
			var type         = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer+QueryDeserializer", throwOnError: true)!;
			var deserializer = Activator.CreateInstance(type, GetSerializer().Schema, db.MappingSchema, db.Options, Untrusted(db))!;
			var flags        = BindingFlags.NonPublic | BindingFlags.Instance;
			var readCount    = type.BaseType!.GetMethod("ReadCount", flags)!;

			type.BaseType!.GetField("Str", flags)!.SetValue(deserializer, data);
			type.BaseType!.GetField("Pos", flags)!.SetValue(deserializer, 0);

			var counts = new object?[count];

			try
			{
				for (var i = 0; i < count; i++)
					counts[i] = readCount.Invoke(deserializer, null);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo
					.Capture(ex.InnerException!)
					.Throw();
				throw;
			}

			return counts;
		}

		// a deserializer of a trusted client (no policy), for its type resolution
		static object? InvokeTrustedDeserializer(DataConnection db, string method, params object?[] args)
		{
			var type         = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer+QueryDeserializer", throwOnError: true)!;
			var deserializer = Activator.CreateInstance(type, GetSerializer().Schema, db.MappingSchema, db.Options, null)!;

			try
			{
				return type.BaseType!.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(deserializer, args);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo
					.Capture(ex.InnerException!)
					.Throw();
				throw;
			}
		}

		static Type ArrayOfRank(int rank)
		{
			var type = typeof(int);

			for (var i = 0; i < rank; i++)
				type = type.MakeArrayType();

			return type;
		}

		// array ranks are not bracket nesting: Int32[][]... measures one level and would resolve to a type of any rank
		[Test]
		public void ArrayRanksInTypeNameAreLimited()
		{
			using var db = CreateConnection();

			var policy = Untrusted(db);

			// control
			policy.TryResolveName("System.Int32[][]", out _).ShouldBeTrue();

			policy.TryResolveName("System.Int32" + string.Concat(Enumerable.Repeat("[]", 100)), out _).ShouldBeFalse();
		}

		// a trusted client's type names reach Type.GetType too, which recurses per nesting level
		[Test]
		public void TrustedTypeNameComplexityIsLimited()
		{
			using var db = CreateConnection();

			// control
			InvokeTrustedDeserializer(db, "ResolveType", NestedListName(2))
				.ShouldBe(typeof(List<List<int>>));

			Assert.That(() => InvokeTrustedDeserializer(db, "ResolveType", NestedListName(40)), Throws.TypeOf<LinqToDBException>());
			Assert.That(() => InvokeTrustedDeserializer(db, "ResolveType", "System.Int32" + string.Concat(Enumerable.Repeat("[]", 100))), Throws.TypeOf<LinqToDBException>());
		}

		// a standalone array type record adds one rank to a type an earlier record defined, so a chain of records has no bound
		[Test]
		public void TrustedStandaloneArrayRankIsLimited()
		{
			using var db = CreateConnection();

			// control
			InvokeTrustedDeserializer(db, "GetArrayTypeEntry", ArrayOfRank(2))
				.ShouldBe(ArrayOfRank(3));

			Assert.That(() => InvokeTrustedDeserializer(db, "GetArrayTypeEntry", ArrayOfRank(40)), Throws.TypeOf<System.Runtime.Serialization.SerializationException>());
		}

		// each count fits the input left after it, but nested arrays could then allocate the request length once per level
		[Test]
		public void ElementCountsTogetherBeyondRequestLengthAreRejected()
		{
			using var db = CreateConnection();

			// control: counts the request holds together
			ReadCounts(db, " 2 2 abcd", 2)
				.ShouldBe([2, 2]);

			Assert.That(() => ReadCounts(db, " 4 4 4 aaaa", 3), Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void ElementCountBeyondRequestLengthIsRejectedBeforeAllocation()
		{
			using var db = CreateConnection();

			// control: a count the remaining input can hold is read as is
			ReadCount(db, " 3 abc")
				.ShouldBe(3);

			Assert.That(() => ReadCount(db, " 2000000000 abc"), Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void OutputColumnTypeIsRejected([Values("Insert", "Update", "Delete", "Merge")] string statementKind)
		{
			using var db = CreateConnection();

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.Expression, InertText);

			var output = new SqlOutputClause { OutputColumns = [new SqlExpression(new DbDataType(typeof(LocalEntity)), InertText, One)] };

			SqlStatement statement = statementKind switch
			{
				"Insert" => new SqlInsertStatement { Output = output },
				"Update" => new SqlUpdateStatement(new SelectQuery()) { Output = output },
				"Delete" => new SqlDeleteStatement { Output = output },
				_        => new SqlMergeStatement(MappedTable(db)) { Output = output },
			};

			var exception = RejectedUnlessTrusted(db, statement, RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog))!;

			exception.Rejections.ShouldContain(static r => r.NodeType == "ResultColumn");
		}

		static SqlSelectStatement WithIdentifier(DataConnection db, string position, string name)
		{
			var table  = MappedTable(db);
			var query  = new SelectQuery();

			if (position == "TableAlias")
				table.Alias = name;

			query.From.Tables.Add(new SqlTableSource(table, position == "TableSourceAlias" ? name : "t"));
			query.Select.Add(position == "ParameterName" ? new SqlParameter(new DbDataType(typeof(int)), name, 1) : One);

			if (position == "ColumnAlias")
				query.Select.Columns[0].Alias = name;

			return new SqlSelectStatement(query);
		}

		// a provider derived outside the library, keeping the library's parameter normalizer
		sealed class DerivedSQLiteProvider() : LinqToDB.Internal.DataProvider.SQLite.SQLiteDataProvider(ProviderName.SQLiteMS, SQLiteProvider.Microsoft);

		// a provider whose parameter normalizer is not known to reshape names
		sealed class ThirdPartyNormalizerSQLiteProvider() : LinqToDB.Internal.DataProvider.SQLite.SQLiteDataProvider(ProviderName.SQLiteMS, SQLiteProvider.Microsoft)
		{
			public override LinqToDB.Internal.DataProvider.IQueryParametersNormalizer GetQueryParameterNormalizer() => new ThirdPartyNormalizer();
		}

		sealed class ThirdPartyNormalizer : LinqToDB.Internal.DataProvider.UniqueParametersNormalizer;

		static string? ParameterNameOf(LinqServiceQuery query) =>
			((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression.ShouldBeOfType<SqlParameter>().Name;

		// compiler-generated (VB closures, F# primary constructors) and non-ASCII parameter names are not rejected: a library
		// normalizer reshapes them as it does a direct query's, and another normalizer's are renamed here
		[TestCase("$VB$Local_id",  "VBLocal_id")]
		[TestCase("<Parameter>P",  "ParameterP")]
		[TestCase("параметр",      "p")]
		[TestCase("1 not a name",  "notaname")]
		public void ParameterNameOutsideShape(string name, string renamed)
		{
			using var db         = CreateConnection();
			using var thirdParty = new DataConnection(new DataOptions()
				.UseConnectionString(new ThirdPartyNormalizerSQLiteProvider(), "Data Source=:memory:"));

			ParameterNameOf(RoundTrip(db,         WithIdentifier(db, "ParameterName", name),         RemoteQueryPolicy.Create(db,         [_thisAssembly], null)))
				.ShouldBe(name);
			ParameterNameOf(RoundTrip(thirdParty, WithIdentifier(thirdParty, "ParameterName", name), RemoteQueryPolicy.Create(thirdParty, [_thisAssembly], null)))
				.ShouldBe(renamed);
		}

		// renaming here would run the library normalizer over another name than a direct query's, and the SQL would differ
		[TestCase("абвгдеёжзиабвгдеёжзиz")]
		[TestCase("Tests.Linq.InterfaceTests.IExplicitInterface<Tests.Linq.InterfaceTests.Issue4715Table>.ExplicitPropertyRW")]
		public void ParameterNameOfDerivedProviderIsLeftToItsNormalizer(string name)
		{
			using var derived = new DataConnection(new DataOptions()
				.UseConnectionString(new DerivedSQLiteProvider(), "Data Source=:memory:"));

			ParameterNameOf(RoundTrip(derived, WithIdentifier(derived, "ParameterName", name), RemoteQueryPolicy.Create(derived, [_thisAssembly], null)))
				.ShouldBe(name);
		}

		// an alias outside the shape is reduced as IIdentifierService.CorrectAlias reduces a direct query's
		[Test]
		public void AliasOutsideShapeIsCorrected(
			[Values("TableSourceAlias", "TableAlias", "ColumnAlias")] string position,
			[Values("$VB$It|VBIt", "not a name|notaname", "v0.Id|v0Id", "тбл|")] string names)
		{
			var (name, corrected) = (names.Split('|')[0], names.Split('|')[1]);

			using var db = CreateConnection();

			var query  = RoundTrip(db, WithIdentifier(db, position, name), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
			var select = ((SqlSelectStatement)query.Statement).SelectQuery;

			var alias = position switch
			{
				"TableSourceAlias" => select.From.Tables[0].Alias,
				"TableAlias"       => ((SqlTable)select.From.Tables[0].Source).Alias,
				_                  => select.Select.Columns[0].Alias,
			};

			alias.ShouldBe(corrected.Length == 0 ? null : corrected);
		}

		[Test]
		public void IdentifierInShapeIsAccepted([Values("TableSourceAlias", "TableAlias", "ColumnAlias", "ParameterName")] string position)
		{
			using var db = CreateConnection();

			RoundTrip(db, WithIdentifier(db, position, "a_name_1"), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		[Test]
		public void AllFieldSentinelIsAccepted()
		{
			using var db = CreateConnection();

			var table = MappedTable(db);
			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(table, "t"));
			query.Select.Add(table.All);

			RoundTrip(db, new SqlSelectStatement(query), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		// Sql.GroupBy's GROUPING({fields, ', '}): a list token is accepted with up to MaxListItems items
		[TestCase(1), TestCase(2), TestCase(8)]
		public void ListTemplateIsAcceptedWithinTheBound(int items)
		{
			using var db = CreateConnection();

			var placeholders = Enumerable
				.Range(0, items)
				.Select(static i => $"{{{i}}}");
			var arguments    = Enumerable
				.Repeat<ISqlExpression>(One, items)
				.ToArray();
			var text         = "GROUPING(" + string.Join(", ", placeholders) + ")";

			RoundTrip(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)), text, arguments)), Untrusted(db));
		}

		[Test]
		public void ListTemplateBeyondTheBoundIsRejected()
		{
			using var db = CreateConnection();

			var placeholders = Enumerable
				.Range(0, 9)
				.Select(static i => $"{{{i}}}");
			var arguments    = Enumerable
				.Repeat<ISqlExpression>(One, 9)
				.ToArray();
			var text         = "GROUPING(" + string.Join(", ", placeholders) + ")";

			RejectedSingle(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)), text, arguments)))
				.Reason
				.ShouldBe(RemoteRejectionReason.TextNotInCatalog);
		}

		[Test]
		public void RowOfAllowedValuesIsAccepted()
		{
			using var db = CreateConnection();

			var policy = Untrusted(db);

			policy
				.TryResolveName(typeof(Sql.SqlRow<string, int>[]).AssemblyQualifiedName!, out var type)
				.ShouldBeTrue();

			var rows = new[] { Sql.Row("a", 1), Sql.Row("b", 2) };

			// the role check runs before conversion; a hand-built row value then fails to convert, trusted or not
			var exception = Shouldly.Should.Throw<Exception>(() => RoundTrip(db, SelectOf(new SqlValue(new DbDataType(typeof(Sql.SqlRow<string, int>[])), rows)), policy));

			exception.ShouldNotBeOfType<RemoteRequestRejectedException>();
		}

		[Test]
		public void RowOfDisallowedValueIsRejected()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlValue(new DbDataType(typeof(Sql.SqlRow<string, RecordingValue>[])), new[] { Sql.Row("a", new RecordingValue("x")) }));

			Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db, _thisAssembly)))
				.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TypeNotAllowed);
		}

		// FromSqlScalar<string> builds its raw table over the scalar type itself
		[Test]
		public void ScalarRawTableKeepsItsObjectType()
		{
			using var db = CreateConnection();

			// as RawSqlContext builds it for FromSqlScalar<string>
			var raw     = new SqlRawSqlTable(db.MappingSchema.GetEntityDescriptor(typeof(string)), InertText, true, [One]);
			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.RawSqlTable, InertText);

			var query = RoundTrip(db, SelectFrom(raw), RemoteQueryPolicy.Create(db, [], null, catalog));

			((SqlRawSqlTable)query.Statement.SelectQuery!.From.Tables[0].Source)
				.ObjectType
				.ShouldBe(typeof(string));
		}

		// its value field maps no column of the scalar type, so it is checked by shape, as before the type was kept
		[Test]
		public void ScalarRawTableFieldIsAccepted()
		{
			using var db = CreateConnection();

			var raw     = new SqlRawSqlTable(db.MappingSchema.GetEntityDescriptor(typeof(string)), InertText, true, [One]);
			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.RawSqlTable, InertText);

			// the builder adds the scalar's column as the field "value"
			var value = new SqlField(new DbDataType(typeof(string)), "value", true);

			raw.Add(value);

			var query = new SelectQuery();

			query.From.Tables.Add(new SqlTableSource(raw, "t"));
			query.Select.Add(value);

			RoundTrip(db, new SqlSelectStatement(query), RemoteQueryPolicy.Create(db, [], null, catalog));
		}

		// MergeBuilder's output action pseudo-field: a table-less field with a fixed name the builders replace
		[Test]
		public void MergeActionPseudoFieldIsAccepted()
		{
			using var db = CreateConnection();

			var field = new SqlField(PseudoFunctions.MERGE_ACTION, PseudoFunctions.MERGE_ACTION) { Type = new DbDataType(typeof(string)) };

			RoundTrip(db, SelectOf(field), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		[Test]
		public void OtherTablelessFieldOutsideShapeIsRejected()
		{
			using var db = CreateConnection();

			var field = new SqlField("$other$", "$other$") { Type = new DbDataType(typeof(string)) };

			Rejected(db, SelectOf(field))
				.Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.IdentifierNotMapped && r.Text == "$other$");
		}

		// every builder in the validator's argument table, with the identifier key it accepts, if any
		static readonly (string Builder, string? IdentifierKey)[] _builders =
		[
			("LinqToDB.Internal.SqlProvider.HintExtensionBuilder",                                 null),
			("LinqToDB.Internal.SqlProvider.HintWithParameterExtensionBuilder",                    "hintParameter"),
			("LinqToDB.Internal.SqlProvider.HintWithParametersExtensionBuilder",                   "hintParameters.0"),
			("LinqToDB.Internal.SqlProvider.HintWithFormatParametersExtensionBuilder",             null),
			("LinqToDB.Internal.DataProvider.TableSpecHintExtensionBuilder",                       "hintParameter"),
			("LinqToDB.DataProvider.ClickHouse.ClickHouseHints+TableHintExtensionBuilder",         null),
			("LinqToDB.DataProvider.Ydb.YdbHints+YdbQueryHintExtensionBuilder",                    null),
			("LinqToDB.DataProvider.PostgreSQL.PostgreSQLHints+SubQueryTableHintExtensionBuilder", null),
			("LinqToDB.DataProvider.MySql.MySqlHints+SubQueryTableHintExtensionBuilder",           null),
			("LinqToDB.DataProvider.SqlServer.SqlServerHints+WithForceSeekExtensionBuilder",       "indexName"),
			("LinqToDB.DataProvider.SqlServer.SqlServerHints+ParamsExtensionBuilder",              null),
			("LinqToDB.DataProvider.SqlServer.SqlServerHints+TableParamsExtensionBuilder",         null),
			("LinqToDB.DataProvider.SqlServer.SqlServerHints+TemporalTableExtensionBuilder",       null),
		];

		static IEnumerable<string> BuilderNames()           => _builders.Select(static b => b.Builder);
		static IEnumerable<string> BuildersWithIdentifier() => _builders
			.Where(static b => b.IdentifierKey != null)
			.Select(static b => b.Builder);

		static SqlSelectStatement WithExtension(string builder, string key, ISqlExpression value, Sql.QueryExtensionScope scope = Sql.QueryExtensionScope.QueryHint)
		{
			return WithExtension(typeof(DataOptions).Assembly.GetType(builder, throwOnError: true)!, key, value, scope);
		}

		static SqlSelectStatement WithExtension(Type builder, string key, ISqlExpression value, Sql.QueryExtensionScope scope = Sql.QueryExtensionScope.QueryHint)
		{
			var statement = SelectOf(One);

			statement.SelectQuery!.SqlQueryExtensions =
			[
				new SqlQueryExtension
				{
					Scope       = scope,
					BuilderType = builder,
					Arguments   = new(StringComparer.Ordinal) { [key] = value },
				},
			];

			return statement;
		}

		[Test]
		public void UnknownBuilderArgumentKeyIsRejected([ValueSource(nameof(BuilderNames))] string builder)
		{
			using var db = CreateConnection();

			Rejected(db, WithExtension(builder, "unknown_key", One)).Rejections
				.ShouldContain(r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text == builder + ":unknown_key");
		}

		[Test]
		public void BuilderHintTextOutsideCatalogIsRejected([ValueSource(nameof(BuilderNames))] string builder)
		{
			using var db = CreateConnection();

			Rejected(db, WithExtension(builder, "hint", new SqlValue(InertText))).Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.ExtensionArgument && r.Text == InertText);
		}

		[Test]
		public void BuilderIdentifierArgumentInShapeIsAccepted([ValueSource(nameof(BuildersWithIdentifier))] string builder)
		{
			var key = _builders.Single(b => b.Builder == builder).IdentifierKey!;

			using var db = CreateConnection();

			RoundTrip(db, WithExtension(builder, key, new SqlValue("IX_user_chosen_1")), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		[Test]
		public void NoneBuilderArgumentsAreNotChecked()
		{
			using var db = CreateConnection();

			// renders nothing, so even text outside the catalog never reaches the SQL
			RoundTrip(db, WithExtension("LinqToDB.SqlQuery.NoneExtensionBuilder", "hint", new SqlValue(InertText)), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		/// <summary>An extension builder of this test assembly, with roles declared by <see cref="BuilderRoles"/>.</summary>
		public sealed class MarkerHintBuilder : ISqlQueryExtensionBuilder
		{
			public void Build(NullabilityContext nullability, ISqlBuilder sqlBuilder, System.Text.StringBuilder stringBuilder, SqlQueryExtension sqlQueryExtension)
			{
				stringBuilder.Append("MARKER");
			}
		}

		/// <summary>Roles for this assembly's builder, and an attempt to widen a library builder's roles, which is ignored.</summary>
		public sealed class BuilderRoles : ISqlExtensionBuilderRoles
		{
			public IReadOnlyList<SqlExtensionArgument> Arguments { get; } =
			[
				new(typeof(MarkerHintBuilder),             "hint",    SqlExtensionArgumentRole.Text),
				new(typeof(MarkerHintBuilder),             "names.*", SqlExtensionArgumentRole.Identifier),
				new(typeof(TableSpecHintExtensionBuilder), "widened", SqlExtensionArgumentRole.Unrendered),
			];
		}

		[Test]
		public void DeclaredBuilderRolesAreApplied()
		{
			using var db = CreateConnection();

			var policy = RemoteQueryPolicy.Create(db, [_thisAssembly], null);

			RoundTrip(db, WithExtension(typeof(MarkerHintBuilder), "names.0", new SqlValue("IX_user_chosen_1")), policy);

			Rejected(db, WithExtension(typeof(MarkerHintBuilder), "names.0", new SqlValue("NOT A NAME"))).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.IdentifierNotMapped);

			Rejected(db, WithExtension(typeof(MarkerHintBuilder), "hint", new SqlValue(InertText))).Rejections
				.ShouldContain(static r => r.Kind == SqlTextKind.ExtensionArgument && r.Text == InertText);

			Rejected(db, WithExtension(typeof(MarkerHintBuilder), "undeclared", One)).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text.EndsWith(":undeclared", StringComparison.Ordinal));
		}

		[Test]
		public void BuilderRolesComeOnlyFromMappingAndProviderAssemblies()
		{
			using var db = CreateConnection();

			// the same assembly as a catalog-only source: its text is read, its builder roles and types are not
			var policy = RemoteQueryPolicy.Create(db, [], null, null, [_thisAssembly]);

			RejectedUnlessTrusted(db, WithExtension(typeof(MarkerHintBuilder), "names.0", new SqlValue("IX_user_chosen_1")), policy)!
				.Rejections.ShouldContain(static r => r.Reason == RemoteRejectionReason.BuilderNotAllowed);
		}

		[Test]
		public void DeclaredRolesNeverWidenAnotherAssemblysBuilder()
		{
			using var db = CreateConnection();

			Rejected(db, WithExtension(typeof(TableSpecHintExtensionBuilder), "widened", One)).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text.EndsWith(":widened", StringComparison.Ordinal));
		}

		[Test, NonParallelizable]
		public void BuilderNamedLikeALibraryBuilderGetsNoLibraryRoles()
		{
			using var db = CreateConnection();

			// same full name as the library's HintExtensionBuilder, declared in this assembly with no roles of its own;
			// only an assembly-qualified name on the wire reaches it, since a bare name resolves to the library first
			var saved = Configuration.LinqService.SerializeAssemblyQualifiedName;

			try
			{
				Configuration.LinqService.SerializeAssemblyQualifiedName = true;

				Rejected(db, WithExtension(typeof(LinqToDB.Internal.SqlProvider.HintExtensionBuilder), "hint", new SqlValue("MARKER"))).Rejections
					.ShouldContain(static r => r.Reason == RemoteRejectionReason.BuilderNotAllowed);
			}
			finally
			{
				Configuration.LinqService.SerializeAssemblyQualifiedName = saved;
			}
		}

		static Sql.SqlID MarkerID => new(Sql.SqlIDType.TableAlias, "MARKER");

		[Test]
		public void NonStringHintValueIsRejected([ValueSource(nameof(BuilderNames))] string builder)
		{
			using var db = CreateConnection();

			// a table ID renders as its type and text through ToString wherever a builder writes the hint as is
			Rejected(db, WithExtension(builder, "hint", new SqlValue(MarkerID))).Rejections
				.ShouldContain(r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text == builder + ":hint value");
		}

		[Test]
		public void HintTextFromAnotherElementIsRejected()
		{
			using var db = CreateConnection();

			Rejected(db, WithExtension("LinqToDB.Internal.SqlProvider.HintExtensionBuilder", "hint", new SqlExpression(new DbDataType(typeof(string)), "{0}", new SqlValue("MARKER")))).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text.EndsWith(":hint value", StringComparison.Ordinal));
		}

		[Test]
		public void NumericIdentifierArgumentIsAccepted([ValueSource(nameof(BuildersWithIdentifier))] string builder)
		{
			var key = _builders.Single(b => b.Builder == builder).IdentifierKey!;

			using var db = CreateConnection();

			RoundTrip(db, WithExtension(builder, key, new SqlValue(10)), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		[Test]
		public void TableIdIsAcceptedOnlyWhereTheBuilderResolvesIt()
		{
			using var db = CreateConnection();

			RoundTrip(db, WithExtension("LinqToDB.Internal.SqlProvider.HintWithParameterExtensionBuilder", "hintParameter", new SqlValue(MarkerID)), RemoteQueryPolicy.Create(db, [_thisAssembly], null));

			// TableSpecHintExtensionBuilder writes its parameters as is, without BuildSqlID
			Rejected(db, WithExtension("LinqToDB.Internal.DataProvider.TableSpecHintExtensionBuilder", "hintParameter", new SqlValue(MarkerID))).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text.EndsWith(":hintParameter value", StringComparison.Ordinal));
		}

		[Test]
		public void CountArgumentMustBeAnInteger()
		{
			using var db = CreateConnection();

			Rejected(db, WithExtension("LinqToDB.Internal.SqlProvider.HintWithParametersExtensionBuilder", "hintParameters.Count", new SqlValue("1"))).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text.EndsWith(":hintParameters.Count value", StringComparison.Ordinal));
		}

		[Test]
		public void IdentifierWithTrailingLineFeedIsRejected()
		{
			using var db = CreateConnection();

			Rejected(db, WithExtension("LinqToDB.Internal.SqlProvider.HintWithParameterExtensionBuilder", "hintParameter", new SqlValue("IX_user_chosen_1\n"))).Rejections
				.ShouldContain(static r => r.Reason == RemoteRejectionReason.IdentifierNotMapped);
		}

		static DataConnection CreateSqlServerConnection()
		{
			// never opened: a request is only deserialized and validated
			return new DataConnection(new DataOptions()
				.UseSqlServer("Server=localhost", SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient));
		}

		static SqlSelectStatement WithJoinHint(string hint)
		{
			return WithExtension(NoneBuilderName, "hint", new SqlValue(hint), Sql.QueryExtensionScope.JoinHint);
		}

		const string NoneBuilderName = "LinqToDB.SqlQuery.NoneExtensionBuilder";

		[Test]
		public void JoinHintTextIsCheckedWhereTheSqlBuilderRendersIt()
		{
			using (var db = CreateSqlServerConnection())
			{
				RejectedUnlessTrusted(db, WithJoinHint(InertText), RemoteQueryPolicy.Create(db, [], null))!
					.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.ExtensionArgument && r.Text == InertText);

				// control: the library's own join hint is catalogued
				RoundTrip(db, WithJoinHint(SqlServerHints.Join.Loop), RemoteQueryPolicy.Create(db, [], null));
			}

			// the SQLite builder never renders a join hint, so its text stays unchecked
			using (var db = CreateConnection())
				RoundTrip(db, WithJoinHint(InertText), RemoteQueryPolicy.Create(db, [], null));
		}

		[Test]
		public void TableTypeWithExpressionIsRejected()
		{
			using var db = CreateConnection();

			const string expression = "NOT_THE_NAME({2}) {1}";

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableExpression, expression);

			var table = MappedTable(db);

			// the builder renders the name of a plain table and ignores the expression, so the pair is never library output
			table.Expression     = expression;
			table.TableName      = new SqlObjectName("NOT_A_MAPPED_NAME");
			table.TableArguments = [One];

			var exception = RejectedUnlessTrusted(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog))!;

			exception.Rejections.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text == "SqlTable.Expression");
			exception.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.TableName && r.Text == "NOT_A_MAPPED_NAME");
		}

		[Test]
		public void NameOfExpressionTableWithoutNamePlaceholderMustBeIdentifierShaped()
		{
			using var db = CreateConnection();

			const string expression = "NOT_THE_NAME({2}) {1}";

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableExpression, expression);

			var table = MappedTable(db);

			// the name still qualifies fields that have no table alias
			table.SqlTableType   = SqlTableType.Expression;
			table.Expression     = expression;
			table.TableName      = new SqlObjectName("NOT A NAME");
			table.TableArguments = [One];

			var exception = RejectedUnlessTrusted(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog))!;

			exception.Rejections.ShouldContain(static r => r.Reason == RemoteRejectionReason.IdentifierNotMapped && r.Text == "NOT A NAME");
		}

		static SqlTable FunctionTable(DataConnection db, string expression, string name)
		{
			var table = MappedTable(db);

			table.SqlTableType = SqlTableType.Function;
			table.Expression   = expression;
			table.TableName    = new SqlObjectName(name);

			return table;
		}

		[Test]
		public void TableFunctionExpressionMayOnlyRepeatItsName()
		{
			using var db = CreateConnection();

			RejectedUnlessTrusted(db, SelectFrom(FunctionTable(db, "MARKER_OTHER", "MARKER_FUNCTION")), RemoteQueryPolicy.Create(db, [_thisAssembly], null))!
				.Rejections.ShouldContain(static r => r.Reason == RemoteRejectionReason.NodeNotAllowed && r.Text == "SqlTable.Expression");
		}

		[Test]
		public void TableFunctionNameIsCheckedAsTableName()
		{
			using var db = CreateConnection();

			var table = FunctionTable(db, "MARKER_FUNCTION", "MARKER_FUNCTION");

			RejectedUnlessTrusted(db, SelectFrom(table), RemoteQueryPolicy.Create(db, [_thisAssembly], null))!
				.Rejections.ShouldContain(static r => r.Kind == SqlTextKind.TableName && r.Text == "MARKER_FUNCTION");

			var catalog = new SqlTextCatalog();

			catalog.Add(SqlTextKind.TableName, "MARKER_FUNCTION");

			RoundTrip(db, SelectFrom(FunctionTable(db, "MARKER_FUNCTION", "MARKER_FUNCTION")), RemoteQueryPolicy.Create(db, [_thisAssembly], null, catalog));
		}

		/// <summary>A test-owned type a reader could build from a database string; records whether it ever was.</summary>
		public sealed class ProbeResult
		{
			public static int Constructed;

			public ProbeResult(string value)
			{
				Constructed++;
				Value = value;
			}

			public string Value { get; }
		}

		sealed class SQLiteService : LinqService
		{
			public override DataConnection CreateDataContext(string? configuration) => CreateConnection();
		}

		// Characterization, not red-to-green: on this path the reader is built for the column type that was validated (the int
		// of the first branch), so the folded branch's type never reaches it, and LinqService's check at the reader is a second
		// line behind validation. The assertion that matters is that the folded branch's type is never constructed.
		[Test, NonParallelizable]
		public async Task FoldedResultColumnNeverBuildsTheFoldedBranchType()
		{
			var service = new SQLiteService();

			service.MappingAssemblies.Add(_thisAssembly);

			var column = new SqlConditionExpression(SqlPredicate.False, new SqlValue(1), new SqlValue(new DbDataType(typeof(ProbeResult)), "MARKER"));

			using var db = CreateConnection();

			var (serialize, _, schema) = GetSerializer();
			var data                   = (string)serialize.Invoke(null, [schema, SelectOf(column), null, null, db.Options])!;
			var constructed            = ProbeResult.Constructed;

			await Assert.ThatAsync(async () => await service.ExecuteReaderAsync(null, data), Throws.InstanceOf<LinqToDBException>());

			ProbeResult.Constructed.ShouldBe(constructed);
		}

		sealed class SchemaService(MappingSchema? schema) : LinqService
		{
			public MappingSchema? Schema { get; set; } = schema;

			public override DataConnection CreateDataContext(string? configuration) => CreateConnection(Schema);
		}

		// a fragment has no SystemType: the column is read as the raw provider value
		[Test]
		public async Task ColumnWithoutTypeIsReadAsProviderValue()
		{
			var service = new SchemaService(null) { TrustedClient = true };

			await service.ExecuteReaderAsync(null, Serialize(SelectOf(new SqlFragment("1"))));
		}

		static string Serialize(SqlStatement statement)
		{
			using var db = CreateConnection();

			var (serialize, _, schema) = GetSerializer();

			return (string)serialize.Invoke(null, [schema, statement, null, null, db.Options])!;
		}

		// the request is either rejected by the policy, or accepted and then fails in SQLite, which does not matter here
		static async Task<bool> IsRejected(LinqService service, string data)
		{
			try
			{
				await service.ExecuteScalarAsync(null, data);
				return false;
			}
			catch (RemoteRequestRejectedException)
			{
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}

		// 1 + 1 + ... + 1, each level one wire object
		static ISqlExpression NestedSum(int depth)
		{
			ISqlExpression sum = new SqlValue(1);

			for (var i = 0; i < depth; i++)
				sum = new SqlBinaryExpression(typeof(int), sum, "+", new SqlValue(1), Precedence.Additive);

			return sum;
		}

		// x_k = x_(k-1) + x_(k-1): k binary objects on the wire, 2^k nodes once expanded. Written on the wire, because the
		// client serializer walks every path of a shared tree: the unshared sum is serialized and each right operand re-pointed
		// at the left one; the right-hand values stay behind unreferenced.
		static string SharedDoublingSumRequest(int depth)
			=> ShareRightOperands(Serialize(SelectOf(NestedSum(depth))), depth);

		// re-points the right operand of each of the wire's NestedSum levels at its left one
		static string ShareRightOperands(string wire, int depth)
		{
			var binary  = ((int)QueryElementType.SqlBinaryExpression).ToString(CultureInfo.InvariantCulture);
			var lines   = wire.Split('\n');
			var rewired = 0;

			for (var i = 0; i < lines.Length; i++)
			{
				// index, element type, DbDataType fields, left, operation, right, precedence
				var tokens = lines[i].Split(' ');

				if (tokens.Length >= 7 && tokens[1] == binary && tokens[^3] == "1:+")
				{
					tokens[^2] = tokens[^4];
					lines[i]  = string.Join(" ", tokens);
					rewired++;
				}
			}

			rewired.ShouldBe(depth);

			return string.Join("\n", lines);
		}

		static async Task<Exception?> ExecuteScalarFailure(LinqService service, string data)
		{
			try
			{
				await service.ExecuteScalarAsync(null, data);
				return null;
			}
			catch (Exception ex)
			{
				return ex;
			}
		}

		[Test]
		public async Task RequestDeeperThanMaxQueryDepthIsRejected([Values] bool trusted)
		{
			var service = new SchemaService(null) { TrustedClient = trusted, MaxQueryDepth = 50 };

			var failure = await ExecuteScalarFailure(service, Serialize(SelectOf(NestedSum(60))));

			if (trusted)
			{
				failure.ShouldBeOfType<LinqToDBException>();
				failure.Message.ShouldContain(nameof(LinqService.MaxQueryDepth));
			}
			else
			{
				failure.ShouldBeOfType<RemoteRequestRejectedException>()
					.Rejections[0].Reason
					.ShouldBe(RemoteRejectionReason.RequestTooComplex);
			}
		}

		[Test]
		public async Task RequestWithinMaxQueryDepthIsAccepted([Values] bool trusted)
		{
			var service = new SchemaService(null) { TrustedClient = trusted, MaxQueryDepth = 50 };

			(await ExecuteScalarFailure(service, Serialize(SelectOf(NestedSum(30)))))
				.ShouldBeNull();
		}

		static bool AcceptedAtDepth(DataConnection db, string data, int maxQueryDepth)
		{
			var (_, _, schema) = GetSerializer();

			var deserialize = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer", throwOnError: true)!
				.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
				.Single(static m => m.Name == "Deserialize" && m.GetParameters().Length == 8);

			try
			{
				deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, null, db.DataProvider, maxQueryDepth, null]);
				return true;
			}
			catch (TargetInvocationException ex) when (ex.InnerException is LinqToDBException inner && inner.Message.Contains(nameof(LinqService.MaxQueryDepth), StringComparison.Ordinal))
			{
				return false;
			}
		}

		// the largest size of a shape the depth check accepts at the default limit; a shape whose counted depth does not grow
		// with its size recurses along links the check does not count, and fails here by name
		static (int Size, string Data) LargestAcceptedAtDefaultDepth(DataConnection db, string shape, Func<int, SqlStatement> build)
		{
			var limit = new SchemaService(null).MaxQueryDepth;

			int    accepted = 0, rejected = 8;
			string data     = Serialize(build(0));

			while (AcceptedAtDepth(db, Serialize(build(rejected)), limit))
			{
				accepted  = rejected;
				rejected *= 2;

				if (rejected > 16 * limit)
					Assert.Fail(FormattableString.Invariant($"{shape}: still accepted at {accepted} levels, so the depth check does not count its links"));
			}

			while (rejected - accepted > 1)
			{
				var middle = (accepted + rejected) / 2;

				if (AcceptedAtDepth(db, Serialize(build(middle)), limit))
					accepted = middle;
				else
					rejected = middle;
			}

			if (accepted > 0)
				data = Serialize(build(accepted));

			return (accepted, data);
		}

		static void OnOneMegabyteStack(Action action)
		{
			Exception? error  = null;
			var        thread = new Thread(() =>
			{
				try
				{
					action();
				}
				catch (Exception ex)
				{
					error = ex;
				}
			}, 1024 * 1024);

			thread.Start();
			thread.Join();

			if (error != null)
				ExceptionDispatchInfo.Capture(error).Throw();
		}

		static SqlStatement DepthShape(DataConnection db, string shape, int size)
		{
			switch (shape)
			{
				// SELECT c FROM (SELECT c FROM (... SELECT 1)): column on column, with no alias set, so a column's alias and type
				// are read down the chain
				case "ColumnChain":
				{
					var query = new SelectQuery();
					query.Select.AddNew(new SqlValue(1));

					for (var i = 0; i < size; i++)
					{
						var outer = new SelectQuery();
						outer.From.Table(query);
						outer.Select.AddNew(query.Select.Columns[0]);
						query = outer;
					}

					return new SqlSelectStatement(query);
				}

				// SELECT 1 UNION ALL SELECT c FROM (SELECT 1 UNION ALL ...): column on set-operator branch column
				case "SetOperatorChain":
				{
					var query = new SelectQuery();
					query.Select.AddNew(new SqlValue(1));

					for (var i = 0; i < size; i++)
					{
						var branch = new SelectQuery();
						branch.From.Table(query);
						branch.Select.AddNew(query.Select.Columns[0]);

						var head = new SelectQuery();
						head.Select.AddNew(new SqlValue(1));
						head.SetOperators.Add(new SqlSetOperator(branch, SetOperation.UnionAll));
						query = head;
					}

					return new SqlSelectStatement(query);
				}

				// each CTE selects from the one before: column, CTE field, CTE table field, column
				default:
				{
					var query = db.SelectQuery(() => new LocalEntity { Id = 1 }).AsCte();

					for (var i = 0; i < size; i++)
						query = query.Select(static e => new LocalEntity { Id = e.Id }).AsCte();

					return query.GetStatement();
				}
			}
		}

		// the recursions with no stack guard of their own (nullability, the type walks, a column's type and alias, the alias
		// pass, the result-type loop after execution) follow links the depth check counts: a request at the default depth
		// completes on a 1 MB stack (measured: each shape fits at a depth of 1024 and overflows at 2048). No work budget: the
		// stack is what is tested, and a long column chain costs more nullability work than the default allows.
		[Test]
		public void RequestAtTheDefaultDepthFitsAOneMegabyteStack([Values("ColumnChain", "SetOperatorChain", "CteChain")] string shape)
		{
			using var db = CreateConnection();

			var (size, data) = LargestAcceptedAtDefaultDepth(db, shape, n => DepthShape(db, shape, n));

			size.ShouldBeGreaterThan(0);

			var service = new SchemaService(null) { TrustedClient = true, MaxRequestWork = 0 };

			OnOneMegabyteStack(() => service.ExecuteReaderAsync(null, data).GetAwaiter().GetResult());
		}

		// T0 JOIN (T1 JOIN (T2 ...)): Access parenthesizes joins, counting them recursively first (measured: a depth of 2048
		// still fits; the builder's own join recursion has a stack guard)
		[Test]
		public void JoinNestAtTheDefaultDepthFitsAOneMegabyteStack()
		{
			using var db = new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(AccessVersion.Ace, AccessProvider.OleDb), "Data Source=offline"));

			SqlStatement JoinNest(int size)
			{
				var descriptor = db.MappingSchema.GetEntityDescriptor(typeof(LocalEntity));
				var root       = new SqlTableSource(new SqlTable(descriptor), "t0");
				var current    = root;

				for (var i = 1; i <= size; i++)
				{
					var next = new SqlTableSource(new SqlTable(descriptor), FormattableString.Invariant($"t{i}"));
					current.Joins.Add(new SqlJoinedTable(JoinType.Inner, next, false, new SqlSearchCondition()));
					current = next;
				}

				var query = new SelectQuery();
				query.From.Tables.Add(root);
				query.Select.Add(One);

				return new SqlSelectStatement(query);
			}

			var (size, data) = LargestAcceptedAtDefaultDepth(db, "JoinNest", JoinNest);

			size.ShouldBeGreaterThan(0);

			OnOneMegabyteStack(() => PrepareOnServer(db, data));
		}

		[Test]
		public async Task SharedSubexpressionsAreChargedAsExpanded([Values] bool trusted)
		{
			// 40 doublings: a few kilobytes on the wire, about 10^12 nodes for any walk without a visited set
			var service = new SchemaService(null) { TrustedClient = trusted, MaxRequestWork = 1_000_000 };

			var failure = await ExecuteScalarFailure(service, SharedDoublingSumRequest(40));

			if (trusted)
			{
				failure.ShouldBeOfType<LinqToDBException>();
				failure.Message.ShouldContain(nameof(LinqService.MaxRequestWork));
			}
			else
			{
				failure.ShouldBeOfType<RemoteRequestRejectedException>()
					.Rejections[0].Reason
					.ShouldBe(RemoteRejectionReason.RequestTooComplex);
			}
		}

		// the client serializer walks each element once, however many parents share it
		[Test]
		public void ClientSerializesASharedSubexpressionOnce()
		{
			var statement = SelectOf(SharedDoublingSum(40));
			var run       = Task.Run(() => Serialize(statement));

			// a ceiling, not a speed bound: a walk per path visits 2^40 nodes
			((IAsyncResult)run).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(60)).ShouldBeTrue();

			// one line per object: the 40 sums, the value, the query and its parts
			run.Result.Split('\n').Length.ShouldBeLessThan(100);
		}

		// the sharing survives the round trip
		[Test]
		public void SharedSubexpressionIsSentShared()
		{
			using var db = CreateConnection();

			var query = RoundTrip(db, SelectOf(SharedDoublingSum(8)), null);

			var expression = ((SqlSelectStatement)query.Statement).SelectQuery.Select.Columns[0].Expression;

			for (var i = 0; i < 8; i++)
			{
				var sum = expression.ShouldBeOfType<SqlBinaryExpression>();

				sum.Expr2.ShouldBeSameAs(sum.Expr1);

				expression = sum.Expr1;
			}

			expression.ShouldBeOfType<SqlValue>().Value.ShouldBe(1);
		}

		[Test]
		public async Task SmallSharedSubexpressionIsAccepted([Values] bool trusted)
		{
			var service = new SchemaService(null) { TrustedClient = trusted, MaxRequestWork = 1_000_000 };

			(await ExecuteScalarFailure(service, SharedDoublingSumRequest(5)))
				.ShouldBeNull();
		}

		static object? AmbientBudget()
			=> typeof(LinqService).Assembly.GetType("LinqToDB.Internal.Remote.RemoteRequestBudget", true)!
				.GetProperty("Current", BindingFlags.Static | BindingFlags.Public)!
				.GetValue(null);

		[Test]
		public async Task ServerWalksAreChargedToTheRequest([Values] bool trusted)
		{
			// an unshared chain: a few hundred units of expanded size, many times that once the server's passes walk it
			var data = Serialize(SelectOf(NestedSum(100)));

			(await ExecuteScalarFailure(new SchemaService(null) { TrustedClient = trusted }, data))
				.ShouldBeNull();

			var failure = await ExecuteScalarFailure(new SchemaService(null) { TrustedClient = trusted, MaxRequestWork = 1_000 }, data);

			var text = trusted
				? failure.ShouldBeOfType<LinqToDBException>().Message
				: failure.ShouldBeOfType<RemoteRequestRejectedException>().Rejections[0].Text;

			// stopped by a walk the server runs, not by the size the request was charged at deserialization
			text.ShouldContain("work units");
			text.ShouldNotContain("(ExpandedSize)");

			AmbientBudget().ShouldBeNull();
		}

		[Test]
		public async Task BatchSharesOneBudget([Values] bool trusted)
		{
			var query = Serialize(SelectOf(NestedSum(100)));

			(await ExecuteScalarFailure(new SchemaService(null) { TrustedClient = trusted, MaxRequestWork = 100_000 }, query))
				.ShouldBeNull();

			// the string array as the client writes it: the count, then each string with its length
			var batch   = FormattableString.Invariant($" 100") + string.Concat(Enumerable.Repeat(FormattableString.Invariant($" {query.Length}:{query}"), 100));
			var service = new SchemaService(null) { TrustedClient = trusted, MaxRequestWork = 100_000 };

			Exception? failure = null;

			try
			{
				await service.ExecuteBatchAsync(null, batch);
			}
			catch (Exception ex)
			{
				failure = ex;
			}

			var text = trusted
				? failure.ShouldBeOfType<LinqToDBException>().Message
				: failure.ShouldBeOfType<RemoteRequestRejectedException>().Rejections[0].Text;

			text.ShouldContain("work units");
		}

		sealed class NullableNestRow
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? X  { get; set; }
			[Column]     public int? Z  { get; set; }
		}

		// nested predicates as a client sends them: each level wraps the previous one; x alternates with z between levels
		static SqlSelectStatement NestedPredicate(DataConnection db, string shape, int levels)
		{
			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(NullableNestRow)));
			var x     = table.FindFieldByMemberName(nameof(NullableNestRow.X))!;
			var z     = table.FindFieldByMemberName(nameof(NullableNestRow.Z))!;
			var query = new SelectQuery();

			query.From.Table(table, "t1");
			query.Select.Add(x);

			ISqlPredicate p = new SqlPredicate.ExprExpr(x, SqlPredicate.Operator.Equal, new SqlValue(1), null);

			for (var i = 0; i < levels; i++)
			{
				var isOr = i % 2 == 0;
				var col  = isOr ? x : z;

				p = shape switch
				{
					"NestedNot"        => new SqlPredicate.Not(new SqlSearchCondition(true, null, p, new SqlPredicate.ExprExpr(x, SqlPredicate.Operator.Greater, new SqlValue(i), null))),
					"AndOr"            => new SqlSearchCondition(isOr, null, p, new SqlPredicate.ExprExpr(x, SqlPredicate.Operator.Greater, new SqlValue(i), null)),
					"IsNullSibling"    => new SqlSearchCondition(isOr, null, new SqlPredicate.IsNull(col, !isOr), p),
					"NullParamSibling" => new SqlSearchCondition(isOr, null,
						new SqlPredicate.ExprExpr(col, isOr ? SqlPredicate.Operator.Equal : SqlPredicate.Operator.NotEqual, new SqlParameter(new DbDataType(typeof(int?)), "p", null), null),
						p),
					"MergeableSibling" => new SqlSearchCondition(isOr)
						.Add(new SqlPredicate.IsNull(col, !isOr))
						.Add(new SqlPredicate.ExprExpr(col, SqlPredicate.Operator.Equal, new SqlValue(i), null))
						.Add(p),
					"MergeableArith"   => new SqlSearchCondition(isOr)
						.Add(new SqlPredicate.IsNull(col, !isOr))
						.Add(new SqlPredicate.ExprExpr(col, SqlPredicate.Operator.Equal, new SqlValue(i), null))
						.Add(new SqlPredicate.ExprExpr(new SqlBinaryExpression(typeof(int?), col, "+", new SqlValue(1)), SqlPredicate.Operator.Less, new SqlValue(4), null))
						.Add(p),
					_ => throw new ArgumentOutOfRangeException(nameof(shape)),
				};
			}

			query.Where.SearchCondition.Predicates.Add(p);

			return new SqlSelectStatement(query);
		}

		// the work the server's optimizer does to prepare a nested predicate, in Visit units; null when the limit was hit
		static long? OptimizerVisits(DataConnection db, string shape, int levels, long limit)
		{
			var  data   = Serialize(NestedPredicate(db, shape, levels));
			long units  = 0;
			var  failed = false;

			// 500 levels need under 512 KB; 16 MB leaves room for a deeper-recursing regression and stays reservable in a 32-bit
			// process (256 MB was not, late in an x86 run)
			var thread = new Thread(() =>
			{
				using var probe = new BudgetProbe(limit);

				try
				{
					PrepareOnServer(db, data, probe: probe);
				}
				catch (Exception)
				{
					failed = true;
				}

				failed |= probe.Exceeded;
				units   = probe.UnitsAt("Visit");
			}, 16 * 1024 * 1024);

			thread.Start();
			thread.Join();

			return failed ? null : units;
		}

		// GHSA-p5w2: the render-time optimizer did quadratic, quartic or exponential work on nested NOT, AND / OR and
		// IS [NOT] NULL-sibling nests; its work per nesting level is now bounded
		// limit: about 3x the units the deepest size takes now, so a super-linear run ends by budget rather than by time
		[TestCase("NestedNot",        125, 2.5,    50_000)]
		[TestCase("AndOr",            125, 2.5,    50_000)]
		[TestCase("IsNullSibling",    125, 2.5,    50_000)]
		[TestCase("NullParamSibling", 125, 2.5,    50_000)]
		// a level whose null check may merge with a sibling comparison keeps the post-merge route: quadratic, and cubic with a
		// sibling the check's fact rewrites (recorded residuals; exponential before)
		[TestCase("MergeableSibling",  32, 4.5,   200_000)]
		[TestCase("MergeableArith",    32, 9.0, 8_000_000)]
		public void NestedPredicateOptimizationIsBounded(string shape, int levels, double maxGrowthPerDoubling, long limit)
		{
			using var db = CreateConnection();

			var small = OptimizerVisits(db, shape, levels,     limit);
			var mid   = OptimizerVisits(db, shape, levels * 2, limit);
			var large = OptimizerVisits(db, shape, levels * 4, limit);

			small.ShouldNotBeNull($"{shape} at {levels} levels exceeded {limit} units");
			mid  .ShouldNotBeNull($"{shape} at {levels * 2} levels exceeded {limit} units");
			large.ShouldNotBeNull($"{shape} at {levels * 4} levels exceeded {limit} units");

			((double)mid.Value   / small.Value).ShouldBeLessThanOrEqualTo(maxGrowthPerDoubling, $"{shape}: {small} -> {mid}");
			((double)large.Value / mid.Value  ).ShouldBeLessThanOrEqualTo(maxGrowthPerDoubling, $"{shape}: {mid} -> {large}");
		}

		static readonly PropertyInfo _structuralHashes = typeof(SimilarityMerger).GetProperty("StructuralHashes", BindingFlags.NonPublic | BindingFlags.Static)!;

		// similarity grouping took a structural hash of every predicate's whole subtree on every visit: quadratic in the depth of
		// a nest; a bounded code now picks the few predicates worth comparing
		[Test, NonParallelizable]
		public void NestedPredicateIsNotHashedWholeAtEveryLevel()
		{
			using var db = CreateConnection();

			// a process-wide counter, so the test runs alone
			var hashes = new StrongBox<long>();

			_structuralHashes.SetValue(null, hashes);

			try
			{
				OptimizerVisits(db, "NestedNot", 500, long.MaxValue).ShouldNotBeNull();
			}
			finally
			{
				_structuralHashes.SetValue(null, null);
			}

			hashes.Value.ShouldBeLessThanOrEqualTo(16);
		}

		// the request budget is internal: entered here by reflection, as LinqService enters it around a request's steps
		sealed class BudgetProbe : IDisposable
		{
			static readonly Type _budgetType = typeof(LinqService).Assembly.GetType("LinqToDB.Internal.Remote.RemoteRequestBudget", true)!;
			static readonly Type _siteType   = typeof(LinqService).Assembly.GetType("LinqToDB.Internal.Remote.RemoteChargeSite",    true)!;

			readonly object      _budget;
			readonly IDisposable _scope;

			public BudgetProbe(long limit)
			{
				_budget = Activator.CreateInstance(_budgetType, limit)!;
				_scope  = (IDisposable)_budgetType.GetMethod("Enter", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [_budget])!;
			}

			public object Budget => _budget;

			public bool Exceeded => (bool)_budgetType.GetProperty("Exceeded")!.GetValue(_budget)!;
			public long Used     => (long)_budgetType.GetProperty("Used")!.GetValue(_budget)!;

			public long UnitsAt(string site) => (long)_budgetType.GetMethod("UnitsAt")!.Invoke(_budget, [Enum.Parse(_siteType, site)])!;

			public void Charge(string site)
			{
				try
				{
					_budgetType.GetMethod("Charge")!.Invoke(_budget, [Enum.Parse(_siteType, site), 1L]);
				}
				catch (TargetInvocationException ex)
				{
					ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
				}
			}

			public void Dispose() => _scope.Dispose();
		}

		// the walk is stopped by the budget, the site was charged, and the stop is sticky: a caller that swallowed the first
		// throw cannot resume the walk
		static void AssertStoppedAt(BudgetProbe probe, string site, Action walk)
		{
			Assert.That(() => walk(), Throws.TypeOf<LinqToDBException>());

			probe.Exceeded.ShouldBeTrue();
			probe.UnitsAt(site).ShouldBeGreaterThan(0);

			Assert.That(() => probe.Charge("Visit"), Throws.TypeOf<LinqToDBException>());
		}

		// x_k = x_(k-1) + x_(k-1) as an AST: 2^k nodes for a walk without a visited set
		static ISqlExpression SharedDoublingSum(int depth)
		{
			ISqlExpression sum = new SqlValue(1);

			for (var i = 0; i < depth; i++)
				sum = new SqlBinaryExpression(typeof(int), sum, "+", sum, Precedence.Additive);

			return sum;
		}

		[Test]
		public void VisitorWalkIsCharged()
		{
			var chain = SharedDoublingSum(20);

			using var probe = new BudgetProbe(10);

			AssertStoppedAt(probe, "Visit", () => chain.Find(static _ => false));
		}

		[Test]
		public void EvaluatorIsCharged()
		{
			var chain = NestedSum(30);

			using var probe = new BudgetProbe(10);

			AssertStoppedAt(probe, "Evaluate", () => chain.EvaluateExpression(new EvaluationContext()));
		}

		[Test]
		public void NullabilityColumnHopsAreCharged()
		{
			// column k = column (k-1) + column (k-1), each level a query over the previous one
			ISqlExpression column = new SqlValue(1);
			SelectQuery?   query  = null;

			for (var i = 0; i < 20; i++)
			{
				var next = new SelectQuery();

				if (query != null)
					next.From.Table(query);

				column = next.Select.AddNewColumn(new SqlBinaryExpression(typeof(int), column, "+", column, Precedence.Additive));
				query  = next;
			}

			using var probe = new BudgetProbe(10);

			AssertStoppedAt(probe, "NullabilityColumn", () => NullabilityContext.GetContext(query).CanBeNull(column));
		}

		[Test]
		public void BuilderIsCharged([Values("BuildExpression", "BuildPredicate")] string site)
		{
			using var db = CreateConnection();

			void Build()
			{
				// opaque fragments, so nothing is folded before it is built: one predicate and two expressions per condition
				var query = new SelectQuery();

				query.Select.Add(new SqlFragment("1"));

				for (var i = 0; i < 300; i++)
					query.Where.EnsureConjunction().AddEqual(new SqlFragment("1"), new SqlFragment("2"), CompareNulls.LikeSql);

				var provider     = db.DataProvider;
				var sqlOptimizer = provider.GetSqlOptimizer(db.Options);

				var optimizationContext = new OptimizationContext(
					new EvaluationContext(),
					db.Options,
					provider.SqlProviderFlags,
					provider.MappingSchema,
					new SqlExpressionOptimizerVisitor(false),
					sqlOptimizer.CreateConvertVisitor(false),
					sqlOptimizer.CreateSqlExpressionFactory(provider.MappingSchema, db.Options),
					false,
					static () => NoopQueryParametersNormalizer.Instance);

				provider
					.CreateSqlBuilder(provider.MappingSchema, db.Options)
					.BuildSql(new SqlSelectStatement(query), new StringBuilder(), optimizationContext, new AliasesContext(), null, 0);
			}

			// the build also runs visitor passes: measured first, then stopped one unit short of its whole work
			long used;

			using (var measure = new BudgetProbe(long.MaxValue))
			{
				Build();

				measure.UnitsAt(site).ShouldBeGreaterThanOrEqualTo(300);
				used = measure.Used;
			}

			using var probe = new BudgetProbe(used - 1);

			AssertStoppedAt(probe, site, Build);
		}

		// x_k = x_(k-1) + x_(k-1) over an opaque leaf: 2^k leaves once rendered
		static ISqlExpression SharedOpaqueSum(int depth)
		{
			ISqlExpression sum = new SqlFragment("x");

			for (var i = 0; i < depth; i++)
				sum = new SqlBinaryExpression(typeof(int), sum, "+", sum, Precedence.Additive);

			return sum;
		}

		static bool TryFold(object left, string operation, object right, out object? result)
		{
			var expression = new SqlBinaryExpression(left.GetType(), new SqlValue(new DbDataType(left.GetType()), left), operation, new SqlValue(new DbDataType(right.GetType()), right), Precedence.Multiplicative);

			return expression.TryEvaluateExpression(new EvaluationContext(), out result);
		}

		// a + over text or binary values is not folded: the folded value grows with every level, and the provider's + may not
		// concatenate at all (SQLite adds)
		[TestCase("String")]
		[TestCase("SqlString")]
		[TestCase("SqlBinary")]
		public void TextConcatenationIsNotFolded(string kind)
		{
			(object left, object right) = kind switch
			{
				"String"    => ((object)"a",           (object)"b"),
				"SqlString" => (new SqlString("a"),     new SqlString("b")),
				_           => (new SqlBinary([1]),     new SqlBinary([2])),
			};

			TryFold(left, "+", right, out _).ShouldBeFalse();
		}

		// arithmetic over a BigInteger wider than any provider integer is not folded: its cost grows with the digits
		[Test]
		public void WideBigIntegerArithmeticIsNotFolded()
		{
			var wide = BigInteger.Parse("1" + new string('0', 4999), CultureInfo.InvariantCulture);

			TryFold(wide, "*", new BigInteger(2), out _).ShouldBeFalse();
		}

		[Test]
		public void OtherArithmeticStillFolds()
		{
			var narrow = BigInteger.Parse("1" + new string('0', 3999), CultureInfo.InvariantCulture);

			TryFold(narrow, "*", new BigInteger(2), out var product).ShouldBeTrue();
			product.ShouldBe(narrow * 2);

			TryFold(1.5m, "+", 2.25m, out var sum).ShouldBeTrue();
			sum.ShouldBe(3.75m);

			TryFold(new DateTime(2024, 1, 1), "+", TimeSpan.FromDays(1), out var date).ShouldBeTrue();
			date.ShouldBe(new DateTime(2024, 1, 2));

			TryFold(2, "*", 3, out var integer).ShouldBeTrue();
			integer.ShouldBe(6);
		}

		static ISqlExpression GrowingFoldChain(string kind, int levels)
		{
			if (kind == "String")
			{
				var literal = new SqlValue(new DbDataType(typeof(string)), new string('x', 10_000));

				ISqlExpression chain = literal;

				for (var i = 0; i < levels; i++)
					chain = new SqlBinaryExpression(typeof(string), chain, "+", literal, Precedence.Additive);

				return chain;
			}
			else
			{
				var literal = new SqlValue(new DbDataType(typeof(BigInteger)), BigInteger.Parse(new string('7', 4000), CultureInfo.InvariantCulture));

				ISqlExpression chain = literal;

				for (var i = 0; i < levels; i++)
					chain = new SqlBinaryExpression(typeof(BigInteger), chain, "*", literal, Precedence.Multiplicative);

				return chain;
			}
		}

		// the server's preparation of a request: deserialized as LinqService does, then the command built (GetCommand), without
		// running it; a reader request passes empty parameter values, so a parameter's own value is evaluated
		// with a probe, the deserialization is charged to it too, as LinqService charges a request's expanded size
		static void PrepareOnServer(DataConnection db, string data, IReadOnlyParameterValues? parameterValues = null, BudgetProbe? probe = null)
		{
			var (_, deserialize, schema) = GetSerializer();

			var query = probe == null
				? (LinqServiceQuery)deserialize.Invoke(null, [schema, db.MappingSchema, db.Options, data, null])!
				: (LinqServiceQuery)deserialize.DeclaringType!
					.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
					.Single(static m => m.Name == "Deserialize" && m.GetParameters().Length == 8)
					.Invoke(null, [schema, db.MappingSchema, db.Options, data, null, db.DataProvider, 0, probe.Budget])!;

			var contextType = typeof(LinqService).GetNestedType("QueryContext", BindingFlags.NonPublic)!;
			var context     = Activator.CreateInstance(contextType, query.Statement, query.DataOptions)!;
			var getCommand  = typeof(DataConnection).GetNestedType("QueryRunner", BindingFlags.NonPublic | BindingFlags.Public)!
				.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
				.Single(static m => m.Name == "GetCommand" && m.GetParameters().Length == 5);

			try
			{
				getCommand.Invoke(null, [db, context, parameterValues, false, 0]);
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
			}
		}

		// the CompareTo lowering names each operand twice, so every level doubles the literal's copies in the SQL text
		static ISqlExpression NestedCompareTo(int levels, int literalLength)
		{
			ISqlExpression expression = new SqlCompareToExpression(new SqlFragment("c"), new SqlValue(new DbDataType(typeof(string)), new string('x', literalLength)));

			// compared with an opaque operand, so no level can be simplified away
			for (var i = 1; i < levels; i++)
				expression = new SqlCompareToExpression(expression, new SqlFragment("c"));

			return expression;
		}

		// the text the builder writes is charged as it is written: a request of a few objects that renders megabytes
		[Test]
		public void RenderedTextIsCharged()
		{
			using var db = CreateConnection();

			const long limit = 200_000;

			// two levels: two copies of the literal, within the limit
			using (new BudgetProbe(limit))
				PrepareOnServer(db, Serialize(SelectOf(NestedCompareTo(2, 65_536))));

			// eight levels: 256 copies, 16 MB of text (measured: about 262,000 text units against 28,000 node units)
			using var probe = new BudgetProbe(limit);

			var failure = Shouldly.Should.Throw<LinqToDBException>(() => PrepareOnServer(db, Serialize(SelectOf(NestedCompareTo(8, 65_536)))));

			failure.Message.ShouldContain("(BufferDelta)");

			// the nodes alone stay within the limit: it is the text that exceeds it
			(probe.UnitsAt("Visit") + probe.UnitsAt("BuildExpression") + probe.UnitsAt("BuildPredicate")).ShouldBeLessThan(limit);
		}

		// each CompareTo level names its operand twice, so the walks double per level; the convert pass's second visit of
		// the lowered CASE does not walk the inner one again, which would quadruple them (measured 661, 1,424, 2,979, 6,118
		// visits at 3 to 6 levels)
		[Test]
		public void CompareToLoweringVisitsDoublePerLevel()
		{
			using var db = CreateConnection();

			long VisitsAt(int levels)
			{
				using var probe = new BudgetProbe(long.MaxValue);

				PrepareOnServer(db, Serialize(SelectOf(NestedCompareTo(levels, 16))));

				return probe.UnitsAt("Visit");
			}

			((double)VisitsAt(5) / VisitsAt(4)).ShouldBeLessThan(2.5);
		}

		// built at run time: the generated text catalog of this assembly follows a constant, even through a field initializer,
		// and an expression "({0})" there admits what FromSqlTests expects refused
		static readonly string ParenthesizedTemplate = string.Join("{0}", "(", ")");

		// a template's argument is rendered into a temporary buffer, then copied out twice (ToString, then into the parent)
		static ISqlExpression NestedTemplate(int levels, int literalLength)
		{
			ISqlExpression expression = new SqlValue(new DbDataType(typeof(string)), new string('x', literalLength));

			for (var i = 0; i < levels; i++)
				expression = new SqlExpression(new DbDataType(typeof(string)), ParenthesizedTemplate, Precedence.Primary, expression);

			return expression;
		}

		[Test]
		public void SwappedBuffersAreCharged()
		{
			using var db = CreateConnection();

			const long limit = 200_000;

			// 100 levels over 256 KB: each swap pays its 4,096 units, more than twice the limit together
			var data = Serialize(SelectOf(NestedTemplate(100, 262_144)));

			using (var measure = new BudgetProbe(long.MaxValue))
			{
				PrepareOnServer(db, data);

				measure.UnitsAt("BufferSwap").ShouldBeGreaterThan(2 * limit);
			}

			using var probe = new BudgetProbe(limit);

			Shouldly.Should.Throw<LinqToDBException>(() => PrepareOnServer(db, data)).Message.ShouldContain("work units");
		}

		static void BuildOffline(DataConnection db, SqlStatement statement)
		{
			var provider     = db.DataProvider;
			var sqlOptimizer = provider.GetSqlOptimizer(db.Options);

			var optimizationContext = new OptimizationContext(
				new EvaluationContext(),
				db.Options,
				provider.SqlProviderFlags,
				provider.MappingSchema,
				new SqlExpressionOptimizerVisitor(false),
				sqlOptimizer.CreateConvertVisitor(false),
				sqlOptimizer.CreateSqlExpressionFactory(provider.MappingSchema, db.Options),
				false,
				static () => NoopQueryParametersNormalizer.Instance);

			provider
				.CreateSqlBuilder(provider.MappingSchema, db.Options)
				.BuildSql(statement, new StringBuilder(), optimizationContext, new AliasesContext(), null, 0);
		}

		// a table id referenced before its table is built is resolved by a Replace over the whole command once the build ends:
		// k such references over an N-character command cost k·N without the command growing
		[Test]
		public void InPlaceOperationsAreCharged()
		{
			using var db = CreateConnection();

			const long limit = 100_000;

			SqlStatement ForwardIds(int count)
			{
				var query = new SelectQuery();

				// AddNew: Add would merge the equal columns into one
				for (var i = 0; i < count; i++)
					query.Select.AddNew(new SqlValue(new DbDataType(typeof(Sql.SqlID)), new Sql.SqlID(Sql.SqlIDType.TableAlias, "t")));

				// about 1 MB of command text
				query.Select.Add(new SqlValue(new DbDataType(typeof(string)), new string('x', 1_000_000)));

				// an id is registered for a table rendered with an alias
				query.From.Table(new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(GenericColumnRow))) { ID = "t" }, "t1");

				return new SqlSelectStatement(query);
			}

			// measured first: what the build writes and visits stays under the limit, the replaces alone exceed it
			using (var measure = new BudgetProbe(long.MaxValue))
			{
				BuildOffline(db, ForwardIds(2000));

				(measure.Used - measure.UnitsAt("InPlaceBuffer")).ShouldBeLessThan(limit);
				measure.UnitsAt("InPlaceBuffer").ShouldBeGreaterThan(limit);
			}

			using var probe = new BudgetProbe(limit);

			Shouldly.Should.Throw<LinqToDBException>(() => BuildOffline(db, ForwardIds(2000))).Message.ShouldContain("(InPlaceBuffer)");
		}

		// SQL Server's ForceSeek hint builds each column argument into the builder's own buffer through a swap: the text is
		// charged once, however many swaps land on the buffer that already holds it
		[Test]
		public void SwapIntoTheTrackedBufferChargesItsTextOnce()
		{
			using var db = CreateSqlServerConnection();

			const int literalLength = 100_000;
			const int columns       = 50;

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(GenericColumnRow)));
			var id    = table.FindFieldByMemberName(nameof(GenericColumnRow.Id))!;

			var arguments = new Dictionary<string, ISqlExpression>(StringComparer.Ordinal)
			{
				["indexName"]     = new SqlValue("IX_Id"),
				["columns.Count"] = new SqlValue(columns),
			};

			for (var i = 0; i < columns; i++)
				arguments["columns." + i.ToString(CultureInfo.InvariantCulture)] = id;

			table.SqlQueryExtensions =
			[
				new SqlQueryExtension
				{
					Configuration = ProviderName.SqlServer,
					Scope         = Sql.QueryExtensionScope.TableHint,
					BuilderType   = typeof(SqlServerHints).GetNestedType("WithForceSeekExtensionBuilder", BindingFlags.NonPublic)!,
					Arguments     = arguments,
				},
			];

			var query = new SelectQuery();

			query.Select.Add(new SqlValue(new DbDataType(typeof(string)), new string('x', literalLength)));
			query.From.Table(table, "t1");

			using var probe = new BudgetProbe(long.MaxValue);

			var provider     = db.DataProvider;
			var sqlOptimizer = provider.GetSqlOptimizer(db.Options);
			var sql          = new StringBuilder();

			provider
				.CreateSqlBuilder(provider.MappingSchema, db.Options)
				.BuildSql(new SqlSelectStatement(query), sql, new OptimizationContext(
					new EvaluationContext(),
					db.Options,
					provider.SqlProviderFlags,
					provider.MappingSchema,
					new SqlExpressionOptimizerVisitor(false),
					sqlOptimizer.CreateConvertVisitor(false),
					sqlOptimizer.CreateSqlExpressionFactory(provider.MappingSchema, db.Options),
					false,
					static () => NoopQueryParametersNormalizer.Instance), new AliasesContext(), null, 0);

			var text = sql.ToString();

			text.ShouldContain("ForceSeek(IX_Id(");
			(text.Split(["[Id]"], StringSplitOptions.None).Length - 1).ShouldBeGreaterThanOrEqualTo(columns);

			// one charge per text unit, give or take the remainder left at each read (the hint trims its last separator, so a
			// read can see the buffer shorter than charged); a swap that charged the whole buffer would add about 50 × 100 KB
			// 64 characters per unit (RequestShapeCheck.CharactersPerUnit, internal)
			var units = sql.Length / 64;

			(probe.UnitsAt("BufferDelta") + probe.UnitsAt("BufferSwap")).ShouldBeInRange(units - 1, units + columns);
		}

		// depth check off: each level would fold into a longer value than the last, and the optimizer's parameter check walked
		// every revisited node's subtree again (cubic in the levels)
		[Test, NonParallelizable]
		public void GrowingFoldsAreNotComputed([Values("String", "BigInteger")] string kind)
		{
			using var db = CreateConnection();

			var data = Serialize(SelectOf(GrowingFoldChain(kind, kind == "String" ? 300 : 250)));

#if NET
			var allocated = GC.GetAllocatedBytesForCurrentThread();
#endif

			// the work the server does, counted by the request budget: wall-clock time varies with the machine's load
			using var probe = new BudgetProbe(long.MaxValue);

			PrepareOnServer(db, data);

			probe.Used.ShouldBeLessThan(1_000_000);

#if NET
			(GC.GetAllocatedBytesForCurrentThread() - allocated).ShouldBeLessThan(64L * 1024 * 1024);
#endif
		}

		// Lower and Upper alternate, so every level folds into a new copy of the literal (an unchanged ToLowerInvariant
		// returns its argument on .NET Core and copies nothing)
		static ISqlExpression AlternatingCaseChain(int levels, int literalLength)
		{
			var text = new StringBuilder(literalLength);

			for (var i = 0; i < literalLength; i++)
				text.Append(i % 2 == 0 ? 'a' : 'B');

			ISqlExpression chain = new SqlValue(new DbDataType(typeof(string)), text.ToString());

			for (var i = 0; i < levels; i++)
				chain = new SqlFunction(new DbDataType(typeof(string)), i % 2 == 0 ? PseudoFunctions.TO_LOWER : PseudoFunctions.TO_UPPER, chain);

			return chain;
		}

		// the values the evaluator builds are charged by their size: 200 copies of a 1 MB literal from a request of about
		// 16,000 wire units
		[Test, NonParallelizable]
		public void EvaluatedValuesAreChargedBySize()
		{
			using var db = CreateConnection();

			const long limit = 1_000_000;

			// control: the same chain over a short literal
			using (new BudgetProbe(limit))
				PrepareOnServer(db, Serialize(SelectOf(AlternatingCaseChain(200, 10))));

			var data = Serialize(SelectOf(AlternatingCaseChain(200, 1_000_000)));

			using var probe = new BudgetProbe(limit);

			Shouldly.Should.Throw<LinqToDBException>(() => PrepareOnServer(db, data)).Message.ShouldContain("(EvaluatorResult)");

			// everything else stays within the limit: it is the folded copies that exceed it
			(probe.Used - probe.UnitsAt("EvaluatorResult")).ShouldBeLessThan(limit);
		}

		// IN predicates over one shared bound collection: each enumerates all of it, nulls included
		static SqlSelectStatement SharedCollectionInLists(int predicates, string?[] items) => SharedCollectionInLists(predicates, items, typeof(string));

		static SqlSelectStatement SharedCollectionInLists(int predicates, object items, Type elementType)
		{
			var list  = new SqlParameter(new DbDataType(items.GetType()), "list", items);
			var query = new SelectQuery();

			query.Select.Add(new SqlValue(1));

			// distinct operands, so no two predicates are merged; WithNull set, so the nulls are skipped
			for (var i = 0; i < predicates; i++)
				query.Where.EnsureConjunction().Add(new SqlPredicate.InList(
					new SqlExpression(new DbDataType(elementType), "c" + i.ToString(CultureInfo.InvariantCulture), Precedence.Primary),
					false,
					false,
					list));

			return new SqlSelectStatement(query);
		}

		[TestCase("SQLite")]
#if !NETFRAMEWORK
		[TestCase("Ydb")]
#endif
		public void CollectionElementsAreCharged(string provider)
		{
			using var db = provider == "SQLite"
				? CreateConnection()
				: new DataConnection(new DataOptions().UseYdb("Endpoint=grpc://offline:2136;Database=/local"));

			const long limit = 1_000_000;

			// control: 500 predicates over 10 elements
			using (new BudgetProbe(limit))
				BuildOffline(db, SharedCollectionInLists(500, new string?[10]));

			// 500 predicates over 10,000 nulls: 5,000,000 elements enumerated, none of them rendered
			using var probe = new BudgetProbe(limit);

			Shouldly.Should.Throw<LinqToDBException>(() => BuildOffline(db, SharedCollectionInLists(500, new string?[10_000]))).Message.ShouldContain("(CollectionIteration)");
		}

		sealed class KeyedRow
		{
			[PrimaryKey] public int Id { get; set; }
		}

		// a table compared IN a bound collection of entities is expanded by the convert pass, one unit per entity
		[Test]
		public void TableSourceInListElementsAreCharged()
		{
			using var db = CreateConnection();

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(KeyedRow)));
			var rows  = Enumerable.Range(0, 10_000).Select(static i => new KeyedRow { Id = i }).ToList();
			var query = new SelectQuery();

			query.From.Table(table, "t1");
			query.Select.Add(table.FindFieldByMemberName(nameof(KeyedRow.Id))!);
			query.Where.SearchCondition.Predicates.Add(new SqlPredicate.InList(table, null, false, new SqlParameter(new DbDataType(typeof(List<KeyedRow>)), "rows", rows)));

			using var probe = new BudgetProbe(long.MaxValue);

			BuildOffline(db, new SqlSelectStatement(query));

			probe.UnitsAt("CollectionIteration").ShouldBe(rows.Count);
		}

		// collections other than a typed array arrive and are enumerated too: a List<long> on a PostgreSQL host, and a bound
		// byte[] as an IN list's sole value (enumerated byte by byte)
		[Test, NonParallelizable]
		public void BoundCollectionsArriveAndAreCharged([Values("List", "Bytes")] string kind)
		{
			using var db = kind == "List" ? OfflineConnection("PostgreSQL") : CreateConnection();

			const int predicates = 100;
			const int elements   = 10_000;

			var data = kind == "List"
				? Serialize(SharedCollectionInLists(predicates, Enumerable.Range(0, elements).Select(static i => (long)i).ToList(), typeof(long)))
				: Serialize(SharedCollectionInLists(predicates, new byte[elements], typeof(byte)));

			// measured first: every element of every predicate's enumeration, so the value reached the server as the collection
			using (var measure = new BudgetProbe(long.MaxValue))
			{
				PrepareOnServer(db, data, SqlParameterValues.Empty);

				measure.UnitsAt("CollectionIteration").ShouldBe((long)predicates * elements);
			}

			using var probe = new BudgetProbe(predicates * elements / 2);

			Shouldly.Should.Throw<LinqToDBException>(() => PrepareOnServer(db, data, SqlParameterValues.Empty)).Message.ShouldContain("(CollectionIteration)");
		}

		// a bound array used as an array (PostgreSQL's = ANY) is passed as one parameter, never enumerated
		[Test]
		public void BoundArrayOperandIsNotIterated()
		{
			using var db = OfflineConnection("PostgreSQL");

			var ids   = new SqlParameter(new DbDataType(typeof(long[])), "ids", new long[1_000_000]);
			var query = new SelectQuery();

			query.Select.Add(new SqlExpression(new DbDataType(typeof(bool)), "{0} = ANY({1})", Precedence.Comparison, new SqlFragment("c"), ids));

			using var probe = new BudgetProbe(long.MaxValue);

			BuildOffline(db, new SqlSelectStatement(query));

			probe.UnitsAt("CollectionIteration").ShouldBe(0);
		}

		// a balanced decimal sum of RANDOM() calls: no column descriptor anywhere, and nothing to fold
		static ISqlExpression RandomDecimalTree(int leaves)
		{
			if (leaves == 1)
				return new SqlFunction(new DbDataType(typeof(decimal)), "RANDOM");

			var left = leaves / 2;

			return new SqlBinaryExpression(typeof(decimal), RandomDecimalTree(left), "+", RandomDecimalTree(leaves - left), Precedence.Additive);
		}

		static readonly PropertyInfo _columnDescriptorEntries = typeof(QueryHelper).GetProperty("ColumnDescriptorEntries", BindingFlags.NonPublic | BindingFlags.Static)!;

		// the IN list's tested expression is checked for a stored column once per predicate: once per item walked a 4,000-node
		// expression 2,000 times
		[Test, NonParallelizable]
		public void InListWalksItsTestedExpressionOnce()
		{
			using var db = CreateConnection();

			var query = new SelectQuery();

			query.Select.Add(new SqlValue(1));
			query.Where.SearchCondition.Predicates.Add(new SqlPredicate.InList(
				RandomDecimalTree(2000),
				null,
				false,
				new SqlParameter(new DbDataType(typeof(decimal[])), "list", Enumerable.Range(1, 2000).Select(static i => (decimal)i).ToArray())));

			// a process-wide counter, so the test runs alone
			var entries = new StrongBox<long>();

			_columnDescriptorEntries.SetValue(null, entries);

			try
			{
				BuildOffline(db, new SqlSelectStatement(query));
			}
			finally
			{
				_columnDescriptorEntries.SetValue(null, null);
			}

			entries.Value.ShouldBeLessThan(40_000);
		}

		// 2^28 paths took 1 min 49 s to 13 min on a walk without kept answers; with them a 40-level walk takes microseconds
		const int TypeWalkLevels = 40;

		// x_k reaches x_(k-1) twice through the arm each type walk takes when the first answer is empty: a walk that only
		// guards against cycles re-walks x_(k-1) from both, 2^k paths
		static ISqlExpression DoublingForTypeWalk(string walk, int levels)
		{
			switch (walk)
			{
				// a binary's descriptor is its first operand's, else its second's
				case "ColumnDescriptor":
				{
					ISqlExpression x = new SqlValue(new DbDataType(typeof(int)), null);

					for (var i = 0; i < levels; i++)
						x = new SqlBinaryExpression(typeof(int), x, "+", x, Precedence.Additive);

					return x;
				}

				// a column's suggestion is its expression's, else its set-operator branch column's
				case "SuggestDbDataType":
				{
					ISqlExpression x = new SqlValue(new DbDataType(typeof(int)), null);

					for (var i = 0; i < levels; i++)
					{
						var branch = new SelectQuery();
						branch.Select.AddNew(x);

						var query = new SelectQuery();
						var column = query.Select.AddNewColumn(x);
						query.SetOperators.Add(new SqlSetOperator(branch, SetOperation.UnionAll));

						x = column;
					}

					return x;
				}

				// a condition's type is its true value's, else its false value's
				default:
				{
					ISqlExpression x = new SqlValue(new DbDataType(typeof(int)), null);

					for (var i = 0; i < levels; i++)
						x = new SqlConditionExpression(SqlPredicate.True, x, x);

					return x;
				}
			}
		}

		static void WalkDoublingForTypeWalk(string walk, int levels)
		{
			var expression = DoublingForTypeWalk(walk, levels);

			switch (walk)
			{
				case "ColumnDescriptor":
					QueryHelper.GetColumnDescriptor(expression).ShouldBeNull();
					break;
				case "SuggestDbDataType":
					QueryHelper.SuggestDbDataType(expression).ShouldBeNull();
					break;
				default:
					QueryHelper.GetDbDataType(expression, MappingSchema.Default).SystemType.ShouldBe(typeof(int));
					break;
			}
		}

		// 12 levels: 4,096 paths, quick with or without the kept answers
		[Test]
		public void TypeWalksOverSharedSubexpressionsAnswer([Values("ColumnDescriptor", "SuggestDbDataType", "DbDataType")] string walk)
		{
			WalkDoublingForTypeWalk(walk, 12);
		}

		[Test, SkipCI, Performance]
		public void TypeWalksOverSharedSubexpressionsAreLinear([Values("ColumnDescriptor", "SuggestDbDataType", "DbDataType")] string walk)
		{
			var stopwatch = Stopwatch.StartNew();

			WalkDoublingForTypeWalk(walk, TypeWalkLevels);

			// 2^40 paths on a walk without a memo; a memoized one answers in microseconds
			stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
		}

		sealed class TypedRow
		{
			[Column]                              public int     IntValue  { get; set; }
			[Column]                              public long    LongValue { get; set; }
			[Column(DataType = DataType.NVarChar)] public string? Unicode   { get; set; }
			[Column(DataType = DataType.VarChar)]  public string? Ansi      { get; set; }
		}

		static SqlField TypedField(string member) =>
			new SqlTable(MappingSchema.Default.GetEntityDescriptor(typeof(TypedRow))).FindFieldByMemberName(member)!;

		// a CTE field whose column is built afterwards, from the reference to the field itself or to another one
		static (SqlCteField field, SqlCteTableField reference) CteFieldOf(Type type)
		{
			var field = new SqlCteField(new DbDataType(type), "f");

			return (field, new SqlCteTableField(field));
		}

		static readonly PropertyInfo _verifyTypeWalkAnswers = typeof(QueryHelper).GetProperty("VerifyTypeWalkAnswers", BindingFlags.NonPublic | BindingFlags.Static)!;

		// every type walk also walked keeping no answers, a difference throwing: the kept answers change no result
		static T WithVerifiedTypeWalks<T>(Func<T> walk)
		{
			_verifyTypeWalkAnswers.SetValue(null, true);

			try
			{
				return walk();
			}
			finally
			{
				_verifyTypeWalkAnswers.SetValue(null, false);
			}
		}

		static void WalkAllTypes(ISqlExpression expression)
		{
			QueryHelper.GetColumnDescriptor(expression);
			QueryHelper.GetColumnDescriptorForTyping(expression);
			QueryHelper.SuggestDbDataType(expression);
			QueryHelper.GetDbDataType(expression, MappingSchema.Default);
		}

		// shapes where a cycle decides the answer: an answer that met a cut is not kept, so each path computes its own, as a
		// walk keeping no answers does; the expected values are what that walk gives
		[Test, NonParallelizable]
		public void AnswersThatMetACycleAreNotKept([Values("TwoFields", "OffThenOnCycle", "SetOperatorCycle")] string shape)
		{
			switch (shape)
			{
				// A = B + int, B = COALESCE(A, long): through A first, B's answer is the long (A is on the path) and A has none
				// (its type is not long); through B, A's answer is the int, and so is B's
				case "TwoFields":
				{
					var (fieldA, refA) = CteFieldOf(typeof(int));
					var (fieldB, refB) = CteFieldOf(typeof(int));
					var intValue       = TypedField(nameof(TypedRow.IntValue));

					fieldA.Column = new SelectQuery().Select.AddNewColumn(new SqlBinaryExpression(typeof(int), refB, "+", intValue, Precedence.Additive));
					fieldB.Column = new SelectQuery().Select.AddNewColumn(new SqlCoalesceExpression(refA, TypedField(nameof(TypedRow.LongValue))));

					var root = new SqlConcatExpression(true, refA, refB);

					WithVerifiedTypeWalks(() => QueryHelper.GetColumnDescriptor(root)).ShouldBeSameAs(intValue.ColumnDescriptor);
					WithVerifiedTypeWalks(() => { WalkAllTypes(root); return 0; });
					break;
				}

				// X = COALESCE(A, nvarchar), A = COALESCE(X, varchar): reached directly, X answers the varchar (A meets X on the
				// path); reached through A, X answers the nvarchar, which a typing walk of a concatenation takes
				case "OffThenOnCycle":
				{
					var (fieldA, refA) = CteFieldOf(typeof(string));
					var unicode        = TypedField(nameof(TypedRow.Unicode));

					var columnX = new SelectQuery().Select.AddNewColumn(new SqlCoalesceExpression(refA, unicode));

					fieldA.Column = new SelectQuery().Select.AddNewColumn(new SqlCoalesceExpression(columnX, TypedField(nameof(TypedRow.Ansi))));

					var root = new SqlConcatExpression(true, columnX, refA);

					WithVerifiedTypeWalks(() => QueryHelper.GetColumnDescriptorForTyping(root)).ShouldBeSameAs(unicode.ColumnDescriptor);
					WithVerifiedTypeWalks(() => { WalkAllTypes(root); return 0; });
					break;
				}

				// a set-operator branch column that is the column itself
				default:
				{
					var query  = new SelectQuery();
					var column = query.Select.AddNewColumn(new SqlValue(new DbDataType(typeof(int)), null));
					var branch = new SelectQuery();

					branch.Select.AddNew(column);
					query.SetOperators.Add(new SqlSetOperator(branch, SetOperation.UnionAll));

					WithVerifiedTypeWalks(() => QueryHelper.GetColumnDescriptor(column)).ShouldBeNull();
					WithVerifiedTypeWalks(() => { WalkAllTypes(column); return 0; });
					break;
				}
			}
		}

		// above a cycle every answer met a cut, so none is kept and a doubling chain stays 2^n paths; each crossing of the
		// cycle's link is charged, so under a request budget the walk stops
		[Test]
		public void TypeWalkOverACycleIsBoundedByTheBudget()
		{
			var (field, reference) = CteFieldOf(typeof(int));

			field.Column = new SelectQuery().Select.AddNewColumn(new SqlCoalesceExpression(reference, new SqlValue(new DbDataType(typeof(int)), null)));

			ISqlExpression x = reference;

			for (var i = 0; i < 30; i++)
				x = new SqlBinaryExpression(typeof(int), x, "+", x, Precedence.Additive);

			// stopped after 100,000 crossings; without the charge the walk runs its 2^30 paths
			using var probe = new BudgetProbe(100_000);

			Shouldly.Should.Throw<LinqToDBException>(() => QueryHelper.GetColumnDescriptor(x)).Message.ShouldContain("(CutEdgeArrival)");
		}

		// a recursive CTE of k fields: the anchor all NULL, each recursive column the sum of the other fields, and a level
		// field that ends the recursion; every column-descriptor answer is empty, so a walk from a result column enumerates
		// the simple paths through the fields, about (k-1)!
		static SqlSelectStatement FieldCycleCte(int fields)
		{
			var cte    = new CteClause(null, typeof(LocalEntity), isRecursive: true, "CTE_CYCLE");
			var anchor = new SelectQuery();
			var member = new SelectQuery();
			var source = new SqlCteTable(cte, typeof(LocalEntity));
			var refs   = new SqlCteTableField[fields + 1];

			for (var i = 0; i <= fields; i++)
			{
				var field = new SqlCteField(new DbDataType(typeof(int)), i < fields ? FormattableString.Invariant($"f{i}") : "lvl");

				cte.Fields.Add(field);
				source.Add(refs[i] = new SqlCteTableField(field));
			}

			for (var i = 0; i < fields; i++)
				anchor.Select.AddNew(new SqlValue(new DbDataType(typeof(int)), null));

			anchor.Select.AddNew(new SqlValue(0));

			member.From.Table(source, "r");

			for (var i = 0; i < fields; i++)
			{
				ISqlExpression? sum = null;

				for (var j = 0; j < fields; j++)
					if (j != i)
						sum = sum == null ? refs[j] : new SqlBinaryExpression(typeof(int), sum, "+", refs[j], Precedence.Additive);

				member.Select.AddNew(sum!);
			}

			member.Select.AddNew(new SqlBinaryExpression(typeof(int), refs[fields], "+", new SqlValue(1), Precedence.Additive));
			member.Where.SearchCondition.Add(new SqlPredicate.ExprExpr(refs[fields], SqlPredicate.Operator.Less, new SqlValue(3), null));

			anchor.SetOperators.Add(new SqlSetOperator(member, SetOperation.UnionAll));
			cte.Body = anchor;

			for (var i = 0; i <= fields; i++)
				cte.Fields[i].Column = anchor.Select.Columns[i];

			var result = new SqlCteTable(cte, typeof(LocalEntity));
			var query  = new SelectQuery();

			query.From.Table(result, "c");

			for (var i = 0; i < fields; i++)
			{
				var reference = new SqlCteTableField(cte.Fields[i]);

				result.Add(reference);
				query.Select.AddNew(reference);
			}

			query.Select.Take(10, null);

			var with = new SqlWithClause();
			with.Clauses.Add(cte);

			return new SqlSelectStatement(query) { With = with };
		}

		// the result-type step after execution walks each result column through the field cycle; it runs under the request
		// budget, where each crossing of a cycle link is charged (with no budget, measured end to end: 0.6 to 3 s at 8
		// fields, 6 s at 9, 52 s at 10)
		[Test]
		public async Task ResultTypeWalkOverACycleIsChargedToTheRequest()
		{
			using var db = CreateConnection();

			var data = Serialize(FieldCycleCte(12));

			// the preparation alone: its type walks do not follow the cycle and its nullability walks stay polynomial (a column
			// guards only its own walk path, so the crossings grow about cubically: 765 at 6 fields, 5,696 at 12), so it stays small
			long prepared;

			using (var probe = new BudgetProbe(long.MaxValue))
			{
				PrepareOnServer(db, data, probe: probe);

				prepared = probe.Used;

				probe.UnitsAt("CutEdgeArrival").ShouldBeLessThan(10_000);
				prepared.ShouldBeLessThan(100_000);
			}

			// so only the result-type step can cross this limit; the service's own preparation charges more than this one
			// (at 1.1 times it crossed in GetCommand), the cycle walk vastly more
			var service = new SchemaService(null) { TrustedClient = true, MaxRequestWork = checked((int)(prepared * 2)) };
			var run     = Task.Run(() => service.ExecuteReaderAsync(null, data));

			// a ceiling, not a speed bound: the unbounded walk takes hours at 12 fields
			((IAsyncResult)run).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(60)).ShouldBeTrue();

			var failure = await Shouldly.Should.ThrowAsync<LinqToDBException>(run);

			failure.Message.ShouldContain("(CutEdgeArrival)");
			failure.StackTrace!.ShouldContain("GetResultFieldType");
		}

		// a CTE field's column is a delayed link, not a read edge, so a column reached only through it is outside the
		// request's expanded size: here a column of a query nothing else reads, topped by a shared doubling sum. The client
		// serializer writes only what the statement reaches, so the query is serialized as a second CTE's body and that CTE
		// is then dropped from the WITH list.
		static string CteColumnTowerRequest(int depth)
		{
			var cte  = new CteClause(null, typeof(LocalEntity), isRecursive: false, "CTE_TOWER");
			var body = new SelectQuery();

			body.Select.AddNew(new SqlValue(1));
			cte.Body = body;

			var detached = new SelectQuery();
			detached.Select.AddNew(NestedSum(depth));

			var decoy = new CteClause(detached, typeof(LocalEntity), isRecursive: false, "CTE_DECOY");
			decoy.Fields.Add(new SqlCteField(new DbDataType(typeof(int)), "f0") { Column = detached.Select.Columns[0] });

			var field = new SqlCteField(new DbDataType(typeof(int)), "f0") { Column = detached.Select.Columns[0] };
			cte.Fields.Add(field);

			var result    = new SqlCteTable(cte, typeof(LocalEntity));
			var reference = new SqlCteTableField(field);
			var query     = new SelectQuery();

			result.Add(reference);
			query.From.Table(result, "c");
			query.Select.AddNew(reference);

			// the decoy first: the serializer writes a column met through a CTE field without its expression
			var with = new SqlWithClause();
			with.Clauses.Add(decoy);
			with.Clauses.Add(cte);

			var withType = ((int)QueryElementType.WithClause).ToString(CultureInfo.InvariantCulture);
			var lines    = Serialize(new SqlSelectStatement(query) { With = with }).Split('\n');
			var dropped  = 0;

			for (var i = 0; i < lines.Length; i++)
			{
				// index, element type, clause count, clause indexes
				var tokens = lines[i].Split(' ');

				if (tokens.Length == 5 && tokens[1] == withType && tokens[2] == "2")
				{
					lines[i] = string.Join(" ", tokens[0], tokens[1], "1", tokens[4]);
					dropped++;
				}
			}

			dropped.ShouldBe(1);

			return ShareRightOperands(string.Join("\n", lines), depth);
		}

		[Test]
		public async Task CteFieldColumnTowerIsChargedToTheRequest([Values] bool trusted)
		{
			var service = new SchemaService(null) { TrustedClient = trusted, MaxRequestWork = 100_000 };
			var data    = CteColumnTowerRequest(40);
			var run     = Task.Run(() => service.ExecuteReaderAsync(null, data));

			// a ceiling, not a speed bound: 2^40 nodes for an uncharged walk
			((IAsyncResult)run).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(60)).ShouldBeTrue();

			var failure = await FailureOf(run);

			if (trusted)
			{
				failure.ShouldBeOfType<LinqToDBException>();
				failure.Message.ShouldContain(nameof(LinqService.MaxRequestWork));
			}
			else
			{
				failure.ShouldBeOfType<RemoteRequestRejectedException>()
					.Rejections[0].Reason
					.ShouldBe(RemoteRejectionReason.RequestTooComplex);
			}
		}

		static async Task<Exception?> FailureOf(Task run)
		{
			try
			{
				await run;
				return null;
			}
			catch (Exception ex)
			{
				return ex;
			}
		}

#if NET
		// the kept answers are allocated on the first element with a second child: a plain chain allocates no more than a
		// walk keeping no answers
		[Test]
		public void PlainChainAllocatesNoKeptAnswers()
		{
			ISqlExpression chain = TypedField(nameof(TypedRow.IntValue));

			for (var i = 0; i < 40; i++)
				chain = new SelectQuery().Select.AddNewColumn(chain);

			var walkType = typeof(QueryHelper).Assembly.GetType("LinqToDB.Internal.SqlQuery.TypeWalk`1", true)!.MakeGenericType(typeof(ColumnDescriptor));
			var walkOf   = typeof(QueryHelper).GetMethod("GetColumnDescriptor", BindingFlags.NonPublic | BindingFlags.Static, [typeof(ISqlExpression), walkType, typeof(bool)])!;

			long Allocated(bool keepsNoAnswers)
			{
				var walk = Activator.CreateInstance(walkType)!;
				walkType.GetProperty("KeepsNoAnswers")!.SetValue(walk, keepsNoAnswers);

				var before = GC.GetAllocatedBytesForCurrentThread();

				walkOf.Invoke(null, [chain, walk, false]);

				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			// warm-up
			Allocated(false);
			Allocated(true);

			Allocated(false).ShouldBeLessThanOrEqualTo(Allocated(true));
		}
#endif

		const int LikePredicates = 2000;

		// Contains predicates over one shared bound parameter: the convert pass evaluates the pattern, escapes it and adds
		// the wildcards once per predicate, a new copy each time
		static SqlSelectStatement SharedPatternSearches(int predicates, int patternLength)
		{
			var pattern = new SqlParameter(new DbDataType(typeof(string)), "p", new string('x', patternLength));
			var query   = new SelectQuery();

			query.Select.Add(new SqlValue(1));

			// distinct operands, so no two predicates are merged
			for (var i = 0; i < predicates; i++)
				query.Where.EnsureConjunction().Add(new SqlPredicate.SearchString(
					new SqlExpression(new DbDataType(typeof(string)), "c" + i.ToString(CultureInfo.InvariantCulture), Precedence.Primary),
					false,
					pattern,
					SqlPredicate.SearchString.SearchKind.Contains,
					new SqlValue(false)));

			return new SqlSelectStatement(query);
		}

		[Test, NonParallelizable]
		public void LikePatternCopiesAreCharged([Values("SQLite", "Access")] string provider)
		{
			using var db = provider == "SQLite"
				? CreateConnection()
				: new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(AccessVersion.Ace, AccessProvider.OleDb), "Data Source=offline"));

			const long limit = 1_000_000;

			// control: the same predicates over a short pattern
			using (new BudgetProbe(limit))
				PrepareOnServer(db, Serialize(SharedPatternSearches(LikePredicates, 10)), SqlParameterValues.Empty);

			var data = Serialize(SharedPatternSearches(LikePredicates, 1_000_000));

			using var probe = new BudgetProbe(limit);

			Shouldly.Should.Throw<LinqToDBException>(() => PrepareOnServer(db, data, SqlParameterValues.Empty)).Message.ShouldContain("(LikeCopy)");
		}

		// a flat concatenation of literals folds into one literal: built once, and charged by the length it appends
		[Test, NonParallelizable]
		public void ConcatenationFoldIsLinearAndCharged()
		{
			using var db = CreateConnection();

			const int operands      = 500;
			const int literalLength = 65_536;

			var literal = new SqlValue(new DbDataType(typeof(string)), new string('x', literalLength));
			var data    = Serialize(SelectOf(new SqlConcatExpression(true, Enumerable.Repeat<ISqlExpression>(literal, operands).ToArray())));

			long fold, beforeRender;

			// linear: the run used to be rebuilt for every literal (pending + s, 8 GB of copies at this size)
			using (var measure = new BudgetProbe(long.MaxValue))
			{
				PrepareOnServer(db, data);

				fold = measure.UnitsAt("ConcatFold");
				fold.ShouldBe(operands * literalLength / 64L);

				beforeRender = measure.Used - fold - measure.UnitsAt("BufferDelta") - measure.UnitsAt("BufferSwap");
			}

			// half the fold over everything else: the fold is what crosses the limit
			using var probe = new BudgetProbe(beforeRender + fold / 2);

			Shouldly.Should.Throw<LinqToDBException>(() => PrepareOnServer(db, data)).Message.ShouldContain("(ConcatFold)");
		}

		static readonly MethodInfo _elementName = typeof(QueryHelper).Assembly.GetType("LinqToDB.Internal.SqlQuery.QueryElementName", true)!.GetMethod("Of")!;

		// every exception message on the server path names its element through one helper: the kind, and a table's or a
		// column's name and source id, never the element rendered - at the top of a 30,000-level chain, as at the top of a leaf
		[Test]
		public void ElementNamesInMessagesDoNotRenderTheElement([Values("Expression", "Column", "Query", "Field", "Table")] string kind)
		{
			ISqlExpression chain = new SqlFragment("x");

			for (var i = 0; i < 30_000; i++)
				chain = new SqlBinaryExpression(typeof(int), chain, "+", new SqlFragment("x"), Precedence.Additive);

			var table  = new SqlTable(MappingSchema.Default.GetEntityDescriptor(typeof(TypedRow)));
			var query  = new SelectQuery();
			var column = query.Select.AddNewColumn(chain);

			IQueryElement element = kind switch
			{
				"Expression" => chain,
				"Column"     => column,
				"Query"      => query,
				"Field"      => table.FindFieldByMemberName(nameof(TypedRow.IntValue))!,
				_            => table,
			};

			var name = (string)_elementName.Invoke(null, [element])!;

			name.Length.ShouldBeLessThan(100);
			name.ShouldNotContain("x +");

			switch (kind)
			{
				case "Expression": name.ShouldBe("SqlBinaryExpression"); break;
				case "Column":     name.ShouldStartWith("column '");     break;
				case "Query":      name.ShouldStartWith("SqlQuery #");   break;
				case "Field":      name.ShouldStartWith("field 'IntValue' of table '"); break;
				default:           name.ShouldStartWith("table '");      break;
			}
		}

		static ISqlExpression DeepFragmentChain(int levels)
		{
			ISqlExpression chain = new SqlFragment("x");

			for (var i = 0; i < levels; i++)
				chain = new SqlBinaryExpression(typeof(int), chain, "+", new SqlFragment("x"), Precedence.Additive);

			return chain;
		}

		static void ShouldName(Exception failure, string named)
		{
			failure.Message.ShouldContain(named);
			failure.Message.Length.ShouldBeLessThan(300);
			failure.Message.ShouldNotContain("x +");
		}

		static void Finalize(DataConnection db, SqlStatement statement) =>
			db.DataProvider.GetSqlOptimizer(db.Options).Finalize(db.MappingSchema, statement, db.Options);

		static SqlUpdateStatement UpdateOf(SqlTable table, SqlSetExpression setter)
		{
			var update = new SqlUpdateStatement(new SelectQuery());

			update.SelectQuery.From.Table(table, "t");
			update.Update.Table = table;
			update.Update.Items.Add(setter);

			return update;
		}

		// each exception message of the server path that interpolated an element now names it; the element is made deep
		// where the site's input can be, so that rendering it would show. Not reachable from a statement, so not here: the
		// row-setter rewrite's message (FlattenRowConstructors refuses the same setters first), the visitor's replaced-twice
		// message (an invariant of the visitor itself), and the builder's three "should have an alias" messages (on SQLite an
		// unnamed table still renders as a quoted name, and a sub-query without an alias is refused by the physical-name
		// lookup before the check)
		[Test]
		public void ServerPathMessagesNameTheElement([Values(
			"StatementTableNotFound", "QueryTableNotFound", "CteFieldTableNotFound", "FlattenRowSetter", "UpdateColumn")] string site)
		{
			var table     = new SqlTable(MappingSchema.Default.GetEntityDescriptor(typeof(TypedRow)));
			var intValue  = table.FindFieldByMemberName(nameof(TypedRow.IntValue))!;
			var longValue = table.FindFieldByMemberName(nameof(TypedRow.LongValue))!;

			switch (site)
			{
				// a field of a table the statement does not contain
				case "StatementTableNotFound":
				case "QueryTableNotFound":
				case "CteFieldTableNotFound":
				{
					var query = new SelectQuery();

					query.Select.Add(site == "CteFieldTableNotFound" ? new SqlCteTableField(new SqlCteField(new DbDataType(typeof(int)), "f")) { Table = table } : intValue);

					var ensure = typeof(QueryHelper).GetMethod("EnsureFindTables", BindingFlags.NonPublic | BindingFlags.Static, [site == "QueryTableNotFound" ? typeof(SelectQuery) : typeof(SqlStatement)])!;

					var failure = Shouldly.Should.Throw<TargetInvocationException>(() => ensure.Invoke(null, [site == "QueryTableNotFound" ? query : new SqlSelectStatement(query)]));

					ShouldName(failure.InnerException!, "The table 'TypedRow'");
					break;
				}

				// UPDATE t SET (a, b) = 5 on a provider that flattens row setters
				case "FlattenRowSetter":
				{
					using var db = IdentityConnection("Firebird");

					ShouldName(
						Shouldly.Should.Throw<LinqToDBException>(() => Finalize(db, UpdateOf(table, new SqlSetExpression(new SqlRowExpression([intValue, longValue]), new SqlValue(5))))),
						"Cannot flatten row setter for SqlRow");
					break;
				}

				// a setter whose target is a column over a deep expression, which names no field
				default:
				{
					using var db = IdentityConnection("Firebird");

					var joined = new SqlTable(MappingSchema.Default.GetEntityDescriptor(typeof(TypedRow)));
					var update = new SqlUpdateStatement(new SelectQuery());

					update.SelectQuery.From.Table(table, "t");
					update.SelectQuery.From.Tables[0].Joins.Add(new SqlJoinedTable(JoinType.Inner, new SqlTableSource(joined, "j"), false, new SqlSearchCondition()));

					var column = update.SelectQuery.Select.AddNewColumn(DeepFragmentChain(1_000));

					update.Update.Table = table;
					update.Update.Items.Add(new SqlSetExpression(column, new SqlValue(1)));

					ShouldName(Shouldly.Should.Throw<InvalidOperationException>(() => Finalize(db, update)), "cannot be used for update field");
					break;
				}
			}
		}

		// an error message names the element: rendering a shared tree into it would cost as much as the tree's expansion
		[Test]
		public void EvaluationErrorDoesNotRenderTheExpression()
		{
			var failure = Shouldly.Should.Throw<LinqToDBException>(() => SharedOpaqueSum(12).EvaluateExpression(new EvaluationContext()));

			failure.Message.ShouldNotContain("x + x");
			failure.Message.Length.ShouldBeLessThan(200);
		}

		[Test]
		public void TableNotFoundErrorDoesNotRenderTheColumn()
		{
			// a column of a query the statement does not contain
			var detached = new SelectQuery();
			var column   = detached.Select.AddNewColumn(SharedOpaqueSum(12));

			var query = new SelectQuery();
			query.Select.Add(column);

			using var db = CreateConnection();

			var provider     = db.DataProvider;
			var sqlOptimizer = provider.GetSqlOptimizer(db.Options);

			var optimizationContext = new OptimizationContext(
				new EvaluationContext(),
				db.Options,
				provider.SqlProviderFlags,
				provider.MappingSchema,
				new SqlExpressionOptimizerVisitor(false),
				sqlOptimizer.CreateConvertVisitor(false),
				sqlOptimizer.CreateSqlExpressionFactory(provider.MappingSchema, db.Options),
				false,
				static () => NoopQueryParametersNormalizer.Instance);

			var failure = Shouldly.Should.Throw<LinqToDBException>(() => provider
				.CreateSqlBuilder(provider.MappingSchema, db.Options)
				.BuildSql(new SqlSelectStatement(query), new StringBuilder(), optimizationContext, new AliasesContext(), null, 0));

			failure.Message.ShouldContain("Table not found");
			failure.Message.ShouldNotContain("x + x");
			failure.Message.Length.ShouldBeLessThan(200);
		}

		[Test]
		public async Task MappingAssemblyAddedAfterARequestTakesEffect()
		{
			var service = new SchemaService(null);
			var data    = Serialize(SelectOf(new SqlExpression(new DbDataType(typeof(int)), MappingAssemblyText, One)));

			(await IsRejected(service, data))
				.ShouldBeTrue();

			service.MappingAssemblies.Add(_thisAssembly);

			(await IsRejected(service, data))
				.ShouldBeFalse();

			service.MappingAssemblies.Remove(_thisAssembly);

			(await IsRejected(service, data))
				.ShouldBeTrue();
		}

		[Test]
		public async Task ScalarTypeRegisteredAfterARequestTakesEffect()
		{
			var schema  = new MappingSchema();
			var service = new SchemaService(schema);
			var data    = Serialize(SelectOf(new SqlValue(new DbDataType(typeof(int)), new UnregisteredStruct())));

			service.MappingAssemblies.Add(_thisAssembly);

			(await IsRejected(service, data))
				.ShouldBeTrue();

			schema.AddScalarType(typeof(UnregisteredStruct));

			(await IsRejected(service, data))
				.ShouldBeFalse();
		}

		[Test]
		public async Task SharedPolicyCacheIsBounded()
		{
			var service = new SchemaService(null);
			var data    = Serialize(SelectOf(One));
			var count   = typeof(LinqService).GetProperty("SharedPolicyCount", BindingFlags.Instance | BindingFlags.NonPublic)!;

			// a schema per request, as some hosts build them
			for (var i = 0; i < 100; i++)
			{
				var schema = new MappingSchema();

				schema.SetConvertExpression<int, MarkerScalar>(v => new MarkerScalar());
				service.Schema = schema;

				await IsRejected(service, data);
			}

			((int)count.GetValue(service)!)
				.ShouldBeLessThanOrEqualTo(64);
		}

		sealed class MarkerScalar;

		static string NestedListName(int depth) => string.Concat(Enumerable.Repeat("System.Collections.Generic.List`1[[", depth)) + "System.Int32" + string.Concat(Enumerable.Repeat("]]", depth));

		[Test]
		public void DeeplyNestedTypeNameIsNotResolved()
		{
			using var db = CreateConnection();

			var policy = RemoteQueryPolicy.Create(db, [], null);

			// control: the same shape, shallower, resolves
			policy
				.TryResolveName(NestedListName(2), out _)
				.ShouldBeTrue();

			policy
				.TryResolveName(NestedListName(9), out _)
				.ShouldBeFalse();
		}

		[Test, NonParallelizable]
		public void OverlongTypeNameNeverReachesTypeResolver()
		{
			using var db = CreateConnection();

			var seen  = new List<string>();
			var saved = LinqService.TypeResolver;

			try
			{
				LinqService.TypeResolver = name =>
				{
					lock (seen)
						seen.Add(name);
					return null;
				};

				var policy = RemoteQueryPolicy.Create(db, [], null);

				// control: an unresolved name of ordinary length is offered to the host's resolver
				policy
					.TryResolveName("MARKER_TYPE", out _)
					.ShouldBeFalse();
				policy
					.TryResolveName(new string('A', 2000), out _)
					.ShouldBeFalse();
			}
			finally
			{
				LinqService.TypeResolver = saved;
			}

			seen.ShouldBe(["MARKER_TYPE"]);
		}

		const string MappingAssemblyText = "MAPPING_ASSEMBLY_TEXT({0})";

		/// <summary>The catalog this test assembly contributes when a host lists it in <c>MappingAssemblies</c>.</summary>
		public sealed class MappingAssemblyCatalog : ISqlTextCatalog
		{
			public IReadOnlyList<SqlTextItem> Items { get; } = [new(SqlTextKind.Expression, MappingAssemblyText, null, nameof(RemoteQueryValidatorTests), false)];
		}

		[Test]
		public void MappingAssemblyCatalogContributesEntries()
		{
			using var db = CreateConnection();

			var statement = SelectOf(new SqlExpression(new DbDataType(typeof(int)), MappingAssemblyText, One));

			RoundTrip(db, statement, RemoteQueryPolicy.Create(db, [_thisAssembly], null));

			// without the assembly its catalog is not consulted: the text fails closed, and the exception names the provider
			var exception = RejectedUnlessTrusted(db, statement, RemoteQueryPolicy.Create(db, [], null))!;

			exception.Rejections[0].Reason.ShouldBe(RemoteRejectionReason.TextNotInCatalog);
			exception.Provider.ShouldBe(db.DataProvider.Name);
		}

		const string SecondMappingAssemblyText = "SECOND_MAPPING_ASSEMBLY_TEXT({0})";

		/// <summary>A second catalog of this test assembly, as a generated catalog beside a hand-written one would be.</summary>
		public sealed class SecondMappingAssemblyCatalog : ISqlTextCatalog
		{
			public IReadOnlyList<SqlTextItem> Items { get; } = [new(SqlTextKind.Expression, SecondMappingAssemblyText, null, nameof(RemoteQueryValidatorTests), false)];
		}

		[Test]
		public void EveryCatalogOfAnAssemblyContributesEntries()
		{
			using var db = CreateConnection();

			var policy = RemoteQueryPolicy.Create(db, [_thisAssembly], null);

			RoundTrip(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)), MappingAssemblyText,       One)), policy);
			RoundTrip(db, SelectOf(new SqlExpression(new DbDataType(typeof(int)), SecondMappingAssemblyText, One)), RemoteQueryPolicy.Create(db, [_thisAssembly], null));
		}

		// Every text-bearing member of every query element, with how an untrusted request's value is handled.
		// A member added later is not in this list and fails the guard below until someone records its disposition.
		static readonly string[] _textMemberDispositions =
		[
			"LinqToDB.Internal.SqlQuery.CteClause.Name: identifier shape",
			"LinqToDB.Internal.SqlQuery.QueryElement.DebugText: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SelectQuery.QueryName: identifier shape",
			"LinqToDB.Internal.SqlQuery.SelectQuery.SqlText: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlBinaryExpression.Operation: closed operator set, else Operator catalog text",
			"LinqToDB.Internal.SqlQuery.SqlBinaryExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlCaseExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlCaseExpression._dataType: backs Type",
			"LinqToDB.Internal.SqlQuery.SqlCastExpression.ToType: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlCastExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlColumn.Alias: identifier shape, else dropped; * admitted",
			"LinqToDB.Internal.SqlQuery.SqlColumn.RawAlias: identifier shape, else dropped; * admitted",
			"LinqToDB.Internal.SqlQuery.SqlComment.Lines: only SqlStatement.Tag holds a comment; BuildSqlComment removes every delimiter",
			"LinqToDB.Internal.SqlQuery.SqlCreateTableStatement.StatementFooter: StatementFooter catalog text",
			"LinqToDB.Internal.SqlQuery.SqlCreateTableStatement.StatementHeader: StatementHeader catalog text",
			"LinqToDB.Internal.SqlQuery.SqlCteField.Name: identifier shape",
			"LinqToDB.Internal.SqlQuery.SqlCteField.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlCteTable.Alias: identifier shape",
			"LinqToDB.Internal.SqlQuery.SqlCteTable.SqlText: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlCteTable.TableName: derived from the checked CteClause, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlCteTableField.Name: derived from the checked SqlCteField, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlCteTableField.Type: derived from the checked SqlCteField, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlDefaultValueExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlExpression.Expr: Expression catalog text",
			"LinqToDB.Internal.SqlQuery.SqlExtendedFunction.FunctionName: Function catalog text",
			"LinqToDB.Internal.SqlQuery.SqlExtendedFunction.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlField.CreateFormat: rejected",
			"LinqToDB.Internal.SqlQuery.SqlField.PhysicalName: mapped name for a mapped table, else identifier shape",
			"LinqToDB.Internal.SqlQuery.SqlFieldBase.Name: on the wire for SqlField but never rendered, PhysicalName is",
			"LinqToDB.Internal.SqlQuery.SqlFieldBase.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlFragment.Expr: Fragment catalog text",
			"LinqToDB.Internal.SqlQuery.SqlFunction.Name: Function catalog text",
			"LinqToDB.Internal.SqlQuery.SqlIntervalDifferenceExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlIntervalExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlIntervalPartExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlMergeStatement.Hint: MergeHint catalog text",
			"LinqToDB.Internal.SqlQuery.SqlObjectNameExpression.Name: element not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlParameter.Name: identifier shape, else renamed to it",
			"LinqToDB.Internal.SqlQuery.SqlParameter.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlParameterizedExpressionBase.ExprOrName: base of SqlExpression.Expr and SqlFunction.Name",
			"LinqToDB.Internal.SqlQuery.SqlParameterizedExpressionBase.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlPredicate+Like.FunctionName: Function catalog text",
			"LinqToDB.Internal.SqlQuery.SqlQueryExtension.Arguments: per-builder argument roles",
			"LinqToDB.Internal.SqlQuery.SqlQueryExtension.Configuration: matched against the provider, never rendered",
			"LinqToDB.Internal.SqlQuery.SqlRawSqlTable.SQL: RawSqlTable catalog text",
			"LinqToDB.Internal.SqlQuery.SqlRawSqlTable.SqlText: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlStatement.DebugSqlText: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlStatement.SqlText: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlTable.Alias: identifier shape, else dropped",
			"LinqToDB.Internal.SqlQuery.SqlTable.Expression: TableExpression catalog text",
			"LinqToDB.Internal.SqlQuery.SqlTable.ID: matched by table hints, never rendered",
			"LinqToDB.Internal.SqlQuery.SqlTable.NameForLogging: computed, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlTable.TableName: each part differing from the mapping is TableName catalog text",
			"LinqToDB.Internal.SqlQuery.SqlTable._fieldsLookup: lookup over the checked fields",
			"LinqToDB.Internal.SqlQuery.SqlTableLikeSource.Name: derived, not on the wire",
			"LinqToDB.Internal.SqlQuery.SqlTableSource.Alias: identifier shape, else dropped",
			"LinqToDB.Internal.SqlQuery.SqlTableSource.RawAlias: identifier shape, else dropped; $ and $F admitted",
			"LinqToDB.Internal.SqlQuery.SqlTableSource._alias: backs Alias",
			"LinqToDB.Internal.SqlQuery.SqlTemporalArithmeticExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlUnaryExpression.Type: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.Internal.SqlQuery.SqlValue.ValueType: DbDataType, DbType shape in ReadDbDataType",
			"LinqToDB.SqlQuery.SqlDataType.Type: DbDataType, DbType shape in ReadDbDataType",
		];

		static bool IsTextBearing(Type type)
		{
			type = Nullable.GetUnderlyingType(type) ?? type;

			if (type == typeof(string) || type == typeof(DbDataType) || type == typeof(SqlObjectName))
				return true;

			return type
				.GetInterfaces()
				.Concat([type])
				.Any(static i => i.IsGenericType
				&& (i.GetGenericTypeDefinition() == typeof(IEnumerable<>) && i.GetGenericArguments()[0] == typeof(string)
				 || i.GetGenericTypeDefinition() == typeof(IDictionary<,>) && i.GetGenericArguments()[0] == typeof(string)
				 || i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>) && i.GetGenericArguments()[0] == typeof(string)));
		}

		[Test]
		public void EveryTextBearingMemberHasADisposition()
		{
			const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

			var actual = typeof(DataOptions).Assembly.GetTypes()
				.Where(static t => typeof(IQueryElement).IsAssignableFrom(t) && !t.IsInterface)
				.SelectMany(t => t.GetFields(flags).Where(static f => f.Name[0] != '<').Select(static f => (Member: (MemberInfo)f, Type: f.FieldType))
					.Concat(t.GetProperties(flags).Select(static p => (Member: (MemberInfo)p, Type: p.PropertyType)))
					.Where(m => IsTextBearing(m.Type))
					.Select(m => $"{t.FullName}.{m.Member.Name}"))
				.Distinct()
				.OrderBy(static n => n, StringComparer.Ordinal)
				.ToList();

			var recorded = _textMemberDispositions
				.Select(static d => d.Split(':')[0])
				.ToList();

			// QueryElement.DebugText exists in a Debug build of the library only
			if (typeof(QueryElement).GetProperty("DebugText") == null)
				recorded.Remove("LinqToDB.Internal.SqlQuery.QueryElement.DebugText");

			actual
				.Except(recorded)
				.ShouldBeEmpty("text-bearing members without a disposition");
			recorded
				.Except(actual)
				.ShouldBeEmpty("dispositions for members that no longer exist");
		}

		[Test]
		public void UnregisteredStructIsRejectedUntilRegistered()
		{
			var schema = new MappingSchema();

			using (var db = CreateConnection(schema))
			{
				var statement = SelectOf(new SqlValue(new DbDataType(typeof(int)), new UnregisteredStruct()));

				RejectedUnlessTrusted(db, statement, Untrusted(db, _thisAssembly));
			}

			schema.AddScalarType(typeof(UnregisteredStruct));

			using (var db = CreateConnection(schema))
			{
				var statement = SelectOf(new SqlValue(new DbDataType(typeof(int)), new UnregisteredStruct()));

				RoundTrip(db, statement, Untrusted(db, _thisAssembly));
			}
		}

		// NonParallelizable: AssemblyResolve is process-global, so another test's resolution would be counted
		[Test, NonParallelizable]
		public void NameInUnknownAssemblyIsNotLoaded()
		{
			using var db = CreateConnection();

			var policy   = Untrusted(db);
			var resolves = 0;

			Assembly? OnResolve(object? sender, ResolveEventArgs args)
			{
				resolves++;
				return null;
			}

			AppDomain.CurrentDomain.AssemblyResolve += OnResolve;

			try
			{
				var resolved = policy.TryResolveName("Missing.Type, Tests.Not.Loaded.Assembly", out var type);

				resolved.ShouldBeFalse();
				type.ShouldBeNull();
				resolves.ShouldBe(0);
			}
			finally
			{
				AppDomain.CurrentDomain.AssemblyResolve -= OnResolve;
			}
		}

		[Test]
		public void AllViolationsAreReportedWithEscapedMessage()
		{
			using var db = CreateConnection();

			var statement = SelectOf(
				new SqlValue(new DbDataType(typeof(string)), new RecordingValue("a")),
				new SqlValue(new DbDataType(typeof(string)), new LocalEntity()));

			// not RejectedUnlessTrusted: a trusted server cannot convert an entity value from its text either
			var exception = Shouldly.Should.Throw<RemoteRequestRejectedException>(() => RoundTrip(db, statement, Untrusted(db)));

			exception.Rejections.Count.ShouldBe(2);
			exception.Provider.ShouldBe(db.DataProvider.Name);
		}
	}
}
