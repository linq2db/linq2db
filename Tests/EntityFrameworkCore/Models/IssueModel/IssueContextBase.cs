using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

using Tests;

namespace LinqToDB.EntityFrameworkCore.Tests.Models.IssueModel
{
	public abstract class IssueContextBase : DbContext
	{
		public DbSet<Issue73Entity> Issue73Entities { get; set; } = null!;

		public DbSet<Patent> Patents { get; set; } = null!;

		public DbSet<Parent> Parents { get; set; } = null!;
		public DbSet<Child> Children { get; set; } = null!;
		public DbSet<GrandChild> GrandChildren { get; set; } = null!;

		public DbSet<IdentityTable> Identities { get; set; } = null!;

		public DbSet<Issue4624ItemTicketDate> Issue4624ItemTicketDates { get; set; } = null!;
		public DbSet<Issue4624Item> Issue4624Items { get; set; } = null!;

		public DbSet<Master> Masters { get; set; } = null!;
		public DbSet<Detail> Details { get; set; } = null!;

		public DbSet<TypesTable> Types { get; set; } = null!;

		public DbSet<Issue4627Container> Containers { get; set; } = null!;

		public DbSet<Issue4628Other> Issue4628Others { get; set; } = null!;

		public DbSet<Issue4629Post> Issue4629Posts { get; set; } = null!;
		public DbSet<Issue4629Tag> Issue4629Tags { get; set; } = null!;

		public DbSet<Issue340Entity> Issue340Entities { get; set; } = null!;

		public DbSet<Issue4640Table> Issue4640 { get; set; } = null!;

		public DbSet<Issue212Table> Issue212 { get; set; } = null!;

		public DbSet<Issue4642Table1> Issue4642Table1 { get; set; } = null!;
		public DbSet<Issue4642Table2> Issue4642Table2 { get; set; } = null!;

		public DbSet<Issue4644Main> Issue4644Mains { get; set; } = null!;
		public DbSet<Issue4644PricedItem> Issue4644Priced { get; set; } = null!;

		public DbSet<Issue4649Table> Issue4649 { get; set; } = null!;

		public DbSet<Issue4662Table> Issue4662 { get; set; } = null!;

#if NET8_0_OR_GREATER
		public DbSet<Issue4663Entity> Issue4663 { get; set; } = null!;
#endif

		public DbSet<Issue4666BaseEntity> Issue4666 { get; set; } = null!;
		public DbSet<Issue4668Table> Issue4668 { get; set; } = null!;
		public DbSet<IssueEnumTable> IssueEnum { get; set; } = null!;

		public DbSet<Issue4783Record> Issue4783Records { get; set; } = null!;

		public DbSet<Issue5177Table> Issue5177 { get; set; } = null!;

		public DbSet<Issue5975TableOne> Issue5975TableOnes { get; set; } = null!;
		public DbSet<Issue5975TableTwo> Issue5975TableTwos { get; set; } = null!;

		public DbSet<Issue6181TableOne> Issue6181TableOnes { get; set; } = null!;
		public DbSet<Issue6181TableTwo> Issue6181TableTwos { get; set; } = null!;

		public DbSet<Issue5355LicenseProfile> Issue5355LicenseProfiles { get; set; } = null!;
		public DbSet<Issue5355Customer>       Issue5355Customers       { get; set; } = null!;

		public DbSet<Issue5547CustomerShare>  Issue5547CustomerShares  { get; set; } = null!;

#if !NETFRAMEWORK
		public DbSet<Issue5585Customer> Issue5585Customers { get; set; } = null!;
		public DbSet<Issue5585CustomerShare> Issue5585CustomerShares { get; set; } = null!;
		public DbSet<Issue5585User> Issue5585Users { get; set; } = null!;
#endif

		protected IssueContextBase(DbContextOptions options) : base(options)
		{
		}

		/// <summary>
		/// Mapped database function without client implementation. Its translation contains constants.
		/// </summary>
		public static string ReplaceOneWithNine(string? value) => throw new NotSupportedException();

