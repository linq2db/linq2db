using System;
using System.Text;
using System.Xml.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.Sybase;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	public partial class ParameterTests
	{
		static DataOptions XmlParameterProvider(string provider) => provider switch
		{
			ProviderName.SQLiteMS      => new DataOptions().UseSQLite("Data Source=:memory:", SQLiteProvider.Microsoft),
			ProviderName.SQLiteClassic => new DataOptions().UseSQLite("Data Source=:memory:", SQLiteProvider.System),
			ProviderName.SqlCe         => new DataOptions().UseSqlCe("Data Source=offline.sdf"),
			ProviderName.SybaseManaged => new DataOptions().UseAse("Data Source=offline", SybaseProvider.DataAction),
			ProviderName.DuckDB        => new DataOptions().UseDuckDB("Data Source=:memory:"),
			_                          => throw new ArgumentOutOfRangeException(nameof(provider)),
		};

		// indented, a nested document's text grows with the square of its depth: an XML value reaches the driver as it parses,
		// whatever data type the parameter has
		[Test]
		public void XmlParameterTextIsCompact(
			[IncludeDataSources(ProviderName.SQLiteMS, ProviderName.SQLiteClassic, ProviderName.SqlCe, ProviderName.SybaseManaged, ProviderName.DuckDB)] string provider,
			[Values(typeof(XDocument), typeof(XElement))]                Type     type,
			[Values(DataType.Xml, DataType.NVarChar, DataType.Undefined)] DataType dataType)
		{
			var text = new StringBuilder();

			for (var i = 0; i < 100; i++) text.Append("<a k=\"v\">");
			text.Append("x<b>y</b>");
			for (var i = 0; i < 100; i++) text.Append("</a>");

			var compact = text.ToString();
			var value   = type == typeof(XDocument) ? (object)XDocument.Parse(compact) : XElement.Parse(compact);
			var dbType  = new DbDataType(type, dataType);

			using var db         = new DataConnection(XmlParameterProvider(provider));
			using var connection = db.DataProvider.CreateConnection(db.ConnectionString!);
			using var command    = connection.CreateCommand();

			var parameter = command.CreateParameter();

			db.DataProvider.SetParameter(db, parameter, "p", dbType, value);

			parameter.Value.ShouldBe(compact);
			db.DataProvider.ConvertParameterType(type, dbType).ShouldBe(typeof(string));
		}
	}
}
