using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;
using LinqToDB.Schema;
using LinqToDB.SqlQuery;

using Microsoft.FSharp.Core;
using Microsoft.FSharp.Reflection;

using NUnit.Framework;

namespace Tests.Scaffold.Harness
{
	/// <summary>
	/// Executes compiled model against SQLite database: creates tables from the source schema, inserts and reads back sample
	/// rows, invokes generated Find methods and loads associations. The same path for C# and F# models.
	/// </summary>
	/// <remarks>
	/// The database is created from the schema, not from the model, and columns of a table get distinct values (except
	/// <see cref="bool"/>), so wrong column names, swapped key columns and associations over other columns, in the wrong
	/// direction or with the wrong cardinality fail. Not detected: wrong schema name (SQLite has none), a dropped nullable column,
	/// a lost identity flag.
	/// </remarks>
	public static class ModelSmoke
	{
		public sealed record Report(int Tables, int Rows, IReadOnlyList<string> FindMethods, int Associations);

		/// <summary>
		/// Number of sample rows per table. Row 1 has <see langword="null"/> in nullable columns, other rows have values in all
		/// columns, so a nullable foreign key still links two source rows.
		/// </summary>
		public const int RowCount = 3;

		const int NullRow = 1;

		// target of both non-null source rows of a non-unique foreign key
		const int SharedTarget = NullRow;

		// columns per table with distinct values
		const int MaxColumns = 64;

		// sample row: value index per column (null for NULL) and entity, built from them
		sealed class Row(Dictionary<ColumnDescriptor, int?> values)
		{
			public Dictionary<ColumnDescriptor, int?> Values { get; } = values;
			public object                             Entity { get; set; } = null!;
		}

		sealed record RowSet(EntityDescriptor Descriptor, Row[] Rows);

		/// <summary>
		/// Runs smoke for a model that contradicts its schema and returns the failure message. Fails the test when smoke passes.
		/// </summary>
		public static string Failure(ScaffoldedModel model, DataOptions options)
		{
			// assertion failures inside smoke must not fail the calling test
			using (new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext())
			{
				try
				{
					Run(model, options);
				}
				catch (Exception ex)
				{
					return ex.Message;
				}
			}

			Assert.Fail($"{model}: smoke passed, failure expected");
			return null!;
		}

