using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace DocsSamples.Generator
{
	/// <summary>
	/// Records the text of every command and runs none: a command affects one row, a scalar and an output parameter are 1,
	/// a reader has one row of NULL, or none.
	/// </summary>
	sealed class CaptureConnection(bool noRows) : DbConnection
	{
		ConnectionState _state;

		public List<string> Commands { get; } = [];
		public bool         NoRows   => noRows;

		[AllowNull]
		public override string          ConnectionString { get; set; } = "";
		public override string          Database         => "";
		public override string          DataSource       => "";
		public override string          ServerVersion    => "";
		public override ConnectionState State            => _state;

		public override void ChangeDatabase(string databaseName) { }
		public override void Close() => _state = ConnectionState.Closed;
		public override void Open()  => _state = ConnectionState.Open;

		protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new CaptureTransaction(this, isolationLevel);
		protected override DbCommand     CreateDbCommand()                                 => new CaptureCommand(this);
	}

	sealed class CaptureTransaction(CaptureConnection connection, IsolationLevel isolationLevel) : DbTransaction
	{
		public override    IsolationLevel IsolationLevel => isolationLevel;
		protected override DbConnection   DbConnection   => connection;

		public override void Commit()   { }
		public override void Rollback() { }
	}

	sealed class CaptureCommand(CaptureConnection connection) : DbCommand
	{
		// more than any sample selects
		const int ColumnCount = 32;

		// values are inlined; only output parameters are used
		readonly CaptureParameters _parameters = new();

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

			foreach (DbParameter parameter in _parameters)
				if (parameter.Direction != ParameterDirection.Input)
					parameter.Value = 1;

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

			var table = new DataTable();

			for (var i = 0; i < ColumnCount; i++)
				table.Columns.Add();

			if (!connection.NoRows)
				table.Rows.Add(table.NewRow());

			return table.CreateDataReader();
		}

		protected override DbParameter CreateDbParameter() => new CaptureParameter();
	}

	sealed class CaptureParameter : DbParameter
	{
		public override DbType             DbType                  { get; set; }
		public override ParameterDirection Direction               { get; set; } = ParameterDirection.Input;
		public override bool               IsNullable              { get; set; }
		[AllowNull]
		public override string             ParameterName           { get; set; } = "";
		public override int                Size                    { get; set; }
		[AllowNull]
		public override string             SourceColumn            { get; set; } = "";
		public override bool               SourceColumnNullMapping { get; set; }
		public override object?            Value                   { get; set; }

		public override void ResetDbType() { }
	}

	sealed class CaptureParameters : DbParameterCollection
	{
		readonly List<DbParameter> _items = [];

		public override int    Count    => _items.Count;
		public override object SyncRoot => _items;

		public override int  Add(object value)
		{
			_items.Add((DbParameter)value);
			return _items.Count - 1;
		}

		public override void AddRange(Array values)
		{
			foreach (DbParameter value in values)
				_items.Add(value);
		}

		public override void        Clear()                               => _items.Clear();
		public override bool        Contains(object value)                => _items.Contains((DbParameter)value);
		public override bool        Contains(string value)                => IndexOf(value) >= 0;
		public override void        CopyTo(Array array, int index)        => ((ICollection)_items).CopyTo(array, index);
		public override IEnumerator GetEnumerator()                       => _items.GetEnumerator();
		public override int         IndexOf(object value)                 => _items.IndexOf((DbParameter)value);
		public override int         IndexOf(string parameterName)         => _items.FindIndex(p => p.ParameterName == parameterName);
		public override void        Insert(int index, object value)       => _items.Insert(index, (DbParameter)value);
		public override void        Remove(object value)                  => _items.Remove((DbParameter)value);
		public override void        RemoveAt(int index)                   => _items.RemoveAt(index);
		public override void        RemoveAt(string parameterName)        => _items.RemoveAt(IndexOf(parameterName));

		protected override DbParameter GetParameter(int index)            => _items[index];
		protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];

		protected override void SetParameter(int index, DbParameter value)            => _items[index] = value;
		protected override void SetParameter(string parameterName, DbParameter value) => _items[IndexOf(parameterName)] = value;
	}
}