		protected override void OnModelCreating(ModelBuilder modelBuilder)
		{
			modelBuilder
				.HasDbFunction(typeof(IssueContextBase).GetMethod(nameof(ReplaceOneWithNine))!)
				.HasTranslation(args =>
				{
#if !NETFRAMEWORK
					var value = args[0];
					var one   = new SqlConstantExpression("1", typeof(string), value.TypeMapping);
					var nine  = new SqlConstantExpression("9", typeof(string), value.TypeMapping);

					return new SqlFunctionExpression("replace", [value, one, nine], true, [true, false, false], typeof(string), value.TypeMapping);
#else
					var value = args.First();
					var one   = new SqlConstantExpression(System.Linq.Expressions.Expression.Constant("1"), value.TypeMapping);
					var nine  = new SqlConstantExpression(System.Linq.Expressions.Expression.Constant("9"), value.TypeMapping);

					return SqlFunctionExpression.Create("replace", [value, one, nine], typeof(string), value.TypeMapping);
#endif
				});

			modelBuilder.Entity<Issue73Entity>(b =>
			{
				b.HasKey(x => new { x.Id });

				b.HasOne(x => x.Parent!)
					.WithMany(x => x.Childs)
					.HasForeignKey(x => new { x.ParentId })
					.HasPrincipalKey(x => new { x.Id });

				b.HasData(
				[
					new Issue73Entity
					{
						Id = 2,
						Name = "Name1_2",
					},
					new Issue73Entity
					{
						Id = 3,
						Name = "Name1_3",
						ParentId = 2
					},
				]);
			});
			modelBuilder
				.Entity<Patent>()
				.HasOne(p => p.Assessment!)
				.WithOne(pa => pa.Patent)
				.HasForeignKey<PatentAssessment>(pa => pa.PatentId)
				.OnDelete(DeleteBehavior.Restrict);

			modelBuilder.Entity<Parent>(e =>
			{
				e.Property(e => e.Id).ValueGeneratedNever();
				e.Property(e => e.ParentId).IsRequired(false);
				e.HasMany(e => e.Children).WithOne(e => e.Parent).HasForeignKey(e => e.ParentId);
				e.HasOne(e => e.ParentsParent).WithMany(e => e.ParentChildren).HasForeignKey(e => e.ParentId).OnDelete(DeleteBehavior.NoAction);

				e.HasData(new Parent() { Id = 2 }, new Parent() { Id = 1, ParentId = 2 });
			});
			modelBuilder.Entity<Child>(e =>
			{
				e.Property(e => e.Id).ValueGeneratedNever();
				e.Property(e => e.ParentId);
				e.HasMany(e => e.GrandChildren).WithOne(e => e.Child).HasForeignKey(e => e.ChildId);

				e.HasData(new Child() { Id = 11, ParentId = 1, IsActive = true }, new Child() { Id = 12, ParentId = 2, IsActive = false });
			});
			modelBuilder.Entity<GrandChild>(e =>
			{
				e.Property(e => e.Id).ValueGeneratedNever();
				e.Property(e => e.ChildId);

				e.HasData(new GrandChild() { Id = 21, ChildId = 11 }, new GrandChild() { Id = 22, ChildId = 12 });
			});

			modelBuilder.Entity<ShadowTable>(e =>
			{
				e.Property(e => e.Id).ValueGeneratedNever();
				e.Property<bool>("IsDeleted").IsRequired();
				e.HasQueryFilter(p => !EF.Property<bool>(p, "IsDeleted"));
			});

			modelBuilder.Entity<Issue4624Item>(e =>
			{
				e.HasMany(e => e.ItemTicketDates).WithOne(e => e.Item).HasForeignKey(e => e.ItemId);
				e.HasMany(e => e.Entries).WithOne(e => e.Item).HasForeignKey(e => e.AclItemId);
			});
			modelBuilder.Entity<Issue4624Entry>();
			modelBuilder.Entity<Issue4624ItemTicketDate>();

			modelBuilder.Entity<Master>(e =>
			{
				e.HasMany(e => e.Details).WithOne(e => e.Master).HasForeignKey(e => e.MasterId);

				e.HasData(new Master() { Id = 1 });
			});
			modelBuilder.Entity<Detail>(e =>
			{
				e.HasData(new Detail() { Id = 1, MasterId = 1 }, new Detail() { Id = 2, MasterId = 1 });
			});

			modelBuilder.Entity<TypesTable>(e =>
			{
				e.Property(e => e.DateTimeOffsetWithConverter).HasConversion(new DateTimeOffsetToBinaryConverter());
				e.Property(e => e.DateTimeOffsetNWithConverter).HasConversion(new DateTimeOffsetToBinaryConverter());

				e.HasData(
					new TypesTable() { Id = 1 },
					new TypesTable()
					{
						Id = 2,
						DateTimeOffset = TestData.DateTimeOffset,
						DateTimeOffsetN = TestData.DateTimeOffset
					});
			});

			modelBuilder.Entity<Issue4627Container>(e =>
			{
				e.HasKey(x => x.Id);
				e.Property(x => x.Id).UseIdentityColumn();
			});
			modelBuilder.Entity<Issue4627Item>(e =>
			{
				e.HasKey(x => x.Id);
				e.Property(x => x.Id).UseIdentityColumn();

				e.HasOne(a => a.Container)
					.WithMany(b => b.Items)
					.IsRequired()
					.HasForeignKey(a => a.ContainerId);
			});
			modelBuilder.Entity<Issue4627ChildItem>(e =>
			{
				e.HasKey(e => e.Id);
				e.Property(e => e.Id).ValueGeneratedNever();

				// semantically each ChildItem is also an Item, hence one-to-one relationship with Id as FK
				e.HasOne(a => a.Parent)
					.WithOne(b => b.Child)
					.IsRequired()
					.HasForeignKey<Issue4627ChildItem>(a => a.Id);
			});

			modelBuilder.Entity<Issue4628Other>(e =>
			{
				e.HasData(new Issue4628Other() { Id = 1 });
			});
			modelBuilder.Entity<Issue4628Inherited>(e =>
			{
				e.HasData(new Issue4628Inherited() { Id = 11, OtherId = 1, SomeValue = "Value 11" });
			});

			modelBuilder.Entity<Issue4629Post>(e =>
			{
				e.HasMany(e => e.Tags).WithOne(e => e.Post).HasForeignKey(e => e.PostId);

				e.HasData(new Issue4629Post() { Id = 1 });
				e.HasData(new Issue4629Post() { Id = 2 });
			});
			modelBuilder.Entity<Issue4629Tag>(e =>
			{
				e.HasData(new Issue4629Tag() { Id = 1, PostId = 1, Weight = 10 });
				e.HasData(new Issue4629Tag() { Id = 2, PostId = 1, Weight = 7 });
				e.HasData(new Issue4629Tag() { Id = 3, PostId = 2, Weight = 0 });
				e.HasData(new Issue4629Tag() { Id = 4, PostId = 2, Weight = 6 });
				e.HasData(new Issue4629Tag() { Id = 5, PostId = 2, Weight = 4 });
				e.HasData(new Issue4629Tag() { Id = 6, PostId = 2, Weight = 3 });
			});

			modelBuilder.Entity<Issue340Entity>();

			modelBuilder.Entity<Issue4640Table>(e =>
			{
				e.Property(e => e.Id).ValueGeneratedNever();

				var converter = new ValueConverter<List<Issue4640Items>?, string>(
					v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
					v => JsonSerializer.Deserialize<List<Issue4640Items>>(v, (JsonSerializerOptions?)null));

				e.Property(e => e.Items)
					.HasConversion(converter)
					.Metadata
					.SetValueComparer(new ValueComparer<List<Issue4640Items>?>(
						(c1, c2) => c1!.SequenceEqual(c2!),
						c => c!.Aggregate(0, (a, v) => a ^ v.GetHashCode()),
						c => c!.ToList()));
			});

			modelBuilder.Entity<Issue212Table>(e =>
			{
				e.HasKey(x => new { x.Id, x.Value });
				e.Property(x => x.Value)
					.IsRequired(true)
					.HasMaxLength(20)
					.IsUnicode(false);
			});

			modelBuilder.Entity<Issue4642Table2>(builder =>
			{
				builder.HasKey(x => new { x.Id, x.SystemId });
				builder.Property(x => x.SystemId)
					.IsRequired(true)
					.HasMaxLength(20)
					.IsUnicode(false);
			});
			modelBuilder.Entity<Issue4642Table1>(builder =>
			{
				builder.HasKey(x => x.Id);
			});

			// disabled for now as it blocks tests execution
#if !NETFRAMEWORK
			modelBuilder.Ignore<Issue4644EntityBase>();
			modelBuilder.Entity<Issue4644BaseItem>(bb =>
			{
				bb.ToTable("Issue245MainDetails");
			});
			modelBuilder.Entity<Issue4644Main>(bb =>
			{
				bb.HasOne(m => m.Details)
					.WithOne(d => d!.Main!);
			});
			modelBuilder.Entity<Issue4644PricedItem>(bb =>
			{
				bb.ToTable("Issue245PricedDetails");
			});
#endif

			modelBuilder.Entity<Issue4649Table>(b =>
			{
				b.HasKey(e => e.Id);

				b.Property(e => e.Id)
					.UseIdentityColumn();
			});

			modelBuilder.Entity<Issue4662Table>(b =>
			{
				b.Property(e => e.Value)
					.HasConversion<string>()
					.HasMaxLength(50);
			});

#if NET8_0_OR_GREATER
			modelBuilder.Entity<Issue4663Entity>(b =>
			{
				b.ComplexProperty(
					cp => cp.Value,
					cp =>
					{
						cp.Property(p => p.Value).HasColumnName("ColumnPropA");
					});
			});
#endif

			modelBuilder.Entity<Issue4666BaseEntity>(builder =>
			{
				builder.Property(e => e.Id).ValueGeneratedNever();

				builder.HasDiscriminator(x => x.Type)
					.HasValue<Issue4666BaseEntity>(Issue4666EntityType.None)
					.HasValue<Issue4666Type1Entity>(Issue4666EntityType.Type1)
					.HasValue<Issue4666Type2Entity>(Issue4666EntityType.Type2);
			});

			modelBuilder.Entity<Issue4668TableBase>();
			modelBuilder.Entity<Issue4668Table>(builder =>
			{
				builder.HasBaseType((Type?)null);
			});

			modelBuilder.Entity<Issue4671Entity1>();

			modelBuilder.Entity<IssueEnumTable>();

			modelBuilder.Entity<Issue4783Record>(builder =>
			{
				builder.Property(e => e.StatusString).HasConversion<string>();
				builder.Property(e => e.StatusConverter).HasConversion(new EnumToStringConverter<Issue4783Status>());

				builder.Property(e => e.NullableStatusString).HasConversion<string>();
				builder.Property(e => e.NullableStatusConverter).HasConversion(new EnumToStringConverter<Issue4783Status>());
			});

			modelBuilder.Entity<Issue5177Table>(e =>
			{
				e.Property(e => e.Id).ValueGeneratedNever();

				var converter = new ValueConverter<Issue5177Table.GuidValue, Guid>(
					v => v.Value,
					v => new Issue5177Table.GuidValue() { Value = v });

				e.Property(e => e.Value).HasConversion(converter);
			});

			// CLR-only conversions: the nullable one delegates to the plain one, as in the issue
			var issue5975Converter = new ValueConverter<DateTime, DateTime>(
				v => Issue5975ToStore(v),
				v => Issue5975FromStore(v));
			var issue5975NullableConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue5975Converter.ConvertToProvider(v.Value) : (DateTime?)null,
				v => v != null ? (DateTime?)issue5975Converter.ConvertFromProvider(v.Value) : (DateTime?)null);

