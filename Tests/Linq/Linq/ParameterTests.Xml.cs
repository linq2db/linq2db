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
			"SQLite.MS"      => new DataOptions().UseSQLite("Data Source=:memory:", SQLiteProvider.Microsoft),
			"SQLite.Classic" => new DataOptions().UseSQLite("Data Source=:memory:", SQLiteProvider.System),
			"SqlCe"          => new DataOptions().UseSqlCe("Data Source=offline.sdf"),
			"Sybase"         => new DataOptions().UseAse("Data Source=offline", SybaseProvider.DataAction),
			"DuckDB"         => new DataOptions().UseDuckDB("Data Source=:memory:"),
			_                => throw new ArgumentOutOfRangeException(nameof(provider)),
		};

		// indented, a nested document's text grows with the square of its depth: an XML value reaches the driver as it parses,
		// whatever data type the parameter has
		[Test]
		public void XmlParameterTextIsCompact(
			[Values("SQLite.MS", "SQLite.Classic", "SqlCe", "Sybase", "DuckDB")] string provider,
			[Values(typeof(XDocument), typeof(XElement))]                         Type   type,
			[Values(DataType.Xml, DataType.NVarChar, DataType.Undefined)]          DataType dataType)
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
