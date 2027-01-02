using System;
using System.Linq;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;
using LinqToDB.Metadata;

using DataAnnotations = System.ComponentModel.DataAnnotations;

namespace DocsSamples.Snippets.Mapping
{
	// <attributes>
	[Table("Products", Schema = "shop")]
	public class Product
	{
		[PrimaryKey, Identity]
		public int Id { get; set; }

		[Column("ProductName", Length = 100), NotNull]
		public string Name { get; set; } = null!;

		[Column(Precision = 10, Scale = 2)]
		public decimal Price { get; set; }

		[Column(SkipOnUpdate = true)]
		public DateTime CreatedOn { get; set; }

		// no attribute: not a column
		public bool IsSelected { get; set; }
	}
	// </attributes>

	// <fluent>
	public static class ShopMapping
	{
		// created once, used by every context
		public static readonly MappingSchema Schema = Create();

		static MappingSchema Create()
		{
			var builder = new FluentMappingBuilder();

			builder.Entity<Product>()
				.HasTableName("Products")
				.HasSchemaName("shop")
				.Property(p => p.Id)
					.IsPrimaryKey()
					.IsIdentity()
				.Property(p => p.Name)
					.HasColumnName("ProductName")
					.HasLength(100)
					.IsNotNull()
				.Property(p => p.CreatedOn)
					.HasSkipOnUpdate()
				.Property(p => p.IsSelected)
					.IsNotColumn();

			builder.Build();

			return builder.MappingSchema;
		}
	}
	// </fluent>

	static class Use
	{
		static DataOptions Options(string connectionString)
		{
			// <use>
			var options = new DataOptions()
				.UseSqlServer(connectionString)
				.UseMappingSchema(ShopMapping.Schema);
			// </use>

			return options;
		}

		static DataOptions Naming(DataOptions options)
		{
			// <naming>
			options = options.UseOnEntityDescriptorCreated((_, entity) =>
			{
				entity.TableName = entity.TableName.ToLowerInvariant();

				foreach (var column in entity.Columns)
					column.ColumnName = column.ColumnName.ToLowerInvariant();
			});
			// </naming>

			return options;
		}

		static void Convert(MappingSchema schema)
		{
			// <convert-type>
			schema
				.SetConverter<string, Uri>(text => new Uri(text))
				.SetConverter<Uri, DataParameter>(uri => new DataParameter(null, uri.ToString(), DataType.NVarChar));
			schema.SetScalarType(typeof(Uri));
			// </convert-type>
		}

		static DataOptions Reader(DataOptions options)
		{
			// <use-reader>
			var schema = new MappingSchema();
			schema.AddMetadataReader(new DataAnnotationsReader());

			options = options.UseMappingSchema(schema);
			// </use-reader>

			return options;
		}
	}

	public class Text
	{
		// <configuration>
		[Column(DataType = DataType.Text)]
		[Column(Configuration = ProviderName.SqlServer, DbType = "nvarchar(max)")]
		public string Description { get; set; } = null!;
		// </configuration>

		// <calculated>
		[Column(SkipOnInsert = true, SkipOnUpdate = true)]
		public decimal Total { get; set; }
		// </calculated>
	}

	public class Session
	{
		public int      Id        { get; set; }
		public TimeSpan Length    { get; set; }
		public string[] Tags      { get; set; } = null!;
		public bool     IsDeleted { get; set; }
	}

	static class Conversions
	{
		static void Column(FluentMappingBuilder builder)
		{
			// <convert-column>
			// Tags is a list in the class and one text column in the table
			builder.Entity<Session>()
				.Property(s => s.Tags)
					.HasConversion(
						tags => string.Join(",", tags),
						text => text.Split(','));
			// </convert-column>
		}

		static void Filter(FluentMappingBuilder builder, IDataContext db)
		{
			// <filter>
			builder.Entity<Session>()
				.HasQueryFilter(s => !s.IsDeleted);

			// a query that needs the deleted ones too
			var all = db.GetTable<Session>().IgnoreFilters();
			// </filter>
		}
	}

	// <reader>
	/// <summary>Reads [Table], [Column], [Key] and [NotMapped] of System.ComponentModel.DataAnnotations.</summary>
	public class DataAnnotationsReader : IMetadataReader
	{
		public MappingAttribute[] GetAttributes(Type type)
			=> type.GetCustomAttribute<DataAnnotations.Schema.TableAttribute>() is { } table
				? [new TableAttribute(table.Name) { Schema = table.Schema, IsColumnAttributeRequired = false }]
				: [];

		public MappingAttribute[] GetAttributes(Type type, MemberInfo member)
		{
			if (member.IsDefined(typeof(DataAnnotations.Schema.NotMappedAttribute)))
				return [new NotColumnAttribute()];

			var column = member.GetCustomAttribute<DataAnnotations.Schema.ColumnAttribute>();
			var isKey  = member.IsDefined(typeof(DataAnnotations.KeyAttribute));

			return column == null && !isKey
				? []
				: [new ColumnAttribute { Name = column?.Name, DbType = column?.TypeName, IsPrimaryKey = isKey }];
		}

		public MemberInfo[] GetDynamicColumns(Type type) => [];

		// identifies the reader in the caches: the same for readers that return the same
		public string GetObjectID() => $".{nameof(DataAnnotationsReader)}.";
	}
	// </reader>
}