			modelBuilder.Entity<Issue5975TableOne>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();
				b.Property(e => e.FromDate).HasConversion(issue5975NullableConverter);
				b.Property(e => e.ToDate).HasConversion(issue5975NullableConverter);
			});

			modelBuilder.Entity<Issue5975TableTwo>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();
				b.Property(e => e.FromDate).HasConversion(issue5975NullableConverter);
				b.Property(e => e.ToDate).HasConversion(issue5975NullableConverter);

				b.HasOne(e => e.TableOne)
					.WithMany()
					.HasForeignKey(e => e.TableOneId);
			});

			// delegates the same way, to a conversion that stores differently
			var issue6181OtherConverter = new ValueConverter<DateTime, DateTime>(
				v => v.AddHours(2),
				v => v.AddHours(-2));
			var issue6181OtherNullableConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181OtherConverter.ConvertToProvider(v.Value) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181OtherConverter.ConvertFromProvider(v.Value) : (DateTime?)null);

			// delegates through a holder that is not set while the model is mapped
			Issue6181ConverterHolder? issue6181Holder = null;
			var issue6181HeldConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181Holder!.Converter.ConvertToProvider(v.Value) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181Holder!.Converter.ConvertFromProvider(v.Value) : (DateTime?)null);

			// delegates to a converter whose delegates are its own, not compiled from its expressions
			var issue6181Overriding = new Issue6181OverridingConverter();
			var issue6181OverriddenConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181Overriding.ConvertToProvider(v.Value) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181Overriding.ConvertFromProvider(v.Value) : (DateTime?)null);

