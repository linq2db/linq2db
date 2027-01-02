using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.SqlQuery
{
	public sealed class SqlField : SqlFieldBase
	{
		internal static SqlField All(ISqlTableSource table)
		{
			return new SqlField(table, "*", "*");
		}

		public SqlField(ISqlTableSource table, string name)
		{
			Table     = table;
			Name      = name;
			CanBeNull = true;
		}

		public SqlField(DbDataType dbDataType, string? name, bool canBeNull)
		{
			Type      = dbDataType;
			Name      = name!;
			CanBeNull = canBeNull;
		}

		SqlField(ISqlTableSource table, string name, string physicalName)
		{
			Table        = table;
			Name         = name;
			PhysicalName = physicalName;
			CanBeNull    = true;
		}

		public SqlField(string name, string physicalName)
		{
			Name         = name;
			PhysicalName = physicalName;
			CanBeNull    = true;
		}

		public SqlField(SqlField field)
		{
			Type             = field.Type;
			Name             = field.Name;
			PhysicalName     = field.PhysicalName;
			CanBeNull        = field.CanBeNull;
			IsPrimaryKey     = field.IsPrimaryKey;
			PrimaryKeyOrder  = field.PrimaryKeyOrder;
			IsIdentity       = field.IsIdentity;
			IsInsertable     = field.IsInsertable;
			IsUpdatable      = field.IsUpdatable;
			CreateFormat     = field.CreateFormat;
			CreateOrder      = field.CreateOrder;
			ColumnDescriptor = field.ColumnDescriptor;
			IsDynamic        = field.IsDynamic;

			IsNullOfAbsentRow = field.IsNullOfAbsentRow;
		}

		public SqlField(ColumnDescriptor column)
		{
			Type              = column.GetDbDataType(true);
			Name              = column.MemberName;
			PhysicalName      = column.ColumnName;
			CanBeNull         = column.CanBeNull;
			IsPrimaryKey      = column.IsPrimaryKey;
			PrimaryKeyOrder   = column.PrimaryKeyOrder;
			IsIdentity        = column.IsIdentity;
			IsInsertable      = !column.SkipOnInsert;
			IsUpdatable       = !column.SkipOnUpdate;
			SkipOnEntityFetch = column.SkipOnEntityFetch;
			CreateFormat      = column.CreateFormat;
			CreateOrder       = column.Order;
			ColumnDescriptor  = column;
		}

		public bool              CanBeNull         { get; set; }
		public bool              IsPrimaryKey      { get; set; }
		public int               PrimaryKeyOrder   { get; set; }
		public bool              IsIdentity        { get; set; }
		public bool              IsInsertable      { get; set; }
		public bool              IsUpdatable       { get; set; }
		public bool              IsDynamic         { get; set; }
		public bool              SkipOnEntityFetch { get; set; }
		public string?           CreateFormat      { get; set; }
		public int?              CreateOrder       { get; set; }

		/// <summary>
		/// The value is NULL only when the row it was read from is absent. As with a column of an outer joined table, that
		/// NULL is known only to the queries that have <see cref="Table"/> in scope, see <see cref="NullabilityContext"/>.
		/// </summary>
		internal bool           IsNullOfAbsentRow { get; init; }

		public SqlField? BasedOn { get; set; }

		public string PhysicalName
		{
			get => field ?? Name;
			set;
		}

		public ISqlTableSource?  Table             { get; set; }
		public ColumnDescriptor  ColumnDescriptor  { get; set; } = null!; // TODO: not true, we probably should introduce something else for non-column fields

		public override ISqlNamedTable? NamedTable => Table as ISqlNamedTable;

		#region ISqlExpression Members

		public override bool CanBeNullable(NullabilityContext nullability) => nullability.CanBeNull(this);

		#endregion

		#region IQueryElement Members

		public override QueryElementType ElementType => QueryElementType.SqlField;

		public override QueryElementTextWriter ToString(QueryElementTextWriter writer)
		{
			// writer.DebugAppendUniqueId(this);

			if (Table != null)
				writer
					.Append('t')
					.Append(Table.SourceID)
					.Append('.');

			writer.Append(Name);
			if (CanBeNull)
				writer.Append("?");
			return writer;
		}

		public override int GetElementHashCode()
		{
			// Identity-based hash to match reference-equality semantics in Equals (via SqlFieldBase).
			// Mutable members like Name / PhysicalName cannot participate in the hash without
			// violating the hash contract for instances kept in hash-based collections via
			// ISqlExpressionEqualityComparer (e.g. notNullOverrides) across an aliasing pass.
			return RuntimeHelpers.GetHashCode(this);
		}

		#endregion

		internal static SqlField FakeField(DbDataType dataType, string fieldName)
		{
			var field = new SqlField(fieldName, fieldName);
			field.Type = dataType;
			return field;
		}

		public void Assign(SqlField source)
		{
			Type             = source.Type;
			Name             = source.Name;
			PhysicalName     = source.PhysicalName;
			CanBeNull        = source.CanBeNull;
			IsPrimaryKey     = source.IsPrimaryKey;
			PrimaryKeyOrder  = source.PrimaryKeyOrder;
			IsIdentity       = source.IsIdentity;
			IsInsertable     = source.IsInsertable;
			IsUpdatable      = source.IsUpdatable;
			CreateFormat     = source.CreateFormat;
			CreateOrder      = source.CreateOrder;
			IsDynamic        = source.IsDynamic;
		}

		[DebuggerStepThrough]
		public override IQueryElement Accept(QueryElementVisitor visitor) => visitor.VisitSqlFieldReference(this);
	}
}
