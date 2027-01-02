using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Data.Sqlite;

namespace DocsSamples.Generator
{
	/// <summary>
	/// Records the text of every command and runs none: a command affects one row, a scalar is 1, a reader is empty.
	/// </summary>
	sealed class CaptureConnection : DbConnection
	{
		ConnectionState _state;

		public List<string> Commands { get; } = [];

		[AllowNull]
		public override string          ConnectionString { get; set; } = "";
		public override string          Database         => "";
		public override string          DataSource       => "";
		public override string          ServerVersion    => "";
		public override ConnectionState State            => _state;

		public override void ChangeDatabase(string databaseName) { }
		public override void Close() => _state = ConnectionState.Closed;
		public override void Open()  => _state = ConnectionState.Open;

		protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException("A sample cannot use a transaction yet.");
		protected override DbCommand     CreateDbCommand()                                 => new CaptureCommand(this);
	}

	sealed class CaptureCommand(CaptureConnection connection) : DbCommand
	{
		// values are inlined; the collection only has to exist
		readonly DbParameterCollection _parameters = new SqliteCommand().Parameters;

		[AllowNull]
		public override string          CommandText       { get; set; } = "";
		public override int             CommandTimeout    { get; set; }
		public override CommandType     CommandType       { get; set; }
		public override bool            DesignTimeVisible { get; set; }
		public override UpdateRowSource UpdatedRowSource  { get; set; }

		protected override DbConnection?         DbConnection          { get; set; } = connection;
		protected override DbParameterCollection DbParameterCollection => _parameters;
		protected override DbTransaction?        DbTransaction         { get; set; }

		public override void Cancel()  { }
		public override void Prepare() { }

		public override int ExecuteNonQuery()
		{
			connection.Commands.Add(CommandText);
			return 1;
		}

		public override object ExecuteScalar()
		{
			connection.Commands.Add(CommandText);
			return 1;
		}

		protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
		{
			connection.Commands.Add(CommandText);
			return new DataTable().CreateDataReader();
		}

		protected override DbParameter CreateDbParameter() => new SqliteParameter();
	}
}