#if !NETFRAMEWORK
			// the same, overriding the typed delegate the untyped one is built from (absent in EF Core 3.1)
			var issue6181TypedOverriding = new Issue6181TypedOverridingConverter();
			var issue6181TypedOverriddenConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181TypedOverriding.ConvertToProvider(v.Value) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181TypedOverriding.ConvertFromProvider(v.Value) : (DateTime?)null);
#endif

			// one delegate call nested in another: issue5975Converter, then issue6181OtherConverter
			var issue6181ChainedNullableConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181OtherConverter.ConvertToProvider((DateTime)issue5975Converter.ConvertToProvider(v.Value)!) : (DateTime?)null,
				v => v != null ? (DateTime?)issue5975Converter.ConvertFromProvider((DateTime)issue6181OtherConverter.ConvertFromProvider(v.Value)!) : (DateTime?)null);
			var issue6181ChainedConverter = new ValueConverter<DateTime, DateTime>(
				v => Issue5975ToStore(v).AddHours(2),
				v => Issue5975FromStore(v.AddHours(-2)));

			// the target reads its parameter twice; the delegated call evaluates the counted argument once
			var issue6181TwiceConverter = new ValueConverter<DateTime, DateTime>(
				v => Issue6181Twice(v, v),
				v => Issue5975FromStore(v));
			var issue6181CountedConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181TwiceConverter.ConvertToProvider(Issue6181Counted(v.Value)) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181TwiceConverter.ConvertFromProvider(v.Value) : (DateTime?)null);

			// a user-defined conversion in the argument, into the target reading its parameter twice
			var issue6181CastConverter = new ValueConverter<Issue6181Stamp?, DateTime?>(
				v => v != null ? (DateTime?)issue6181TwiceConverter.ConvertToProvider((DateTime)v) : (DateTime?)null,
				v => v != null ? new Issue6181Stamp((DateTime)issue6181TwiceConverter.ConvertFromProvider(v.Value)!) : null);

			// the target reads its parameter once, on a branch never taken; the delegated call still evaluates the argument
			var issue6181GatedTarget = new ValueConverter<DateTime, DateTime>(
				v => Issue6181Converting(Issue6181Never ? v : Issue6181Fixed),
				v => v);
			var issue6181GatedConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181GatedTarget.ConvertToProvider(Issue6181Counted(v.Value)) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181GatedTarget.ConvertFromProvider(v.Value) : (DateTime?)null);

			// the argument reads a field the target advances before it reads its parameter
			var issue6181ClockTarget = new ValueConverter<DateTime, DateTime>(
				v => Issue6181ReadAfter(Issue6181AdvanceClock(), v),
				v => v);
			var issue6181ClockConverter = new ValueConverter<DateTime?, DateTime?>(
				v => v != null ? (DateTime?)issue6181ClockTarget.ConvertToProvider(Issue6181TheClock.Now) : (DateTime?)null,
				v => v != null ? (DateTime?)issue6181ClockTarget.ConvertFromProvider(v.Value) : (DateTime?)null);

			modelBuilder.Entity<Issue6181TableOne>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();
				b.Property(e => e.CreatedOn).HasConversion(issue5975Converter);
				b.Property(e => e.ChainedOn).HasConversion(issue6181ChainedConverter);
				b.Property(e => e.FromDate).HasConversion(issue5975NullableConverter);
				b.Property(e => e.ToDate).HasConversion(issue5975NullableConverter);
			});

			modelBuilder.Entity<Issue6181TableTwo>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();
				b.Property(e => e.FromDate).HasConversion(issue5975NullableConverter);
				b.Property(e => e.ToDate).HasConversion(issue5975NullableConverter);
				b.Property(e => e.OtherDate).HasConversion(issue6181OtherNullableConverter);
				b.Property(e => e.HeldDate).HasConversion(issue6181HeldConverter);
				b.Property(e => e.OverriddenDate).HasConversion(issue6181OverriddenConverter);