		public static Report Run(ScaffoldedModel model, DataOptions options)
		{
			var schema = model.Source.Schema;

			CreateTables(schema, options);

			using var db = model.CreateContext(options);

			var tables = model.GetTables(db);

			if (tables.Count == 0)
				Assert.Fail($"{model}: context has no table properties");

			var rows = new Dictionary<Type, RowSet>();

			foreach (var table in tables)
			{
				var descriptor = db.MappingSchema.GetEntityDescriptor(table.EntityType);
				var set        = Enumerable
					.Range(0, RowCount)
					.Select(i => new Row(DefaultValues(descriptor, i)))
					.ToArray();

				rows[table.EntityType] = new RowSet(descriptor, set);
			}

			LinkForeignKeys(schema, rows.Values);

			foreach (var table in tables)
			{
				foreach (var row in rows[table.EntityType].Rows)
				{
					row.Entity = Materialize(db, table.EntityType, row.Values);
					Call(nameof(Insert), table.EntityType, db, row.Entity);
				}
			}

			var rowCount = 0;

			foreach (var table in tables)
			{
				var actual   = ((IEnumerable)Call(nameof(ToList), table.EntityType, table.GetTable())!)
					.Cast<object>()
					.ToList();
				var expected = rows[table.EntityType].Rows;

				var columns = Comparable(db, table.EntityType);

				var actualKeys   = actual
					.Select(r => RowKey(columns, r))
					.OrderBy(static k => k, StringComparer.Ordinal);
				var expectedKeys = expected
					.Select(r => RowKey(columns, r.Entity))
					.OrderBy(static k => k, StringComparer.Ordinal);

				Assert.That(actualKeys, Is.EqualTo(expectedKeys), $"{model}: {table.Property.Name} rows");

				rowCount += actual.Count;
			}

			var finds = new List<string>();
			foreach (var method in FindMethods(model))
			{
				var entityType = method.GetParameters()[0].ParameterType.IsGenericType
					? method.GetParameters()[0].ParameterType.GetGenericArguments()[0]
					: UnwrapResultType(method.ReturnType);

				// last row: a Find that lost its predicate returns the first inserted row
				var table  = tables.Single(t => t.EntityType == entityType);
				var source = rows[entityType].Rows[RowCount - 1].Entity;
				var found  = InvokeFind(method, db, table.GetTable(), source);

				var parameterTypes = method
					.GetParameters()
					.Select(static p => p.ParameterType.Name);
				var parameters     = string.Join(", ", parameterTypes);

				Assert.That(found, Is.Not.Null, $"{model}: {method.DeclaringType!.Name}.{method.Name}({parameters}) didn't find row");
				Assert.That(RowKey(Comparable(db, entityType), found!), Is.EqualTo(RowKey(Comparable(db, entityType), source)), $"{model}: {method.DeclaringType!.Name}.{method.Name}({parameters}) found another row");

				finds.Add($"{entityType.Name}.{method.Name}({parameters})");
			}

			// structure first: which foreign key and direction each association follows
			var associations = tables
				.SelectMany(t => rows[t.EntityType].Descriptor.Associations.Select(a => (Table: t, Association: a)))
				.Select(a => (a.Table, a.Association, Followed: FollowedForeignKeys(model, db, schema, rows, a.Table, a.Association)))
				.ToList();

			var followed = associations
				.SelectMany(static a => a.Followed)
				.ToList();

			// each foreign key between tables with rows: one association from source, at most one backreference
			foreach (var fk in schema.ForeignKeys)
			{
				var source = rows.Values.FirstOrDefault(s => SameTable(fk.Source, s.Descriptor.Name));
				var target = rows.Values.FirstOrDefault(s => SameTable(fk.Target, s.Descriptor.Name));

				if (source == null || target == null)
					continue;

				var forward  = followed.Count(f => ReferenceEquals(f.ForeignKey, fk) && f.Forward);
				var backward = followed.Count(f => ReferenceEquals(f.ForeignKey, fk) && !f.Forward);

				if (forward != 1 || backward > 1)
					Assert.Fail($"{model}: foreign key {fk.Name}: {forward} associations from {fk.Source.Name}, {backward} backreferences on {fk.Target.Name}; expected 1 and at most 1");
			}

			// then data
			foreach (var (table, association, _) in associations)
				CheckAssociationRows(model, db, rows, table, association);

			return new Report(tables.Count, rowCount, finds, associations.Count);
		}

		/// <summary>
		/// Association must follow a schema foreign key: from its source (single-valued) or as backreference on its target.
		/// Returns followed foreign keys and direction.
		/// </summary>
		static List<(ForeignKey ForeignKey, bool Forward)> FollowedForeignKeys(ScaffoldedModel model, IDataContext db, TestSchema schema, Dictionary<Type, RowSet> rows, TableAccessor table, AssociationDescriptor association)
		{
			var name = $"{table.EntityType.Name}.{association.MemberInfo.Name}";

			var thisDescriptor  = rows[table.EntityType].Descriptor;
			var otherDescriptor = db.MappingSchema.GetEntityDescriptor(association.GetElementType());
			var thisColumns     = KeyColumns(thisDescriptor , association.ThisKey);
			var otherColumns    = KeyColumns(otherDescriptor, association.OtherKey);

			var followed = schema.ForeignKeys
				.Select(fk => (ForeignKey: fk, Forward: Follows(fk, thisDescriptor, thisColumns, otherDescriptor, otherColumns), Backward: Follows(fk, otherDescriptor, otherColumns, thisDescriptor, thisColumns)))
				.Where(static f => f.Forward || f.Backward)
				.Select(static f => (f.ForeignKey, f.Forward))
				.ToList();

			if (followed.Count == 0)
				Assert.Fail($"{model}: association {name} on {Describe(thisDescriptor, thisColumns)} -> {Describe(otherDescriptor, otherColumns)} follows no schema foreign key");

			// foreign key references one row
			if (association.IsList && followed.Any(static f => f.Forward))
				Assert.Fail($"{model}: association {name} is collection on source side of {string.Join(", ", followed.Select(static f => f.ForeignKey.Name))}");

			return followed;
		}

