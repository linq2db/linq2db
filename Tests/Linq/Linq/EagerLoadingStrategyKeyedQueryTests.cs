using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;
using LinqToDB.Tools.Comparers;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class EagerLoadingStrategyKeyedQueryTests : TestBase
	{
		#region Entities — 3-level hierarchy: Company → Department → Employee

		[Table]
		sealed class Company
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Department.CompanyId))]
			public List<Department> Departments { get; set; } = null!;
		}

		[Table]
		sealed class Department
		{
			[Column, PrimaryKey] public int     Id        { get; set; }
			[Column]             public int     CompanyId { get; set; }
			[Column]             public string? Name      { get; set; }
			[Column]             public bool    IsActive  { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Employee.DepartmentId))]
			public List<Employee> Employees { get; set; } = null!;
		}

		[Table]
		sealed class Employee
		{
			[Column, PrimaryKey] public int     Id           { get; set; }
			[Column]             public int     DepartmentId { get; set; }
			[Column]             public string? Name         { get; set; }
			[Column]             public int     Salary       { get; set; }
		}

		// Separate entity for second association tests (avoids table name collision)
		[Table]
		sealed class Contractor
		{
			[Column, PrimaryKey] public int     Id           { get; set; }
			[Column]             public int     DepartmentId { get; set; }
			[Column]             public string? Name         { get; set; }
			[Column]             public int     Rate         { get; set; }
		}

		[Table]
		sealed class Intern
		{
			[Column, PrimaryKey] public int     Id           { get; set; }
			[Column]             public int     DepartmentId { get; set; }
			[Column]             public string? Name         { get; set; }
			[Column]             public string? School       { get; set; }
		}

		static (Company[], Department[], Employee[], Contractor[], Intern[]) GenerateHierarchy()
		{
			var companies = Enumerable.Range(1, 3)
				.Select(i => new Company { Id = i, Name = "Company" + i })
				.ToArray();

			var departments = companies
				.SelectMany(c => Enumerable.Range(1, 2 + c.Id) // 3,4,5 departments per company
					.Select(j => new Department
					{
						Id        = c.Id * 100 + j,
						CompanyId = c.Id,
						Name      = $"Dept{c.Id}_{j}",
						IsActive  = j % 2 == 1, // odd = active
					}))
				.ToArray();

			var employees = departments
				.SelectMany(d => Enumerable.Range(1, (d.Id % 10)) // variable count per dept
					.Select(k => new Employee
					{
						Id           = d.Id * 100 + k,
						DepartmentId = d.Id,
						Name         = $"Emp{d.Id}_{k}",
						Salary       = 40000 + k * 5000,
					}))
				.ToArray();

			var contractors = departments
				.Where(d => d.IsActive) // only active depts have contractors
				.SelectMany(d => Enumerable.Range(1, 2)
					.Select(k => new Contractor
					{
						Id           = d.Id * 100 + k + 50,
						DepartmentId = d.Id,
						Name         = $"Ctr{d.Id}_{k}",
						Rate         = 100 + k * 25,
					}))
				.ToArray();

			var interns = departments
				.Where(d => d.Id % 2 == 0) // even-id depts get interns
				.SelectMany(d => Enumerable.Range(1, 1)
					.Select(k => new Intern
					{
						Id           = d.Id * 100 + k + 80,
						DepartmentId = d.Id,
						Name         = $"Int{d.Id}_{k}",
						School       = $"School{k}",
					}))
				.ToArray();

			return (companies, departments, employees, contractors, interns);
		}

		#endregion

		#region Query count interceptor

		sealed class SelectQueryCounter : CommandInterceptor
		{
			public int Count { get; set; }

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				var sql = command.CommandText;

				if (sql.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("CREATE", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("DROP", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
				{
					Count++;
				}

				return command;
			}
		}

		#endregion

		#region Global DefaultEagerLoadingStrategy — no WithKeyedLoadStrategy() needed

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_GlobalKeyedQuery_InlineCollection(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			// Enable KeyedQuery globally — no WithKeyedLoadStrategy() calls needed
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			if (!context.IsRemote()) counter.Count = 0;

			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			);

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			// 1 buffer harvester + 1 child query = 2 SELECT queries
			if (!context.IsRemote()) counter.Count.ShouldBe(2);
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_GlobalKeyedQuery_MultipleAssociations(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (_, departments, employees, contractors, _) = GenerateHierarchy();
			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			if (!context.IsRemote()) counter.Count = 0;

			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId == d.Id)
						.OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId == d.Id)
						.OrderBy(c => c.Id).ToList(),
				}
			);

			var result = query.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = contractors.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			// 1 buffer harvester + 2 child queries = 3 SELECT queries
			if (!context.IsRemote()) counter.Count.ShouldBe(3);
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_GlobalKeyedQuery_NestedTwoLevel(
			[DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = employees
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void LoadWith_GlobalKeyedQuery_SingleLevel(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			if (!context.IsRemote()) counter.Count = 0;

			// No WithKeyedLoadStrategy() — global strategy applies
			var query = tCo
				.LoadWith(c => c.Departments)
				.OrderBy(c => c.Id);

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var c in result)
			{
				var expected = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList();
				c.Departments.OrderBy(d => d.Id).ToList()
					.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}

			// 1 buffer harvester + 1 child query = 2 SELECT queries
			if (!context.IsRemote()) counter.Count.ShouldBe(2);
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_GlobalKeyedQuery_FirstOrDefault(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			if (!context.IsRemote()) counter.Count = 0;

			var result = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).FirstOrDefault();

			result.ShouldNotBeNull();

			var firstCompany = companies.OrderBy(c => c.Id).First();
			result.Id.ShouldBe(firstCompany.Id);

			var expectedDepts = departments
				.Where(d => d.CompanyId == firstCompany.Id)
				.OrderBy(d => d.Id)
				.ToList();

			AreEqual(expectedDepts, result.Departments, ComparerBuilder.GetEqualityComparer(expectedDepts));

			// 1 buffer harvester + 1 child query = 2 SELECT queries
			if (!context.IsRemote()) counter.Count.ShouldBe(2);
		}

		#endregion

		#region Child projection referencing non-key parent fields

		[Test]
		public void Select_KeyedQuery_ChildProjectsParentFieldFallback(
			[DataSources] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Child anonymous object includes c.Name (parent non-key field)
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							CompanyName = c.Name,
						})
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							CompanyName = c.Name,
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_NestedChildProjectsGrandparentFieldFallback(
			[DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Nested: employee projection includes c.Name (grandparent non-key field)
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.Select(e => new
								{
									e.Id,
									e.Name,
									CompanyName = c.Name,
								})
								.ToList(),
						})
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							Employees = employees
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.Select(e => new
								{
									e.Id,
									e.Name,
									CompanyName = c.Name,
								})
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_KeyedQuery_ChildProjectsParentFieldVerifyValuesFallback(
			[DataSources] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Child uses c.Name (non-key parent field) → falls back to Default strategy
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							CompanyName = c.Name,
						})
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);

			// Verify that parent field values are correctly propagated to each child row
			foreach (var c in result)
			{
				var company = companies.First(co => co.Id == c.Id);
				foreach (var d in c.Departments)
				{
					d.CompanyName.ShouldBe(company.Name);
				}
			}
		}

		[Test]
		public void Select_KeyedQuery_MixedChildrenSomeWithParentFieldsFallback(
			[DataSources] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// One child references c.Name (falls back to Default), another doesn't (stays KeyedQuery)
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					// This child references parent non-key field → Default fallback
					DeptWithCompanyName = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
						})
						.ToList(),
					// This child uses only FK key → KeyedQuery (Contains/VALUES)
					PlainDepts = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DeptWithCompanyName = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
						})
						.ToList(),
					PlainDepts = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// Mixed combinable + non-combinable eager loads in ONE query, nested variant - the highest-risk path flagged in
		// review (rests on EagerResultEnumerable.BuildPlan's ORDERING INVARIANT). Under global KeyedQuery, a Department
		// child that references a parent non-key field (c.Name) falls back to Default (a combinable candidate), but because
		// its OWN nested Employees load stays KeyedQuery it buffers => that whole harvester is NON-combinable and runs
		// first. A sibling Department child (also Default via the same fallback, no nested load) stays COMBINABLE and rides
		// the combined command with the main query. If the plan ever ran a non-combinable harvester against a combinable
		// sibling's not-yet-populated slot, a child collection would come back empty and AreEqual below would catch it.
		[Test]
		public void MixedCombinableAndNonCombinable_NestedKeyedUnderCombinable(
			[DataSources(false, TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			// Eager loads do not combine on a remote context, so it would run the same eager load as separate commands and
			// produce a differently-grouped baseline than the direct leg; remote legs are excluded above.
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			// Combining forced on: the ORDERING INVARIANT this test guards exists only in BuildPlan's combined path, so with
			// the policy switch off (the 6.x default) everything runs sequentially and there is no ordering left to violate.
			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery)
				.UseCombinedCommands(true));

			var counter = new SelectQueryCounter();
			db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			counter.Count = 0;

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					// Default fallback (parent non-key ref) + nested KeyedQuery Employees => buffered => NON-combinable
					DeptsWithEmployees = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
							Employees   = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.Select(e => new { e.Id, e.Name })
								.ToList(),
						})
						.ToList(),
					// Default fallback (parent non-key ref), no nested load => COMBINABLE sibling
					PlainDepts = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
						})
						.ToList(),
				};

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DeptsWithEmployees = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
							Employees   = employees
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.Select(e => new { e.Id, e.Name })
								.ToList(),
						})
						.ToList(),
					PlainDepts = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			// Anti-trivial guard: the non-combinable buffered harvester runs its own queries in addition to the combined
			// command, so a mixed plan is strictly more than a single round-trip (a fully-combined collapse would be 1).
			counter.Count.ShouldBeGreaterThan(1);
		}

		// The other side of the ordering guard. TryGetCombinedEagerEnumerable refuses the combined path for a layout where
		// a non-combinable harvester sits above a combinable one; the shape above is the SAFE mixed one — the buffered
		// harvesters take the low indices and the plain sibling the high one — so the guard has to keep letting it combine.
		// The test above cannot show that: its "more than one round-trip" guard passes just as happily when combining is
		// refused outright and everything runs sequentially, which is exactly how an over-eager guard would fail. Comparing
		// the two configurations does show it.
		[Test]
		public void MixedCombinableAndNonCombinable_StillCombines([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var off = MixedHierarchySelectCount(context, combinedCommands: false);
			var on  = MixedHierarchySelectCount(context, combinedCommands: true);

			on.ShouldBeLessThan(off);
		}

		int MixedHierarchySelectCount(string context, bool combinedCommands)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery)
				.UseCombinedCommands(combinedCommands));

			var counter = new SelectQueryCounter();
			db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			counter.Count = 0;

			// The same mixed shape as above: the nested KeyedQuery load makes DeptsWithEmployees buffered and therefore
			// non-combinable, while PlainDepts stays combinable.
			var result = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					DeptsWithEmployees = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							CompanyName = c.Name,
							Employees   = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.Select(e => new { e.Id, e.Name })
								.ToList(),
						})
						.ToList(),
					PlainDepts = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new { d.Id, CompanyName = c.Name })
						.ToList(),
				})
				.ToList();

			result.Count.ShouldBe(companies.Length);

			return counter.Count;
		}

		[Test]
		public void Select_KeyedQuery_ChildProjectsParentExpressionFallback(
			[DataSources] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Child projection uses expression involving parent field: c.Name + " dept"
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							Label = c.Name + " / " + d.Name,
						})
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							Label = c.Name + " / " + d.Name,
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[ActiveIssue(Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException",
			ErrorMessage = "Mismatch type argument #1, type diff: String!=Optional<Utf8>",
			Details = "no-issue: YDB Re2.PatternFromLike (LIKE UDF) requires a non-nullable String pattern; building it from a nullable column (the parent Name referenced in the child-filter method call) yields Optional<Utf8>. Needs nullable-pattern coercion in the YDB LIKE translation.")]
		[Test]
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		public void Select_KeyedQuery_ChildFilterUsesParentInMethodCallFallback(
			[DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Child filter uses parent field inside a method call (string.StartsWith),
			// not a simple binary comparison → falls back to Default
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id && d.Name!.StartsWith(c.Name!))
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Departments = departments
						.Where(d => d.CompanyId == c.Id && d.Name!.StartsWith(c.Name!))
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Concat with different eager-loaded details

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Concat_KeyedQuery_EagerLoadDifferentDetails(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			var (companies, departments, employees, contractors, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			// Branch 1: departments with filtered employees
			var query1 =
				from d in tDep
					.LoadWith(d => d.Employees, eq => eq.Where(e => e.Salary > 45000))
				where d.IsActive
				select new
				{
					d.Id,
					d.Name,
					Kind    = "Active",
					Workers = d.Employees.OrderBy(e => e.Id).Select(e => new { e.Id, e.Name }).ToList(),
				};

			// Branch 2: departments with contractors (different child type)
			var query2 =
				from d in tDep
				where !d.IsActive
				join c in tCtr on d.Id equals c.DepartmentId into cGroup
				select new
				{
					d.Id,
					d.Name,
					Kind    = "Inactive",
					Workers = cGroup.OrderBy(c => c.Id).Select(c => new { c.Id, c.Name }).ToList(),
				};

			var query  = query1.Concat(query2).WithKeyedLoadStrategy();
			var result = query.ToList();

			var expected = departments
				.Where(d => d.IsActive)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Kind    = "Active",
					Workers = employees
						.Where(e => e.DepartmentId == d.Id && e.Salary > 45000)
						.OrderBy(e => e.Id)
						.Select(e => new { e.Id, e.Name })
						.ToList(),
				})
				.Concat(departments
					.Where(d => !d.IsActive)
					.Select(d => new
					{
						d.Id,
						d.Name,
						Kind    = "Inactive",
						Workers = contractors
							.Where(c => c.DepartmentId == d.Id)
							.OrderBy(c => c.Id)
							.Select(c => new { c.Id, c.Name })
							.ToList(),
					}))
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Tests ported from UnionTests — basic patterns

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void LoadWith_KeyedQuery_SingleLevel(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = tCo
				.LoadWith(c => c.Departments)
				.OrderBy(c => c.Id)
				.WithKeyedLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var c in result)
			{
				var expected = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList();
				c.Departments.OrderBy(d => d.Id).ToList()
					.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_InlineCollection(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_FilteredChildren(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					ActiveDepts = tDep
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					ActiveDepts = departments
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_MultipleAssociations(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (_, departments, employees, contractors, _) = GenerateHierarchy();

			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			var query =
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = contractors.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_KeyedQuery_NestedTwoLevel(
			[DataSources(true)] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = tEmp.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
						})
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void Select_KeyedQuery_ScalarAndCollection(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllInformix)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					DeptCount = tDep.Count(d => d.CompanyId == c.Id),
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DeptCount = departments.Count(d => d.CompanyId == c.Id),
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Tests ported from UnionTests — FirstOrDefault

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_FirstOrDefault_SingleAssociation(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.FirstOrDefault();

			result.ShouldNotBeNull();
			result.Id.ShouldBe(1);
			result.Departments.Count.ShouldBe(departments.Count(d => d.CompanyId == 1));
		}

		[Test]
		public void Select_KeyedQuery_EmptyMaster_OnlyOneQuery(
			[DataSources(true)] string context)
		{
			using var db      = GetDataContext(context);
			using var tCo     = db.CreateLocalTable<Company>();
			using var tDep    = db.CreateLocalTable<Department>();
			var       counter = new SelectQueryCounter();

			if (!context.IsRemote()) db.AddInterceptor(counter);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			result.Count.ShouldBe(0);
			if (!context.IsRemote()) counter.Count.ShouldBe(1);
		}

		#endregion

		#region Tests ported from UnionTests — Association navigation

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Association_KeyedQuery_LoadWithSingleLevel(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = tCo
				.LoadWith(c => c.Departments)
				.OrderBy(c => c.Id);

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var c in result)
			{
				var expected = departments
					.Where(d => d.CompanyId == c.Id)
					.OrderBy(d => d.Id)
					.ToList();

				c.Departments.OrderBy(d => d.Id).ToList()
					.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Association_KeyedQuery_LoadWithThenLoad(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var query = tCo
				.LoadWith(c => c.Departments)
				.ThenLoad(d => d.Employees)
				.OrderBy(c => c.Id);

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var c in result)
			{
				var expectedDepts = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList();
				c.Departments.Count.ShouldBe(expectedDepts.Count);

				foreach (var d in c.Departments)
				{
					var expectedEmps = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList();
					d.Employees.OrderBy(e => e.Id).ToList()
						.ShouldBe(expectedEmps, ComparerBuilder.GetEqualityComparer(expectedEmps));
				}
			}
		}

		#endregion

		#region Tests ported from UnionTests — Root marker

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void RootWithKeyedLoadStrategy_SingleChild(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo.WithKeyedLoadStrategy()
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void RootWithKeyedLoadStrategy_MultipleChildren(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (_, departments, employees, contractors, _) = GenerateHierarchy();

			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			var query =
				from d in tDep.WithKeyedLoadStrategy()
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				};

			var result = query.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = contractors.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Tests ported from UnionTests — ToDictionary

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_ToDictionaryInSelect(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					DepartmentsByKey = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(d => d.Id),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DepartmentsByKey = departments
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(d => d.Id),
				})
				.ToList();

			result.Count.ShouldBe(expected.Count);
			for (int i = 0; i < expected.Count; i++)
			{
				result[i].Id.ShouldBe(expected[i].Id);
				result[i].Name.ShouldBe(expected[i].Name);
				result[i].DepartmentsByKey.Count.ShouldBe(expected[i].DepartmentsByKey.Count);
				foreach (var kvp in expected[i].DepartmentsByKey)
				{
					result[i].DepartmentsByKey.ShouldContainKey(kvp.Key);
					var actual = result[i].DepartmentsByKey[kvp.Key];
					actual.Id.ShouldBe(kvp.Value.Id);
					actual.Name.ShouldBe(kvp.Value.Name);
					actual.CompanyId.ShouldBe(kvp.Value.CompanyId);
				}
			}
		}

		#endregion

		#region Cardinality semantics — Single / SingleAsync

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_Single_OneParent(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = (
				from c in tCo
				where c.Id == 1
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy().Single();

			result.Id.ShouldBe(1);
			result.Departments.Count.ShouldBe(departments.Count(d => d.CompanyId == 1));
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_Single_MultipleParents_Throws(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// No filter — multiple companies match. Single() must throw the standard
			// LINQ "more than one element" InvalidOperationException.
			var query = (
				from c in tCo
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var act = () => query.Single();
			act.ShouldThrow<InvalidOperationException>();
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_SingleOrDefault_MultipleParents_Throws(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = (
				from c in tCo
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			var act = () => query.SingleOrDefault();
			act.ShouldThrow<InvalidOperationException>();
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public async Task Select_KeyedQuery_SingleAsync_MultipleParents_Throws(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = (
				from c in tCo
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy();

			await Assert.ThatAsync(async () => await query.SingleAsync(), Throws.TypeOf<InvalidOperationException>());
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public async Task Select_KeyedQuery_FirstAsync_OneParent(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = await (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithKeyedLoadStrategy().FirstAsync();

			var expectedFirst = companies.OrderBy(c => c.Id).First();
			result.Id.ShouldBe(expectedFirst.Id);
			result.Departments.Count.ShouldBe(departments.Count(d => d.CompanyId == expectedFirst.Id));
		}

		#endregion

		#region Mixed-operator dependency — Contains rewrite gating

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void LoadWith_KeyedQuery_MixedOperatorDependency(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// The predicate references parent's Id in BOTH equality (CompanyId == c.Id) AND
			// non-equality (Id > c.Id). The Contains rewrite path can only handle the equality
			// half; the gating helper forces a fall-back to SelectMany + VALUES JOIN, which
			// resolves both references correctly.
			var query = tCo
				.LoadWith(c => c.Departments.Where(d => d.CompanyId == c.Id && d.Id > c.Id))
				.OrderBy(c => c.Id)
				.WithKeyedLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);
			foreach (var c in result)
			{
				var expectedDepts = departments
					.Where(d => d.CompanyId == c.Id && d.Id > c.Id)
					.OrderBy(d => d.Id)
					.ToList();
				c.Departments.OrderBy(d => d.Id).ToList()
					.ShouldBe(expectedDepts, ComparerBuilder.GetEqualityComparer(expectedDepts));
			}
		}

		#endregion

		// HANA's LATERAL only correlates to a base-table field, and KeyedQuery correlates these collections to the
		// literal VALUES key set — the limitation linq2db#5940 tracks.
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL")]
		public void Select_KeyedQuery_DetailReshapedBeforeTerminalSelect(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Each collection filters on CompanyId == c.Id, then reshapes the rows before the terminal Select:
			// a grouping projected twice, a grouping on a column other than the parent key, and a projection
			// projected again. The terminal Select reads a grouping or an anonymous row, which has no CompanyId.
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Sums = tDep
						.Where(d => d.CompanyId == c.Id)
						.GroupBy(d => d.CompanyId)
						.Select(g => new { S = g.Sum(x => x.Id) })
						.Select(r => r.S)
						.ToList(),
					ActiveCounts = tDep
						.Where(d => d.CompanyId == c.Id)
						.GroupBy(d => d.IsActive)
						.Select(g => new { g.Key, Count = g.Count() })
						.ToList(),
					Names = tDep
						.Where(d => d.CompanyId == c.Id)
						.Select(d => new { d.Id, d.Name })
						.Select(r => r.Name)
						.ToList(),
				};

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);
			foreach (var c in result)
			{
				var children = departments
					.Where(d => d.CompanyId == c.Id)
					.ToList();

				c.Sums
					.ShouldBe(new[] { children.Sum(d => d.Id) });
				c.ActiveCounts
					.OrderBy(g => g.Key)
					.Select(g => (g.Key, g.Count))
					.ShouldBe(children
						.GroupBy(d => d.IsActive)
						.OrderBy(g => g.Key)
						.Select(g => (g.Key, g.Count())));
				c.Names
					.OrderBy(n => n)
					.ShouldBe(children
						.Select(d => d.Name)
						.OrderBy(n => n));
			}
		}

		#region Detail-side Take/Skip — scoped per parent (#5936)

		// Gated for now: HANA's LATERAL only correlates to a base-table field, and KeyedQuery's correlates to the
		// literal VALUES key set — linq2db#5940 tracks the ROW_NUMBER fallback. Default (correlated to Company.Id)
		// and CteUnion (correlated to its key CTE) are unaffected.
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		public void Select_KeyedQuery_DetailTakeIsPerParent(
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Symmetry guard on the path the fix does not change: an explicitly filtered child table
			// already builds the correlated VALUES-join shape, so its limit is per parent under every
			// strategy. The association form below is the one that reaches the Contains rewrite.
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = tDep.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).Take(2).ToList(),
				};

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);
			foreach (var c in result)
			{
				var expectedDepts = departments
					.Where(d => d.CompanyId == c.Id)
					.OrderBy(d => d.Id)
					.Take(2)
					.ToList();
				c.Departments.OrderBy(d => d.Id).ToList()
					.ShouldBe(expectedDepts, ComparerBuilder.GetEqualityComparer(expectedDepts));
			}
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL")]
		public void Select_KeyedQuery_AssociationDetailSkipTakeIsPerParent(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// A global Skip drops rows from the first parent only, so the offset has to be per parent
			// as well as the limit.
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = c.Departments.OrderBy(d => d.Id).Skip(1).Take(2).Select(d => new { d.Id, d.Name }).ToArray(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);
			foreach (var c in result)
			{
				var expectedIds = departments
					.Where(d => d.CompanyId == c.Id)
					.OrderBy(d => d.Id)
					.Skip(1)
					.Take(2)
					.Select(d => d.Id)
					.ToList();
				c.Departments.Select(d => d.Id).OrderBy(id => id).ToList()
					.ShouldBe(expectedIds);
			}
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL")]
		public void Select_KeyedQuery_AssociationDetailTakeIsPerParent(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// The reported shape: an association, limited, projected to a type that drops the FK
			// (CompanyId) — so the child query goes through the terminal-Select envelope wrap.
			// The ordering key stays in the projection: dropping it hits #5935, a separate defect.
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Departments = c.Departments.OrderBy(d => d.Id).Take(2).Select(d => new { d.Id, d.Name }).ToArray(),
				}
			).WithKeyedLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);
			foreach (var c in result)
			{
				var expectedIds = departments
					.Where(d => d.CompanyId == c.Id)
					.OrderBy(d => d.Id)
					.Take(2)
					.Select(d => d.Id)
					.ToList();
				c.Departments.Select(d => d.Id).OrderBy(id => id).ToList()
					.ShouldBe(expectedIds);
			}
		}

		#endregion

		#region Wide projection — exercises BuildValueTupleType beyond 56 fields

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_WideProjection(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// 60 distinct scalar slots in the projection — used to throw with the old
			// 56-field cap on BuildValueTupleType. Each `c.Id * N` is a distinct binary
			// SQL expression that lands as its own placeholder in the buffer carrier.
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					f01 = c.Id *  1, f02 = c.Id *  2, f03 = c.Id *  3, f04 = c.Id *  4, f05 = c.Id *  5,
					f06 = c.Id *  6, f07 = c.Id *  7, f08 = c.Id *  8, f09 = c.Id *  9, f10 = c.Id * 10,
					f11 = c.Id * 11, f12 = c.Id * 12, f13 = c.Id * 13, f14 = c.Id * 14, f15 = c.Id * 15,
					f16 = c.Id * 16, f17 = c.Id * 17, f18 = c.Id * 18, f19 = c.Id * 19, f20 = c.Id * 20,
					f21 = c.Id * 21, f22 = c.Id * 22, f23 = c.Id * 23, f24 = c.Id * 24, f25 = c.Id * 25,
					f26 = c.Id * 26, f27 = c.Id * 27, f28 = c.Id * 28, f29 = c.Id * 29, f30 = c.Id * 30,
					f31 = c.Id * 31, f32 = c.Id * 32, f33 = c.Id * 33, f34 = c.Id * 34, f35 = c.Id * 35,
					f36 = c.Id * 36, f37 = c.Id * 37, f38 = c.Id * 38, f39 = c.Id * 39, f40 = c.Id * 40,
					f41 = c.Id * 41, f42 = c.Id * 42, f43 = c.Id * 43, f44 = c.Id * 44, f45 = c.Id * 45,
					f46 = c.Id * 46, f47 = c.Id * 47, f48 = c.Id * 48, f49 = c.Id * 49, f50 = c.Id * 50,
					f51 = c.Id * 51, f52 = c.Id * 52, f53 = c.Id * 53, f54 = c.Id * 54, f55 = c.Id * 55,
					f56 = c.Id * 56, f57 = c.Id * 57, f58 = c.Id * 58, f59 = c.Id * 59, f60 = c.Id * 60,
					Departments = tDep.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
				};

			var result = query.WithKeyedLoadStrategy().ToList();

			result.Count.ShouldBe(companies.Length);
			for (int i = 0; i < result.Count; i++)
			{
				result[i].Id.ShouldBe(companies[i].Id);
				result[i].f60.ShouldBe(companies[i].Id * 60);
				result[i].Departments.Count.ShouldBe(departments.Count(d => d.CompanyId == companies[i].Id));
			}
		}

		#endregion

		#region Concurrency — shared cached query must not share per-execution key state

		// Regression for MAJ001: the keyed keys were once build-time state baked into the
		// cached query, so concurrent executions of the same cached query clobbered each other's
		// key sets — producing empty or cross-loaded child collections. Keys are now isolated per
		// execution via the harvester-results array, so this must stay green under concurrency.
		// Scoped to providers whose CreateLocalTable tables are visible across connections.
		[Test]
		[NoBaselines("Multi-threading")]
		public void KeyedQuery_ConcurrentExecutions_DoNotShareKeyState(
			[IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			using var d2 = new DisableLogging();

			var (companies, departments, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Warm the query cache once so every worker hits the same cached Query<T> (the shared holder).
			RunKeyed(db, 3);

			const int workers            = 8;
			const int iterationsPerWorker = 12;

			var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();

			RunConcurrently(workers, w =>
			{
				for (var it = 0; it < iterationsPerWorker; it++)
				{
					// Vary the filter so concurrent executions extract different key sets.
					var maxId = (w + it) % 3 + 1;

					try
					{
						using var ldb = GetDataContext(context);

						var rows = RunKeyed(ldb, maxId);

						var gotDeptIds = rows.SelectMany(r => r.Departments).Select(d => d.Id).OrderBy(id => id).ToList();
						var expDeptIds = departments.Where(d => d.CompanyId <= maxId).Select(d => d.Id).OrderBy(id => id).ToList();

						if (!gotDeptIds.SequenceEqual(expDeptIds))
							failures.Enqueue($"maxId={maxId}: expected depts [{string.Join(",", expDeptIds)}], got [{string.Join(",", gotDeptIds)}]");

						foreach (var r in rows)
							foreach (var d in r.Departments)
								if (d.CompanyId != r.Id)
									failures.Enqueue($"maxId={maxId}: company {r.Id} got foreign dept {d.Id} (CompanyId={d.CompanyId})");
					}
					catch (Exception ex)
					{
						failures.Enqueue($"maxId={maxId}: {ex.GetType().Name}: {ex.Message}");
					}
				}
			});

			failures.ShouldBeEmpty();
		}

		// Company → Departments eager load under the KeyedQuery strategy, resolved by type so it can
		// run on any context (the shared tables are created once by the caller).
		static List<CompanyWithDepartments> RunKeyed(IDataContext db, int maxId)
		{
			var query =
				from c in db.GetTable<Company>()
				where c.Id <= maxId
				orderby c.Id
				select new CompanyWithDepartments
				{
					Id          = c.Id,
					Departments = db.GetTable<Department>()
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				};

			return query.WithKeyedLoadStrategy().ToList();
		}

		sealed class CompanyWithDepartments
		{
			public int              Id          { get; set; }
			public List<Department> Departments { get; set; } = null!;
		}

		#endregion

		#region Default strategy — runtime-parameter regression

		// Regression: DetachedHarvester and Harvester<TKey,T> in ExpressionBuilder.EagerLoadDefault.cs
		// used to call query.GetResultEnumerable(…, harvesters, harvesters) — passing harvesters in both
		// the parameters and harvesters slots. Any captured local variable that feeds a SQL parameter on
		// the detail query arrived as null (or empty) because the real parameters array was never forwarded.
		// This test ensures that a captured local variable (minId) reaches the detail query correctly.
		[Test]
		public void Select_DefaultStrategy_RuntimeParameterReachesDetailQuery(
			[DataSources(true)] string context)
		{
			var (_, departments, employees, _, _) = GenerateHierarchy();

			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);

			int minId = 2;

			var query =
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees = tEmp
						.Where(e => e.DepartmentId == d.Id && e.Id >= minId)
						.OrderBy(e => e.Id)
						.ToList(),
				};

			var result = query
				.WithSeparateLoadStrategy()
				.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees = employees
						.Where(e => e.DepartmentId == d.Id && e.Id >= minId)
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region WithSeparateLoadStrategy — explicit Default strategy override

		/// <summary>
		/// Returns <see langword="true"/> when the provider supports Common Table Expressions.
		/// Non-CTE providers fall back from CteUnion to KeyedQuery.
		/// </summary>
		static bool IsCteSupported(string context)
			=> !context.IsAnyOf(TestProvName.AllAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllMySql57);

		// MAJ001: root marker — global KeyedQuery overridden to Default.
		[Test]
		public void WithSeparateLoadStrategy_OverridesGlobalKeyedQuery(
			[DataSources(true)] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// WithSeparateLoadStrategy() on the root query overrides the global KeyedQuery default
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				};

			var result = query
				.WithSeparateLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = employees
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		// MIN001: per-call WithUnionLoadStrategy() marker wins over global DefaultEagerLoadingStrategy = Default.
		// Verified via query count: Default produces N+1 separate queries; CteUnion collapses 2 same-level
		// child collections into a single UNION ALL query (counter == 1 on CTE providers).
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void WithUnionLoadStrategy_OverridesGlobalDefault_QueryCountDistinguishesStrategy(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, contractors, _) = GenerateHierarchy();

			// Scope to one company's departments so the parent row count is predictable
			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			// Global default is Default (N+1 separate queries); WithUnionLoadStrategy() must override it
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.Default));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			if (!context.IsRemote()) counter.Count = 0;

			// Two same-level child collections: CteUnion collapses them into 1 query (vs 3 under KeyedQuery
			// fallback, or N+1 per child under Default).  Single-child queries fall back to KeyedQuery even
			// under CteUnion, so 2 children are required to observe the UNION ALL single-query path.
			var query =
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = contractors.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			// CteUnion (marker won): 1 UNION ALL query loads both child collections.
			// Non-CTE providers fall back to KeyedQuery: 1 buffer harvester + 2 child queries = 3.
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 3 : 1);
		}

		// Last-marker-wins precedence: the OUTERMOST (last-applied) marker decides the strategy; inner markers
		// are ignored. Outer WithUnionLoadStrategy() beats inner WithKeyedLoadStrategy(), so 2 same-level child
		// collections collapse into one UNION ALL (count == 1 on SQLite, which supports CTE). The strategy is
		// resolved at build time and is provider-independent, so one CTE provider validates the precedence.
		[Test]
		public void WithLoadStrategy_LastMarkerWins_OuterUnionOverInnerKeyed(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var (_, departments, employees, contractors, _) = GenerateHierarchy();

			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			// Global default would be N+1 separate queries; the outer marker must override it to CteUnion.
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.Default));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			if (!context.IsRemote()) counter.Count = 0;

			var query =
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy() // inner — ignored
				.WithUnionLoadStrategy() // outer — wins
				.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = contractors.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			// Outer CteUnion won: a single UNION ALL query loads both child collections.
			if (!context.IsRemote()) counter.Count.ShouldBe(1);
		}

		// Inverse order: outer WithKeyedLoadStrategy() beats inner WithUnionLoadStrategy(), so KeyedQuery runs
		// (1 buffer harvester + 2 child queries = 3) even though SQLite supports CTE — proving the rule is
		// "outermost wins", not "CteUnion always wins".
		[Test]
		public void WithLoadStrategy_LastMarkerWins_OuterKeyedOverInnerUnion(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var (_, departments, employees, contractors, _) = GenerateHierarchy();

			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.Default));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			if (!context.IsRemote()) counter.Count = 0;

			var query =
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				};

			var result = query
				.WithUnionLoadStrategy() // inner — ignored
				.WithKeyedLoadStrategy() // outer — wins
				.ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
					Contractors = contractors.Where(c => c.DepartmentId == d.Id).OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			// Outer KeyedQuery won: 1 buffer harvester + 2 child queries = 3.
			if (!context.IsRemote()) counter.Count.ShouldBe(3);
		}

		#endregion

		#region Composite primary key — KeyedQuery with a two-column PK

		[Table]
		sealed class CompositeParent
		{
			[Column, PrimaryKey(1)] public int     Region { get; set; }
			[Column, PrimaryKey(2)] public int     Code   { get; set; }
			[Column]                public string? Name   { get; set; }
		}

		[Table]
		sealed class CompositeChild
		{
			[Column, PrimaryKey] public int     Id           { get; set; }
			[Column]             public int     ParentRegion { get; set; }
			[Column]             public int     ParentCode   { get; set; }
			[Column]             public string? Value        { get; set; }
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void Select_KeyedQuery_CompositeKey_ChildrenAttachedCorrectly(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var parents = new[]
			{
				new CompositeParent { Region = 1, Code = 10, Name = "P1_10" },
				new CompositeParent { Region = 1, Code = 20, Name = "P1_20" },
				new CompositeParent { Region = 2, Code = 10, Name = "P2_10" },
			};

			var children = new[]
			{
				new CompositeChild { Id = 1, ParentRegion = 1, ParentCode = 10, Value = "A" },
				new CompositeChild { Id = 2, ParentRegion = 1, ParentCode = 10, Value = "B" },
				new CompositeChild { Id = 3, ParentRegion = 1, ParentCode = 20, Value = "C" },
				new CompositeChild { Id = 4, ParentRegion = 2, ParentCode = 10, Value = "D" },
			};

			using var db  = GetDataContext(context);
			using var tP  = db.CreateLocalTable(parents);
			using var tC  = db.CreateLocalTable(children);

			var query =
				from p in tP
				orderby p.Region, p.Code
				select new
				{
					p.Region,
					p.Code,
					p.Name,
					Children = tC
						.Where(c => c.ParentRegion == p.Region && c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.ToList(),
				};

			var result = query
				.WithKeyedLoadStrategy()
				.ToList();

			var expected = parents
				.OrderBy(p => p.Region).ThenBy(p => p.Code)
				.Select(p => new
				{
					p.Region,
					p.Code,
					p.Name,
					Children = children
						.Where(c => c.ParentRegion == p.Region && c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Deterministic key order — string keys inlined in ordinal order (#5664)

		[Table]
		sealed class StringKeyParent
		{
			[Column, PrimaryKey] public string  Code { get; set; } = null!;
			[Column]             public string? Name { get; set; }
		}

		[Table]
		sealed class StringKeyChild
		{
			[Column, PrimaryKey] public int     Id         { get; set; }
			[Column]             public string  ParentCode { get; set; } = null!;
			[Column]             public string? Value      { get; set; }
		}

		sealed class CommandTextCollector : CommandInterceptor
		{
			public List<string> Commands { get; } = new();

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				Commands.Add(command.CommandText);
				return command;
			}
		}

		// #5664: the master keys inlined into the detail query's VALUES/IN list must be ordered
		// deterministically, so direct and remote (LinqService) execution emit identical SQL. The order
		// must be ordinal, not culture-linguistic: "zzB" and "zza" are distinct string keys whose ordinal
		// order ('B' 0x42 < 'a' 0x61) is the reverse of their linguistic order (a < B). A culture-sensitive
		// comparer would order them machine-culture-dependently (and unstably for canonically-equal strings),
		// which is exactly the divergence #5664 fixes. Assert the inlined keys appear in ordinal order.
		[Test]
		public void Select_KeyedQuery_StringKeys_InlinedInOrdinalOrder(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var parents = new[]
			{
				new StringKeyParent { Code = "zza", Name = "P_a" },
				new StringKeyParent { Code = "zzB", Name = "P_B" },
			};

			var children = new[]
			{
				new StringKeyChild { Id = 1, ParentCode = "zza", Value = "a1" },
				new StringKeyChild { Id = 2, ParentCode = "zzB", Value = "B1" },
			};

			var collector = new CommandTextCollector();

			using var db = GetDataContext(context);
			db.AddInterceptor(collector);

			using var tP = db.CreateLocalTable(parents);
			using var tC = db.CreateLocalTable(children);

			// Drop the table-creation / insert commands — only the query commands matter below.
			collector.Commands.Clear();

			var query =
				from p in tP
				select new
				{
					p.Code,
					p.Name,
					Children = tC
						.Where(c => c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.ToList(),
				};

			var result = query.WithKeyedLoadStrategy().ToList();

			result.Count.ShouldBe(2);

			// The child detail query is the single command that inlines both parent-code keys.
			var detailSql = collector.Commands.SingleOrDefault(sql => sql.Contains("'zzB'") && sql.Contains("'zza'"));
			detailSql.ShouldNotBeNull();

			// Ordinal order: 'B' sorts before 'a'; culture-linguistic order would be the reverse.
			detailSql.IndexOf("'zzB'", StringComparison.Ordinal)
				.ShouldBeLessThan(detailSql.IndexOf("'zza'", StringComparison.Ordinal));
		}

		#endregion

		#region Nullable FK key — orphan children must not attach to any parent

		[Table]
		sealed class NullableParent
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }
		}

		[Table]
		sealed class NullableChild
		{
			[Column, PrimaryKey] public int     Id       { get; set; }
			[Column]             public int?    ParentId { get; set; }
			[Column]             public string? Name     { get; set; }
		}

		[Test]
		public void Select_KeyedQuery_NullableFK_OrphanChildrenNotAttachedToAnyParent(
			[DataSources] string context)
		{
			var parents = new[]
			{
				new NullableParent { Id = 1, Name = "P1" },
				new NullableParent { Id = 2, Name = "P2" },
			};

			var children = new[]
			{
				new NullableChild { Id = 10, ParentId = 1,    Name = "C1_P1"   },
				new NullableChild { Id = 11, ParentId = 1,    Name = "C2_P1"   },
				new NullableChild { Id = 20, ParentId = 2,    Name = "C1_P2"   },
				new NullableChild { Id = 30, ParentId = null, Name = "Orphan1" },
				new NullableChild { Id = 31, ParentId = null, Name = "Orphan2" },
			};

			using var db  = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tP  = db.CreateLocalTable(parents);
			using var tC  = db.CreateLocalTable(children);

			// --- KeyedQuery strategy ---

			var queryKeyed =
				from p in tP
				orderby p.Id
				select new
				{
					p.Id,
					p.Name,
					Children = tC
						.Where(c => c.ParentId == p.Id)
						.OrderBy(c => c.Id)
						.ToList(),
				};

			var resultKeyed = queryKeyed.ToList();

			var expectedKeyed = parents
				.OrderBy(p => p.Id)
				.Select(p => new
				{
					p.Id,
					p.Name,
					Children = children
						.Where(c => c.ParentId == p.Id)
						.OrderBy(c => c.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expectedKeyed, resultKeyed, ComparerBuilder.GetEqualityComparer(expectedKeyed));

			// Orphan children (ParentId = null) must not appear under any parent.
			resultKeyed.SelectMany(p => p.Children).Any(c => c.ParentId == null).ShouldBeFalse();

			// --- CteUnion strategy (falls back to KeyedQuery when CTEs or window functions are unsupported) ---

			var queryCteUnion =
				from p in tP
				orderby p.Id
				select new
				{
					p.Id,
					p.Name,
					Children = tC
						.Where(c => c.ParentId == p.Id)
						.OrderBy(c => c.Id)
						.ToList(),
				};

			var resultUnion = queryCteUnion
				.WithUnionLoadStrategy()
				.ToList();

			AreEqual(expectedKeyed, resultUnion, ComparerBuilder.GetEqualityComparer(expectedKeyed));

			resultUnion.SelectMany(p => p.Children).Any(c => c.ParentId == null).ShouldBeFalse();
		}

		#endregion

		[Table]
		sealed class OptMaster
		{
			[Column, PrimaryKey] public int     Id1   { get; set; }
			[Column, PrimaryKey] public int     Id2   { get; set; }
			[Column]             public string? Value { get; set; }

			[Association(ThisKey = nameof(Id1), OtherKey = nameof(OptDetail.MasterId))]
			public List<OptDetail> Details { get; set; } = null!;
		}

		[Table]
		sealed class OptDetail
		{
			[Column, PrimaryKey] public int     DetailId    { get; set; }
			[Column]             public int?    MasterId    { get; set; }
			[Column]             public string? DetailValue { get; set; }

			[Association(ThisKey = nameof(MasterId), OtherKey = nameof(OptMaster.Id1), CanBeNull = true)]
			public OptMaster? Master { get; set; }
		}

		// The parent is optional and its row can be missing: a NULL foreign key, or one that points at no row.
		[Test]
		public void Select_KeyedQuery_OptionalAssociation_MissingParent([DataSources] string context)
		{
			var masters = new[]
			{
				new OptMaster { Id1 = 1, Id2 = 1, Value = "M1" },
				new OptMaster { Id1 = 2, Id2 = 2, Value = "M2" },
			};

			var details = new[]
			{
				new OptDetail { DetailId = 1001, MasterId = 1,    DetailValue = "D1001"    },
				new OptDetail { DetailId = 1002, MasterId = 1,    DetailValue = "D1002"    },
				new OptDetail { DetailId = 20,   MasterId = null, DetailValue = "NullFk"   },
				new OptDetail { DetailId = 21,   MasterId = 999,  DetailValue = "DanglFk"  },
			};

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tM = db.CreateLocalTable(masters);
			using var tD = db.CreateLocalTable(details);

			// NULL foreign key: no parent to read a key from.
			tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.DetailId == 20)
				.First()
				.Master.ShouldBeNull();

			// Foreign key pointing at a master that does not exist.
			tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.DetailId == 21)
				.First()
				.Master.ShouldBeNull();

			// Control: the parent exists, so its collection must still be loaded.
			var present = tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.DetailId == 1001)
				.First();

			present.Master.ShouldNotBeNull();
			present.Master!.Details.Count.ShouldBe(2);
		}

		sealed class SelectSqlCapture : CommandInterceptor
		{
			public List<string> Statements { get; } = new();

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				var sql = command.CommandText;

				if (sql.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("CREATE", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("DROP", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
				{
					Statements.Add(sql);
				}

				return command;
			}
		}

		// On SQLite both strategies return the same rows, so the tests around this one pass whichever of them runs.
		// This one checks the SQL: the Default child query repeats the limited parent query and has its LIMIT,
		// the keyed one does not.
		[Test]
		public void Select_KeyedQuery_OptionalAssociation_ActuallyRunsKeyedStrategy(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var masters = new[]
			{
				new OptMaster { Id1 = 1, Id2 = 1, Value = "M1" },
			};

			var details = new[]
			{
				new OptDetail { DetailId = 1001, MasterId = 1, DetailValue = "D1001" },
				new OptDetail { DetailId = 1002, MasterId = 1, DetailValue = "D1002" },
			};

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tM = db.CreateLocalTable(masters);
			using var tD = db.CreateLocalTable(details);

			var capture = new SelectSqlCapture();
			db.AddInterceptor(capture);

			var present = tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.DetailId == 1001)
				.First();

			present.Master.ShouldNotBeNull();
			present.Master!.Details.Count.ShouldBe(2);

			// The main query plus at least one child query.
			capture.Statements.Count.ShouldBeGreaterThan(1);

			// Only the main query is limited; a limited child statement means the preamble re-ran the parent,
			// i.e. the strategy fell back to Default.
			capture.Statements
				.Skip(1)
				.Where(s => s.Contains("LIMIT", StringComparison.OrdinalIgnoreCase))
				.ShouldBeEmpty();
		}

		static readonly OptMaster[] _optMasters =
		[
			new OptMaster { Id1 = 1, Id2 = 1, Value = "M1" },
			new OptMaster { Id1 = 2, Id2 = 2, Value = "M2" },
		];

		// 1001 and 1002 share a master, 20 has a NULL foreign key, 21 points at a master that does not exist.
		static readonly OptDetail[] _optDetails =
		[
			new OptDetail { DetailId = 1001, MasterId = 1,    DetailValue = "D1001"   },
			new OptDetail { DetailId = 1002, MasterId = 1,    DetailValue = "D1002"   },
			new OptDetail { DetailId = 20,   MasterId = null, DetailValue = "NullFk"  },
			new OptDetail { DetailId = 21,   MasterId = 999,  DetailValue = "DanglFk" },
		];

		// Native Access is not excluded here: with a nullable foreign key it keeps using Default.
		[Test]
		public void ElementQuery_NullableForeignKey_LoadsEveryDetail(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);

			var expected = new[] { 1001, 1002 };

			tM.LoadWith(m => m.Details)
				.Where(m => m.Id1 == 1)
				.First()
				.Details
				.Select(d => d.DetailId)
				.ShouldBe(expected, ignoreOrder: true);

			tM.LoadWith(m => m.Details)
				.First(m => m.Id1 == 1)
				.Details
				.Select(d => d.DetailId)
				.ShouldBe(expected, ignoreOrder: true);

			tM.Where(m => m.Id1 == 1)
				.Select(m => new { m.Id1, Details = m.Details.ToList() })
				.First()
				.Details
				.Select(d => d.DetailId)
				.ShouldBe(expected, ignoreOrder: true);

			tM.Where(m => m.Id1 == 1)
				.Select(m => new { m.Id1, Ids = m.Details.Select(d => d.DetailId).ToList() })
				.First()
				.Ids
				.ShouldBe(expected, ignoreOrder: true);
		}

		[Test]
		public void ElementQuery_NullableForeignKey_OptionalParent(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values(1001, 20, 21)] int detailId)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);

			var loadWith = tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.DetailId == detailId)
				.First();

			var thenLoad = tD.LoadWith(d => d.Master)
				.ThenLoad(m => m!.Details)
				.Where(d => d.DetailId == detailId)
				.First();

			var expected = detailId == 1001 ? 2 : (int?)null;

			var loadWithCount = loadWith.Master?.Details.Count;
			var thenLoadCount = thenLoad.Master?.Details.Count;

			loadWithCount.ShouldBe(expected);
			thenLoadCount.ShouldBe(expected);
		}

		[Table]
		sealed class ReqFkMaster
		{
			[Column, PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ReqFkDetail.MasterId))]
			public List<ReqFkDetail> Details { get; set; } = null!;

			public static readonly ReqFkMaster[] Data =
			[
				new ReqFkMaster { Id = 1 },
				new ReqFkMaster { Id = 2 },
			];
		}

		// The foreign key column is not nullable, but nothing enforces it: detail 21 has no master.
		[Table]
		sealed class ReqFkDetail
		{
			[Column, PrimaryKey] public int Id       { get; set; }
			[Column]             public int MasterId { get; set; }

			[Association(ThisKey = nameof(MasterId), OtherKey = nameof(ReqFkMaster.Id), CanBeNull = true)]
			public ReqFkMaster? Master { get; set; }

			public static readonly ReqFkDetail[] Data =
			[
				new ReqFkDetail { Id = 10, MasterId = 1   },
				new ReqFkDetail { Id = 11, MasterId = 1   },
				new ReqFkDetail { Id = 21, MasterId = 999 },
			];
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ElementQuery_RequiredForeignKey_LoadsEveryDetail(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			var expected = new[] { 10, 11 };

			tM.LoadWith(m => m.Details)
				.Where(m => m.Id == 1)
				.First()
				.Details
				.Select(d => d.Id)
				.ShouldBe(expected, ignoreOrder: true);

			tM.LoadWith(m => m.Details)
				.First(m => m.Id == 1)
				.Details
				.Select(d => d.Id)
				.ShouldBe(expected, ignoreOrder: true);

			tM.Where(m => m.Id == 1)
				.Select(m => new { m.Id, Details = m.Details.ToList() })
				.First()
				.Details
				.Select(d => d.Id)
				.ShouldBe(expected, ignoreOrder: true);

			tM.Where(m => m.Id == 1)
				.Select(m => new { m.Id, Ids = m.Details.Select(d => d.Id).ToList() })
				.First()
				.Ids
				.ShouldBe(expected, ignoreOrder: true);
		}

		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ElementQuery_RequiredForeignKey_OptionalParent(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values(10, 21)] int detailId)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			var loadWith = tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.Id == detailId)
				.First();

			var thenLoad = tD.LoadWith(d => d.Master)
				.ThenLoad(m => m!.Details)
				.Where(d => d.Id == detailId)
				.First();

			var firstOrDefault = tD.LoadWith(d => d.Master!.Details)
				.FirstOrDefault(d => d.Id == detailId);

			var single = tD.LoadWith(d => d.Master!.Details)
				.Single(d => d.Id == detailId);

			firstOrDefault.ShouldNotBeNull();

			var expected = detailId == 10 ? 2 : (int?)null;

			var loadWithCount       = loadWith.Master?.Details.Count;
			var thenLoadCount       = thenLoad.Master?.Details.Count;
			var firstOrDefaultCount = firstOrDefault!.Master?.Details.Count;
			var singleCount         = single.Master?.Details.Count;

			loadWithCount.ShouldBe(expected);
			thenLoadCount.ShouldBe(expected);
			firstOrDefaultCount.ShouldBe(expected);
			singleCount.ShouldBe(expected);
		}

		// One query returns rows with and without a parent.
		[Test]
		public void ListQuery_NullableForeignKey_OptionalParent(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);

			tD.LoadWith(d => d.Master!.Details)
				.OrderBy(d => d.DetailId)
				.ToList()
				.Select(d => (d.DetailId, d.Master?.Details.Count))
				.ShouldBe(new (int, int?)[] { (20, null), (21, null), (1001, 2), (1002, 2) });
		}

		// The parent key cannot be NULL, so the join over a nullable foreign key is a plain equality. The null-safe form,
		// `fk = key OR fk IS NULL AND key IS NULL`, returns the same rows and runs many times slower.
		[Test]
		public void ListQuery_NullableForeignKey_JoinsByPlainEquality([DataSources(false)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);

			var capture = new SelectSqlCapture();
			db.AddInterceptor(capture);

			tM.LoadWith(m => m.Details)
				.OrderBy(m => m.Id1)
				.ToList()
				.Select(m => (m.Id1, m.Details.Count))
				.ShouldBe(new[] { (1, 2), (2, 0) });

			capture.Statements.Count.ShouldBe(2);
			capture.Statements
				.Where(s => s.Contains("IS NULL", StringComparison.OrdinalIgnoreCase))
				.ShouldBeEmpty();

			// Default reads the masters in the child query again, and it has no IS NULL either. Native Access falls back to it.
			capture.Statements
				.Count(s => s.Contains(nameof(OptMaster), StringComparison.OrdinalIgnoreCase))
				.ShouldBe(context.IsAnyOf(TestProvName.AllNativeAccess) ? 2 : 1);
		}

		// Both the join and the child projection read the parent key.
		[Test]
		public void ListQuery_NullableForeignKey_KeyInChildProjection(
			[DataSources] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);

			tM.OrderBy(m => m.Id1)
				.Select(m => new
				{
					m.Id1,
					Details = m.Details
						.Select(d => new { d.DetailId, MasterKey = m.Id1 })
						.ToList(),
				})
				.ToList()
				.Select(m => FormatParent(m.Id1, FormatList(m.Details, d => d.DetailId + ":" + d.MasterKey)))
				.ShouldBe(["1=1001:1,1002:1", "2="]);
		}

		[Table]
		sealed class OptSubDetail
		{
			[Column, PrimaryKey] public int  Id       { get; set; }
			[Column]             public int? DetailId { get; set; }
			[Column]             public int? MasterId { get; set; }

			public static readonly OptSubDetail[] Data =
			[
				new OptSubDetail { Id = 1, DetailId = 1001, MasterId = 1    },
				new OptSubDetail { Id = 2, DetailId = 1001, MasterId = 2    },
				new OptSubDetail { Id = 3, DetailId = 1002, MasterId = 1    },
				new OptSubDetail { Id = 4, DetailId = null, MasterId = null },
			];
		}

		// The nested collections are filtered by the key of the root row. In them it is a value of the child query,
		// converted to the type of the nullable column.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ListQuery_NullableForeignKey_NestedFilteredByRootKey(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);
			using var tS = db.CreateLocalTable(OptSubDetail.Data);

			tM.OrderBy(m => m.Id1)
				.Select(m => new
				{
					m.Id1,
					Details = m.Details
						.Select(d => new
						{
							d.DetailId,
							SubDetails = tS
								.Where(s => s.MasterId == m.Id1)
								.ToList(),
						})
						.ToList(),
				})
				.ToList()
				.Select(m => FormatParent(m.Id1, FormatList(m.Details, d => d.DetailId + ":" + FormatIds(d.SubDetails.Select(s => s.Id)))))
				.ShouldBe(["1=1001:1+3,1002:1+3", "2="]);

			tM.OrderBy(m => m.Id1)
				.Select(m => new
				{
					m.Id1,
					Details = m.Details
						.Select(d => new
						{
							d.DetailId,
							SubDetails = tS
								.Where(s => s.DetailId == d.DetailId && s.MasterId == m.Id1)
								.ToList(),
						})
						.ToList(),
				})
				.ToList()
				.Select(m => FormatParent(m.Id1, FormatList(m.Details, d => d.DetailId + ":" + FormatIds(d.SubDetails.Select(s => s.Id)))))
				.ShouldBe(["1=1001:1,1002:3", "2="]);
		}

		// The root is loaded by key, and the collection nested in its children by the union strategy, which numbers the
		// children by their ordering. The ordering of the root is not theirs.
		[Test]
		public void ListQuery_NullableForeignKey_UnionBelowKeyedRoot([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);
			using var tS = db.CreateLocalTable(OptSubDetail.Data);

			tM.OrderByDescending(m => m.Id1)
				.Select(m => new
				{
					m.Id1,
					Details = m.Details
						.OrderByDescending(d => d.DetailId)
						.Select(d => new
						{
							d.DetailId,
							SubDetails = tS
								.Where(s => s.DetailId == d.DetailId)
								.OrderByDescending(s => s.Id)
								.Select(s => s.Id)
								.ToList(),
						})
						.ToList(),
				})
				.WithKeyedLoadStrategy()
				.ToList()
				.Select(m => m.Id1 + "=" + string.Join(",", m.Details.Select(d => d.DetailId + ":" + string.Join("+", d.SubDetails))))
				.ShouldBe(["2=", "1=1002:3,1001:2+1"]);
		}

		// The type of the key has no value for the NULL in its column, and Default matches that NULL to the NULL foreign keys.
		[Test]
		public void ListQuery_NullableForeignKey_ValueOfNullableKey(
			[DataSources] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tD = db.CreateLocalTable(_optDetails);
			using var tS = db.CreateLocalTable(OptSubDetail.Data);

			tD.OrderBy(d => d.DetailId)
				.Select(d => new
				{
					d.DetailId,
					SubDetails = tS
						.Where(s => s.MasterId == d.MasterId!.Value)
						.ToList(),
				})
				.ToList()
				.Select(d => FormatParent(d.DetailId, FormatIds(d.SubDetails.Select(s => s.Id))))
				.ShouldBe(["20=4", "21=", "1001=1+3", "1002=1+3"]);
		}

		// On Sybase an element query is loaded by key without asking for it: under Default the limit of the parent query would
		// apply to its children.
		[Test]
		public void ElementQuery_NullableForeignKey_ValueOfNullableKey(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values(1001, 20)] int detailId)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tD = db.CreateLocalTable(_optDetails);
			using var tS = db.CreateLocalTable(OptSubDetail.Data);

			var detail = tD.Where(d => d.DetailId == detailId)
				.Select(d => new
				{
					d.DetailId,
					SubDetails = tS
						.Where(s => s.MasterId == d.MasterId!.Value)
						.ToList(),
				})
				.First();

			detail.SubDetails
				.Select(s => s.Id)
				.ShouldBe(detailId == 1001 ? new[] { 1, 3 } : new[] { 4 }, ignoreOrder: true);
		}

		enum KeyState
		{
			[MapValue(null)] Unset,
			[MapValue(1)]    Set,
		}

		[Table]
		sealed class EnumKeyMaster
		{
			[Column, PrimaryKey] public int      Id    { get; set; }
			[Column]             public KeyState State { get; set; }

			public static readonly EnumKeyMaster[] Data =
			[
				new EnumKeyMaster { Id = 1, State = KeyState.Set   },
				new EnumKeyMaster { Id = 2, State = KeyState.Unset },
			];
		}

		[Table]
		sealed class EnumKeyDetail
		{
			[Column, PrimaryKey] public int      Id    { get; set; }
			[Column]             public KeyState State { get; set; }

			public static readonly EnumKeyDetail[] Data =
			[
				new EnumKeyDetail { Id = 10, State = KeyState.Set   },
				new EnumKeyDetail { Id = 11, State = KeyState.Unset },
				new EnumKeyDetail { Id = 12, State = KeyState.Unset },
			];
		}

		// An enum is not a nullable type, but this one has a value stored as NULL, so the join still has to match NULLs.
		[Test]
		public void ListQuery_EnumKey_ValueStoredAsNull(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(EnumKeyMaster.Data);
			using var tD = db.CreateLocalTable(EnumKeyDetail.Data);

			tM.OrderBy(m => m.Id)
				.Select(m => new
				{
					m.Id,
					Details = tD
						.Where(d => d.State == m.State)
						.Select(d => d.Id)
						.ToList(),
				})
				.ToList()
				.Select(m => FormatParent(m.Id, FormatIds(m.Details)))
				.ShouldBe(["1=10", "2=11+12"]);

			// The same column is read as a nullable value too.
			tM.OrderBy(m => m.Id)
				.Select(m => new
				{
					m.Id,
					StateOrNull = (KeyState?)m.State,
					Details     = tD
						.Where(d => d.State == m.State)
						.Select(d => d.Id)
						.ToList(),
				})
				.ToList()
				.Select(m => FormatParent(m.Id, FormatIds(m.Details)))
				.ShouldBe(["1=10", "2=11+12"]);
		}

		// The collection is filtered by the key of an optional parent and is read whether the parent is there or not.
		// Detail 21 has no master. Without its key no child matches the first filter, and the second one still finds the
		// detail itself.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ElementQuery_CollectionFilteredByKeyOfAbsentParent(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values] bool keyed,
			[Values(10, 21)] int detailId)
		{
			using var db = GetDataContext(context);
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			IQueryable<ReqFkDetail> source = tD.Where(d => d.Id == detailId);

			if (keyed)
				source = source.WithKeyedLoadStrategy();

			var byMaster = source
				.Select(d => new
				{
					Parent = d.Master,
					Items  = tD
						.Where(c => c.MasterId == d.Master!.Id)
						.Select(c => c.Id)
						.ToList(),
				})
				.First();

			var byMasterOrItself = source
				.Select(d => new
				{
					Parent = d.Master,
					Items  = tD
						.Where(c => c.Id == d.Id || c.MasterId == d.Master!.Id)
						.Select(c => c.Id)
						.ToList(),
				})
				.First();

			var byMasterResult         = byMaster.Parent?.Id + "/" + FormatIds(byMaster.Items);
			var byMasterOrItselfResult = byMasterOrItself.Parent?.Id + "/" + FormatIds(byMasterOrItself.Items);

			byMasterResult.ShouldBe(detailId == 10 ? "1/10+11" : "/");
			byMasterOrItselfResult.ShouldBe(detailId == 10 ? "1/10+11" : "/21");
		}

		// NULL foreign keys match the key of an absent parent, as NULLs are equal in a comparison of nullable values.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ListQuery_NullableForeignKey_CollectionFilteredByKeyOfAbsentParent(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(_optMasters);
			using var tD = db.CreateLocalTable(_optDetails);

			tD.OrderBy(d => d.DetailId)
				.Select(d => new
				{
					d.DetailId,
					d.Master,
					Items = tD
						.Where(c => c.MasterId == d.Master!.Id1)
						.Select(c => c.DetailId)
						.ToList(),
				})
				.ToList()
				.Select(d => FormatParent(d.DetailId, FormatIds(d.Items)))
				.ShouldBe(["20=20", "21=20", "1001=1001+1002", "1002=1001+1002"]);

			tD.OrderBy(d => d.DetailId)
				.Select(d => new
				{
					d.DetailId,
					Items = tD
						.Where(c => c.DetailId == d.DetailId || c.MasterId == d.Master!.Id1)
						.Select(c => c.DetailId)
						.ToList(),
				})
				.ToList()
				.Select(d => FormatParent(d.DetailId, FormatIds(d.Items)))
				.ShouldBe(["20=20", "21=20+21", "1001=1001+1002", "1002=1001+1002"]);
		}

		// The key of an absent parent is read as default(int), in the parent and in its children, and is unequal to no child.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ListQuery_KeyOfAbsentParentIsRead(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			tD.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Master,
					MasterId = d.Master!.Id,
					Items    = tD
						.Where(c => c.Id == d.Id || c.MasterId == d.Master!.Id)
						.Select(c => new { c.Id, MasterId = d.Master!.Id })
						.ToList(),
				})
				.ToList()
				.Select(d => FormatParent(d.Id, d.MasterId + "/" + FormatList(d.Items, c => c.Id + ":" + c.MasterId)))
				.ShouldBe(["10=1/10:1,11:1", "11=1/10:1,11:1", "21=0/21:0"]);

			tD.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Master,
					Items = tD
						.Where(c => c.MasterId != d.Master!.Id)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList()
				.Select(d => FormatParent(d.Id, FormatIds(d.Items)))
				.ShouldBe(["10=21", "11=21", "21="]);
		}

		// Loads a collection of every detail, for all of them at once and for each one with First().
		static void AssertCollections<T>(ITable<ReqFkDetail> details, Expression<Func<ReqFkDetail, List<T>>> items, Func<T, int> id, params string[] expected)
		{
			details.OrderBy(d => d.Id)
				.Select(items)
				.ToList()
				.Select(r => FormatIds(r.Select(id)))
				.ShouldBe(expected);

			ReqFkDetail.Data
				.Select(p => details
					.Where(d => d.Id == p.Id)
					.Select(items)
					.First())
				.Select(r => FormatIds(r.Select(id)))
				.ShouldBe(expected);
		}

		// The key is converted before it is compared, and is NULL for an absent parent just the same. Detail 21 has no master.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void CollectionFilteredByKeyOfAbsentParent_ConvertedKey(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			AssertCollections(
				tD,
				d => tD
					.Where(c => (long)c.MasterId != d.Master!.Id)
					.ToList(),
				c => c.Id,
				"21", "21", "");

			AssertCollections(
				tD,
				d => tD
					.Where(c => !((long)c.MasterId == d.Master!.Id))
					.ToList(),
				c => c.Id,
				"21", "21", "");
		}

		// No child has the key of an absent parent, so a filter that asks for none passes every row. Detail 21 has no master.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		public void CollectionFilteredByKeyOfAbsentParent_BelowNegation(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			AssertCollections(
				tD,
				d => tD
					.Where(c => !tD.Any(x => x.MasterId == d.Master!.Id))
					.ToList(),
				c => c.Id,
				"", "", "10+11+21");

			AssertCollections(
				tD,
				d => tD
					.Where(c => !tD.Any(x => x.MasterId == d.Master!.Id))
					.Select(c => c.Id)
					.ToList(),
				id => id,
				"", "", "10+11+21");

			AssertCollections(
				tD,
				d => tD
					.Where(c => tD.Count(x => x.MasterId == d.Master!.Id) == 0)
					.Select(c => c.Id)
					.ToList(),
				id => id,
				"", "", "10+11+21");
		}

		[Table("NullableKeyRow")]
		sealed class NullableKeyRow
		{
			[Column, PrimaryKey] public int  Id   { get; set; }
			[Column]             public int? Code { get; set; }

			public static readonly NullableKeyRow[] Data =
			[
				new NullableKeyRow { Id = 1, Code = 3    },
				new NullableKeyRow { Id = 2, Code = null },
				new NullableKeyRow { Id = 3, Code = 3    },
				new NullableKeyRow { Id = 4, Code = 1    },
			];
		}

		// The same table, with a property that has no value for the NULL of its column.
		[Table("NullableKeyRow")]
		sealed class NullableKeyRowValue
		{
			[Column, PrimaryKey]       public int Id   { get; set; }
			[Column(CanBeNull = true)] public int Code { get; set; }
		}

		// The key column of a parent that is there holds NULL. It is a value like any other: equal to a NULL, unequal to the rest.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void CollectionFilteredByNullInKeyColumn(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tR = db.CreateLocalTable(NullableKeyRow.Data);

			var tV = db.GetTable<NullableKeyRowValue>();

			AssertIds(
				tV,
				r => r.Id,
				r => tV
					.Where(c => c.Code == r.Code)
					.Select(c => c.Id)
					.ToList(),
				"1+3", "2", "1+3", "4");

			AssertIds(
				tV,
				r => r.Id,
				r => tV
					.Where(c => c.Code != r.Code)
					.Select(c => c.Id)
					.ToList(),
				"2+4", "1+3+4", "2+4", "1+2+3");

			AssertIds(
				tR,
				r => r.Id,
				r => tR
					.Where(c => c.Id != r.Code!.Value)
					.Select(c => c.Id)
					.ToList(),
				"1+2+4", "1+2+3+4", "1+2+4", "2+3+4");

			static void AssertIds<T>(ITable<T> rows, Expression<Func<T, int>> id, Expression<Func<T, List<int>>> items, params string[] expected)
				where T : class
			{
				rows.OrderBy(id)
					.Select(items)
					.ToList()
					.Select(FormatIds)
					.ShouldBe(expected);

				NullableKeyRow.Data
					.Select(r => rows.OrderBy(id).Where(Expression.Lambda<Func<T, bool>>(Expression.Equal(id.Body, Expression.Constant(r.Id)), id.Parameters)).Select(items).First())
					.Select(FormatIds)
					.ShouldBe(expected);
			}
		}

		enum PlainKind
		{
			None,
			First,
		}

		[Table]
		sealed class KindMaster
		{
			[Column, PrimaryKey] public int       Id   { get; set; }
			[Column]             public PlainKind Kind { get; set; }

			public static readonly KindMaster[] Data =
			[
				new KindMaster { Id = 1, Kind = PlainKind.First },
			];
		}

		[Table]
		sealed class KindDetail
		{
			[Column, PrimaryKey] public int       Id       { get; set; }
			[Column]             public int       MasterId { get; set; }
			[Column]             public PlainKind Kind     { get; set; }

			[Association(ThisKey = nameof(MasterId), OtherKey = nameof(KindMaster.Id), CanBeNull = true)]
			public KindMaster? Master { get; set; }

			public static readonly KindDetail[] Data =
			[
				new KindDetail { Id = 10, MasterId = 1,   Kind = PlainKind.First },
				new KindDetail { Id = 21, MasterId = 999, Kind = PlainKind.None  },
			];
		}

		// A value of an absent parent that is read as a nullable type is null, whatever type it is converted to.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void ListQuery_ValueOfAbsentParentIsReadAsNull(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(KindMaster.Data);
			using var tD = db.CreateLocalTable(KindDetail.Data);

			var details = tD.OrderBy(d => d.Id)
				.Select(d => new
				{
					Kind        = (PlainKind?)d.Master!.Kind,
					KindInt     = (int?)d.Master!.Kind,
					KindLong    = (long?)d.Master!.Kind,
					IdInt       = (int?)d.Master!.Id,
					IdLong      = (long?)d.Master!.Id,
					IdDecimal   = (decimal?)d.Master!.Id,
					IdValue     = d.Master!.Id,
					Items       = tD
						.Where(c => c.Kind == d.Master!.Kind)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			details.Count.ShouldBe(2);

			details[0].Kind.ShouldBe(PlainKind.First);
			details[0].KindInt.ShouldBe(1);
			details[0].KindLong.ShouldBe(1L);
			details[0].IdInt.ShouldBe(1);
			details[0].IdLong.ShouldBe(1L);
			details[0].IdDecimal.ShouldBe(1m);
			details[0].IdValue.ShouldBe(1);
			details[0].Items.ShouldBe([10]);

			details[1].Kind.ShouldBeNull();
			details[1].KindInt.ShouldBeNull();
			details[1].KindLong.ShouldBeNull();
			details[1].IdInt.ShouldBeNull();
			details[1].IdLong.ShouldBeNull();
			details[1].IdDecimal.ShouldBeNull();
			details[1].IdValue.ShouldBe(0);
			details[1].Items.ShouldBeEmpty();
		}

		// CteUnion throws for this query.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6769")]
		public void ListQuery_NullableCastOverAbsentRow(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ReqFkMaster.Data);
			using var tD = db.CreateLocalTable(ReqFkDetail.Data);

			var query =
				from m in tM
				from x in tD
					.Where(d => d.Id == 10)
					.Select(d => new
					{
						Key    = d.MasterId,
						Double = d.MasterId * 2,
					})
					.Where(d => d.Key == m.Id)
					.DefaultIfEmpty()
				orderby m.Id
				select new
				{
					m.Id,
					Double  = (int?)x!.Double,
					Details = tD
						.Where(d => d.MasterId == m.Id)
						.Select(d => d.Id)
						.ToList(),
				};

			query
				.ToList()
				.Select(m => FormatParent(m.Id, (m.Double?.ToString(CultureInfo.InvariantCulture) ?? "null") + "/" + FormatIds(m.Details)))
				.ShouldBe(["1=2/10+11", "2=null/"]);
		}

		readonly record struct TypedKey(int Value);

		sealed class TypedKeyConverter() : ValueConverter<TypedKey, int>(k => k.Value, v => new TypedKey(v), false);

		[Table]
		sealed class TypedKeyMaster
		{
			[Column, PrimaryKey]                public int      No { get; set; }
			[Column(DataType = DataType.Int32)] public TypedKey Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(TypedKeyDetail.MasterId))]
			public List<TypedKeyDetail> Details { get; set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(TypedKeyDetail.RequiredId))]
			public List<TypedKeyDetail> RequiredDetails { get; set; } = null!;

			public static readonly TypedKeyMaster[] Data =
			[
				new TypedKeyMaster { No = 1, Id = new TypedKey(101) },
				new TypedKeyMaster { No = 2, Id = new TypedKey(102) },
				new TypedKeyMaster { No = 3, Id = new TypedKey(103) },
			];
		}

		[Table]
		sealed class TypedKeyDetail
		{
			[Column, PrimaryKey]                public int       Id         { get; set; }
			[Column]                            public int       MasterNo   { get; set; }
			[Column(DataType = DataType.Int32)] public TypedKey? MasterId   { get; set; }
			[Column(DataType = DataType.Int32)] public TypedKey  RequiredId { get; set; }

			[Association(ThisKey = nameof(MasterNo), OtherKey = nameof(TypedKeyMaster.No), CanBeNull = true)]
			public TypedKeyMaster? Master { get; set; }

			public static readonly TypedKeyDetail[] Data =
			[
				new TypedKeyDetail { Id = 10, MasterNo = 1,   MasterId = new TypedKey(101), RequiredId = new TypedKey(101) },
				new TypedKeyDetail { Id = 11, MasterNo = 2,   MasterId = new TypedKey(102), RequiredId = new TypedKey(102) },
				new TypedKeyDetail { Id = 12, MasterNo = 2,   MasterId = new TypedKey(102), RequiredId = new TypedKey(102) },
				new TypedKeyDetail { Id = 21, MasterNo = 999, MasterId = null,              RequiredId = new TypedKey(999) },
			];
		}

		public enum TypedKeyConversion
		{
			OnColumns,
			OnSchema,
			OnSchemaAsScalar,
			OnColumnsAndSchema,
		}

		static MappingSchema CreateTypedKeySchema(TypedKeyConversion conversion)
		{
			var schema = new MappingSchema();

			if (conversion is TypedKeyConversion.OnColumns or TypedKeyConversion.OnColumnsAndSchema)
			{
				var builder = new FluentMappingBuilder(schema);

				builder.Entity<TypedKeyMaster>()
					.HasAttribute(m => m.Id, new ValueConverterAttribute { ConverterType = typeof(TypedKeyConverter) });

				builder.Entity<TypedKeyDetail>()
					.HasAttribute(d => d.MasterId,   new ValueConverterAttribute { ConverterType = typeof(TypedKeyConverter) })
					.HasAttribute(d => d.RequiredId, new ValueConverterAttribute { ConverterType = typeof(TypedKeyConverter) });

				builder.Build();
			}

			if (conversion != TypedKeyConversion.OnColumns)
			{
				schema.SetConverter<TypedKey, DataParameter>(k => new DataParameter(null, k.Value, DataType.Int32));

				// The types the providers read an integer column as.
				schema.SetConverter<int,     TypedKey>(v => new TypedKey(v));
				schema.SetConverter<long,    TypedKey>(v => new TypedKey((int)v));
				schema.SetConverter<decimal, TypedKey>(v => new TypedKey((int)v));

				// LinqService sends a value of a custom type as a string.
				schema.SetConverter<TypedKey, string>(k => k.Value.ToString(CultureInfo.InvariantCulture));
				schema.SetConverter<string, TypedKey>(v => new TypedKey(int.Parse(v, CultureInfo.InvariantCulture)));
			}

			if (conversion == TypedKeyConversion.OnSchemaAsScalar)
				schema.AddScalarType(typeof(TypedKey), DataType.Int32);

			return schema;
		}

		// The key is a type of its own, with an `==` operator, and is stored converted.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test]
		public void StronglyTypedKey(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values] TypedKeyConversion conversion)
		{
			using var db = GetDataContext(context, o => o
				.UseMappingSchema(CreateTypedKeySchema(conversion))
				.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(TypedKeyMaster.Data);
			using var tD = db.CreateLocalTable(TypedKeyDetail.Data);

			var withDetails  = tM.LoadWith(m => m.Details);
			var withRequired = tM.LoadWith(m => m.RequiredDetails);
			var numbers      = new[] { 1, 2, 3 };
			var expected     = new[] { "10", "11+12", "" };

			withDetails.OrderBy(m => m.No)
				.ToList()
				.Select(m => FormatIds(m.Details.Select(d => d.Id)))
				.ShouldBe(expected);

			numbers
				.Select(no => withDetails.First(m => m.No == no))
				.Select(m => FormatIds(m.Details.Select(d => d.Id)))
				.ShouldBe(expected);

			withRequired.OrderBy(m => m.No)
				.ToList()
				.Select(m => FormatIds(m.RequiredDetails.Select(d => d.Id)))
				.ShouldBe(expected);

			numbers
				.Select(no => withRequired.First(m => m.No == no))
				.Select(m => FormatIds(m.RequiredDetails.Select(d => d.Id)))
				.ShouldBe(expected);

			numbers
				.Select(no => tM
					.Where(m => m.No == no)
					.Select(m => new
					{
						m.No,
						Ids = m.RequiredDetails
							.Select(d => d.Id)
							.ToList(),
					})
					.First())
				.Select(m => FormatIds(m.Ids))
				.ShouldBe(expected);

			// The same key beside another one.
			numbers
				.Select(no => tM
					.Where(m => m.No == no)
					.Select(m => tD
						.Where(d => d.RequiredId == m.Id && d.MasterNo == m.No)
						.ToList())
					.First())
				.Select(m => FormatIds(m.Select(d => d.Id)))
				.ShouldBe(expected);

			// Detail 21 has no master.
			new[] { 10, 11, 21 }
				.Select(id => tD
					.Where(d => d.Id == id)
					.Select(d => new
					{
						Same = tD
							.Where(c => c.RequiredId == d.Master!.Id)
							.ToList(),
						Other = tD
							.Where(c => c.RequiredId != d.Master!.Id)
							.ToList(),
					})
					.First())
				.Select(d => FormatIds(d.Same.Select(c => c.Id)) + "/" + FormatIds(d.Other.Select(c => c.Id)))
				.ShouldBe(["10/11+12+21", "11+12/10+21", "/"]);
		}

		// NULL is stored as 'none', and 'none' is read as null.
		sealed class NoneCodeConverter() : ValueConverter<string?, string?>(v => v ?? "none", v => v == "none" ? null : v, true);

		[Table]
		sealed class NoneCodeMaster
		{
			[Column, PrimaryKey]                                                             public int     Id   { get; set; }
			[Column(Length = 10), ValueConverter(ConverterType = typeof(NoneCodeConverter))] public string? Code { get; set; }

			public static readonly NoneCodeMaster[] Data =
			[
				new NoneCodeMaster { Id = 1, Code = "a"  },
				new NoneCodeMaster { Id = 2, Code = null },
			];
		}

		[Table]
		sealed class NoneCodeDetail
		{
			[Column, PrimaryKey]                                                             public int     Id       { get; set; }
			[Column]                                                                         public int     MasterId { get; set; }
			[Column(Length = 10), ValueConverter(ConverterType = typeof(NoneCodeConverter))] public string? Code     { get; set; }

			[Association(ThisKey = nameof(MasterId), OtherKey = nameof(NoneCodeMaster.Id), CanBeNull = true)]
			public NoneCodeMaster? Master { get; set; }

			public static readonly NoneCodeDetail[] Data =
			[
				new NoneCodeDetail { Id = 1, MasterId = 1,   Code = "a"  },
				new NoneCodeDetail { Id = 2, MasterId = 2,   Code = null },
				new NoneCodeDetail { Id = 3, MasterId = 999, Code = null },
			];
		}

		// The key of the absent master of detail 3 is read as null, and so is a stored 'none', but no child has that key.
		// Detail 2 is left out: in one list with it both keys are null on the client, and they share the children under Default.
		[Test]
		public void ListQuery_ConverterStoresNullKeyAsValue(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(NoneCodeMaster.Data);
			using var tD = db.CreateLocalTable(NoneCodeDetail.Data);

			tD.Where(d => d.Id != 2)
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					Same = tD
						.Where(c => c.Code == d.Master!.Code)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList()
				.Select(d => FormatParent(d.Id, FormatIds(d.Same)))
				.ShouldBe(["1=1", "3="]);
		}

		// The same for an element query. It can't be loaded by key, and on Sybase the limit of the parent query would apply to
		// its children.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void ElementQuery_ConverterStoresNullKeyAsValue(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values(2, 3)] int detailId)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(NoneCodeMaster.Data);
			using var tD = db.CreateLocalTable(NoneCodeDetail.Data);

			var detail = tD.Where(d => d.Id == detailId)
				.Select(d => new
				{
					d.Id,
					Same = tD
						.Where(c => c.Code == d.Master!.Code)
						.ToList(),
				})
				.First();

			detail.Same
				.Select(c => c.Id)
				.ShouldBe(detailId == 2 ? new[] { 2, 3 } : [], ignoreOrder: true);
		}

		// The parent of a loaded collection comes from a left join.
		// The keyed strategy builds the parent keys as a FROM-less SELECT ... UNION ALL, which native Access rejects.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6767")]
		public void LeftJoin_LoadWithOnAbsentRow(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query =
				from c in db.Child
				from p in db.Parent
					.LoadWith(p => p.Children)
					.Where(p => p.ParentID == c.ParentID + 1)
					.DefaultIfEmpty()
				select new
				{
					c.ChildID,
					Parent = p,
				};

			var expected =
				from c in Child
				let p = Parent.FirstOrDefault(p => p.ParentID == c.ParentID + 1)
				orderby c.ChildID
				select FormatParent(c.ChildID, p == null ? "none" : FormatIds(Child.Where(x => x.ParentID == p.ParentID).Select(x => x.ChildID)));

			query
				.ToList()
				.OrderBy(r => r.ChildID)
				.Select(r => FormatParent(r.ChildID, r.Parent == null ? "none" : FormatIds(r.Parent.Children.Select(x => x.ChildID))))
				.ShouldBe(expected);
		}

		[Table]
		sealed class ShortFkMaster
		{
			[Column, PrimaryKey] public short Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ShortFkDetail.MasterId))]
			public List<ShortFkDetail> Details { get; set; } = null!;

			public static readonly ShortFkMaster[] Data =
			[
				new ShortFkMaster { Id = 1 },
				new ShortFkMaster { Id = 2 },
			];
		}

		[Table]
		sealed class ShortFkDetail
		{
			[Column, PrimaryKey] public int    Id       { get; set; }
			[Column]             public short? MasterId { get; set; }

			public static readonly ShortFkDetail[] Data =
			[
				new ShortFkDetail { Id = 10, MasterId = 1    },
				new ShortFkDetail { Id = 11, MasterId = 1    },
				new ShortFkDetail { Id = 20, MasterId = null },
			];
		}

		[Test]
		public void NullableForeignKey_ShortKey(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(ShortFkMaster.Data);
			using var tD = db.CreateLocalTable(ShortFkDetail.Data);

			tM.LoadWith(m => m.Details)
				.OrderBy(m => m.Id)
				.ToList()
				.Select(m => FormatParent(m.Id, FormatIds(m.Details.Select(d => d.Id))))
				.ShouldBe(["1=10+11", "2="]);

			var first = tM.LoadWith(m => m.Details)
				.Where(m => m.Id == 1)
				.First();

			first.Details
				.Select(d => d.Id)
				.ShouldBe(new[] { 10, 11 }, ignoreOrder: true);
		}

		enum MappedKey
		{
			[MapValue(1)] One,
			[MapValue(2)] Two,
		}

		[Table]
		sealed class EnumFkMaster
		{
			[Column, PrimaryKey] public MappedKey Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(EnumFkDetail.MasterId))]
			public List<EnumFkDetail> Details { get; set; } = null!;

			public static readonly EnumFkMaster[] Data =
			[
				new EnumFkMaster { Id = MappedKey.One },
				new EnumFkMaster { Id = MappedKey.Two },
			];
		}

		[Table]
		sealed class EnumFkDetail
		{
			[Column, PrimaryKey] public int        Id       { get; set; }
			[Column]             public MappedKey? MasterId { get; set; }

			public static readonly EnumFkDetail[] Data =
			[
				new EnumFkDetail { Id = 10, MasterId = MappedKey.One },
				new EnumFkDetail { Id = 11, MasterId = MappedKey.One },
				new EnumFkDetail { Id = 20, MasterId = null          },
			];
		}

		[Test]
		public void NullableForeignKey_MappedEnumKey(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(EnumFkMaster.Data);
			using var tD = db.CreateLocalTable(EnumFkDetail.Data);

			tM.LoadWith(m => m.Details)
				.ToList()
				.OrderBy(m => m.Id)
				.Select(m => m.Id + "=" + FormatIds(m.Details.Select(d => d.Id)))
				.ShouldBe(["One=10+11", "Two="]);

			var first = tM.LoadWith(m => m.Details)
				.Where(m => m.Id == MappedKey.One)
				.First();

			first.Details
				.Select(d => d.Id)
				.ShouldBe(new[] { 10, 11 }, ignoreOrder: true);
		}

		[Table]
		sealed class WideFkMaster
		{
			[Column, PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(WideFkDetail.MasterId))]
			public List<WideFkDetail> Details { get; set; } = null!;

			public static readonly WideFkMaster[] Data =
			[
				new WideFkMaster { Id = 1 },
				new WideFkMaster { Id = 2 },
			];
		}

		// The foreign key is wider than the key it refers to.
		[Table]
		sealed class WideFkDetail
		{
			[Column, PrimaryKey] public int   Id       { get; set; }
			[Column]             public long? MasterId { get; set; }

			[Association(ThisKey = nameof(MasterId), OtherKey = nameof(WideFkMaster.Id), CanBeNull = true)]
			public WideFkMaster? Master { get; set; }

			public static readonly WideFkDetail[] Data =
			[
				new WideFkDetail { Id = 10, MasterId = 1    },
				new WideFkDetail { Id = 11, MasterId = 1    },
				new WideFkDetail { Id = 20, MasterId = null },
				new WideFkDetail { Id = 21, MasterId = 999  },
			];
		}

		// Native Access and the LibRed MDB format have no 64-bit integer type: CREATE TABLE fails there.
		[Test]
		public void ElementQuery_WideForeignKey_OptionalParent(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values(10, 20, 21)] int detailId)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(WideFkMaster.Data);
			using var tD = db.CreateLocalTable(WideFkDetail.Data);

			tM.LoadWith(m => m.Details)
				.First(m => m.Id == 1)
				.Details
				.Select(d => d.Id)
				.ShouldBe(new[] { 10, 11 }, ignoreOrder: true);

			var result = tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.Id == detailId)
				.First();

			var count = result.Master?.Details.Count;
			count.ShouldBe(detailId == 10 ? 2 : (int?)null);
		}

		// Native Access and the LibRed MDB format have no 64-bit integer type: CREATE TABLE fails there.
		[Test]
		public void ListQuery_WideForeignKey_NestedFilteredByRootKey(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(WideFkMaster.Data);
			using var tD = db.CreateLocalTable(WideFkDetail.Data);

			tM.OrderBy(m => m.Id)
				.Select(m => new
				{
					m.Id,
					Details = m.Details
						.Select(d => new
						{
							d.Id,
							Siblings = tD
								.Where(s => s.MasterId == m.Id)
								.Select(s => s.Id)
								.ToList(),
						})
						.ToList(),
				})
				.ToList()
				.Select(m => FormatParent(m.Id, FormatList(m.Details, d => d.Id + ":" + FormatIds(d.Siblings))))
				.ShouldBe(["1=10:10+11,11:10+11", "2="]);
		}

		[Table]
		sealed class PairMaster
		{
			[Column, PrimaryKey(1)] public int Id1 { get; set; }
			[Column, PrimaryKey(2)] public int Id2 { get; set; }

			[Association(ThisKey = "Id1,Id2", OtherKey = "MasterId1,MasterId2")]
			public List<PairDetail> Details { get; set; } = null!;

			public static readonly PairMaster[] Data =
			[
				new PairMaster { Id1 = 1, Id2 = 5 },
				new PairMaster { Id1 = 1, Id2 = 6 },
			];
		}

		[Table]
		sealed class PairDetail
		{
			[Column, PrimaryKey] public int  Id        { get; set; }
			[Column]             public int? MasterId1 { get; set; }
			[Column]             public int? MasterId2 { get; set; }

			[Association(ThisKey = "MasterId1,MasterId2", OtherKey = "Id1,Id2", CanBeNull = true)]
			public PairMaster? Master { get; set; }

			public static readonly PairDetail[] Data =
			[
				new PairDetail { Id = 10, MasterId1 = 1,    MasterId2 = 5    },
				new PairDetail { Id = 11, MasterId1 = 1,    MasterId2 = 5    },
				new PairDetail { Id = 12, MasterId1 = 1,    MasterId2 = 6    },
				new PairDetail { Id = 20, MasterId1 = null, MasterId2 = null },
				new PairDetail { Id = 21, MasterId1 = 1,    MasterId2 = 999  },
			];
		}

		[Test]
		public void ElementQuery_CompositeForeignKey_OptionalParent(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values(10, 20, 21)] int detailId)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tM = db.CreateLocalTable(PairMaster.Data);
			using var tD = db.CreateLocalTable(PairDetail.Data);

			var result = tD.LoadWith(d => d.Master!.Details)
				.Where(d => d.Id == detailId)
				.First();

			var count = result.Master?.Details.Count;
			count.ShouldBe(detailId == 10 ? 2 : (int?)null);
		}

		[Table]
		sealed class PkParent
		{
			[PrimaryKey] public int Id { get; set; }

			// parents 1..4
			public static readonly PkParent[] Data = Enumerable
				.Range(1, 4)
				.Select(i => new PkParent { Id = i })
				.ToArray();
		}

		public interface IPkHasParent
		{
			int ParentId { get; }
		}

		[Table]
		sealed class PkChild : IPkHasParent
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(PkParent.Id), CanBeNull = false)]
			public PkParent Parent { get; set; } = null!;

			// parent p owns p children with ids p * 10 .. p * 10 + p - 1
			public static readonly PkChild[] Data = Enumerable.Range(1, 4)
				.SelectMany(p => Enumerable.Range(0, p).Select(i => new PkChild { Id = p * 10 + i, ParentId = p }))
				.ToArray();
		}

		[Table]
		sealed class PkGrandChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ChildId  { get; set; }
			[Column]     public int ParentId { get; set; }

			// one grandchild per child, carrying the child's parent
			public static readonly PkGrandChild[] Data = PkChild.Data
				.Select(c => new PkGrandChild { Id = c.Id * 100, ChildId = c.Id, ParentId = c.ParentId })
				.ToArray();
		}

		static string FormatList<T>(IEnumerable<T> items, Func<T, string> format)
		{
			var sorted = items
				.Select(format)
				.OrderBy(s => s, StringComparer.Ordinal);

			return string.Join(",", sorted);
		}

		static string FormatIds(IEnumerable<int> ids)
		{
			var sorted = ids
				.OrderBy(i => i)
				.Select(i => i.ToString(CultureInfo.InvariantCulture));

			return string.Join("+", sorted);
		}

		static string FormatParent(int id, string children)
		{
			return id.ToString(CultureInfo.InvariantCulture) + "=" + children;
		}

		// The issue shape: a second Select over the child projection, with a nested collection keyed by a computed member.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_ProjectionChainWithoutKey_NestedComputedKey(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, K = c.Id % 10 })
						.Select(x => new { x.Id, Grand = tg.Where(g => g.ParentId == x.K).Select(g => g.Id).ToList() })
						.ToList(),
				})
				.ToList();

			// child p * 10 + k carries the grandchildren of parent k
			result
				.Select(r => FormatParent(r.Id, FormatList(r.Children, c => c.Id + ":" + FormatIds(c.Grand))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10:", "2=20:,21:1000", "3=30:,31:1000,32:2000+2100", "4=40:,41:1000,42:2000+2100,43:3000+3100+3200"]);
		}

		// The same chain without a nested collection: the terminal Select still reads a row that lacks the key.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_ProjectionChainWithoutKey(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, K = c.Id % 10 })
						.Where(x => x.K > 0)
						.Select(x => new { x.Id, Twice = x.K * 2 })
						.OrderByDescending(x => x.Id)
						.ToList(),
				})
				.ToList();

			// the children keep the descending order
			result
				.Select(r => FormatParent(r.Id, string.Join(",", r.Children.Select(c => c.Id + ":" + c.Twice))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=", "2=21:2", "3=32:4,31:2", "4=43:6,42:4,41:2"]);
		}

		// Distinct over a projection that drops the key is per parent, as under the Default strategy.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_DistinctProjectionWithoutKey(
			[DataSources(true)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { M = c.Id % 2 })
						.Distinct()
						.Select(x => new { x.M })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Children, c => c.M.ToString(CultureInfo.InvariantCulture))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=0", "2=0,1", "3=0,1", "4=0,1"]);
		}

		// Distinct as the last operator of a projection that drops the key.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_DistinctLastWithoutKey(
			[DataSources(true)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { M = c.Id % 2 })
						.Distinct()
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Children, c => c.M.ToString(CultureInfo.InvariantCulture))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=0", "2=0,1", "3=0,1", "4=0,1"]);
		}

		// Distinct over a projection without the key, then a nested collection keyed by a projected column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_DistinctProjectionWithoutKey_NestedCollection(
			[DataSources(true)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.ParentId })
						.Distinct()
						.Select(x => new { x.ParentId, Grand = tg.Where(g => g.ParentId == x.ParentId).Select(g => g.Id).ToList() })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Children, c => c.ParentId + ":" + FormatIds(c.Grand))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=1:1000", "2=2:2000+2100", "3=3:3000+3100+3200", "4=4:4000+4100+4200+4300"]);
		}

		// The issue's CteUnion shape, where CteUnion falls back to KeyedQuery.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_CteUnion_FallbackToKeyed_ProjectionChainWithoutKey(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, K = c.Id % 10 })
						.Select(x => new
						{
							x.Id,
							Grand = tg.Where(g => g.ChildId == x.Id)
								.Select(g => new { g.Id, Deep = tc.Where(c2 => c2.ParentId == x.K).Select(c2 => c2.Id).ToList() })
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			// child p * 10 + k has one grandchild, which carries the children of parent k
			result
				.Select(r => FormatParent(r.Id, FormatList(r.Children, c => c.Id + ":" + FormatList(c.Grand, g => g.Id + "/" + FormatIds(g.Deep)))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10:1000/", "2=20:2000/,21:2100/10", "3=30:3000/,31:3100/10,32:3200/20+21", "4=40:4000/,41:4100/10,42:4200/20+21,43:4300/30+31+32"]);
		}

		// The key equality sits inside a subquery over another table: the projected row does not carry that column.
		// YDB has no correlated subqueries; ClickHouse rejects one that reads the key set joined to the detail.
		[ThrowsCannotBeConverted(TestProvName.AllYdb)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyInSubqueryOverOtherTable(
			// Native Access: syntax error at the EXISTS subquery, under Default too.
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => tg.Any(g => g.ChildId == c.Id && g.ParentId == p.Id))
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// The key equality sits inside a subquery over the same table: its column must not be read from the outer row.
		// YDB has no correlated subqueries; ClickHouse rejects one that reads the key set joined to the detail.
		[ThrowsCannotBeConverted(TestProvName.AllYdb)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyInSubqueryOverSameTable(
			// Native Access: syntax error at the EXISTS subquery, under Default too.
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			// children of the next parent: the inner row matches the parent, the outer row belongs to parent + 1
			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => tc.Any(c2 => c2.ParentId == p.Id && c2.ParentId == c.ParentId - 1))
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=20+21", "2=30+31+32", "3=40+41+42+43", "4="]);
		}

		// The key is reached through an association of the child row.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyThroughAssociation(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.Parent.Id == p.Id)
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// A second equality with the parent key (here inside an OR) must stay correlated to its own parent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_SecondKeyEqualityInOr_Chain(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id && (c.Id < 30 || c.Id == p.Id))
						.Select(c => new { c.Id })
						.Select(x => new { x.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=", "4="]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_SecondKeyEqualityInOr_Single(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id && (c.Id < 30 || c.Id == p.Id))
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=", "4="]);
		}

		// The key equality on the child row comes first; a subquery repeats the parent key on another table.
		// YDB has no correlated subqueries; ClickHouse rejects one that reads the key set joined to the detail.
		[ThrowsCannotBeConverted(TestProvName.AllYdb)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_SubqueryRepeatsKey_Chain(
			// Native Access: syntax error at the EXISTS subquery, under Default too.
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			// only parent 1 owns grandchild 1000
			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id && tg.Any(g => g.ParentId == p.Id && g.Id == 1000))
						.Select(c => new { c.Id })
						.Select(x => new { x.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=", "3=", "4="]);
		}

		[ThrowsCannotBeConverted(TestProvName.AllYdb)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_SubqueryRepeatsKey_Single(
			// Native Access: syntax error at the EXISTS subquery, under Default too.
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id && tg.Any(g => g.ParentId == p.Id && g.Id == 1000))
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=", "3=", "4="]);
		}

		// A second equality with the parent key in a Where above the projection, on a projected member.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_SecondKeyEqualityAboveProjection(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, Q = c.Id % 10 + 1 })
						.Where(x => x.Q == p.Id)
						.Select(x => new { x.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=21", "3=32", "4=43"]);
		}

		// The key is read through a cast to an interface the child implements.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyThroughInterfaceCast(
			[DataSources(true)] string context,
			[Values] bool chain)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = chain
				? tp
					.Select(p => new
					{
						p.Id,
						Children = tc.Where(c => ((IPkHasParent)c).ParentId == p.Id)
							.Select(c => new { c.Id })
							.Select(x => new { x.Id })
							.ToList(),
					})
					.ToList()
				: tp
					.Select(p => new
					{
						p.Id,
						Children = tc.Where(c => ((IPkHasParent)c).ParentId == p.Id)
							.Select(c => new { c.Id })
							.ToList(),
					})
					.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// The single key equality under a negation: the rows it admits are not the parent's own.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_NegatedKeyEquality(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values] bool chain)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = chain
				? tp
					.Select(p => new
					{
						p.Id,
						Children = tc
							.Where(c => !(c.ParentId == p.Id) && c.Id < 22)
							.Select(c => new { c.Id })
							.Select(x => new { x.Id })
							.ToList(),
					})
					.ToList()
				: tp
					.Select(p => new
					{
						p.Id,
						Children = tc
							.Where(c => !(c.ParentId == p.Id) && c.Id < 22)
							.Select(c => new { c.Id })
							.ToList(),
					})
					.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=20+21", "2=10", "3=10+20+21", "4=10+20+21"]);
		}

		// The single key equality in one branch of a conditional: children with Id <= 20 belong to every parent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyEqualityInConditional(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values] bool chain)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = chain
				? tp
					.Select(p => new
					{
						p.Id,
						Children = tc
							.Where(c => c.Id > 20 ? c.ParentId == p.Id : true)
							.Select(c => new { c.Id })
							.Select(x => new { x.Id })
							.ToList(),
					})
					.ToList()
				: tp
					.Select(p => new
					{
						p.Id,
						Children = tc
							.Where(c => c.Id > 20 ? c.ParentId == p.Id : true)
							.Select(c => new { c.Id })
							.ToList(),
					})
					.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10+20", "2=10+20+21", "3=10+20+30+31+32", "4=10+20+40+41+42+43"]);
		}

		// The single key equality inside All: vacuously true for children without a matching grandchild (Id <= 20),
		// which then belong to every parent.
		// YDB has no correlated subqueries; ClickHouse rejects one that reads the key set joined to the detail.
		[ThrowsCannotBeConverted(TestProvName.AllYdb)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "Correlated subqueries in join expression are not supported")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyEqualityInsideAll(
			// Native Access: syntax error at the EXISTS subquery, under Default too.
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values] bool chain)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = chain
				? tp
					.Select(p => new
					{
						p.Id,
						Children = tc
							.Where(c => tg
								.Where(g => g.ChildId == c.Id && g.Id > 2000)
								.All(g => c.ParentId == p.Id))
							.Select(c => new { c.Id })
							.Select(x => new { x.Id })
							.ToList(),
					})
					.ToList()
				: tp
					.Select(p => new
					{
						p.Id,
						Children = tc
							.Where(c => tg
								.Where(g => g.ChildId == c.Id && g.Id > 2000)
								.All(g => c.ParentId == p.Id))
							.Select(c => new { c.Id })
							.ToList(),
					})
					.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10+20", "2=10+20+21", "3=10+20+30+31+32", "4=10+20+40+41+42+43"]);
		}

		// Control: the key filter comes after a projection that keeps the key column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6542")]
		public void Select_KeyedQuery_KeyFilterAfterProjection(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc.Select(c => new { c.Id, c.ParentId })
						.Where(x => x.ParentId == p.Id)
						.Select(x => new { x.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// An aggregate over a constant group: the key cannot be a column of an aggregated query.
		// The gated providers refuse the query under either strategy, SAP HANA under KeyedQuery only.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllSQLite, TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllDB2, TestProvName.AllFirebirdLess4,
			TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllOracle11, ProviderName.PostgreSQL92)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_GroupGuard)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_AggregateOverConstantGroup(
			[DataSources(true)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Sums = tc
						.Where(c => c.ParentId == p.Id)
						.GroupBy(c => 1)
						.Select(g => g.Sum(x => x.Id))
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Sums)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=41", "3=93", "4=166"]);
		}

		// A childless parent gets exactly one default row.
		[Test]
		public void Select_KeyedQuery_DefaultIfEmptyOverFilter(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id && c.Id > 25)
						.Select(c => (int?)c.Id)
						.DefaultIfEmpty()
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Ids, i => i == null ? "null" : i.Value.ToString(CultureInfo.InvariantCulture))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=null", "2=null", "3=30,31,32", "4=40,41,42,43"]);
		}

		// The same with the entity as the element: the default row is a null entity.
		[Test]
		public void Select_KeyedQuery_DefaultIfEmptyEntityOverFilter(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Children = tc
						.Where(c => c.ParentId == p.Id && c.Id > 25)
						.DefaultIfEmpty()
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Children, c => c == null ? "null" : c.Id.ToString(CultureInfo.InvariantCulture))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=null", "2=null", "3=30,31,32", "4=40,41,42,43"]);
		}

		// A RIGHT join above the key filter adds rows that have no filtered row:
		// every parent sees all 10 grandchildren, its own children are the matched ones.
		// The providers gated on #6538 return only the matched rows.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ActiveIssue(6538,
			Configurations = [TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllSybase, TestProvName.AllDB2, TestProvName.AllFirebirdLess4,
				TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllOracle11, ProviderName.PostgreSQL92, TestProvName.AllYdb],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1=1/10{1}but was")]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", TestProvName.Oracle12Managed, ErrorMessage = "ORA-01468")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_RightJoinOverFilter(
			// Native Access: the matched rows only under Default (#6538), "Query input must contain at least one table or query" under KeyedQuery.
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Rows = tc
						.Where(c => c.ParentId == p.Id)
						.RightJoin(tg, (c, g) => c.Id == g.ChildId, (c, g) => new { CId = (int?)c.Id, GId = (int?)g.Id })
						.Select(r => new { r.CId, r.GId })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, r.Rows.Count(x => x.CId != null) + "/" + r.Rows.Count))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=1/10", "2=2/10", "3=3/10", "4=4/10"]);
		}

		// The same for a FULL join. DuckDB cannot decorrelate a FULL join.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ActiveIssue(6538,
			Configurations = [TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebirdLess4,
				TestProvName.AllInformix, TestProvName.AllOracle11, ProviderName.PostgreSQL92, TestProvName.AllYdb],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1=1/10{1}but was")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = "Unsupported join type for flattening correlated subquery")]
		public void Select_KeyedQuery_FullJoinOverFilter(
			// No FULL JOIN on these providers.
			[DataSources(true, TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);
			using var tg = db.CreateLocalTable(PkGrandChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Rows = tc
						.Where(c => c.ParentId == p.Id)
						.FullJoin(tg, (c, g) => c.Id == g.ChildId, (c, g) => new { CId = (int?)c.Id, GId = (int?)g.Id })
						.Select(r => new { r.CId, r.GId })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, r.Rows.Count(x => x.CId != null) + "/" + r.Rows.Count))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=1/10", "2=2/10", "3=3/10", "4=4/10"]);
		}

		// A window function above the key filter numbers each parent's rows from 1.
		// The gated providers refuse the query under either strategy, SAP HANA under KeyedQuery only.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsForProvider(typeof(ServerSideOnlyException), TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, ProviderName.Firebird3,
			TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllOracle11, ProviderName.PostgreSQL92, ErrorMessage = "'RowNumber' is server-side API.")]
		[ThrowsCannotBeConverted(TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, ProviderName.SqlCe)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_WindowOverFilter(
			// YDB refuses the query as well, but its reader's dispose error can replace the exception: "YdbDataReader was closed during transaction execution".
			[DataSources(true, TestProvName.AllYdb)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Rows = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, Rn = Sql.Window.RowNumber(w => w.OrderBy(c.Id)) })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Rows, x => x.Id + ":" + x.Rn)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10:1", "2=20:1,21:2", "3=30:1,31:2,32:3", "4=40:1,41:2,42:3,43:4"]);
		}

		// A window function partitioned by the key is already computed per parent, so the key column can be carried.
		// The gated providers refuse the query under either strategy.
		[Test]
		[ThrowsForProvider(typeof(ServerSideOnlyException), TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, ProviderName.Firebird3,
			TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllOracle11, ProviderName.PostgreSQL92, ErrorMessage = "'RowNumber' is server-side API.")]
		[ThrowsCannotBeConverted(TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, ProviderName.SqlCe)]
		public void Select_KeyedQuery_WindowPartitionedByKey(
			// YDB refuses the query as well, but its reader's dispose error can replace the exception: "YdbDataReader was closed during transaction execution".
			[DataSources(true, TestProvName.AllYdb)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Rows = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, Rn = Sql.Window.RowNumber(w => w.PartitionBy(c.ParentId).OrderBy(c.Id)) })
						.ToList(),
					Filtered = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, Rn = Sql.Window.RowNumber(w => w.PartitionBy(c.ParentId).OrderByDesc(c.Id)) })
						.Where(x => x.Rn == 1)
						.Select(x => new { x.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Rows, x => x.Id + ":" + x.Rn) + "/" + FormatIds(r.Filtered.Select(x => x.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10:1/10", "2=20:1,21:2/21", "3=30:1,31:2,32:3/32", "4=40:1,41:2,42:3,43:4/43"]);
		}

		// A window function partitioned by something other than the key still numbers each parent's rows from 1.
		// The gated providers refuse the query under either strategy, SAP HANA under KeyedQuery only.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsForProvider(typeof(ServerSideOnlyException), TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, ProviderName.Firebird3,
			TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllOracle11, ProviderName.PostgreSQL92, ErrorMessage = "'RowNumber' is server-side API.")]
		[ThrowsCannotBeConverted(TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, ProviderName.SqlCe)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_WindowPartitionedByOtherColumn(
			// YDB refuses the query as well, but its reader's dispose error can replace the exception: "YdbDataReader was closed during transaction execution".
			[DataSources(true, TestProvName.AllYdb)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Rows = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id, Rn = Sql.Window.RowNumber(w => w.PartitionBy(c.Id % 2).OrderBy(c.Id)) })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Rows, x => x.Id + ":" + x.Rn)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10:1", "2=20:1,21:1", "3=30:1,31:1,32:2", "4=40:1,41:1,42:2,43:2"]);
		}

		// Owner and Grp read the same field in the first branch of the Concat, but not in the second one: a window
		// partitioned by Grp is not partitioned by the key.
		// The gated providers refuse the query under either strategy.
		[Test]
		[ThrowsForProvider(typeof(ServerSideOnlyException), TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, ProviderName.Firebird3,
			TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllOracle11, ProviderName.PostgreSQL92, ErrorMessage = "'RowNumber' is server-side API.")]
		[ThrowsCannotBeConverted(TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, ProviderName.SqlCe)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "SET operator in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "SET operator in LATERAL")]
		public void Select_KeyedQuery_WindowPartitionedBySetOperationColumn(
			// YDB refuses the query as well, but its reader's dispose error can replace the exception: "YdbDataReader was closed during transaction execution".
			[DataSources(true, TestProvName.AllYdb)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Rows = tc
						.Select(c => new { c.Id, Owner = c.ParentId, Grp = c.ParentId })
						.Concat(tc.Select(c => new { c.Id, Owner = c.Id % 10, Grp = c.ParentId }))
						.Where(x => x.Owner == p.Id)
						.Select(x => new { x.Id, Rn = Sql.Window.RowNumber(w => w.PartitionBy(x.Grp).OrderBy(x.Id)) })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatList(r.Rows, x => x.Id + ":" + x.Rn)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10:1,21:1,31:1,41:1", "2=20:1,21:2,32:1,42:1", "3=30:1,31:2,32:3,43:1", "4=40:1,41:2,42:3,43:4"]);
		}

		// A tables-in-scope hint above the key filter applies to the child table.
		// Such a chain takes the VALUES join: built apart from the filter, the hint's scope would collect no table.
		[Test]
		public void Select_KeyedQuery_TablesInScopeHintAboveKeyFilter([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.AsSqlServer()
						.WithNoLockInScope()
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID + "=" + string.Join(",", r.Ids.OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(
					Parent
						.Select(p => p.ParentID + "=" + string.Join(",", Child.Where(c => c.ParentID == p.ParentID).Select(c => c.ChildID).OrderBy(i => i)))
						.OrderBy(s => s, StringComparer.Ordinal));

			var baselines = GetCurrentBaselines();

			baselines.ShouldMatch(@"(?s).*\[Child\] \[\w+\] WITH \(NoLock\).*");
		}

		// DisableGuard above the key filter lets the grouping be projected, with the guard on.
		// Such a chain takes the VALUES join: built apart from DisableGuard, the GroupBy would keep the guard on.
		[Test]
		public void Select_KeyedQuery_DisableGuardAboveKeyFilter(
			// The guard throws while the query is built, before any provider-specific step; measured on these.
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery)
				.UseGuardGrouping(true));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Groups = db.Child
						.GroupBy(c => c.ParentID)
						.Where(g => g.Key == p.ParentID)
						.DisableGuard()
						.Select(g => new { g.Key, Items = g })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID + "=" + string.Join(",", r.Groups.SelectMany(g => g.Items).Select(c => c.ChildID).OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(
					Parent
						.Select(p => p.ParentID + "=" + string.Join(",", Child.Where(c => c.ParentID == p.ParentID).Select(c => c.ChildID).OrderBy(i => i)))
						.OrderBy(s => s, StringComparer.Ordinal));
		}

#if NET8_0_OR_GREATER
		// DistinctBy above the key filter keeps one row per parity for each parent.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		// Without LATERAL the parent filter leaves the DISTINCT ON subquery, under every strategy.
		[ActiveIssue(6636, Configuration = ProviderName.PostgreSQL92,
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2=20+21{1}but was")]
		public void Select_KeyedQuery_DistinctByOverFilter(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.OrderBy(c => c.Id)
						.DistinctBy(c => c.Id % 2)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Ids)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31", "4=40+41"]);
		}
#endif

		// GROUP BY above the key filter groups each parent's rows.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_GroupByOverFilter(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Keys = tc
						.Where(c => c.ParentId == p.Id)
						.GroupBy(c => c.Id % 2)
						.Select(g => g.Key)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Keys)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=0", "2=0+1", "3=0+1", "4=0+1"]);
		}

		// HAVING over a constant group: no GROUP BY item and no aggregate column show the grouping.
		// The gated providers stop at the GroupBy guard under either strategy.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllDB2,
			TestProvName.AllFirebirdLess4, TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllOracle11, ProviderName.PostgreSQL92,
			TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_GroupGuard)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_HavingOverConstantGroup(
			[DataSources(true)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Keys = tc
						.Where(c => c.ParentId == p.Id)
						.GroupBy(c => 1)
						.Where(g => g.Count() > 1)
						.Select(g => g.Key)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Keys)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=", "2=1", "3=1", "4=1"]);
		}

		// HAVING over a grouping key counts each parent's rows.
		// HANA's LATERAL only correlates to a base-table field, and the fallback correlates to the VALUES key set (linq2db#5940).
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void Select_KeyedQuery_HavingOverFilter(
			// Native Access: the key set is a FROM-less UNION ALL, "Query input must contain at least one table or query".
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Keys = tc
						.Where(c => c.ParentId == p.Id)
						.GroupBy(c => c.Id % 2)
						.Where(g => g.Count() > 1)
						.Select(g => g.Key)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Keys)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=", "2=", "3=0", "4=0+1"]);
		}

		static int CountOccurrences(IEnumerable<string> commands, string text)
		{
			return commands.Sum(sql => sql.Split([text], StringSplitOptions.None).Length - 1);
		}

		// A chain refused after its SQL was built must not leave its query tag behind: it prints the tag as many
		// times as a chain that is never tried, because it refers to the parent key twice.
		// SQL Server only: SQLite cannot convert the correlated child of the chain that is never tried.
		[Test]
		public void Select_KeyedQuery_RefusedChainKeepsQueryTagCount(
			[IncludeDataSources(false, TestProvName.AllSqlServer2019Plus)] string context)
		{
			var collector = new CommandTextCollector();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			db.AddInterceptor(collector);

			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var refused = tp
				.Select(p => new
				{
					p.Id,
					Counts = tc
						.Where(c => c.ParentId == p.Id)
						.TagQuery("refused-chain")
						.Select(c => Sql.Window.RowNumber(w => w.OrderBy(c.Id)))
						.ToList(),
				})
				.ToList();

			var untried = tp
				.Select(p => new
				{
					p.Id,
					Counts = tc
						.Where(c => c.ParentId == p.Id && c.Id >= p.Id)
						.TagQuery("untried-chain")
						.Select(c => Sql.Window.RowNumber(w => w.OrderBy(c.Id)))
						.ToList(),
				})
				.ToList();

			refused
				.Select(r => FormatParent(r.Id, FormatIds(r.Counts.Select(n => (int)n))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=1", "2=1+2", "3=1+2+3", "4=1+2+3+4"]);

			untried
				.Select(r => FormatParent(r.Id, FormatIds(r.Counts.Select(n => (int)n))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=1", "2=1+2", "3=1+2+3", "4=1+2+3+4"]);

			var untriedCount = CountOccurrences(collector.Commands, "untried-chain");

			untriedCount.ShouldBeGreaterThan(0);

			CountOccurrences(collector.Commands, "refused-chain")
				.ShouldBe(untriedCount);
		}

		// The same for a query hint: a refused chain prints it as many times as a chain that is never tried.
		// SQL Server only: the hint is SQL Server's, and SQLite cannot convert the correlated child of the chain that is never tried.
		[Test]
		public void Select_KeyedQuery_RefusedChainKeepsQueryHintCount(
			[IncludeDataSources(false, TestProvName.AllSqlServer2019Plus)] string context)
		{
			var collector = new CommandTextCollector();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			db.AddInterceptor(collector);

			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			_ = tp
				.Select(p => new
				{
					p.Id,
					Counts = tc
						.QueryHint(SqlServerHints.Query.Recompile)
						.Where(c => c.ParentId == p.Id)
						.Select(c => Sql.Window.RowNumber(w => w.OrderBy(c.Id)))
						.ToList(),
				})
				.ToList();

			var refusedCount = CountOccurrences(collector.Commands, "RECOMPILE");

			collector.Commands.Clear();

			_ = tp
				.Select(p => new
				{
					p.Id,
					Counts = tc
						.QueryHint(SqlServerHints.Query.Recompile)
						.Where(c => c.ParentId == p.Id && c.Id >= p.Id)
						.Select(c => Sql.Window.RowNumber(w => w.OrderBy(c.Id)))
						.ToList(),
				})
				.ToList();

			var untriedCount = CountOccurrences(collector.Commands, "RECOMPILE");

			untriedCount.ShouldBeGreaterThan(0);

			refusedCount.ShouldBe(untriedCount);
		}

		// A projected child keeps its key filter as an IN list and joins no key set; a child returned as it is joins the key set.
		[Test]
		public void Select_KeyedQuery_ChildFiltersByKeyList(
			// SQL text is asserted, so the providers are the ones whose text was read.
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlServer2019, TestProvName.AllPostgreSQL)] string context)
		{
			var collector = new CommandTextCollector();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			db.AddInterceptor(collector);

			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			collector.Commands.Clear();

			var entities = tp
				.Where(p => p.Id > 2)
				.Select(p => new
				{
					p.Id,
					Children = tc
						.Where(c => c.ParentId == p.Id)
						.ToList(),
				})
				.ToList();

			var entitySql = collector.Commands.Single(sql => sql.Contains(nameof(PkChild), StringComparison.Ordinal) && !sql.Contains(nameof(PkParent), StringComparison.Ordinal));

			collector.Commands.Clear();

			var projected = tp
				.Where(p => p.Id > 2)
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Id })
						.Select(x => x.Id)
						.ToList(),
				})
				.ToList();

			var projectedSql = collector.Commands.Single(sql => sql.Contains(nameof(PkChild), StringComparison.Ordinal) && !sql.Contains(nameof(PkParent), StringComparison.Ordinal));

			entities
				.Select(r => FormatParent(r.Id, FormatIds(r.Children.Select(c => c.Id))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["3=30+31+32", "4=40+41+42+43"]);

			projected
				.Select(r => FormatParent(r.Id, FormatIds(r.Ids)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["3=30+31+32", "4=40+41+42+43"]);

			entitySql.ShouldContain("JOIN");
			entitySql.ShouldNotContain("IN (");
			projectedSql.ShouldContain("IN (");
			projectedSql.ShouldNotContain("JOIN");
		}

		// AsQueryable / AsEnumerable over a navigation build their source unchanged, so the key list is kept.
		// On native Access the VALUES join they used to fall back to throws "Query input must contain at least one table or query".
		[Test]
		public void Select_KeyedQuery_PassThroughAboveKeyFilter(
			[DataSources(true)] string context,
			[Values] bool asEnumerable)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var result = asEnumerable
				? db.Parent
					.Select(p => new
					{
						p.ParentID,
						Ids = p.Children
							.AsEnumerable()
							.Select(c => c.ChildID)
							.ToList(),
					})
					.ToList()
				: db.Parent
					.Select(p => new
					{
						p.ParentID,
						Ids = p.Children
							.AsQueryable()
							.Select(c => c.ChildID)
							.ToList(),
					})
					.ToList();

			var expected = Parent
				.Select(p => p.ParentID + "=" + string.Join(",", Child.Where(c => c.ParentID == p.ParentID).Select(c => c.ChildID).OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal);

			result
				.Select(r => r.ParentID + "=" + string.Join(",", r.Ids.OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(expected);
		}

		// The same chains keep the key list rather than joining the key set.
		[Test]
		public void Select_KeyedQuery_PassThroughAboveKeyFilterKeepsKeyList(
			// SQL text is asserted, so the providers are the ones whose text was read.
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlServer2019, TestProvName.AllPostgreSQL)] string context,
			[Values] bool asEnumerable)
		{
			var collector = new CommandTextCollector();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			db.AddInterceptor(collector);

			collector.Commands.Clear();

			_ = asEnumerable
				? db.Parent
					.Select(p => new
					{
						p.ParentID,
						Ids = p.Children
							.AsEnumerable()
							.Select(c => c.ChildID)
							.ToList(),
					})
					.ToList()
				: db.Parent
					.Select(p => new
					{
						p.ParentID,
						Ids = p.Children
							.AsQueryable()
							.Select(c => c.ChildID)
							.ToList(),
					})
					.ToList();

			var childSql = collector.Commands.Single(sql => sql.Contains("[Child]", StringComparison.Ordinal) || sql.Contains("\"Child\"", StringComparison.Ordinal));

			childSql.ShouldContain("IN (");
			childSql.ShouldNotContain("VALUES");
		}

		// Cast builds its source first and wraps it, so the key list is kept as well.
		// Native Access rejects the VALUES join such a chain would otherwise take.
		[Test]
		public void Select_KeyedQuery_CastAboveKeyFilter(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = p.Children
						.Cast<Model.Child>()
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList();

			var expected = Parent
				.Select(p => p.ParentID + "=" + string.Join(",", Child.Where(c => c.ParentID == p.ParentID).Select(c => c.ChildID).OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal);

			result
				.Select(r => r.ParentID + "=" + string.Join(",", r.Ids.OrderBy(i => i)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(expected);
		}

		// The same chain keeps the key list rather than joining the key set.
		[Test]
		public void Select_KeyedQuery_CastAboveKeyFilterKeepsKeyList(
			// SQL text is asserted, so the providers are the ones whose text was read.
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlServer2019, TestProvName.AllPostgreSQL)] string context)
		{
			var collector = new CommandTextCollector();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			db.AddInterceptor(collector);

			collector.Commands.Clear();

			_ = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = p.Children
						.Cast<Model.Child>()
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList();

			var childSql = collector.Commands.Single(sql => sql.Contains("[Child]", StringComparison.Ordinal) || sql.Contains("\"Child\"", StringComparison.Ordinal));

			childSql.ShouldContain("IN (");
			childSql.ShouldNotContain("VALUES");
		}

		public interface ICastChild
		{
			int Id { get; }
		}

		abstract class CastChildBase
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }
		}

		[Table]
		sealed class CastChild : CastChildBase, ICastChild
		{
			// parent p owns p children with ids p * 10 .. p * 10 + p - 1
			public static readonly CastChild[] Data = PkChild.Data
				.Select(c => new CastChild { Id = c.Id, ParentId = c.ParentId })
				.ToArray();
		}

		// A cast to another type adds a conversion over the filter built apart from it.
		[Test]
		public void Select_KeyedQuery_CastToOtherTypeAboveKeyFilter(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(CastChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					FromObject = tc
						.Where(c => c.ParentId == p.Id)
						.Cast<object>()
						.Select(c => ((CastChild)c).Id)
						.ToList(),
					FromInterface = tc
						.Where(c => c.ParentId == p.Id)
						.Cast<ICastChild>()
						.Select(c => c.Id)
						.ToList(),
					FromBase = tc
						.Where(c => c.ParentId == p.Id)
						.Cast<CastChildBase>()
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			string[] expected = ["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"];

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.FromObject)))
				.ShouldBe(expected, ignoreOrder: true);
			result
				.Select(r => FormatParent(r.Id, FormatIds(r.FromInterface)))
				.ShouldBe(expected, ignoreOrder: true);
			result
				.Select(r => FormatParent(r.Id, FormatIds(r.FromBase)))
				.ShouldBe(expected, ignoreOrder: true);
		}

		// The same chains keep the key list rather than joining the key set.
		[Test]
		public void Select_KeyedQuery_CastToOtherTypeAboveKeyFilterKeepsKeyList(
			// SQL text is asserted, so the providers are the ones whose text was read.
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlServer2019, TestProvName.AllPostgreSQL)] string context)
		{
			var collector = new CommandTextCollector();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));
			db.AddInterceptor(collector);

			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(CastChild.Data);

			collector.Commands.Clear();

			_ = tp
				.Select(p => new
				{
					p.Id,
					FromObject = tc
						.Where(c => c.ParentId == p.Id)
						.Cast<object>()
						.Select(c => ((CastChild)c).Id)
						.ToList(),
					FromInterface = tc
						.Where(c => c.ParentId == p.Id)
						.Cast<ICastChild>()
						.Select(c => c.Id)
						.ToList(),
					FromBase = tc
						.Where(c => c.ParentId == p.Id)
						.Cast<CastChildBase>()
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			var childSql = collector.Commands
				.Where(sql => sql.Contains("CastChild", StringComparison.Ordinal))
				.ToList();

			childSql.Count.ShouldBe(3);
			childSql.ShouldAllBe(sql => sql.Contains("IN (", StringComparison.Ordinal) && !sql.Contains("VALUES", StringComparison.Ordinal));
		}

		// A strategy set by a marker on the query reaches the nested collection: it filters by its own parent's keys.
		[Test]
		public void Select_KeyedQuery_MarkerReachesNestedCollection(
			// SQL text is asserted, so the providers are the ones whose text was read.
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlServer2019, TestProvName.AllPostgreSQL)] string context)
		{
			var (companies, departments, employees, _, _) = GenerateHierarchy();

			var collector = new CommandTextCollector();

			using var db = GetDataContext(context);
			db.AddInterceptor(collector);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			collector.Commands.Clear();

			var result = tCo
				.WithKeyedLoadStrategy()
				.Select(c => new
				{
					c.Id,
					Departments = c.Departments
						.Select(d => new { d.Id, Employees = d.Employees.Select(e => e.Id).ToList() })
						.ToList(),
				})
				.ToList();

			var employeeSql = collector.Commands.Single(sql => sql.Contains(nameof(Employee), StringComparison.Ordinal));

			// company c has departments c * 100 + d, department n has employees n * 100 + e
			result
				.Select(r => FormatParent(r.Id, FormatList(r.Departments, d => d.Id + ":" + FormatIds(d.Employees))))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(
				[
					"1=101:10101,102:10201+10202,103:10301+10302+10303",
					"2=201:20101,202:20201+20202,203:20301+20302+20303,204:20401+20402+20403+20404",
					"3=301:30101,302:30201+30202,303:30301+30302+30303,304:30401+30402+30403+30404,305:30501+30502+30503+30504+30505",
				]);

			employeeSql.ShouldContain("IN (");
			employeeSql.ShouldNotContain("JOIN");
		}

		// IgnoreFilters above the key filter covers the table below it.
		[Test]
		public void Select_KeyedQuery_IgnoreFiltersAboveKeyFilter(
			[DataSources(false)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			var ms = new FluentMappingBuilder(new MappingSchema())
				.Entity<PkChild>()
					.HasQueryFilter(c => c.Id % 10 == 0)
				.Build()
				.MappingSchema;

			using var db = GetDataContext(
				context,
				o => o
					.UseMappingSchema(ms)
					.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Where(p => p.Id > 2)
				.Select(p => new
				{
					p.Id,
					Filtered = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => c.Id)
						.ToList(),
					All = tc
						.Where(c => c.ParentId == p.Id)
						.IgnoreFilters()
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Filtered) + "/" + FormatIds(r.All)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["3=30/30+31+32", "4=40/40+41+42+43"]);
		}

		[Table]
		sealed class PaddedKeyParent
		{
			[PrimaryKey]          public int    Id   { get; set; }
			[Column(Length = 10)] public string Code { get; set; } = null!;

			[Association(ThisKey = nameof(Code), OtherKey = nameof(PaddedKeyChild.Code))]
			public List<PaddedKeyChild> Children { get; set; } = null!;
		}

		[Table]
		sealed class PaddedKeyChild
		{
			[PrimaryKey]          public int    Id   { get; set; }
			[Column(Length = 10)] public string Code { get; set; } = null!;
		}

		// SQL Server only: its "=" ignores trailing spaces, so the database matches a child the CLR comparison does not.
		[Test]
		public void LoadWith_KeyedQuery_KeepsChildMatchedByPaddedKey(
			[IncludeDataSources(false, TestProvName.AllSqlServer)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(new[] { new PaddedKeyParent { Id = 1, Code = "ABC" } });
			using var tc = db.CreateLocalTable(new[]
			{
				new PaddedKeyChild { Id = 10, Code = "ABC"  },
				new PaddedKeyChild { Id = 12, Code = "ABC " },
				new PaddedKeyChild { Id = 13, Code = "XYZ"  },
			});

			var result = tp
				.LoadWith(p => p.Children)
				.ToList();

			result[0].Children
				.Select(c => c.Id)
				.OrderBy(i => i)
				.ShouldBe([10, 12]);
		}

		// A CTE below the key filter does not refer to the parent.
		[Test]
		public void Select_AsCteBelowKeyFilter(
			[CteContextSource] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.AsCte()
						.Where(c => c.ParentId == p.Id)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Ids)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// A CTE that is an argument of a join above the key filter does not refer to the parent either.
		[Test]
		public void Select_AsCteJoinedAboveKeyFilter(
			[CteContextSource] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.InnerJoin(tc.AsCte(), (c, g) => c.Id == g.Id, (c, g) => g.Id)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Ids)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// The same with a Select above the join: the key column is carried through it.
		[Test]
		public void Select_AsCteJoinedAboveKeyFilterProjected(
			[CteContextSource] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var result = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.InnerJoin(tc.AsCte(), (c, g) => c.Id == g.Id, (c, g) => new { g.Id })
						.Select(x => x.Id)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Ids)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// A CTE above the key filter has the parent reference in its body, whatever is read from it.
		[Test]
		public void Select_AsCteAboveKeyFilterThrows(
			[CteContextSource] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var member = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.AsCte()
						.Select(c => c.Id)
						.ToList(),
				});

			var constant = tp
				.Select(p => new
				{
					p.Id,
					Ones = tc
						.Where(c => c.ParentId == p.Id)
						.AsCte()
						.Select(c => 1)
						.ToList(),
				});

			var named = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.AsCte("kids")
						.Select(c => c.Id)
						.ToList(),
				});

			var twice = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.AsCte()
						.AsCte()
						.Select(c => c.Id)
						.ToList(),
				});

			var count = tp
				.Select(p => new
				{
					p.Id,
					Count = tc
						.Where(c => c.ParentId == p.Id)
						.AsCte()
						.Count(),
				});

			var any = tp
				.Select(p => new
				{
					p.Id,
					Any = tc
						.Where(c => c.ParentId == p.Id)
						.AsCte()
						.Any(),
				});

			Assert.That(() => member.ToList(),   Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
			Assert.That(() => constant.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
			Assert.That(() => named.ToList(),    Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
			Assert.That(() => twice.ToList(),    Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
			Assert.That(() => count.ToList(),    Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
			Assert.That(() => any.ToList(),      Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));

			// the same collection without AsCte loads
			var result = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Where(c => c.ParentId == p.Id)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => FormatParent(r.Id, FormatIds(r.Ids)))
				.OrderBy(s => s, StringComparer.Ordinal)
				.ShouldBe(["1=10", "2=20+21", "3=30+31+32", "4=40+41+42+43"]);
		}

		// The same for a CTE over an association: its body holds the association's parent predicate.
		[Test]
		public void Select_AsCteAboveAssociationThrows(
			[CteContextSource] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = p.Children
						.AsQueryable()
						.AsCte()
						.Select(c => c.ChildID)
						.ToList(),
				});

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
		}

		// The parent is read only in the projection of the CTE body.
		[Test]
		public void Select_AsCteProjectingParentThrows(
			[CteContextSource] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var tp = db.CreateLocalTable(PkParent.Data);
			using var tc = db.CreateLocalTable(PkChild.Data);

			var query = tp
				.Select(p => new
				{
					p.Id,
					Ids = tc
						.Select(c => new { c.Id, Pid = p.Id })
						.AsCte()
						.Where(x => x.Pid == p.Id)
						.Select(x => x.Id)
						.ToList(),
				});

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_Cte_OuterReference));
		}

		static readonly EagerOrderItem[] ItemData =
		[
			new EagerOrderItem { Id = 1, Value = "one" },
			new EagerOrderItem { Id = 2, Value = "two" },
		];

		// Declared out of Id order on purpose: insertion order must not be able to stand in for the
		// ordering under test, so a run that applies no ordering at all can come back wrong.
		static readonly EagerOrderItemLog[] LogData =
		[
			new EagerOrderItemLog { Id = 3, ItemId = 1, Log = "line3" },
			new EagerOrderItemLog { Id = 1, ItemId = 1, Log = "line1" },
			new EagerOrderItemLog { Id = 2, ItemId = 1, Log = "line2" },
			new EagerOrderItemLog { Id = 6, ItemId = 2, Log = "line6" },
			new EagerOrderItemLog { Id = 4, ItemId = 2, Log = "line4" },
			new EagerOrderItemLog { Id = 5, ItemId = 2, Log = "line5" },
		];

		static readonly EagerOrderItemTag[] TagData =
		[
			new EagerOrderItemTag { Id = 1, LogId = 1, Name = "t1" },
			new EagerOrderItemTag { Id = 2, LogId = 2, Name = "t2" },
			new EagerOrderItemTag { Id = 3, LogId = 3, Name = "t3" },
			new EagerOrderItemTag { Id = 4, LogId = 4, Name = "t4" },
			new EagerOrderItemTag { Id = 5, LogId = 5, Name = "t5" },
			new EagerOrderItemTag { Id = 6, LogId = 6, Name = "t6" },
		];

		// https://github.com/linq2db/linq2db/issues/5935 - an eager-loaded OrderBy whose key is not in the projection must not throw
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void OrderByKeyNotProjected(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderBy(l => l.Id).Select(l => new { l.Log }).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Select(l => l.Log).ShouldBe(["line1", "line2", "line3"]);
			result[1].Logs.Select(l => l.Log).ShouldBe(["line4", "line5", "line6"]);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - descending order survives the same shape
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void OrderByDescendingKeyNotProjected(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderByDescending(l => l.Id).Select(l => new { l.Log }).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Select(l => l.Log).ShouldBe(["line3", "line2", "line1"]);
			result[1].Logs.Select(l => l.Log).ShouldBe(["line6", "line5", "line4"]);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - ThenBy with neither key in the projection
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void ThenByKeyNotProjected(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderBy(l => l.ItemId).ThenByDescending(l => l.Id).Select(l => new { l.Log }).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Select(l => l.Log).ShouldBe(["line3", "line2", "line1"]);
			result[1].Logs.Select(l => l.Log).ShouldBe(["line6", "line5", "line4"]);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - the key-present shape keeps remapping and keeps its order
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void OrderByKeyProjected(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderByDescending(l => l.Id).Select(l => new { l.Id, l.Log }).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Select(l => l.Log).ShouldBe(["line3", "line2", "line1"]);
			result[1].Logs.Select(l => l.Log).ShouldBe(["line6", "line5", "line4"]);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - the key-present ThenBy shape is what still reaches the ThenBy branch after the fix
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void ThenByKeyProjected(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderBy(l => l.ItemId).ThenByDescending(l => l.Id).Select(l => new { l.ItemId, l.Id, l.Log }).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Select(l => l.Log).ShouldBe(["line3", "line2", "line1"]);
			result[1].Logs.Select(l => l.Log).ShouldBe(["line6", "line5", "line4"]);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - SelectMany below an OrderBy changes the element type without a remap
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void OrderByThenSelectMany(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			if (strategy == EagerLoadingStrategy.KeyedQuery && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);
			using var tags  = db.CreateLocalTable(TagData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Tags = i.Logs.OrderByDescending(l => l.Id).SelectMany(l => l.Tags).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Tags.Select(t => t.Name).ShouldBe(["t3", "t2", "t1"]);
			result[1].Tags.Select(t => t.Name).ShouldBe(["t6", "t5", "t4"]);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - Cast below an OrderBy changes the element type without a remap
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		public void OrderByThenCast(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			if (strategy == EagerLoadingStrategy.KeyedQuery && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderByDescending(l => l.Id).Cast<object>().ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Cast<EagerOrderItemLog>().Select(l => l.Id).ShouldBe([3, 2, 1]);
			result[1].Logs.Cast<EagerOrderItemLog>().Select(l => l.Id).ShouldBe([6, 5, 4]);
		}

		// Order is deliberately unasserted - for a limited detail the ORDER BY stays inside the APPLY
		// subquery and never reaches the outer preamble query (#5937).
		// https://github.com/linq2db/linq2db/issues/5935 - a limited detail hits the same defect
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void OrderByTakeKeyNotProjected(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			if (strategy == EagerLoadingStrategy.KeyedQuery && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderBy(l => l.Id).Take(2).Select(l => new { l.Log }).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Length.ShouldBe(2);
			result[1].Logs.Length.ShouldBe(2);
		}

		// https://github.com/linq2db/linq2db/issues/5935 - a wrapper that keeps the element type must not drop the client-side ordering
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5935")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		public void OrderByAsQueryableTake(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			if (strategy == EagerLoadingStrategy.KeyedQuery && context.IsAnyOf(TestProvName.AllNativeAccess))
				Assert.Ignore("KeyedQuery emits its key set as a FROM-less UNION ALL derived table, which Access rejects.");

			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(ItemData);
			using var logs  = db.CreateLocalTable(LogData);

			var result = items
				.OrderBy(i => i.Id)
				.Select(i => new
				{
					i.Value,
					Logs = i.Logs.OrderByDescending(l => l.Id).AsQueryable().Take(2).ToArray(),
				})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Logs.Select(l => l.Id).ShouldBe([3, 2]);
			result[1].Logs.Select(l => l.Id).ShouldBe([6, 5]);
		}

		[Table]
		sealed class LooseKeyParent
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Code { get; set; }
		}

		[Table]
		sealed class LooseKeyChild
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Code { get; set; }
		}

		[ActiveIssue(6635, Configurations = [TestProvName.AllMySql, TestProvName.AllSqlServer2022], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[(1, 10,1{1}but was",
			Details = "The IN path files a child under its own key, so one the database matched loosely is lost; measured on MySqlConnector 5.7 and 8.0 and SqlServer.2022")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6635")]
		// MySQL compares keys case-insensitively and SQL Server ignores trailing spaces; SQLite compares strictly and is the control
		public void KeyedQueryKeepsChildrenMatchedByLooseKeyComparison([IncludeDataSources(true, TestProvName.AllMySql, TestProvName.AllSqlServer2022, TestProvName.AllSQLiteBase)] string context)
		{
			using var db      = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.Default));
			using var parents = db.CreateLocalTable(
			[
				new LooseKeyParent { Id = 1, Code = "ABC" },
				new LooseKeyParent { Id = 2, Code = "XYZ" },
			]);
			using var children = db.CreateLocalTable(
			[
				new LooseKeyChild { Id = 10, Code = "ABC"  },
				new LooseKeyChild { Id = 11, Code = "abc"  },
				new LooseKeyChild { Id = 12, Code = "ABC " },
				new LooseKeyChild { Id = 20, Code = "XYZ"  },
			]);

			var defaultQuery = parents
				.Select(p => new
				{
					p.Id,
					Ids = children
						.Where(c => c.Code == p.Code)
						.Select(c => c.Id)
						.ToList(),
				});

			var keyedQuery = parents
				.Select(p => new
				{
					p.Id,
					Ids = children
						.Where(c => c.Code == p.Code)
						.Select(c => c.Id)
						.ToList(),
				})
				.WithKeyedLoadStrategy();

			var expected = defaultQuery
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, Ids: string.Join(",", r.Ids.OrderBy(i => i))))
				.ToList();

			var actual = keyedQuery
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, Ids: string.Join(",", r.Ids.OrderBy(i => i))))
				.ToList();

			// expected: whatever the database matched for parent 1, 10,11,12, or 10,12 under a case-sensitive collation
			actual.ShouldBe(expected);
		}

		[Table]
		sealed class EagerOrderItem
		{
			[Column, PrimaryKey] public int     Id    { get; set; }
			[Column]             public string? Value { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(EagerOrderItemLog.ItemId))]
			public IEnumerable<EagerOrderItemLog> Logs { get; set; } = null!;
		}

		[Table]
		sealed class EagerOrderItemLog
		{
			[Column, PrimaryKey] public int     Id     { get; set; }
			[Column]             public int     ItemId { get; set; }
			[Column]             public string? Log    { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(EagerOrderItemTag.LogId))]
			public IEnumerable<EagerOrderItemTag> Tags { get; set; } = null!;
		}

		[Table]
		sealed class EagerOrderItemTag
		{
			[Column, PrimaryKey] public int     Id    { get; set; }
			[Column]             public int     LogId { get; set; }
			[Column]             public string? Name  { get; set; }
		}
	}
}