#if !NETFRAMEWORK
				b.Property(e => e.TypedOverriddenDate).HasConversion(issue6181TypedOverriddenConverter);
#endif
				b.Property(e => e.ChainedDate).HasConversion(issue6181ChainedNullableConverter);
				b.Property(e => e.CountedDate).HasConversion(issue6181CountedConverter);
				b.Property(e => e.GatedDate).HasConversion(issue6181GatedConverter);
				b.Property(e => e.CastDate).HasConversion(issue6181CastConverter);
				b.Property(e => e.ClockDate).HasConversion(issue6181ClockConverter);

				b.HasOne(e => e.TableOne)
					.WithMany()
					.HasForeignKey(e => e.TableOneId);
			});

			modelBuilder.Entity<Issue5388Task>().Property(x => x.IsArchived)
				.IsRequired()
				.HasConversion<short>(); // bool stored as smallint in database

			modelBuilder.Entity<Issue5355LicenseProfile>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();

				b.HasData(
					new Issue5355LicenseProfile { Id = 1, License = "12345" },
					new Issue5355LicenseProfile { Id = 2, License = "67890" });
			});

			modelBuilder.Entity<Issue5355Customer>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();

				b.HasOne(e => e.Profile)
					.WithMany()
					.HasForeignKey(e => e.ProfileId);

				b.HasData(
					new Issue5355Customer { Id = 1, ProfileId = 1, Name = "Alice Smith" },
					new Issue5355Customer { Id = 2, ProfileId = 1, Name = "Bob Jones"   },
					new Issue5355Customer { Id = 3, ProfileId = 2, Name = "Carol Davis" });
			});

			modelBuilder.Entity<Issue5547CustomerShare>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();

				b.HasOne(e => e.Customer)
					.WithMany()
					.HasForeignKey(e => e.CustomerId);

				b.HasData(
					new Issue5547CustomerShare { Id = 1, CustomerId = 1 },
					new Issue5547CustomerShare { Id = 2, CustomerId = 2 },
					new Issue5547CustomerShare { Id = 3, CustomerId = 3 });
			});

