using System;
using System.Globalization;

using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Mapping
{
	/// <summary>
	/// Maps databse table or view to a class or interface.
	/// You can apply it to any class including non-public, nester or abstract classes.
	/// Applying it to interfaces will allow you to perform queries against target table, but you need to specify
	/// projection in your query explicitly, if you want to select data from such mapping.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = true, Inherited = true)]
	public class TableAttribute : MappingAttribute
	{
		/// <summary>
		/// Creates new table mapping attribute.
		/// </summary>
		public TableAttribute()
		{
			IsColumnAttributeRequired = true;
		}

		/// <summary>
		/// Creates new table mapping attribute.
		/// </summary>
		/// <param name="tableName">Name of mapped table or view in database.</param>
		public TableAttribute(string tableName) : this()
		{
			Name = tableName;
		}

		/// <summary>
		/// Gets or sets name of table or view in database.
		/// When not specified, name of class or interface will be used.
		/// </summary>
		public string? Name                     { get; set; }

		/// <summary>
		/// Gets or sets optional schema/owner name, to override default name. See <see cref="LinqExtensions.SchemaName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		public string? Schema                   { get; set; }

		/// <summary>
		/// Gets or sets optional database name, to override default database name. See <see cref="LinqExtensions.DatabaseName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		public string? Database                 { get; set; }

		/// <summary>
		/// Gets or sets optional linked server name. See <see cref="LinqExtensions.ServerName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		public string? Server                   { get; set; }

		/// <summary>
		/// Gets or sets IsTemporary flag. See <see cref="TableExtensions.IsTemporary{T}(ITable{T}, bool)"/> method for support information per provider.
		/// </summary>
		public bool IsTemporary
		{
			get => TableOptions.HasIsTemporary();
			set
			{
				if (value)
					TableOptions |= TableOptions.IsTemporary;
				else
					TableOptions &= ~TableOptions.IsTemporary;
			}
		}

		/// <summary>
		/// Gets or sets Table options. See <see cref="TableOptions"/> enum for support information per provider.
		/// </summary>
		public TableOptions TableOptions        { get; set; }

		/// <summary>
		/// Gets or sets column mapping rules for current class or interface.
		/// If <see langword="true"/>, properties and fields should be marked with one of those attributes to be used for mapping:
		/// - <see cref="ColumnAttribute"/>;
		/// - <see cref="PrimaryKeyAttribute"/>;
		/// - <see cref="IdentityAttribute"/>;
		/// - <see cref="NullableAttribute"/> or <see cref="NotNullAttribute"/>;
		/// - <see cref="ColumnAliasAttribute"/>.
		/// Otherwise all supported members of scalar type will be used:
		/// - public instance fields and properties;
		/// - explicit interface implementation properties.
		/// Also see <seealso cref="Common.Configuration.IsStructIsScalarType"/> and <seealso cref="ScalarTypeAttribute"/>.
		/// Default value: <see langword="true"/>.
		/// </summary>
		public bool   IsColumnAttributeRequired { get; set; }

		/// <summary>
		/// This property is not used by linq2db and could be used for informational purposes.
		/// </summary>
		public bool   IsView                    { get; set; }

		/// <summary>
		/// Gets or sets flag, indicating that the table has triggers for the <c>UPDATE</c> operation.
		/// <see cref="Linq.IEntityUpdateSpec{TTarget}.Fetch{TV}"/> then reads values with a separate <c>SELECT</c> instead of
		/// an <c>OUTPUT</c> / <c>RETURNING</c> clause, which can return values from before the triggers ran and which
		/// SQL Server rejects for such a table.
		/// Default value: <see langword="false"/>.
		/// </summary>
		/// <remarks>
		/// On SQL Server the trigger should start with <c>SET NOCOUNT ON</c>. Otherwise the records it writes are added to the
		/// number of affected records, and an update that matched no record, including a failed
		/// <see cref="Linq.IEntityUpdateSpec{TTarget}.UseConcurrencyField{TV}"/> check, can go unnoticed.
		/// <para>
		/// A class with its own <see cref="TableAttribute"/> does not inherit the flag from its base class.
		/// </para>
		/// </remarks>
		public bool   HasTriggers               { get; set; }

		public override string GetObjectID()
		{
			return string.Create(CultureInfo.InvariantCulture, $".{Configuration}.{Name}.{Schema}.{Database}.{Server}.{(IsTemporary?'1':'0')}.{(int)TableOptions}.{(IsColumnAttributeRequired?'1':'0')}.{(IsView?'1':'0')}.{(HasTriggers?'1':'0')}.");
		}
	}
}