		/// <summary>
		/// Each loaded row must get exactly the rows the association keys relate it to in the inserted data, and loading the
		/// association must return every inserted row.
		/// </summary>
		static void CheckAssociationRows(ScaffoldedModel model, IDataContext db, Dictionary<Type, RowSet> rows, TableAccessor table, AssociationDescriptor association)
		{
			var name = $"{table.EntityType.Name}.{association.MemberInfo.Name}";

			var otherType = association.GetElementType();

			// target without context property has table, but no rows to compare with
			if (!rows.TryGetValue(otherType, out var otherSet))
				return;

			var thisSet         = rows[table.EntityType];
			var targets         = otherSet.Rows;
			var thisColumns     = KeyColumns(thisSet.Descriptor , association.ThisKey);
			var otherColumns    = KeyColumns(otherSet.Descriptor, association.OtherKey);

			var thisComparable  = Comparable(db, table.EntityType);
			var otherComparable = Comparable(db, otherType);

			var sources = thisSet.Rows.ToLookup(r => RowKey(thisComparable, r.Entity), StringComparer.Ordinal);

			var loaded = ((IEnumerable)Call(nameof(LoadWith), table.EntityType, table.GetTable(), association.MemberInfo)!)
				.Cast<object>()
				.ToList();

			var populated = 0;

			foreach (var entity in loaded)
			{
				var key    = RowKey(thisComparable, entity);
				var source = sources[key].First();

				var expected = targets
					.Where(t => KeysEqual(source, thisColumns, t, otherColumns))
					.Select(t => RowKey(otherComparable, t.Entity))
					.OrderBy(static k => k, StringComparer.Ordinal)
					.ToList();
				var actual   = Associated(GetValue(association.MemberInfo, entity))
					.Select(o => RowKey(otherComparable, o))
					.OrderBy(static k => k, StringComparer.Ordinal)
					.ToList();

				Assert.That(actual, Is.EqualTo(expected), $"{model}: association {name} of row [{key}]");

				if (actual.Count > 0)
					populated++;
			}

			Assert.That(populated, Is.GreaterThan(0), $"{model}: association {name} not loaded for any row");

			// LoadWith of an association marked required renders INNER JOIN: rows without a parent must not disappear
			var loadedKeys   = loaded
				.Select(o => RowKey(thisComparable, o))
				.OrderBy(static k => k, StringComparer.Ordinal);
			var expectedKeys = thisSet.Rows
				.Select(r => RowKey(thisComparable, r.Entity))
				.OrderBy(static k => k, StringComparer.Ordinal);

			Assert.That(loadedKeys, Is.EqualTo(expectedKeys), $"{model}: rows loaded with association {name}");
		}

		static ColumnDescriptor[] KeyColumns(EntityDescriptor descriptor, string[] members)
			=> members
				.Select(m => descriptor.Columns.Single(c => c.MemberName == m))
				.ToArray();

		static string Describe(EntityDescriptor descriptor, ColumnDescriptor[] columns)
			=> $"{descriptor.Name.Name}({string.Join(", ", columns.Select(static c => c.ColumnName))})";

		// foreign key from source to target over exactly these column pairs
		static bool Follows(ForeignKey fk, EntityDescriptor source, ColumnDescriptor[] sourceColumns, EntityDescriptor target, ColumnDescriptor[] targetColumns)
		{
			if (!SameTable(fk.Source, source.Name) || !SameTable(fk.Target, target.Name) || fk.Relation.Count != sourceColumns.Length)
				return false;

			var pairs = sourceColumns
				.Zip(targetColumns, static (s, t) => (s.ColumnName, t.ColumnName))
				.ToHashSet();

			return fk.Relation.All(r => pairs.Contains((r.SourceColumn, r.TargetColumn)));
		}

		// SQLite renders database, not schema
		static bool SameTable(SqlObjectName schema, SqlObjectName mapped)
			=> string.Equals(schema.Name, mapped.Name, StringComparison.Ordinal) && string.Equals(schema.Database, mapped.Database, StringComparison.Ordinal);

		static bool KeysEqual(Row source, ColumnDescriptor[] sourceColumns, Row target, ColumnDescriptor[] targetColumns)
		{
			for (var i = 0; i < sourceColumns.Length; i++)
			{
				if (source.Values[sourceColumns[i]] is not { } value || target.Values[targetColumns[i]] != value)
					return false;
			}

			return true;
		}

		static IEnumerable<object> Associated(object? value)
		{
			if (value?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(FSharpOption<>))
				value = type
					.GetProperty(nameof(FSharpOption<>.Value))!
					.GetValue(value);

			return value switch
			{
				null                 => [],
				IEnumerable children => children.Cast<object>(),
				_                    => [value],
			};
		}