#if !NETFRAMEWORK
			modelBuilder.Entity<Issue5585Customer>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();

				b.HasMany(e => e.CustomerShares)
					.WithOne(e => e.Customer)
					.HasForeignKey(e => e.CustomerId);

				b.HasData(
					new Issue5585Customer { Id = 1, Name = "Alice Smith" },
					new Issue5585Customer { Id = 2, Name = "Bob Jones"   });
			});

			modelBuilder.Entity<Issue5585CustomerShare>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();

				b.HasMany(e => e.Users)
					.WithMany(e => e.CustomerShares)
					.UsingEntity(j => j.HasData(
						new { CustomerSharesId = 1, UsersId = 1 },
						new { CustomerSharesId = 2, UsersId = 1 },
						new { CustomerSharesId = 3, UsersId = 2 }));

				b.HasData(
					new Issue5585CustomerShare { Id = 1, CustomerId = 1 },
					new Issue5585CustomerShare { Id = 2, CustomerId = 1 },
					new Issue5585CustomerShare { Id = 3, CustomerId = 2 });
			});

			modelBuilder.Entity<Issue5585User>(b =>
			{
				b.Property(e => e.Id).ValueGeneratedNever();

				b.HasData(
					new Issue5585User { Id = 1, Email = "user@mail.com"  },
					new Issue5585User { Id = 2, Email = "other@mail.com" });
			});