		/// <summary>
		/// Points each foreign key of a sample row to another row of the target, never the same row index. When the foreign key
		/// is the source primary key, row <c>i</c> references row <c>i + s</c> (<c>s</c> is 1 or 2, alternating by foreign key).
		/// Otherwise rows 0 and 2, which have values in nullable columns, both reference row 1, and row 1 references row
		/// <c>1 + s</c>, so one target row has two source rows. <see langword="null"/> foreign keys stay <see langword="null"/>.
		/// </summary>
		static void LinkForeignKeys(TestSchema schema, IReadOnlyCollection<RowSet> sets)
		{
			for (var k = 0; k < schema.ForeignKeys.Count; k++)
			{
				var fk     = schema.ForeignKeys[k];
				var source = sets.FirstOrDefault(s => SameTable(fk.Source, s.Descriptor.Name));
				var target = sets.FirstOrDefault(s => SameTable(fk.Target, s.Descriptor.Name));

				if (source == null || target == null)
					continue;

				var shift      = 1 + k % (RowCount - 1);
				var primaryKey = schema.Tables
					.FirstOrDefault(t => SameTable(fk.Source, t.Name))
					?.PrimaryKey
					?.Columns;
				var injective  = primaryKey != null && primaryKey.ToHashSet(StringComparer.Ordinal).SetEquals(fk.Relation.Select(static r => r.SourceColumn));

				int Shifted(int row) => (row + shift) % RowCount;

				var pairs = fk.Relation
					.Select(r => (Source: source.Descriptor.Columns.FirstOrDefault(c => c.ColumnName == r.SourceColumn), Target: target.Descriptor.Columns.FirstOrDefault(c => c.ColumnName == r.TargetColumn)))
					.ToArray();

				// mapping that lost a key column fails on insert or association check
				if (pairs.Any(static p => p.Source == null || p.Target == null))
					continue;

				for (var i = 0; i < RowCount; i++)
				{
					var from = source.Rows[i];
					var to   = target.Rows[!injective && i != NullRow ? SharedTarget : Shifted(i)];

					foreach (var (sourceColumn, targetColumn) in pairs)
					{
						if (from.Values[sourceColumn!] != null)
							from.Values[sourceColumn!] = to.Values[targetColumn!];
					}
				}
			}
		}

		/// <summary>
		/// Creates tables for schema tables and views (views as tables) in SQLite dialect.
		/// </summary>
		static void CreateTables(TestSchema schema, DataOptions options)
		{
			using var db = new DataConnection(options);

			foreach (var table in schema.Tables.Concat<TableLikeObject>(schema.Views))
				db.Execute(CreateTableSql(table));
		}

		static string CreateTableSql(TableLikeObject table)
		{
			var identity   = table.Identity?.Column;
			var primaryKey = table.PrimaryKey?.Columns;

			// identity is rowid alias: database assigns 1, 2, ... in insert order
			var rowId = identity != null && primaryKey?.Count == 1 && primaryKey.Single() == identity;

			var definitions = table.Columns
				.Select(c => rowId && c.Name == identity
					? $"{Quote(c.Name)} INTEGER PRIMARY KEY AUTOINCREMENT"
					: $"{Quote(c.Name)} {c.Type.Name}{(c.Nullable || !c.Insertable ? null : " NOT NULL")}")
				.ToList();

			if (primaryKey != null && !rowId)
				definitions.Add($"PRIMARY KEY ({string.Join(", ", primaryKey.Select(Quote))})");

			var name = table.Name.Database != null
				? $"{Quote(table.Name.Database)}.{Quote(table.Name.Name)}"
				: Quote(table.Name.Name);

			return $"CREATE TABLE {name} ({string.Join(", ", definitions)})";
		}

		static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