#endif
		}

		static DateTime Issue5975ToStore  (DateTime v) => v.AddHours(1);
		static DateTime Issue5975FromStore(DateTime v) => v.AddHours(-1);

		public sealed class Issue6181Counts
		{
			public int Arguments   { get; set; }
			public int Conversions { get; set; }
		}

		// set by the test that reads it, so runs on other providers do not count into it
		public static readonly AsyncLocal<Issue6181Counts?> Issue6181Counting = new();

		internal static void Issue6181CountArgument()
		{
			if (Issue6181Counting.Value is { } counts)
				counts.Arguments++;
		}

		static void Issue6181CountConversion()
		{
			if (Issue6181Counting.Value is { } counts)
				counts.Conversions++;
		}

		static DateTime Issue6181Counted(DateTime v)
		{
			Issue6181CountArgument();
			return v;
		}

		static DateTime Issue6181Twice(DateTime first, DateTime second)
		{
			Issue6181CountConversion();
			return Issue5975ToStore(first).AddTicks(second.Ticks - first.Ticks);
		}

		static bool     Issue6181Never => false;
		static DateTime Issue6181Fixed => new(2020, 1, 1);

		static DateTime Issue6181Converting(DateTime v)
		{
			Issue6181CountConversion();
			return v;
		}

		sealed class Issue6181Clock
		{
			public DateTime Now;
			public DateTime Before;
		}

		static readonly Issue6181Clock Issue6181TheClock = new();

		static readonly Lock Issue6181ClockLock = new();

		// serializes the test runs on different providers, which share the clock
		public static void Issue6181WithClock(Action action)
		{
			lock (Issue6181ClockLock)
				action();
		}

		static DateTime Issue6181AdvanceClock()
		{
			Issue6181TheClock.Before = Issue6181TheClock.Now;
			Issue6181TheClock.Now    = Issue6181TheClock.Now.AddHours(1);
			return default;
		}

		// counts an argument read before the target advanced the clock
		static DateTime Issue6181ReadAfter(DateTime ignored, DateTime value)
		{
			Issue6181CountConversion();

			if (value == Issue6181TheClock.Before)
				Issue6181CountArgument();

			return value;
		}

		sealed class Issue6181ConverterHolder
		{
			public ValueConverter<DateTime, DateTime> Converter = new(v => v, v => v);
		}

		sealed class Issue6181OverridingConverter : ValueConverter<DateTime, DateTime>
		{
			public Issue6181OverridingConverter() : base(v => Issue5975ToStore(v), v => Issue5975FromStore(v))
			{
			}

			public override Func<object?, object?> ConvertToProvider   => base.ConvertToProvider;
			public override Func<object?, object?> ConvertFromProvider => base.ConvertFromProvider;
		}

#if !NETFRAMEWORK
		sealed class Issue6181TypedOverridingConverter : ValueConverter<DateTime, DateTime>
		{
			public Issue6181TypedOverridingConverter() : base(v => Issue5975ToStore(v), v => Issue5975FromStore(v))
			{
			}

			public override Func<DateTime, DateTime> ConvertToProviderTyped   => base.ConvertToProviderTyped;
			public override Func<DateTime, DateTime> ConvertFromProviderTyped => base.ConvertFromProviderTyped;
		}
#endif
	}
}