		// by-primary-key methods on context are named Find<Entity>[Async|Query]
		static readonly System.Text.RegularExpressions.Regex _findName = new("^Find[A-Za-z0-9_]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

		/// <summary>
		/// Generated Find/FindAsync/FindQuery extension methods.
		/// </summary>
		public static IReadOnlyList<MethodInfo> FindMethods(ScaffoldedModel model)
			=> model.Types
				.SelectMany(static t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
				.Where(static m => _findName.IsMatch(m.Name) && m.GetParameters().Length > 1)
				.ToList();

		/// <summary>
		/// Invokes Find method for entity <paramref name="source"/>: primary key parameters are taken from entity by name,
		/// entity parameter gets entity. Returns found entity or <see langword="null"/>.
		/// </summary>
		public static object? InvokeFind(MethodInfo method, IDataContext db, object table, object source)
		{
			var parameters = method.GetParameters();
			var args       = new object?[parameters.Length];

			args[0] = parameters[0].ParameterType.IsInstanceOfType(db) ? db : table;

			for (var i = 1; i < parameters.Length; i++)
			{
				var parameter = parameters[i];

				if (parameter.ParameterType == typeof(CancellationToken))
					args[i] = CancellationToken.None;
				else if (parameter.ParameterType.IsInstanceOfType(source))
					args[i] = source;
				else
				{
					var member = source
						.GetType()
						.GetProperty(parameter.Name!, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
						?? throw new InvalidOperationException($"{method.Name}: no entity member for parameter '{parameter.Name}'");

					args[i] = member.GetValue(source);
				}
			}

			var result = method.Invoke(null, args);

			if (result is Task task)
			{
				task
					.GetAwaiter()
					.GetResult();
				result = task
					.GetType()
					.GetProperty(nameof(Task<>.Result))!
					.GetValue(task);
			}

			if (result is IQueryable query)
				result = Call(nameof(FirstOrDefault), query.ElementType, query);

			return result;
		}

		static Type UnwrapResultType(Type type)
		{
			if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Task<>) || type.GetGenericTypeDefinition() == typeof(IQueryable<>)))
				return type.GetGenericArguments()[0];

			return type;
		}

		/// <summary>
		/// Creates sample entity: generated values for mapped columns, <see langword="null"/> for nullable columns in row 1.
		/// Equal row indexes give equal entities.
		/// </summary>
		public static object CreateRow(IDataContext db, Type entityType, int row)
			=> Materialize(db, entityType, DefaultValues(db.MappingSchema.GetEntityDescriptor(entityType), row));

		/// <summary>
		/// Value index per column: <c>(table slot * MaxColumns + column ordinal) * RowCount + row</c>, so columns of one table
		/// never share values, and columns of different tables only on table slot collision. Identity gets the value database
		/// assigns to the row.
		/// </summary>
		static Dictionary<ColumnDescriptor, int?> DefaultValues(EntityDescriptor descriptor, int row)
		{
			var columns = descriptor.Columns;

			if (columns.Count > MaxColumns)
				throw new NotSupportedException($"{descriptor.Name}: more than {MaxColumns} columns");

			var table  = TableSlot(descriptor.Name);
			var values = new Dictionary<ColumnDescriptor, int?>();

			for (var i = 0; i < columns.Count; i++)
			{
				var column = columns[i];

				values[column] = column.CanBeNull && row == NullRow
					? null
					: column.IsIdentity
						? row
						: (table * MaxColumns + i) * RowCount + row;
			}

			return values;
		}

		// FNV-1a: deterministic across processes, unlike string.GetHashCode
		static int TableSlot(SqlObjectName table)
		{
			var hash = 2166136261u;

			foreach (var c in $"{table.Database}\0{table.Schema}\0{table.Name}")
			{
				hash ^= c;
				hash *= 16777619u;
			}

			return (int)(hash % 10_000);
		}

		static object Materialize(IDataContext db, Type entityType, Dictionary<ColumnDescriptor, int?> values)
		{
			var columns = db.MappingSchema.GetEntityDescriptor(entityType).Columns;

			if (FSharpType.IsRecord(entityType, null))
			{
				var template = entityType
					.GetProperties(BindingFlags.Public | BindingFlags.Static)
					.FirstOrDefault(p => p.PropertyType == entityType && p.Name.StartsWith("Empty", StringComparison.Ordinal))
					?.GetValue(null);

				var fields = FSharpType.GetRecordFields(entityType, null);
				var record = fields
					.Select(f =>
					{
						var column = columns.FirstOrDefault(c => c.MemberName == f.Name);

						return column != null
							? SampleValue(f.PropertyType, values[column])
							: template != null ? f.GetValue(template) : null;
					})
					.ToArray();

				return FSharpValue.MakeRecord(entityType, record, null);
			}

			var entity = Activator.CreateInstance(entityType)!;

			foreach (var column in columns)
				column.MemberAccessor.SetValue(entity, SampleValue(column.MemberType, values[column]));

			return entity;
		}

		/// <summary>
		/// Deterministic value of <paramref name="type"/> for value index; <see langword="null"/> index gives <see langword="null"/>.
		/// Equal indexes give equal values for equal types. Distinct indexes of one table give distinct values, except for
		/// <see cref="bool"/>: narrow types use the index within table (<c>MaxColumns * RowCount</c> values).
		/// </summary>
		public static object? SampleValue(Type type, int? value)
		{
			if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(FSharpOption<>))
			{
				// None is represented by null
				if (value == null)
					return null;

				var inner = type.GetGenericArguments()[0];
				return type.GetMethod(nameof(FSharpOption<>.Some))!.Invoke(null, [SampleValue(inner, value)]);
			}

			var underlying = Nullable.GetUnderlyingType(type);

			if (value is not { } v)
				return underlying != null || !type.IsValueType ? null : throw new InvalidOperationException($"NULL for non-nullable {type}");

			type = underlying ?? type;

			var local = v % (MaxColumns * RowCount);

			return Type.GetTypeCode(type) switch
			{
				TypeCode.Int32    => v + 1,
				TypeCode.Int64    => (long)v + 1,
				TypeCode.Int16    => (short)(local + 1),
				TypeCode.Byte     => (byte)(local + 1),
				TypeCode.Decimal  => v + 1.25m,
				TypeCode.Double   => v + 0.5,
				TypeCode.Single   => v + 0.5f,
				TypeCode.Boolean  => v % 2 == 0,
				TypeCode.String   => "v" + v.ToString(CultureInfo.InvariantCulture),
				TypeCode.DateTime => new DateTime(2020, 1, 1) + TimeSpan.FromDays(v % 36500),
				// Latin Extended-A and B: printable, one UTF-16 unit
				TypeCode.Char     => (char)(0x100 + local),
				_ when type == typeof(Guid)   => new Guid(v + 1, 0, 0, new byte[8]),
				_ when type == typeof(byte[]) => new byte[] { 1, 2, (byte)v, (byte)(v >> 8), (byte)(v >> 16) },
				_ => throw new NotSupportedException($"No sample value for type {type}"),
			};
		}

		static object? GetValue(MemberInfo member, object obj)
			=> member switch
			{
				PropertyInfo property => property.GetValue(obj),
				FieldInfo    field    => field.GetValue(obj),
				_                     => throw new NotSupportedException($"Member {member} not supported"),
			};

		// identity is compared too: rowid assigns the value index of the row (see DefaultValues), so rows differ by it
		static IReadOnlyList<ColumnDescriptor> Comparable(IDataContext db, Type entityType)
			=> db.MappingSchema.GetEntityDescriptor(entityType).Columns
				.Where(static c => c.IsIdentity || !c.SkipOnInsert)
				.OrderBy(static c => c.MemberName, StringComparer.Ordinal)
				.ToList();

		static string RowKey(IReadOnlyList<ColumnDescriptor> columns, object row)
			=> string.Join("|", columns.Select(c => Normalize(c.MemberAccessor.GetValue(row))));

		static string Normalize(object? value)
		{
			if (value?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(FSharpOption<>))
				value = type
					.GetProperty(nameof(FSharpOption<>.Value))!
					.GetValue(value);

			return value switch
			{
				null           => "<null>",
				byte[] bytes   => Convert.ToBase64String(bytes),
				DateTime dt    => dt.Ticks.ToString(CultureInfo.InvariantCulture),
				IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
				_              => value.ToString() ?? "",
			};
		}

		static object? Call(string method, Type entityType, params object[] args)
		{
			try
			{
				return typeof(ModelSmoke)
					.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!
					.MakeGenericMethod(entityType)
					.Invoke(null, args);
			}
			catch (TargetInvocationException ex) when (ex.InnerException != null)
			{
				ExceptionDispatchInfo
					.Capture(ex.InnerException)
					.Throw();
				throw;
			}
		}

		static void Insert<T>(IDataContext db, T entity)
			where T : notnull
			=> db.Insert(entity);

		static List<T> ToList<T>(ITable<T> table)
			where T : notnull
			=> table.ToList();

		static T? FirstOrDefault<T>(IQueryable<T> query)
			=> query.FirstOrDefault();

		static List<T> LoadWith<T>(ITable<T> table, MemberInfo association)
			where T : class
		{
			var parameter = Expression.Parameter(typeof(T), "e");
			var selector  = Expression.Lambda<Func<T, object?>>(Expression.Convert(Expression.MakeMemberAccess(parameter, association), typeof(object)), parameter);

			return table
				.LoadWith(selector)
				.ToList();
		}
	}
}
