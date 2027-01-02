using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.SQLite;
using LinqToDB.Mapping;
using LinqToDB.Tools.Comparers;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class EagerLoadingStrategyUnionTests : TestBase
	{
		#region Entities — 4-level hierarchy: Company → Department → Employee → EmployeeTask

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

			[Association(ThisKey = nameof(Id), OtherKey = nameof(EmployeeTask.EmployeeId))]
			public List<EmployeeTask> Tasks { get; set; } = null!;
		}

		[Table]
		sealed class EmployeeTask
		{
			[Column, PrimaryKey] public int     Id         { get; set; }
			[Column]             public int     EmployeeId { get; set; }
			[Column]             public string? Title      { get; set; }
		}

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

		static (Company[], Department[], Employee[], Contractor[], Intern[], EmployeeTask[]) GenerateHierarchy()
		{
			var companies = Enumerable.Range(1, 3)
				.Select(i => new Company { Id = i, Name = "Company" + i })
				.ToArray();

			var departments = companies
				.SelectMany(c => Enumerable.Range(1, 2 + c.Id)
					.Select(j => new Department
					{
						Id        = c.Id * 100 + j,
						CompanyId = c.Id,
						Name      = $"Dept{c.Id}_{j}",
						IsActive  = j % 2 == 1,
					}))
				.ToArray();

			var employees = departments
				.SelectMany(d => Enumerable.Range(1, (d.Id % 10))
					.Select(k => new Employee
					{
						Id           = d.Id * 100 + k,
						DepartmentId = d.Id,
						Name         = $"Emp{d.Id}_{k}",
						Salary       = 40000 + k * 5000,
					}))
				.ToArray();

			var contractors = departments
				.Where(d => d.IsActive)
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
				.Where(d => d.Id % 2 == 0)
				.SelectMany(d => Enumerable.Range(1, 1)
					.Select(k => new Intern
					{
						Id           = d.Id * 100 + k + 80,
						DepartmentId = d.Id,
						Name         = $"Int{d.Id}_{k}",
						School       = $"School{k}",
					}))
				.ToArray();

			var tasks = employees
				.SelectMany(e => Enumerable.Range(1, 1 + (e.Id % 3))
					.Select(t => new EmployeeTask
					{
						Id         = e.Id * 100 + t,
						EmployeeId = e.Id,
						Title      = $"Task{e.Id}_{t}",
					}))
				.ToArray();

			return (companies, departments, employees, contractors, interns, tasks);
		}

		#endregion

		/// <summary>
		/// Returns <see langword="true"/> when the provider supports Common Table Expressions.
		/// Non-CTE providers (SqlCe, MySQL 5.7) fall back from CteUnion to KeyedQuery.
		/// </summary>
		static bool IsCteSupported(string context)
			=> !context.IsAnyOf(TestProvName.AllAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllMySql57);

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

		#region Basic Union — single level (LoadWith)

		[Test]
		public void LoadWith_Union_SingleLevel(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = tCo
				.LoadWith(c => c.Departments)
				.OrderBy(c => c.Id)
				.WithUnionLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var c in result)
			{
				var expected = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList();
				c.Departments.OrderBy(d => d.Id).ToList()
					.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		#endregion

		#region Select with inline eager loading — single level

		[Test]
		public void Select_Union_InlineCollection(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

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

			var result = query
				.WithUnionLoadStrategy()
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

		#endregion

		#region Select with filter on children

		[Test]
		public void Select_Union_FilteredChildren(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Only load active departments
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					ActiveDepts = tDep
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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

		#endregion

		#region Multiple associations in same Select

		[Test]
		public void Select_Union_MultipleAssociations(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, contractors, _, _) = GenerateHierarchy();

			// Use only a subset of departments as the root
			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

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
		}

		#endregion

		#region 3-level flat: root loads 2 levels of children independently

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void Select_Union_ThreeLevelFlat(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Root query loads departments AND employees independently (3 entity types, CteUnion)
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
					AllEmployees = tEmp
						.Where(e => tDep.Any(d => d.CompanyId == c.Id && d.Id == e.DepartmentId))
						.OrderBy(e => e.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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
					AllEmployees = employees
						.Where(e => departments.Any(d => d.CompanyId == c.Id && d.Id == e.DepartmentId))
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Filtered parent + multiple Union collections

		[Test]
		public void Select_Union_FilteredParentMultipleCollections(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, contractors, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			// Filter companies, load departments + contractors at same level
			var query = (
				from c in tCo
				where c.Id >= 2
				orderby c.Id
				select new
				{
					c.Id,
					ActiveDepts = tDep
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
					InactiveDepts = tDep
						.Where(d => d.CompanyId == c.Id && !d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.Where(c => c.Id >= 2)
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					ActiveDepts = departments
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
					InactiveDepts = departments
						.Where(d => d.CompanyId == c.Id && !d.IsActive)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Scalar aggregates alongside Union collections

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void Select_Union_ScalarAndCollection(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Mix scalar projections with Union collection
			var query = (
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
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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

		#region Union with Take/Skip on parent

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[ActiveIssue(6523, Configuration = TestProvName.AllInformix, ErrorMessage = "07001")]
		public void Select_Union_ParentWithTake(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Take first 2 companies, load departments via Union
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
			).Take(2);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Take(2)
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

		#endregion

		#region Nested: 2-level Company → Departments(with Employees)

		[Test]
		public void Select_Union_NestedTwoLevel(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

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

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			// CteUnion: single UNION ALL query; non-CTE providers fall back to KeyedQuery (buffer + 2 child queries)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 3 : 1);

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

		#endregion

		#region Nested: 3-level Company → Departments → Employees + Contractors

		[Test]
		public void Select_Union_NestedThreeLevel(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, contractors, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					CompanyName = c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							DeptName = d.Name,
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
							Contractors = tCtr
								.Where(ct => ct.DepartmentId == d.Id)
								.OrderBy(ct => ct.Id)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					CompanyName = c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							DeptName = d.Name,
							Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
							Contractors = contractors.Where(ct => ct.DepartmentId == d.Id).OrderBy(ct => ct.Id).ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_NestedThreeCollectionsAtThirdLevel(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, contractors, interns, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);
			using var tInt = db.CreateLocalTable(interns);

			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					CompanyName = c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							DeptName = d.Name,
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
							Contractors = tCtr
								.Where(ct => ct.DepartmentId == d.Id)
								.OrderBy(ct => ct.Id)
								.ToList(),
							Interns = tInt
								.Where(i => i.DepartmentId == d.Id)
								.OrderBy(i => i.Id)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					CompanyName = c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							DeptName = d.Name,
							Employees   = employees.Where(e => e.DepartmentId == d.Id).OrderBy(e => e.Id).ToList(),
							Contractors = contractors.Where(ct => ct.DepartmentId == d.Id).OrderBy(ct => ct.Id).ToList(),
							Interns     = interns.Where(i => i.DepartmentId == d.Id).OrderBy(i => i.Id).ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Nested with filters at each level

		[Test]
		public void Select_Union_NestedWithFilters(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Filter at each level: companies >= 2, active departments only, high-salary employees
			var query = (
				from c in tCo
				where c.Id >= 2
				orderby c.Id
				select new
				{
					c.Id,
					ActiveDepartments = tDep
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							HighPaidEmployees = tEmp
								.Where(e => e.DepartmentId == d.Id && e.Salary > 45000)
								.OrderByDescending(e => e.Salary)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.Where(c => c.Id >= 2)
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					ActiveDepartments = departments
						.Where(d => d.CompanyId == c.Id && d.IsActive)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							HighPaidEmployees = employees
								.Where(e => e.DepartmentId == d.Id && e.Salary > 45000)
								.OrderByDescending(e => e.Salary)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Nested: scalar + collection mix at each level

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void Select_Union_NestedScalarAndCollection(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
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
					DeptCount = tDep.Count(d => d.CompanyId == c.Id),
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							EmpCount  = tEmp.Count(e => e.DepartmentId == d.Id),
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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
						.Select(d => new
						{
							d.Id,
							d.Name,
							EmpCount  = employees.Count(e => e.DepartmentId == d.Id),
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

		#endregion

		#region FirstOrDefault — single association, verify query count

		[Test]
		public void Select_Union_FirstOrDefault_SingleAssociation(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context);

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			if (!context.IsRemote()) counter.Count = 0; // reset after DDL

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
				)
				.WithUnionLoadStrategy()
				.FirstOrDefault();

			result.ShouldNotBeNull();

			var firstCompany = companies.OrderBy(c => c.Id).First();
			result.Id.ShouldBe(firstCompany.Id);
			result.Name.ShouldBe(firstCompany.Name);

			var expectedDepts = departments
				.Where(d => d.CompanyId == firstCompany.Id)
				.OrderBy(d => d.Id)
				.ToList();

			AreEqual(expectedDepts, result.Departments, ComparerBuilder.GetEqualityComparer(expectedDepts));

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 1 child query)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 2 : 1);
		}

		#endregion

		#region FirstOrDefault — no matching children, verify empty list

		[Test]
		public void Select_Union_FirstOrDefault_NoChildren(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Only one company, no departments match
			var companies   = new[] { new Company { Id = 999, Name = "Lonely" } };
			var departments = Array.Empty<Department>();

			using var db = GetDataContext(context);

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
						Departments = tDep
							.Where(d => d.CompanyId == c.Id)
							.OrderBy(d => d.Id)
							.ToList(),
					}
				)
				.WithUnionLoadStrategy()
				.FirstOrDefault();

			result.ShouldNotBeNull();
			result.Id.ShouldBe(999);
			result.Departments.ShouldNotBeNull();
			result.Departments.Count.ShouldBe(0);

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 1 child query)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 2 : 1);
		}

		#endregion

		#region FirstOrDefault — multiple associations, verify query count

		[Test]
		public void Select_Union_FirstOrDefault_MultipleAssociations(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, contractors, _, _) = GenerateHierarchy();
			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db = GetDataContext(context);

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tDep = db.CreateLocalTable(rootDepts);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			if (!context.IsRemote()) counter.Count = 0;

			var result = (
					from d in tDep
					orderby d.Id
					select new
					{
						d.Id,
						d.Name,
						Employees = tEmp.Where(e => e.DepartmentId == d.Id)
							.OrderBy(e => e.Id).ToList(),
						Contractors = tCtr.Where(c => c.DepartmentId == d.Id)
							.OrderBy(c => c.Id).ToList(),
					}
				)
				.WithUnionLoadStrategy()
				.FirstOrDefault();

			result.ShouldNotBeNull();

			var firstDept = rootDepts.OrderBy(d => d.Id).First();
			result.Id.ShouldBe(firstDept.Id);

			var expectedEmps = employees.Where(e => e.DepartmentId == firstDept.Id).OrderBy(e => e.Id).ToList();
			var expectedCtrs = contractors.Where(c => c.DepartmentId == firstDept.Id).OrderBy(c => c.Id).ToList();

			AreEqual(expectedEmps, result.Employees, ComparerBuilder.GetEqualityComparer(expectedEmps));
			AreEqual(expectedCtrs, result.Contractors, ComparerBuilder.GetEqualityComparer(expectedCtrs));

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 2 child queries)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 3 : 1);
		}

		#endregion

		#region Empty master — no rows returned, only 1 query executed

		[Test]
		public void Select_Union_EmptyMaster_OnlyOneQuery(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			// Empty companies table — master returns nothing
			var companies   = Array.Empty<Company>();
			var departments = GenerateHierarchy().Item2;

			using var db = GetDataContext(context);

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

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(0);

			// TODO: When full UNION ALL optimization is implemented, assert counter.Count == 1
		}

		[Test]
		public void Select_Union_EmptyMaster_MultipleAssociations_OnlyOneQuery(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, _, employees, contractors, _, _) = GenerateHierarchy();

			// Empty departments — master returns nothing
			var rootDepts = Array.Empty<Department>();

			using var db = GetDataContext(context);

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

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(0);

			// TODO: When full UNION ALL optimization is implemented, assert counter.Count == 1
		}

		[Test]
		public void Select_Union_EmptyMaster_FirstOrDefault_OnlyOneQuery(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var companies   = Array.Empty<Company>();
			var departments = Array.Empty<Department>();

			using var db = GetDataContext(context);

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
						Departments = tDep
							.Where(d => d.CompanyId == c.Id)
							.OrderBy(d => d.Id)
							.ToList(),
					}
				)
				.WithUnionLoadStrategy()
				.FirstOrDefault();

			result.ShouldBeNull();

			// TODO: When full UNION ALL optimization is implemented, assert counter.Count == 1
		}

		#endregion

		#region Global DefaultEagerLoadingStrategy — no WithUnionLoadStrategy() needed

		[Test]
		public void Select_GlobalUnion_InlineCollection(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			// Enable CteUnion globally — no WithUnionLoadStrategy() calls needed
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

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

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 1 child query)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 2 : 1);
		}

		[Test]
		public void Select_GlobalUnion_MultipleAssociations(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, contractors, _, _) = GenerateHierarchy();
			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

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

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 2 child queries)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 3 : 1);
		}

		[Test]
		public void Select_GlobalUnion_NestedTwoLevel(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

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

		[Test]
		public void LoadWith_GlobalUnion_SingleLevel(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			if (!context.IsRemote()) counter.Count = 0;

			// No WithUnionLoadStrategy() — global strategy applies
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

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 1 child query)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 2 : 1);
		}

		[Test]
		public void Select_GlobalUnion_FirstOrDefault(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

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

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 1 child query)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 2 : 1);
		}

		#endregion

		#region Non-equality operators and OR predicates

		[Test]
		public void Select_Union_GreaterThanOperator(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					HigherIdEmployees = tEmp
						.Where(e => e.DepartmentId > d.Id)
						.OrderBy(e => e.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = departments
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					HigherIdEmployees = employees
						.Where(e => e.DepartmentId > d.Id)
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_LessThanOrEqualOperator(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, _, contractors, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);
			using var tCtr = db.CreateLocalTable(contractors);

			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					LowerOrEqualContractors = tCtr
						.Where(c => c.DepartmentId <= d.Id)
						.OrderBy(c => c.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = departments
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					LowerOrEqualContractors = contractors
						.Where(c => c.DepartmentId <= d.Id)
						.OrderBy(c => c.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_MixedOperators(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, contractors, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			// One collection uses >, another uses <=
			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					Employees   = tEmp.Where(e => e.DepartmentId > d.Id)
						.OrderBy(e => e.Id).ToList(),
					Contractors = tCtr.Where(c => c.DepartmentId <= d.Id)
						.OrderBy(c => c.Id).ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = departments
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					Employees   = employees
						.Where(e => e.DepartmentId > d.Id)
						.OrderBy(e => e.Id).ToList(),
					Contractors = contractors
						.Where(c => c.DepartmentId <= d.Id)
						.OrderBy(c => c.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_OrPredicate(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// OR predicate: employees from this department OR with salary above threshold
			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					MatchingEmployees = tEmp
						.Where(e => e.DepartmentId == d.Id || e.Salary > 60000)
						.OrderBy(e => e.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = departments
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					MatchingEmployees = employees
						.Where(e => e.DepartmentId == d.Id || e.Salary > 60000)
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_NotEqualOperator(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// != operator: employees NOT from this department
			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.Name,
					OtherEmployees = tEmp
						.Where(e => e.DepartmentId != d.Id)
						.OrderBy(e => e.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = departments
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.Name,
					OtherEmployees = employees
						.Where(e => e.DepartmentId != d.Id)
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_OrWithMultipleParentKeys(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// OR using two parent columns: match by Id OR by CompanyId
			var query = (
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					d.CompanyId,
					d.Name,
					MatchingEmployees = tEmp
						.Where(e => e.DepartmentId == d.Id || e.DepartmentId == d.CompanyId)
						.OrderBy(e => e.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = departments
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					d.CompanyId,
					d.Name,
					MatchingEmployees = employees
						.Where(e => e.DepartmentId == d.Id || e.DepartmentId == d.CompanyId)
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Query cache validation — iteration 2 must hit cache with correct values

		[Test, QueryCacheTest]
		public void Cache_Union_ParentFilterChanged(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context,
			[Values(1, 2)] int iteration)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Filter on parent: iteration 1 → CompanyId <= 1, iteration 2 → CompanyId <= 2
			var maxCompanyId = iteration;

			var query =
				from c in tCo
				where c.Id <= maxCompanyId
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

			var cacheMiss = query.GetCacheMissCount();

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.Where(c => c.Id <= maxCompanyId)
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

			if (iteration == 2)
			{
				// Second iteration must hit cache — no new cache miss
				query.GetCacheMissCount().ShouldBe(cacheMiss);
			}
		}

		[Test, QueryCacheTest]
		public void Cache_Union_ChildFilterChanged(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context,
			[Values(1, 2)] int iteration)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Filter on children: iteration 1 → Salary > 50000, iteration 2 → Salary > 45000
			var minSalary = iteration == 1 ? 50000 : 45000;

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
							HighPaidEmployees = tEmp
								.Where(e => e.DepartmentId == d.Id && e.Salary > minSalary)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				};

			var cacheMiss = query.GetCacheMissCount();

			var result = query
				.WithUnionLoadStrategy()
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
							HighPaidEmployees = employees
								.Where(e => e.DepartmentId == d.Id && e.Salary > minSalary)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			if (iteration == 2)
			{
				query.GetCacheMissCount().ShouldBe(cacheMiss);
			}
		}

		// TODO: Handle Clickhouse correlated subquery in join expression
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test, QueryCacheTest]
		public void Cache_Union_MultipleAssociationsFilterChanged(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllFirebirdLess3)] string context,
			[Values(1, 2)] int iteration)
		{
			var (companies, departments, employees, contractors, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);
			using var tCtr = db.CreateLocalTable(contractors);

			// Filter on parent: iteration 1 → Id <= 2, iteration 2 → Id <= 3
			var maxId = iteration + 1;

			var query =
				from c in tCo
				where c.Id <= maxId
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
					Contractors = tCtr
						.Where(ct => tDep.Any(d => d.CompanyId == c.Id && d.Id == ct.DepartmentId))
						.OrderBy(ct => ct.Id)
						.ToList(),
				};

			var cacheMiss = query.GetCacheMissCount();

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.Where(c => c.Id <= maxId)
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					Departments = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
					Contractors = contractors
						.Where(ct => departments.Any(d => d.CompanyId == c.Id && d.Id == ct.DepartmentId))
						.OrderBy(ct => ct.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));

			if (iteration == 2)
			{
				query.GetCacheMissCount().ShouldBe(cacheMiss);
			}
		}

		#endregion

		#region Root-level WithUnionLoadStrategy applies to all child collections

		[Test]
		public void RootWithUnionLoadStrategy_SingleChild(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// WithUnionLoadStrategy on root — no WithUnionLoadStrategy on child collection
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
				.WithUnionLoadStrategy()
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

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void RootWithUnionLoadStrategy_MultipleChildren(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// WithUnionLoadStrategy on root — strategy propagates to both child collections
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
					Employees = tEmp
						.Where(e => tDep.Any(d => d.CompanyId == c.Id && d.Id == e.DepartmentId))
						.OrderBy(e => e.Id)
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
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
					Employees = employees
						.Where(e => departments.Any(d => d.CompanyId == c.Id && d.Id == e.DepartmentId))
						.OrderBy(e => e.Id)
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void RootWithUnionLoadStrategy_NestedTwoLevel(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// WithUnionLoadStrategy on root — propagates through nested levels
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
				.WithUnionLoadStrategy()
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

		#endregion

		#region Association navigation properties with Union

		[Test]
		public void Association_Union_LoadWithSingleLevel(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// LoadWith using association navigation property
			var query = tCo
				.LoadWith(c => c.Departments)
				.OrderBy(c => c.Id);

			var result = query
				.WithUnionLoadStrategy()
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

		[Test]
		public void Association_Union_LoadWithThenLoad(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// LoadWith + ThenLoad using association navigation properties
			var query = tCo
				.LoadWith(c => c.Departments)
				.ThenLoad(d => d.Employees)
				.OrderBy(c => c.Id);

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var c in result)
			{
				var expectedDepts = departments
					.Where(d => d.CompanyId == c.Id)
					.OrderBy(d => d.Id)
					.ToList();

				c.Departments.Count.ShouldBe(expectedDepts.Count);

				foreach (var d in c.Departments)
				{
					var expectedEmps = employees
						.Where(e => e.DepartmentId == d.Id)
						.OrderBy(e => e.Id)
						.ToList();

					d.Employees.OrderBy(e => e.Id).ToList()
						.ShouldBe(expectedEmps, ComparerBuilder.GetEqualityComparer(expectedEmps));
				}
			}
		}

		[Test]
		public void Association_Union_SelectNavigation([DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Select projection using association navigation property
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = c.Departments
						.OrderBy(d => d.Id)
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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

		[Test]
		public void Association_Union_SelectNestedNavigation(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Nested associations in Select projection: c.Departments → d.Employees
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = c.Departments
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = d.Employees
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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

		[Test]
		public void Association_Union_RootWithUnionLoadStrategyWithNavigation([DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Root-level WithUnionLoadStrategy with association navigation properties (no per-child WithUnionLoadStrategy)
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = c.Departments
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = d.Employees
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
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

		#endregion

		#region Concat/Union with Predicate (eagerLoad.Predicate)

		[Test]
		public void Concat_Union_DifferentConstants(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllDB2, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db      = GetDataContext(context);
			using var tCo     = db.CreateLocalTable(companies);
			using var tDep    = db.CreateLocalTable(departments);
			var       counter = new SelectQueryCounter();

			if (!context.IsRemote()) db.AddInterceptor(counter);

			// Two Concat branches with same companies but different constants.
			// Both branches select all companies — if child results are grouped
			// incorrectly, duplicate departments would appear.
			var query1 =
				from c in tCo
				select new
				{
					Label       = "Small",
					c.Id,
					c.Name,
					Departments = c.Departments.OrderBy(d => d.Id).ToList(),
				};

			var query2 =
				from c in tCo
				select new
				{
					Label       = "Large",
					c.Id,
					c.Name,
					Departments = c.Departments.OrderBy(d => d.Id).ToList(),
				};

			var query  = query1
				.Concat(query2)
				.WithUnionLoadStrategy();

			var result = query.ToList();

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 1 child query)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 2 : 1);

			var expected = companies
				.Select(c => new
				{
					Label       = "Small",
					c.Id,
					c.Name,
					Departments = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
				})
				.Concat(companies
					.Select(c => new
					{
						Label       = "Large",
						c.Id,
						c.Name,
						Departments = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
					}))
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Concat_Union_DifferentChildFilters(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllDB2, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db      = GetDataContext(context);
			using var tCo     = db.CreateLocalTable(companies);
			using var tDep    = db.CreateLocalTable(departments);
			var       counter = new SelectQueryCounter();

			if (!context.IsRemote()) db.AddInterceptor(counter);

			// Two Concat branches with SAME companies but different child filters.
			// Both branches select all companies — if the predicate is not applied to
			// child queries, active-only and all departments would be mixed/duplicated.
			var query1 =
				from c in tCo
				select new
				{
					Label       = "ActiveOnly",
					c.Id,
					Departments = c.Departments.Where(d => d.IsActive).OrderBy(d => d.Id).ToList(),
				};

			var query2 =
				from c in tCo
				select new
				{
					Label       = "All",
					c.Id,
					Departments = c.Departments.OrderBy(d => d.Id).ToList(),
				};

			var query  = query1
				.Concat(query2)
				.WithUnionLoadStrategy();

			var result = query.ToList();

			// CteUnion: single query; non-CTE providers fall back to KeyedQuery (buffer + 2 child queries — one per Concat branch)
			if (!context.IsRemote()) counter.Count.ShouldBe(!IsCteSupported(context) ? 3 : 1);

			var expected = companies
				.Select(c => new
				{
					Label       = "ActiveOnly",
					c.Id,
					Departments = departments.Where(d => d.CompanyId == c.Id && d.IsActive).OrderBy(d => d.Id).ToList(),
				})
				.Concat(companies
					.Select(c => new
					{
						Label       = "All",
						c.Id,
						Departments = departments.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
					}))
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Union_Union_NestedEagerLoading(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllDB2, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// Two UnionAll branches with same companies but different labels.
			// Both select all companies — overlapping IDs test that predicate is applied correctly.
			var query1 =
				from c in tCo
				select new
				{
					Label       = "First",
					c.Id,
					Departments = c.Departments
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = d.Employees.OrderBy(e => e.Id).ToList(),
						})
						.ToList(),
				};

			var query2 =
				from c in tCo
				select new
				{
					Label       = "Second",
					c.Id,
					Departments = c.Departments
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = d.Employees.OrderBy(e => e.Id).ToList(),
						})
						.ToList(),
				};

			var query  = query1.UnionAll(query2);
			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.Select(c => new
				{
					Label       = "First",
					c.Id,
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
				.Concat(companies
					.Select(c => new
					{
						Label       = "Second",
						c.Id,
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
					}))
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region Nested: 4-level Company → Departments → Employees → Tasks (via navigation)

		[Test]
		public void Select_Union_NestedFourLevel(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, tasks) = GenerateHierarchy();

			using var db    = GetDataContext(context);
			using var tCo   = db.CreateLocalTable(companies);
			using var tDep  = db.CreateLocalTable(departments);
			using var tEmp  = db.CreateLocalTable(employees);
			using var tTask = db.CreateLocalTable(tasks);

			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = c.Departments
						.OrderBy(d => d.Id)
						.Select(d => new
						{
							d.Id,
							d.Name,
							Employees = d.Employees
								.OrderBy(e => e.Id)
								.Select(e => new
								{
									e.Id,
									e.Name,
									e.Salary,
									Tasks = e.Tasks
										.OrderBy(t => t.Id)
										.ToList(),
								})
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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
								.Select(e => new
								{
									e.Id,
									e.Name,
									e.Salary,
									Tasks = tasks
										.Where(t => t.EmployeeId == e.Id)
										.OrderBy(t => t.Id)
										.ToList(),
								})
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region CollectOrderBy traverses Select projection

		[Test]
		public void Select_Union_OrderByBeforeSelect(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// OrderBy sits BELOW Select — CollectOrderBy must walk through the Select
			// and remap (Department d => d.Id) → (projected p => p.DeptId)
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
						.Select(d => new { DeptId = d.Id, DeptName = d.Name })
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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
						.Select(d => new { DeptId = d.Id, DeptName = d.Name })
						.ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void Select_Union_OrderByBeforeSelectWrapped(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			// OrderBy below Select that wraps entity — tests nested member remapping
			// CollectOrderBy must remap (Department d => d.Id) → (projected p => p.Dept.Id)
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
							Dept      = d,
							Employees = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.OrderBy(e => e.Id)
								.ToList(),
						})
						.ToList(),
				}
			);

			var result = query
				.WithUnionLoadStrategy()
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
							Dept      = d,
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

		#endregion

		#region ToDictionary inside Select

		[Test]
		public void Select_Union_ToDictionaryInSelect(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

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
					DepartmentEmployees = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(
							d => d.Id),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DepartmentEmployees = departments
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(d => d.Id),
				})
				.ToList();

			result.Count.ShouldBe(expected.Count);
			for (int i = 0; i < expected.Count; i++)
			{
				result[i].Id.ShouldBe(expected[i].Id);
				result[i].Name.ShouldBe(expected[i].Name);
				result[i].DepartmentEmployees.Count.ShouldBe(expected[i].DepartmentEmployees.Count);
				foreach (var kvp in expected[i].DepartmentEmployees)
				{
					result[i].DepartmentEmployees.ShouldContainKey(kvp.Key);
					var actual = result[i].DepartmentEmployees[kvp.Key];
					actual.Id.ShouldBe(kvp.Value.Id);
					actual.Name.ShouldBe(kvp.Value.Name);
					actual.CompanyId.ShouldBe(kvp.Value.CompanyId);
				}
			}
		}

		[Test]
		public void Select_Union_ToDictionaryInSelectNested(
			[DataSources(true, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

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
							EmployeesByKey = tEmp
								.Where(e => e.DepartmentId == d.Id)
								.ToDictionary(e => e.Id),
						})
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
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
							EmployeesByKey = employees
								.Where(e => e.DepartmentId == d.Id)
								.ToDictionary(e => e.Id),
						})
						.ToList(),
				})
				.ToList();

			result.Count.ShouldBe(expected.Count);
			for (int i = 0; i < expected.Count; i++)
			{
				result[i].Id.ShouldBe(expected[i].Id);
				result[i].Name.ShouldBe(expected[i].Name);
				result[i].Departments.Count.ShouldBe(expected[i].Departments.Count);
				for (int j = 0; j < expected[i].Departments.Count; j++)
				{
					var expDept = expected[i].Departments[j];
					var actDept = result[i].Departments[j];
					actDept.Id.ShouldBe(expDept.Id);
					actDept.Name.ShouldBe(expDept.Name);
					actDept.EmployeesByKey.Count.ShouldBe(expDept.EmployeesByKey.Count);
					foreach (var kvp in expDept.EmployeesByKey)
					{
						actDept.EmployeesByKey.ShouldContainKey(kvp.Key);
						var actual = actDept.EmployeesByKey[kvp.Key];
						actual.Id.ShouldBe(kvp.Value.Id);
						actual.Name.ShouldBe(kvp.Value.Name);
						actual.DepartmentId.ShouldBe(kvp.Value.DepartmentId);
					}
				}
			}
		}

		[Test]
		public void Select_Union_ToDictionaryInSelect_OuterReferenceInValue(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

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
						.ToDictionary(
							d => d.Id,
							d => new { d.Name, OuterCompanyName = c.Name }),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DepartmentsByKey = departments
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(
							d => d.Id,
							d => new { d.Name, OuterCompanyName = c.Name }),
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
					actual.Name.ShouldBe(kvp.Value.Name);
					actual.OuterCompanyName.ShouldBe(kvp.Value.OuterCompanyName);
				}
			}
		}

		[Test]
		public void Select_Union_ToDictionaryInSelect_OuterTableQueryInValue(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Embedding a query over an outer table (tCo) inside the ToDictionary value selector
			// is not supported under the UNION-batched strategy. The translator must surface a
			// LinqToDBException — not an internal ArgumentException / ArgumentNullException.
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					DepartmentsByKey = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(
							d => d.Id,
							d => new
							{
								d.Name,
								SiblingCompanyName = tCo
									.Where(x => x.Id == d.CompanyId)
									.Select(x => x.Name)
									.FirstOrDefault(),
							}),
				};

			var act = () => query.WithUnionLoadStrategy().ToList();
			act.ShouldThrow<LinqToDBException>();
		}

		[ThrowsCannotBeConverted]
		[Test]
		public void Select_Union_ToDictionaryInSelect_CollectionAssociationInValue(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Referencing a collection association (d.Employees) inside the ToDictionary value
			// selector is likewise unsupported under UNION batching — the per-row association
			// cannot be materialized from inside a client-side materialization lambda.
			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					c.Name,
					DepartmentsByKey = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(
							d => d.Id,
							d => new
							{
								d.Name,
								DepartmentNames = c.Departments.Select(e => e.Name).ToList(),
							}),
				};

			_ = query.WithUnionLoadStrategy().ToList();
		}

		[Test]
		public void Select_Union_ToDictionaryInSelect_OuterReferenceInKey(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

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
						.ToDictionary(d => d.Id + c.Id),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					c.Name,
					DepartmentsByKey = departments
						.Where(d => d.CompanyId == c.Id)
						.ToDictionary(d => d.Id + c.Id),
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

		#region MaxColumnCount fallback — CteUnion → KeyedQuery when carrier exceeds the provider limit

		// Dedicated entity types (not shared with other tests) so the linq2db query cache can't
		// serve a previously-compiled plan that was built under the provider's real MaxColumnCount.
		[Table]
		sealed class MaxColParent
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }
		}

		[Table]
		sealed class MaxColChildA
		{
			[Column, PrimaryKey] public int     Id       { get; set; }
			[Column]             public int     ParentId { get; set; }
			[Column]             public string? Name     { get; set; }
			[Column]             public int     Value    { get; set; }
		}

		[Table]
		sealed class MaxColChildB
		{
			[Column, PrimaryKey] public int     Id       { get; set; }
			[Column]             public int     ParentId { get; set; }
			[Column]             public string? Name     { get; set; }
			[Column]             public int     Rate     { get; set; }
		}

		// A dedicated SQLite provider whose MaxColumnCount is preset low. Using a separate provider instance
		// keeps the limit off the shared per-provider SqlProviderFlags singleton, which a parallel test run
		// would otherwise observe (each provider instance owns its own SqlProviderFlags).
		sealed class LimitedColumnsSQLiteProvider : SQLiteDataProvider
		{
			public LimitedColumnsSQLiteProvider(string name, SQLiteProvider provider, int maxColumnCount)
				: base(name, provider)
			{
				SqlProviderFlags.MaxColumnCount = maxColumnCount;
			}
		}

		[Test]
		public void Select_Union_FallsBackToKeyedQuery_WhenExceedsMaxColumnCount(
			[IncludeDataSources(false, TestProvName.AllSQLiteBase)] string context)
		{
			var parents = Enumerable.Range(1, 3).Select(i => new MaxColParent { Id = i, Name = "P" + i }).ToArray();
			var childA  = parents.SelectMany(p => Enumerable.Range(1, 2)
				.Select(k => new MaxColChildA { Id = p.Id * 100 + k, ParentId = p.Id, Name = $"A{p.Id}_{k}", Value = 10 + k })).ToArray();
			var childB  = parents.SelectMany(p => Enumerable.Range(1, 2)
				.Select(k => new MaxColChildB { Id = p.Id * 100 + k + 40, ParentId = p.Id, Name = $"B{p.Id}_{k}", Rate = 100 + k })).ToArray();

			// Drive the fallback through a provider with MaxColumnCount = 5 instead of mutating the shared
			// provider singleton, so concurrent SQLite tests never observe the temporary limit.
			var sqliteProvider = context == ProviderName.SQLiteClassic ? SQLiteProvider.System : SQLiteProvider.Microsoft;
			var dataProvider   = new LimitedColumnsSQLiteProvider(context + ".MaxCol5", sqliteProvider, maxColumnCount: 5);
			var options        = new DataOptions().UseConnectionString(dataProvider, GetConnectionString(context));

			using var db  = GetDataConnection(options);
			using var tP  = db.CreateLocalTable(parents);
			using var tA  = db.CreateLocalTable(childA);
			using var tB  = db.CreateLocalTable(childB);

			var counter = new SelectQueryCounter();
			db.AddInterceptor(counter);

			var query =
				from p in tP
				orderby p.Id
				select new
				{
					p.Id,
					p.Name,
					A = tA.Where(a => a.ParentId == p.Id).OrderBy(a => a.Id).ToList(),
					B = tB.Where(b => b.ParentId == p.Id).OrderBy(b => b.Id).ToList(),
				};

			var result = query.WithUnionLoadStrategy().ToList();

			// CteUnion carrier exceeds MaxColumnCount → whole-strategy fallback to KeyedQuery:
			// 1 main buffer query + 2 child preambles = 3 queries (vs. 1 for native CteUnion).
			counter.Count.ShouldBe(3);

			var expected = parents
				.OrderBy(p => p.Id)
				.Select(p => new
				{
					p.Id,
					p.Name,
					A = childA.Where(a => a.ParentId == p.Id).OrderBy(a => a.Id).ToList(),
					B = childB.Where(b => b.ParentId == p.Id).OrderBy(b => b.Id).ToList(),
				})
				.ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		#endregion

		#region HasConversion mismatch — same CLR type but different value converters must not share a carrier slot

		[Table]
		sealed class ConvA
		{
			[Column, PrimaryKey] public int Id           { get; set; }
			[Column]             public int DepartmentId { get; set; }
			[Column]             public int Value        { get; set; }
		}

		[Table]
		sealed class ConvB
		{
			[Column, PrimaryKey] public int Id           { get; set; }
			[Column]             public int DepartmentId { get; set; }
			[Column]             public int Value        { get; set; }
		}

		[Test]
		public void Select_Union_SameClrType_DifferentHasConversion(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (_, departments, _, _, _, _) = GenerateHierarchy();
			var rootDepts = departments.Where(d => d.CompanyId == 1).ToArray();

			var aItems = rootDepts.SelectMany(d => Enumerable.Range(1, 2)
				.Select(k => new ConvA { Id = d.Id * 100 + k, DepartmentId = d.Id, Value = 10 + k })).ToArray();
			var bItems = rootDepts.SelectMany(d => Enumerable.Range(1, 2)
				.Select(k => new ConvB { Id = d.Id * 100 + k + 40, DepartmentId = d.Id, Value = 50 + k })).ToArray();

			// ConvB.Value uses a string-encoded HasConversion — same CLR int, but stored as varchar.
			// ConvA.Value stays a plain int. A naive slot-reuse based on CLR type only would attempt
			// to union an int column with a varchar column and either fail at the provider or corrupt
			// values when read back.
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<ConvB>()
					.Property(e => e.Value)
						.HasDataType(DataType.VarChar)
						.HasLength(20)
						.HasConversion(v => "V-" + v, s => int.Parse(s.Substring(2)))
				.Build();

			using var db   = GetDataContext(context, ms);
			using var tDep = db.CreateLocalTable(rootDepts);
			using var tA   = db.CreateLocalTable(aItems);
			using var tB   = db.CreateLocalTable(bItems);

			var query =
				from d in tDep
				orderby d.Id
				select new
				{
					d.Id,
					A = tA.Where(a => a.DepartmentId == d.Id).OrderBy(a => a.Id).ToList(),
					B = tB.Where(b => b.DepartmentId == d.Id).OrderBy(b => b.Id).ToList(),
				};

			var result = query.WithUnionLoadStrategy().ToList();

			var expected = rootDepts
				.OrderBy(d => d.Id)
				.Select(d => new
				{
					d.Id,
					A = aItems.Where(a => a.DepartmentId == d.Id).OrderBy(a => a.Id).ToList(),
					B = bItems.Where(b => b.DepartmentId == d.Id).OrderBy(b => b.Id).ToList(),
				})
				.ToList();

			result.Count.ShouldBe(expected.Count);
			for (int i = 0; i < expected.Count; i++)
			{
				result[i].Id.ShouldBe(expected[i].Id);
				result[i].A.ShouldBe(expected[i].A, ComparerBuilder.GetEqualityComparer(expected[i].A));
				result[i].B.ShouldBe(expected[i].B, ComparerBuilder.GetEqualityComparer(expected[i].B));
			}
		}

		#endregion

		#region MATERIALIZED hint on multiply-referenced CTEs

		sealed class SqlTextCapture : CommandInterceptor
		{
			readonly List<string> _captured = new();

			public IReadOnlyList<string> Captured => _captured;

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				_captured.Add(command.CommandText);
				return command;
			}
		}

		[Test]
		public void Select_Union_MaterializesMultiplyReferencedCtes(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var (companies, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var capture = new SqlTextCapture();
			db.AddInterceptor(capture);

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

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			// Verify the data is correct (same shape as Select_Union_NestedTwoLevel)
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

			// Locate the CteUnion preamble: the one command that contains a WITH … clause.
			var withSql = capture.Captured.FirstOrDefault(s => s.Contains("WITH ", StringComparison.OrdinalIgnoreCase));
			withSql.ShouldNotBeNull("expected a CTE (WITH …) query to have been issued");

			// The main CTE and the Departments branch (which has the Employees child) are
			// multiply-referenced and must be marked MATERIALIZED; the leaf Employees CTE is
			// referenced only once and must not be.
			var materializeCount = CountOccurrences(withSql, "MATERIALIZED");
			materializeCount.ShouldBe(2,
				$"expected exactly 2 MATERIALIZED occurrences (main CTE + Departments branch); actual SQL:\n{withSql}");

			static int CountOccurrences(string text, string token)
			{
				int count = 0, pos = 0;
				while ((pos = text.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase)) >= 0)
				{
					count++;
					pos += token.Length;
				}

				return count;
			}
		}

		#endregion

		#region Cardinality semantics — Single / FirstAsync / SingleAsync

		[Test]
		public async Task Select_Union_FirstAsync_OneParent(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Pre-fix, CteUnion installed query.GetElement but never query.GetElementAsync,
			// so awaiting FirstAsync against an WithUnionLoadStrategy() pipeline crashed on a null
			// delegate. The SetElementSelection wiring now installs both.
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
			).WithUnionLoadStrategy().FirstAsync();

			var expectedFirst = companies.OrderBy(c => c.Id).First();
			result.Id.ShouldBe(expectedFirst.Id);
			result.Departments.Count.ShouldBe(departments.Count(d => d.CompanyId == expectedFirst.Id));
		}

		[Test]
		public void Select_Union_Single_OneParent(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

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
			).WithUnionLoadStrategy().Single();

			result.Id.ShouldBe(1);
			result.Departments.Count.ShouldBe(departments.Count(d => d.CompanyId == 1));
		}

		[Test]
		public async Task Select_Union_SingleAsync_MultipleParents_Throws(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// No filter — multiple parent rows match. Pre-fix the CteUnion override returned
			// the first parent it found regardless of count; SetElementSelection now wires
			// SingleAsync through GetResultEnumerable so the cardinality check is enforced.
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
			).WithUnionLoadStrategy();

			await Assert.ThatAsync(async () => await query.SingleAsync(), Throws.TypeOf<InvalidOperationException>());
		}

		#endregion

		#region Root ordering preservation

		[Test]
		public void Confirm_Union_PreservesRootOrderBy_MultiColumn(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Two companies share Name "A" — Id is the tiebreaker. With ThenBy(Id),
			// the duplicate-Name pair sorts (Id=2, Id=4); with ThenByDescending(Id) it would flip.
			var companies = new[]
			{
				new Company { Id = 1, Name = "B" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "C" },
				new Company { Id = 4, Name = "A" },
			};

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable<Department>();

			var result = (
				from c in tCo
				orderby c.Name, c.Id
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
				}
			).WithUnionLoadStrategy().ToList();

			result.Select(r => r.Id).ShouldBe(new[] { 2, 4, 1, 3 });
		}

		[Test]
		public void Confirm_Union_PreservesRootOrderByDescending(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var companies = new[]
			{
				new Company { Id = 1, Name = "C" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "B" },
			};

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable<Department>();

			var result = (
				from c in tCo
				orderby c.Name descending
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
				}
			).WithUnionLoadStrategy().ToList();

			result.Select(r => r.Name).ShouldBe(new[] { "C", "B", "A" });
		}

		[Test]
		public void Confirm_Union_SelectQuery_TwoCollections_First(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Constructed-root union: db.SelectQuery synthesises a single row whose fields are
			// two eagerly-loaded collections. WithUnionLoadStrategy should activate CteUnion on a non-table
			// root and emit a single UNION ALL — not per-collection separate queries.
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);
			if (!context.IsRemote()) counter.Count = 0;

			var query1 = tCo.OrderBy(c => c.Id);
			var query2 = tDep.OrderBy(d => d.Id);

			var result = db
				.SelectQuery(() => new
				{
					Items1 = query1.ToList(),
					Items2 = query2.ToList()
				})
				.WithUnionLoadStrategy()
				.First();

			result.Items1.Count.ShouldBe(companies.Length);
			result.Items2.Count.ShouldBe(departments.Length);

			// CteUnion emits a single UNION ALL. On non-CTE providers this falls back to KeyedQuery, but the two
			// collections are independent (not parent-keyed), so the combined engine batches them and the root into
			// one multi-result-set command — but only when combining is enabled (UseCombinedCommands is opt-in in 6.x)
			// and the provider supports it. Otherwise the buffer + 2 child queries run as 3 separate commands.
			if (!context.IsRemote())
			{
				var oneCommand = IsCteSupported(context) || db.UsesCombinedEagerLoading();
				counter.Count.ShouldBe(oneCommand ? 1 : 3);
			}
		}

		[Test]
		public void Confirm_Union_SelectQuery_TwoCollectionsWithScalar_First(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Constructed-root union with a scalar SQL placeholder alongside the eager-loads.
			// The parent CTE carries the scalar (Count) into a parent UNION ALL branch, while
			// the eager-loaded collections form their own branches. Cardinality must still be 1.
			//
			// Currently the child branches still SelectDistinct from the parent CTE — a future
			// improvement could decouple them (the children don't correlate via parent keys),
			// emitting cleaner SQL. See ExpressionBuilder.EagerLoadUnion.cs Phase 3a.
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);
			if (!context.IsRemote()) counter.Count = 0;

			var query1 = tCo.OrderBy(c => c.Id);
			var query2 = tDep.OrderBy(d => d.Id);

			var result = db
				.SelectQuery(() => new
				{
					Count  = query1.Count(),
					Items1 = query1.ToList(),
					Items2 = query2.ToList()
				})
				.WithUnionLoadStrategy()
				.First();

			result.Count.ShouldBe(companies.Length);
			result.Items1.Count.ShouldBe(companies.Length);
			result.Items2.Count.ShouldBe(departments.Length);

			// CteUnion emits a single UNION ALL. On non-CTE providers this falls back to KeyedQuery, but the two
			// collections are independent (not parent-keyed) and the scalar folds into the root, so the combined
			// engine batches them into one multi-result-set command — but only when combining is enabled
			// (UseCombinedCommands is opt-in in 6.x) and the provider supports it. Otherwise the 3 statements run separately.
			if (!context.IsRemote())
			{
				var oneCommand = IsCteSupported(context) || db.UsesCombinedEagerLoading();
				counter.Count.ShouldBe(oneCommand ? 1 : 3);
			}
		}

		[Test]
		public void Confirm_Union_PrunesOrderByDroppedByDistinct(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// OrderBy(d.Name) is recorded on the builder's OrderBy state, then Distinct
			// projects only d.CompanyId and drops Name from its column list. DistinctBuilder
			// must prune the captured OrderBy entry — otherwise the downstream CteUnion
			// would inject Name into the parent CTE's projection (via RegisterVirtualField
			// for the row-number OVER clause), inflating Distinct from (CompanyId) to
			// (CompanyId, Name) and producing duplicate parent rows.
			//
			// Departments per company: 3, 4, 5 → 12 rows total with unique Names.
			// Correct Distinct(CompanyId) yields 3 rows (one per company).
			// Buggy leak yields 12 (Distinct over CompanyId × Name).
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var distinctCompanyIds =
				from d in tDep
				orderby d.Name
				select new { d.CompanyId };

			var query =
				from x in distinctCompanyIds.Distinct()
				select new
				{
					x.CompanyId,
					Departments = tDep.Where(dd => dd.CompanyId == x.CompanyId).OrderBy(dd => dd.Id).ToList(),
				};

			var result = query.WithUnionLoadStrategy().ToList();

			// One parent per distinct CompanyId — not one per (CompanyId, Name) pair.
			result.Count.ShouldBe(companies.Length);
		}

		[ThrowsCannotBeConverted([TestProvName.AllSybase])]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void Confirm_Union_PreservesRootOrderBy_OnlyForOuterScope(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllClickHouse)] string context)
		{
			// Inner subquery's OrderBy must not pollute the outer's captured state. The outer
			// .OrderBy(c.Name) is what should drive parent ordering, not the inner Where's
			// subquery OrderBy.
			var companies = new[]
			{
				new Company { Id = 1, Name = "C" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "B" },
			};

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable<Department>();

			var result = (
				from c in tCo
				where tCo.OrderByDescending(x => x.Id).Take(100).Any(x => x.Id == c.Id)
				orderby c.Name
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep.Where(d => d.CompanyId == c.Id).OrderBy(d => d.Id).ToList(),
				}
			).WithUnionLoadStrategy().ToList();

			result.Select(r => r.Name).ShouldBe(new[] { "A", "B", "C" });
		}

		[Test]
		public void Confirm_Union_PreservesRootOrderBy(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Companies inserted with Names that are NOT in PK order — Id=1 "C", Id=2 "A", Id=3 "B".
			// If CteUnion preserves the root OrderBy, parents come back as A, B, C.
			// If it falls back to key order (the suspected bug), they come back as C, A, B.
			var companies = new[]
			{
				new Company { Id = 1, Name = "C" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "B" },
			};
			var (_, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = (
				from c in tCo
				orderby c.Name
				select new
				{
					c.Id,
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				}
			).WithUnionLoadStrategy().ToList();

			result.Select(r => r.Name).ShouldBe(new[] { "A", "B", "C" });
		}

		// CteUnion needs a CTE and ROW_NUMBER(): Access has neither, Firebird < 3 has no ROW_NUMBER().
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootOrderAfterJoinWithOrderedInner(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// The joined rows are ordered by company Name first, then by department Id descending; the inner ordering alone
			// would put company 3's departments (301..305) first.
			var companies = new[]
			{
				new Company { Id = 1, Name = "C" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "B" },
			};
			var (_, departments, employees, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);
			using var tEmp = db.CreateLocalTable(employees);

			var query =
				from c in tCo.OrderBy(c => c.Name)
				join d in tDep.OrderByDescending(d => d.Id) on c.Id equals d.CompanyId
				select new
				{
					c.Name,
					DepartmentId = d.Id,
					Employees = tEmp
						.Where(e => e.DepartmentId == d.Id)
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			var joined =
				from c in companies.OrderBy(c => c.Name)
				join d in departments.OrderByDescending(d => d.Id) on c.Id equals d.CompanyId
				select (c.Name, DepartmentId: d.Id, EmployeeCount: employees.Count(e => e.DepartmentId == d.Id));

			var expected = joined.ToList();

			var actual = result
				.Select(r => (r.Name, r.DepartmentId, EmployeeCount: r.Employees.Count))
				.ToList();

			actual.ShouldBe(expected);
		}

		// CteUnion needs a CTE and ROW_NUMBER(): Access has neither, Firebird < 3 has no ROW_NUMBER().
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootOrderAfterGroupByKeepsKeyOrdering(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// An ordering by the grouping key survives the grouping, so the groups come back as 3, 2, 1; falling back to
			// key order would give 1, 2, 3.
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo.OrderByDescending(c => c.Id)
				group c by c.Id into g
				select new
				{
					g.Key,
					Departments = tDep
						.Where(d => d.CompanyId == g.Key)
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result
				.Select(r => (r.Key, r.Departments.Count))
				.ToList()
				.ShouldBe(new[] { (3, 5), (2, 4), (1, 3) });
		}

		// CteUnion needs a CTE and ROW_NUMBER(): Access has neither, Firebird < 3 has no ROW_NUMBER().
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootOrderAfterGroupByKeepsKeyFunctionOrdering(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// An ordering computed from the grouping key survives the grouping, so the groups come back as 3, 2, 1; falling
			// back to key order would give 1, 2, 3.
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo.OrderBy(c => -c.Id)
				group c by c.Id into g
				select new
				{
					g.Key,
					Departments = tDep
						.Where(d => d.CompanyId == g.Key)
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result
				.Select(r => (r.Key, r.Departments.Count))
				.ToList()
				.ShouldBe(new[] { (3, 5), (2, 4), (1, 3) });
		}

		// CteUnion needs a CTE and ROW_NUMBER(): Access has neither, Firebird < 3 has no ROW_NUMBER().
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootAfterGroupByDropsNonKeyOrdering(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Name is not a grouping key, so its ordering does not reach the root row number, which falls back to the keys.
			// Names out of key order make a leaked Name ordering observable (2, 3, 1 instead of 1, 2, 3).
			var companies = new[]
			{
				new Company { Id = 1, Name = "C" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "B" },
			};
			var (_, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo.OrderBy(c => c.Name)
				group c by c.Id into g
				select new
				{
					g.Key,
					Departments = tDep
						.Where(d => d.CompanyId == g.Key)
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result
				.Select(r => (r.Key, r.Departments.Count))
				.ToList()
				.ShouldBe(new[] { (1, 3), (2, 4), (3, 5) });
		}

#if NET5_0_OR_GREATER
		// CteUnion needs a CTE and ROW_NUMBER(): Access has neither, Firebird < 3 has no ROW_NUMBER(). DistinctBy cannot be
		// converted on the rest of DistinctByMethodTests' gate.
		[ThrowsCannotBeConverted([ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootOrderAfterDistinctBy(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// Company names are unique, so DistinctBy keeps every company and only the order is observable: Id descending,
			// where falling back to the key columns gives 1, 2, 3.
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = tCo
				.OrderByDescending(c => c.Id)
				.DistinctBy(c => c.Name)
				.Select(c => new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToList(),
				});

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result
				.Select(r => (r.Id, r.Departments.Count))
				.ToList()
				.ShouldBe(new[] { (3, 5), (2, 4), (1, 3) });
		}

		// CteUnion needs a CTE and ROW_NUMBER(): Access has neither, Firebird < 3 has no ROW_NUMBER(). DistinctBy cannot be
		// converted on the rest of DistinctByMethodTests' gate.
		[ThrowsCannotBeConverted([ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootOrderAfterDistinctByOnLeadingKey(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			// The ordering already leads with the DistinctBy key, so DISTINCT ON keeps its ORDER BY and only publishes the
			// ordering: Name ascending gives 2, 3, 1, where falling back to the key columns gives 1, 2, 3.
			var companies = new[]
			{
				new Company { Id = 1, Name = "C" },
				new Company { Id = 2, Name = "A" },
				new Company { Id = 3, Name = "B" },
			};
			var (_, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = tCo
				.OrderBy(c => c.Name)
				.DistinctBy(c => c.Name)
				.Select(c => new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToList(),
				});

			var result = query
				.WithUnionLoadStrategy()
				.ToList();

			result
				.Select(r => (r.Id, r.Departments.Count))
				.ToList()
				.ShouldBe(new[] { (2, 4), (3, 5), (1, 3) });
		}

		// An ordering anchored inside the CTE body cannot reach the DISTINCT ON query, which would keep an arbitrary row per key;
		// only the DISTINCT ON lowering (PostgreSQL, DuckDB) reaches that check.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void Confirm_Union_RootAfterCteDistinctByRequiresOrderBy(
			[IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query = tCo
				.OrderByDescending(c => c.Id)
				.AsCte()
				.Where(c => c.Id > 0)
				.DistinctBy(c => c.Name)
				.Select(c => new
				{
					c.Id,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.ToList(),
				});

			query
				.WithUnionLoadStrategy()
				.ToList();
		}
#endif

		#endregion

		#region IOrderedEnumerable child projection — PassThroughOrderedCollection adapter

		// Child sub-query ends in OrderByDescending without a terminal .ToList(), so its CLR
		// type is IOrderedEnumerable<Department>.  ExpressionBuilder.AdjustType wraps the
		// materialized list in a PassThroughOrderedCollection<T> to satisfy that type contract.
		// This test verifies that the wrapped sequence comes back in the SQL-driven order, not
		// re-sorted in memory, and that the full result set matches in-memory expectations.
		[Test]
		public void Select_Union_ChildOrderedEnumerable_PreservesDescendingOrder(
			[DataSources(true, TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			// Depts projected as IOrderedEnumerable<Department> (OrderByDescending, no .ToList()).
			var query = (
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Depts = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderByDescending(d => d.Id),
				}
			).WithUnionLoadStrategy();

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Depts = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderByDescending(d => d.Id)
						.AsEnumerable(),
				})
				.ToList();

			result.Count.ShouldBe(expected.Count);

			for (var i = 0; i < result.Count; i++)
			{
				result[i].Id.ShouldBe(expected[i].Id);

				var resultDepts   = result[i].Depts.ToList();
				var expectedDepts = expected[i].Depts.ToList();

				AreEqual(expectedDepts, resultDepts, ComparerBuilder.GetEqualityComparer(expectedDepts));

				// Verify that descending order is maintained in the materialized sequence.
				resultDepts.Zip(resultDepts.Skip(1), (a, b) => a.Id >= b.Id).ShouldAllBe(v => v);
			}
		}

		[Test]
		public void Select_KeyedQuery_ChildOrderedEnumerable_PreservesDescendingOrder(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery));

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var query =
				from c in tCo
				orderby c.Id
				select new
				{
					c.Id,
					Depts = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderByDescending(d => d.Id),
				};

			var result = query.ToList();

			var expected = companies
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Depts = departments
						.Where(d => d.CompanyId == c.Id)
						.OrderByDescending(d => d.Id)
						.AsEnumerable(),
				})
				.ToList();

			result.Count.ShouldBe(expected.Count);

			for (var i = 0; i < result.Count; i++)
			{
				result[i].Id.ShouldBe(expected[i].Id);

				var resultDepts   = result[i].Depts.ToList();
				var expectedDepts = expected[i].Depts.ToList();

				AreEqual(expectedDepts, resultDepts, ComparerBuilder.GetEqualityComparer(expectedDepts));

				resultDepts.Zip(resultDepts.Skip(1), (a, b) => a.Id >= b.Id).ShouldAllBe(v => v);
			}
		}

		#endregion

		// CteUnion belongs to the detached collection's query; the root, built by another strategy, still has to be optimized.
		// Unoptimized, the root reaches the database as an APPLY or a FROM-less SELECT the database rejects.
		// Jet / ACE refuse the root's FROM-less SELECT holding a subquery either way.
		[Test]
		public void NestedInDetachedCollection_RootIsOptimized([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = db.Select(() => new
			{
				First     = tCo
					.OrderBy(c => c.Id)
					.Select(c => new { c.Id, c.Name })
					.First(),
				Companies = tCo
					.OrderBy(c => c.Id)
					.Select(c => new
					{
						c.Id,
						Departments = tDep
							.Where(d => d.CompanyId == c.Id)
							.OrderBy(d => d.Id)
							.ToList(),
					})
					.WithUnionLoadStrategy()
					.ToList(),
			});

			result.First.Id.ShouldBe(companies[0].Id);
			result.Companies.Count.ShouldBe(companies.Length);

			foreach (var company in result.Companies)
			{
				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				company.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// A CteUnion query that pages shares its SelectQuery with the CTE body, which is why it skips finalization.
		[Test]
		[ActiveIssue(6523, Configuration = TestProvName.AllInformix, ErrorMessage = "07001")]
		public void NestedInPagedDetachedCollection_RootIsOptimized([DataSources(TestProvName.AllNativeAccess)] string context, [Values(0, 1)] int skip)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = db.Select(() => new
			{
				First     = tCo
					.OrderBy(c => c.Id)
					.Select(c => c.Id)
					.First(),
				Companies = tCo
					.OrderBy(c => c.Id)
					.Skip(skip)
					.Take(2)
					.Select(c => new
					{
						c.Id,
						Departments = tDep
							.Where(d => d.CompanyId == c.Id)
							.OrderBy(d => d.Id)
							.ToList(),
					})
					.WithUnionLoadStrategy()
					.ToList(),
			});

			var expectedIds = companies
				.OrderBy(c => c.Id)
				.Skip(skip)
				.Take(2)
				.Select(c => c.Id)
				.ToList();

			result.First.ShouldBe(companies[0].Id);
			result.Companies
				.Select(c => c.Id)
				.ShouldBe(expectedIds);

			foreach (var company in result.Companies)
			{
				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				company.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// The parent row reads the computed value and, for the collection, the correlation key.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void ParentReadsComputedMember(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					Tag         = c.Name + "_x",
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			for (var i = 0; i < result.Count; i++)
			{
				var company = companies[i];

				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				result[i].Tag.ShouldBe(company.Name + "_x");
				result[i].Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// The correlation key is read only for the collection.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void ParentReadsKeyItDoesNotProject(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Name,
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			for (var i = 0; i < result.Count; i++)
			{
				var company = companies[i];

				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				result[i].Name.ShouldBe(company.Name);
				result[i].Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// A value computed on the client reads its column, which the projection does not hold as a member.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void ParentReadsColumnsOfAClientValue(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					Tag         = ClientTag(c.Name, c.Id),
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			for (var i = 0; i < result.Count; i++)
			{
				var company = companies[i];

				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				result[i].Tag.ShouldBe(ClientTag(company.Name, company.Id));
				result[i].Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// A concatenation with no SQL translation for its operand is computed from the column on the client.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void ParentReadsColumnOfAnUntranslatedConcat(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					Tag         = "p_" + c.Id.ToString("D3", System.Globalization.CultureInfo.InvariantCulture),
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			for (var i = 0; i < result.Count; i++)
			{
				var company = companies[i];

				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				result[i].Tag.ShouldBe("p_" + company.Id.ToString("D3", System.Globalization.CultureInfo.InvariantCulture));
				result[i].Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// The parent row reads nothing but the key of its collection, and stays in the one statement where CteUnion runs:
		// Firebird 2.5 has no window functions, so it falls back to KeyedQuery like the providers without CTEs.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void ParentReadsOnlyTheKey(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db = GetDataContext(context);

			var counter = new SelectQueryCounter();
			if (!context.IsRemote()) db.AddInterceptor(counter);

			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			if (!context.IsRemote()) counter.Count = 0;

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);
			if (!context.IsRemote()) counter.Count.ShouldBe(IsCteSupported(context) && !context.IsAnyOf(TestProvName.AllFirebirdLess3) ? 1 : 2);

			for (var i = 0; i < result.Count; i++)
			{
				var company = companies[i];

				var expected = departments
					.Where(d => d.CompanyId == company.Id)
					.OrderBy(d => d.Id)
					.ToList();

				result[i].Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// An aggregate of a non-nullable value checks its slot for NULL as it is read.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void ParentReadsCheckedAggregate(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			var companyIds = departments
				.Select(d => d.CompanyId)
				.Distinct()
				.ToArray();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies.Where(c => companyIds.Contains(c.Id)));
			using var tDep = db.CreateLocalTable(departments);

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					MaxId       = tDep
						.Where(d => d.CompanyId == c.Id)
						.Max(d => d.Id),
					Departments = tDep
						.Where(d => d.CompanyId == c.Id)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companyIds.Length);

			foreach (var row in result)
			{
				var expected = departments
					.Where(d => d.CompanyId == row.Id)
					.OrderBy(d => d.Id)
					.ToList();

				row.MaxId.ShouldBe(expected.Max(d => d.Id));
				row.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// The parent's columns come out of a grouping rather than a table.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void ParentIsAGrouping(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (_, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);

			var result = tDep
				.GroupBy(d => d.CompanyId)
				.OrderBy(g => g.Key)
				.Select(g => new
				{
					g.Key,
					Total = g.Count(),
					Items = tDep
						.Where(d => d.CompanyId == g.Key)
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var groups = departments
				.GroupBy(d => d.CompanyId)
				.OrderBy(g => g.Key)
				.ToList();

			result.Count.ShouldBe(groups.Count);

			for (var i = 0; i < result.Count; i++)
			{
				var expected = groups[i]
					.OrderBy(d => d.Id)
					.ToList();

				result[i].Key.ShouldBe(groups[i].Key);
				result[i].Total.ShouldBe(expected.Count);
				result[i].Items.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// Each collection reshapes its rows before the terminal Select, which then reads a grouping or an anonymous
		// row instead of a department. Providers without CTE support run it through the KeyedQuery fallback.
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void DetailReshapedBeforeTerminalSelect(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var result = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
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
				})
				.WithUnionLoadStrategy()
				.ToList();

			result.Count.ShouldBe(companies.Length);

			foreach (var row in result)
			{
				var children = departments
					.Where(d => d.CompanyId == row.Id)
					.ToList();

				row.Sums
					.ShouldBe(new[] { children.Sum(d => d.Id) });
				row.ActiveCounts
					.OrderBy(g => g.Key)
					.Select(g => (g.Key, g.Count))
					.ShouldBe(children
						.GroupBy(d => d.IsActive)
						.OrderBy(g => g.Key)
						.Select(g => (g.Key, g.Count())));
				row.Names
					.OrderBy(n => n)
					.ShouldBe(children
						.Select(d => d.Name)
						.OrderBy(n => n));
			}
		}

		// The parent row reads no column, and its collection does not correlate with it: the parent's rows still
		// come from its table, one per company, and none when the table yields none.
		[Test]
		public void ParentReadsNoColumn(
			[DataSources(true)] string context)
		{
			var (companies, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tCo  = db.CreateLocalTable(companies);
			using var tDep = db.CreateLocalTable(departments);

			var tag = 5;

			var expected = departments
				.OrderBy(d => d.Id)
				.ToList();

			var withConstant = tCo
				.Select(c => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var withCapturedValue = tCo
				.Select(c => new
				{
					Tag         = tag,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var collectionOnly = tCo
				.Select(c => new
				{
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var noParentRows = tCo
				.Where(c => c.Id < 0)
				.Select(c => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var ordered = tCo
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var firstOfNoParentRows = tCo
				.Where(c => c.Id < 0)
				.Select(c => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.FirstOrDefault();

			withConstant.Count.ShouldBe(companies.Length);
			withCapturedValue.Count.ShouldBe(companies.Length);
			collectionOnly.Count.ShouldBe(companies.Length);
			noParentRows.ShouldBeEmpty();
			ordered.Count.ShouldBe(companies.Length);
			firstOfNoParentRows.ShouldBeNull();

			foreach (var row in withConstant)
			{
				row.Tag.ShouldBe(1);
				row.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}

			foreach (var row in withCapturedValue)
			{
				row.Tag.ShouldBe(tag);
				row.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}

			foreach (var row in collectionOnly)
			{
				row.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}

			foreach (var row in ordered)
			{
				row.Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
			}
		}

		// A constructed root is one row until a filter removes it, and then it returns none.
		// Native Access rejects the constructed root's FROM-less select: "Syntax error (missing operator) in query expression".
		[Test]
		public void ConstructedParentFilteredToNoRow(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (_, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);

			var flag = false;

			var filtered = db
				.SelectQuery(() => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.Where(_ => flag)
				.WithUnionLoadStrategy()
				.ToList();

			var filteredCollectionOnly = db
				.SelectQuery(() => new
				{
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.Where(_ => flag)
				.WithUnionLoadStrategy()
				.ToList();

			filtered.ShouldBeEmpty();
			filteredCollectionOnly.ShouldBeEmpty();
		}

		// A Take can empty a constructed root too; only a known positive one, such as First()'s, leaves its one row.
		// Native Access rejects the constructed root's FROM-less select: "Syntax error (missing operator) in query expression".
		[Test]
		[ActiveIssue(6540, Configurations = [TestProvName.AllFirebirdLess3, TestProvName.AllInformix], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty but had{0}1{1}item")]
		public void ConstructedParentTakenToNoRow(
			[DataSources(true, TestProvName.AllNativeAccess)] string context)
		{
			var (_, departments, _, _, _, _) = GenerateHierarchy();

			using var db   = GetDataContext(context);
			using var tDep = db.CreateLocalTable(departments);

			var take = 0;

			var expected = departments
				.OrderBy(d => d.Id)
				.ToList();

			var takeZero = db
				.SelectQuery(() => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.Take(0)
				.WithUnionLoadStrategy()
				.ToList();

			var takeParameter = db
				.SelectQuery(() => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.Take(take)
				.WithUnionLoadStrategy()
				.ToList();

			var takeZeroConstant = db
				.SelectQuery(() => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.Take(() => 0)
				.WithUnionLoadStrategy()
				.ToList();

			var takeOneConstant = db
				.SelectQuery(() => new
				{
					Tag         = 1,
					Departments = tDep
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.Take(() => 1)
				.WithUnionLoadStrategy()
				.ToList();

			takeZero.ShouldBeEmpty();
			takeParameter.ShouldBeEmpty();
			takeZeroConstant.ShouldBeEmpty();
			takeOneConstant.Count.ShouldBe(1);
			takeOneConstant[0].Departments.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		[ActiveIssue(6293, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllMySql, TestProvName.AllClickHouse, TestProvName.AllFirebird3Plus, ProviderName.DuckDB, TestProvName.AllYdb],
			ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Table '[Child({0})]' not found.",
			Details = "Row-number ordering picks up the CTE body ordering whose table is out of scope; measured on all CTE-capable local providers except Firebird.2.5, which passes on CI")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6293")]
		public void UnionLoadStrategyOverJoinToOrderedCte(
			// AsCte needs CTE support (same set as IsCteSupported)
			[DataSources(true, TestProvName.AllAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllMySql57)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.OrderByDescending(c => c.ChildID)
				.AsCte();

			var query =
				from p in db.Parent
				join c in cte on p.ParentID equals c.ParentID
				select new
				{
					p.ParentID,
					c.ChildID,
					Kids = db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.OrderBy(g => g.GrandChildID)
						.Select(g => g.GrandChildID)
						.ToList(),
				};

			var result = query
				.WithUnionLoadStrategy()
				.ToList()
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ToList();

			var expected =
				(
					from p in Parent
					join c in Child on p.ParentID equals c.ParentID
					select new
					{
						p.ParentID,
						c.ChildID,
						Kids = GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.OrderBy(g => g.GrandChildID)
							.Select(g => g.GrandChildID)
							.ToList(),
					}
				)
				.OrderBy(r => r.ParentID)
				.ThenBy(r => r.ChildID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6513")]
		public void CteUnionEagerKeyedByWindowValue(
			// SQLite, PostgreSQL, SQL Server 2022, DuckDB: the providers where CteUnion nested ROW_NUMBER() inside ROW_NUMBER()
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer2022, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var numbered = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Rn = Sql.Window.RowNumber(w => w.OrderBy(p.ParentID)),
				});

			var query =
				from r in numbered
				where r.Rn <= 3
				select new
				{
					r.ParentID,
					r.Rn,
					Children = db.Child
						.Where(c => c.ParentID == r.Rn)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.ToList(),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Take(3)
				.Select((p, i) => new
				{
					p.ParentID,
					Rn       = (long)(i + 1),
					Children = Child
						.Where(c => c.ParentID == i + 1)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList();

			result.Count.ShouldBe(3);
			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		// A parent whose key is NULL matches no collection element; a NULL-key parent gets an empty list, not an exception.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6524")]
		public void NullParentKeyGetsEmptyCollection([DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					p.Value1,
					Children = db.GrandChild
						.Where(g => g.ParentID == p.Value1)
						.OrderBy(g => g.GrandChildID)
						.Select(g => g.GrandChildID)
						.ToList(),
				});

			var result = query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			// NULL never equals a value, so a NULL key matches nothing (the issue's expectation, same as the default strategy)
			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					p.Value1,
					Children = GrandChild
						.Where(g => p.Value1 != null && g.ParentID == p.Value1)
						.OrderBy(g => g.GrandChildID)
						.Select(g => g.GrandChildID)
						.ToList(),
				})
				.ToList();

			expected.ShouldContain(r => r.Value1 == null);
			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6525")]
		public void NestedCollectionKeyedByComputedChildMember([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = c.ChildID % 10 })
						.Select(x => new
						{
							x.ChildID,
							GrandChildren = db.GrandChild
								.Where(g => g.ParentID == x.K)
								.OrderBy(g => g.GrandChildID)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.ToList(),
				});

			var result = query
				.ToList()
				.Select(r => new
				{
					r.ParentID,
					Children = r.Children
						.OrderBy(x => x.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = c.ChildID % 10 })
						.Select(x => new
						{
							x.ChildID,
							GrandChildren = GrandChild
								.Where(g => g.ParentID == x.K)
								.OrderBy(g => g.GrandChildID)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.OrderBy(x => x.ChildID)
						.ToList(),
				})
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		static string ClientTag(string? name, int id)
		{
			return name + "#" + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
		}

		[Test]
		public void CteUnion_NestedKeyedByComputedMember(
			[DataSources(true)] string context,
			[Values] bool filterByKey)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query = db.Parent
				.Where(p => p.ParentID <= 4)
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = c.ChildID % 10 })
						.Where(x => !filterByKey || x.K <= 2)
						.Select(x => new
						{
							x.ChildID,
							x.K,
							GrandChildren = db.GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.ToList(),
				});

			var result = query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Where(p => p.ParentID <= 4)
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = c.ChildID % 10 })
						.Where(x => !filterByKey || x.K <= 2)
						.Select(x => new
						{
							x.ChildID,
							x.K,
							GrandChildren = GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID)
								.OrderBy(id => id)
								.ToList(),
						})
						.OrderBy(x => x.ChildID)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				var actualChildren   = result[i].Children
					.OrderBy(c => c.ChildID)
					.ToList();
				var expectedChildren = expected[i].Children;

				actualChildren
					.Select(c => (c.ChildID, c.K))
					.ShouldBe(expectedChildren.Select(c => (c.ChildID, c.K)));

				for (var j = 0; j < actualChildren.Count; j++)
				{
					actualChildren[j].GrandChildren
						.OrderBy(id => id)
						.ShouldBe(expectedChildren[j].GrandChildren);
				}
			}
		}

		[Test]
		public void CteUnion_NestedKeyedByComputedMemberNotProjected(
			[DataSources(true)] string context,
			[Values] bool filterByKey)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			// The inner projection does not select K: the key reaches the parent rows only to correlate.
			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = c.ChildID % 10 })
						.Where(x => !filterByKey || x.K <= 2)
						.Select(x => new
						{
							x.ChildID,
							GrandChildren = db.GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.ToList(),
				});

			var result = query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = c.ChildID % 10 })
						.Where(x => !filterByKey || x.K <= 2)
						.Select(x => new
						{
							x.ChildID,
							GrandChildren = GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID)
								.OrderBy(id => id)
								.ToList(),
						})
						.OrderBy(x => x.ChildID)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				var actualChildren   = result[i].Children
					.OrderBy(c => c.ChildID)
					.ToList();
				var expectedChildren = expected[i].Children;

				actualChildren
					.Select(c => c.ChildID)
					.ShouldBe(expectedChildren.Select(c => c.ChildID));

				for (var j = 0; j < actualChildren.Count; j++)
				{
					actualChildren[j].GrandChildren
						.OrderBy(id => id)
						.ShouldBe(expectedChildren[j].GrandChildren);
				}
			}
		}

		// The nested collection is keyed by a member of the child projection that the child projection
		// also selects, converted to another type.
		[Test]
		public void CteUnion_NestedKeyProjectedAsOtherType(
			[DataSources(true)] string context,
			[Values] bool computedKey)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query = db.Parent
				.Where(p => p.ParentID <= 4)
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = computedKey ? c.ChildID % 10 : c.ParentID })
						.Select(x => new
						{
							x.ChildID,
							KN            = (int?)x.K,
							GrandChildren = db.GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.ToList(),
				});

			var result = query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Where(p => p.ParentID <= 4)
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, K = computedKey ? c.ChildID % 10 : c.ParentID })
						.Select(x => new
						{
							x.ChildID,
							KN            = (int?)x.K,
							GrandChildren = GrandChild
								.Where(g => g.ParentID == x.K)
								.Select(g => g.GrandChildID)
								.OrderBy(id => id)
								.ToList(),
						})
						.OrderBy(x => x.ChildID)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				var actualChildren   = result[i].Children
					.OrderBy(c => c.ChildID)
					.ToList();
				var expectedChildren = expected[i].Children;

				actualChildren
					.Select(c => (c.ChildID, c.KN))
					.ShouldBe(expectedChildren.Select(c => (c.ChildID, c.KN)));

				for (var j = 0; j < actualChildren.Count; j++)
				{
					actualChildren[j].GrandChildren
						.OrderBy(id => id)
						.ShouldBe(expectedChildren[j].GrandChildren);
				}
			}
		}

		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void CteUnion_DistinctChildProjectionOverComputedMember(
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.CteUnion, EagerLoadingStrategy.Default)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			// DISTINCT keeps every column of its select: a second column for K (or for the ChildID it is computed
			// from) would return one row per child instead of one per distinct K.
			// The remainder is taken off before dividing: C# truncates an integer division, but Oracle, MySQL, Access,
			// ClickHouse, Informix and SAP HANA divide exactly, and a bare ChildID / 10 is a value of its own per child there.
			var result = db.Parent
				.Where(p => p.ParentID <= 5)
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { K = (c.ChildID - c.ChildID % 10) / 10 })
						.Distinct()
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Where(p => p.ParentID <= 5)
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID / 10)
						.Distinct()
						.OrderBy(k => k)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				result[i].Children
					.Select(c => c.K)
					.OrderBy(k => k)
					.ShouldBe(expected[i].Children);
			}
		}

		[ActiveIssue(6903, Configuration = TestProvName.AllFirebird3Plus, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[({1})]{2}but was",
			Details = "Returns duplicate rows: 10 instead of 4 for Except, 7 instead of 2 for Intersect. Measured on Firebird 3 and 5, direct and remote; Firebird 4 is not measured.")]
		// Firebird 3+ is the provider of the report: it emulates EXCEPT and INTERSECT.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6903")]
		public void EmulatedExceptWithLoadWithCollectionReturnsDistinctRows(
			[IncludeDataSources(true, TestProvName.AllFirebird3Plus)] string context,
			[Values] bool intersect)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var first  = db.Child.Select(c => new { P = c.Parent!, K = c.ParentID % 2 });
			var second = db.Child
				.Where(c => c.ParentID > 5)
				.Select(c => new { P = c.Parent!, K = c.ParentID % 2 });

			var query = intersect
				? first.Intersect(second)
				: first.Except(second);

			var result = query
				.LoadWith(x => x.P.Children)
				.ToList();

			var expected = Child
				.Select(c => c.ParentID)
				.Distinct()
				.Where(id => intersect ? id > 5 : id <= 5)
				.OrderBy(id => id)
				.Select(id => (id, id % 2, string.Join(",", Child.Where(c => c.ParentID == id).Select(c => c.ChildID).OrderBy(i => i))));

			result
				.Select(r => (r.P.ParentID, r.K, string.Join(",", r.P.Children.Select(c => c.ChildID).OrderBy(i => i))))
				.OrderBy(r => r.ParentID)
				.ShouldBe(expected);
		}

		// The nested select reads a column of the child row, so CteUnion builds it as a correlated subquery.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void CteUnion_NestedSelectInChildProjection(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Children = p.Children
						.Select(c => new { c.ChildID, Next = db.Select(() => c.ChildID + 1) })
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (c.ChildID, Next: c.ChildID + 1))
						.OrderBy(c => c.ChildID)
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				result[i].Children
					.Select(c => (c.ChildID, c.Next))
					.OrderBy(c => c.ChildID)
					.ShouldBe(expected[i].Children);
			}
		}

		// Three levels: the third-level collection is keyed by a computed member of the second-level projection,
		// and the second-level projection does not select that member.
		[Test]
		public void CteUnion_ThirdLevelKeyedByComputedMemberNotProjected(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Parent
				.Where(p => p.ParentID <= 3)
				.Select(p => new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new
						{
							c.ChildID,
							GrandChildren = db.GrandChild
								.Where(g => g.ChildID == c.ChildID)
								.Select(g => new { g.GrandChildID, K = g.GrandChildID % 10 })
								.Select(x => new
								{
									x.GrandChildID,
									Siblings = db.Child
										.Where(s => s.ParentID == x.K)
										.Select(s => s.ChildID)
										.ToList(),
								})
								.ToList(),
						})
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Where(p => p.ParentID <= 3)
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => new
						{
							c.ChildID,
							GrandChildren = GrandChild
								.Where(g => g.ChildID == c.ChildID)
								.OrderBy(g => g.GrandChildID)
								.Select(g => new
								{
									g.GrandChildID,
									Siblings = Child
										.Where(s => s.ParentID == g.GrandChildID % 10)
										.Select(s => s.ChildID)
										.OrderBy(id => id)
										.ToList(),
								})
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				var actualChildren   = result[i].Children
					.OrderBy(c => c.ChildID)
					.ToList();
				var expectedChildren = expected[i].Children;

				actualChildren
					.Select(c => c.ChildID)
					.ShouldBe(expectedChildren.Select(c => c.ChildID));

				for (var j = 0; j < actualChildren.Count; j++)
				{
					var actualGrandChildren = actualChildren[j].GrandChildren
						.OrderBy(g => g.GrandChildID)
						.ToList();
					var expectedGrandChildren = expectedChildren[j].GrandChildren;

					actualGrandChildren
						.Select(g => g.GrandChildID)
						.ShouldBe(expectedGrandChildren.Select(g => g.GrandChildID));

					for (var k = 0; k < actualGrandChildren.Count; k++)
					{
						actualGrandChildren[k].Siblings
							.OrderBy(id => id)
							.ShouldBe(expectedGrandChildren[k].Siblings);
					}
				}
			}
		}

		// SQLite.MS, PostgreSQL 17 and SQL Server 2022 are the providers the report measured.
		[ActiveIssue(6904, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, PostgreSQL 17 and SQL Server 2022, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void NestedCollectionReadsNullableValueOfUpperLevel(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new
						{
							c.ChildID,
							Grand = db.GrandChild
								.Where(g => g.ChildID == c.ChildID && p.Value1.HasValue && g.GrandChildID % 10 <= p.Value1.Value)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Kids = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new
						{
							c.ChildID,
							Grand = GrandChild
								.Where(g => g.ChildID == c.ChildID && p.Value1.HasValue && g.GrandChildID % 10 <= p.Value1.Value)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		// SQLite.MS, PostgreSQL 17 and SQL Server 2022 are the providers the report measured.
		[ActiveIssue(6904, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, PostgreSQL 17 and SQL Server 2022, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void NestedCollectionReadsNullableDistinctValueOfUpperLevel(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Parent
				.Select(p => new { p.ParentID, V = p.Value1 })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => new
						{
							c.ChildID,
							Grand = db.GrandChild
								.Where(g => g.ChildID == c.ChildID && x.V.HasValue && g.GrandChildID % 10 <= x.V.Value)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Select(p => new { p.ParentID, V = p.Value1 })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => new
						{
							c.ChildID,
							Grand = GrandChild
								.Where(g => g.ChildID == c.ChildID && x.V.HasValue && g.GrandChildID % 10 <= x.V.Value)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Table]
		sealed class NullableDateParent
		{
			[PrimaryKey] public int       ID             { get; set; }
			[Column]     public DateTime? DateTimeValue2 { get; set; }

			// ID is a ParentID with children and grandchildren; the month, and the day after, keep a part of them for 3 and 4
			public static readonly NullableDateParent[] Data =
			[
				new() { ID = 1, DateTimeValue2 = new DateTime(2024, 1, 1) },
				new() { ID = 2, DateTimeValue2 = null                     },
				new() { ID = 3, DateTimeValue2 = new DateTime(2024, 2, 1) },
				new() { ID = 4, DateTimeValue2 = new DateTime(2024, 3, 2) },
			];
		}

		// SQLite.MS, PostgreSQL 17 and SQL Server 2022 are the providers the report measured.
		[ActiveIssue(6904, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, PostgreSQL 17 and SQL Server 2022, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void NestedCollectionReadsMemberOfNullableValueOfUpperLevel(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));
			using var dates = db.CreateLocalTable(NullableDateParent.Data);

			var result = dates
				.Select(t => new { t.ID, D = t.DateTimeValue2 })
				.Distinct()
				.Select(x => new
				{
					x.ID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ID)
						.Select(c => new
						{
							c.ChildID,
							Grand = db.GrandChild
								.Where(g => g.ChildID == c.ChildID && x.D.HasValue && g.GrandChildID % 10 <= x.D.Value.Month)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ID)
				.ToList();

			var expected = NullableDateParent.Data
				.Select(t => new { t.ID, D = t.DateTimeValue2 })
				.Distinct()
				.Select(x => new
				{
					x.ID,
					Kids = Child
						.Where(c => c.ParentID == x.ID)
						.Select(c => new
						{
							c.ChildID,
							Grand = GrandChild
								.Where(g => g.ChildID == c.ChildID && x.D.HasValue && g.GrandChildID % 10 <= x.D.Value.Month)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		// SQLite.MS, PostgreSQL 17 and SQL Server 2022 are the providers the report measured.
		[ActiveIssue(6904, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, PostgreSQL 17 and SQL Server 2022, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void NestedCollectionReadsMemberOfComputedNullableValueOfUpperLevel(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));
			using var dates = db.CreateLocalTable(NullableDateParent.Data);

			var result = dates
				.Select(t => new { t.ID, D = t.DateTimeValue2 == null? (DateTime?)null : t.DateTimeValue2.Value.AddDays(1) })
				.Distinct()
				.Select(x => new
				{
					x.ID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ID)
						.Select(c => new
						{
							c.ChildID,
							Grand = db.GrandChild
								.Where(g => g.ChildID == c.ChildID && x.D.HasValue && g.GrandChildID % 10 <= x.D.Value.Day)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ID)
				.ToList();

			var expected = NullableDateParent.Data
				.Select(t => new { t.ID, D = t.DateTimeValue2 == null? (DateTime?)null : t.DateTimeValue2.Value.AddDays(1) })
				.Distinct()
				.Select(x => new
				{
					x.ID,
					Kids = Child
						.Where(c => c.ParentID == x.ID)
						.Select(c => new
						{
							c.ChildID,
							Grand = GrandChild
								.Where(g => g.ChildID == c.ChildID && x.D.HasValue && g.GrandChildID % 10 <= x.D.Value.Day)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		// SQLite.MS, PostgreSQL 17 and SQL Server 2022 are the providers the report measured.
		[ActiveIssue(6904, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression could not be converted to SQL.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, direct and remote. A declared refusal on SQLite turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void ThirdLevelCollectionReadsNullableDistinctValueOfSecondLevel(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			AssertThirdLevelCollectionReadsNullableDistinctValue(context, strategy);
		}

		// SQLite.MS, PostgreSQL 17 and SQL Server 2022 are the providers the report measured.
		[ActiveIssue(6904, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression could not be converted to SQL.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, direct and remote. A declared refusal on SQLite turns this red too.")]
		[ActiveIssue(6904, Configurations = [TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022], ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Placeholder belongs to different context.",
			Details = "The query throws instead of returning the rows. Measured on PostgreSQL 17 and SQL Server 2022, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void ThirdLevelCteUnionCollectionReadsNullableDistinctValueOfSecondLevel(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context)
		{
			AssertThirdLevelCollectionReadsNullableDistinctValue(context, EagerLoadingStrategy.CteUnion);
		}

		void AssertThirdLevelCollectionReadsNullableDistinctValue(string context, EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var result = db.Parent
				.Select(p => new { p.ParentID })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => new { c.ChildID, W = c.ChildID % 3 == 0 ? (int?)null : c.ChildID % 10 })
						.Distinct()
						.Select(k => new
						{
							k.ChildID,
							Grand = db.GrandChild
								.Where(g => g.ChildID == k.ChildID && k.W.HasValue && g.GrandChildID % 10 <= k.W.Value)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Select(p => new { p.ParentID })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => new { c.ChildID, W = c.ChildID % 3 == 0 ? (int?)null : c.ChildID % 10 })
						.Distinct()
						.Select(k => new
						{
							k.ChildID,
							Grand = GrandChild
								.Where(g => g.ChildID == k.ChildID && k.W.HasValue && g.GrandChildID % 10 <= k.W.Value)
								.Select(g => g.GrandChildID)
								.OrderBy(i => i)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		// SQLite.MS is the provider of the report, PostgreSQL 17 and SQL Server 2022 are the controls.
		[ActiveIssue(6904, Configuration = ProviderName.SQLiteMS, SkipForLinqService = true, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Table '[Parent{0}]' not found",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, direct.")]
		[ActiveIssue(6904, Configuration = ProviderName.SQLiteMS, SkipForNonLinqService = true, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Unknown object '[Parent{0}]'",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void NestedOrderByNullableValueOfUpperLevelWithTake(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			AssertNestedOrderByNullableValueWithTake(context, strategy);
		}

		// SQLite.MS is the provider of the report, PostgreSQL 17 and SQL Server 2022 are the controls.
		[ActiveIssue(6904, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Placeholder belongs to different context.",
			Details = "The query throws instead of returning the rows. Measured on SQLite.MS, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6904")]
		public void NestedCteUnionOrderByNullableValueOfUpperLevelWithTake(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.PostgreSQL17, TestProvName.AllSqlServer2022)] string context)
		{
			AssertNestedOrderByNullableValueWithTake(context, EagerLoadingStrategy.CteUnion);
		}

		void AssertNestedOrderByNullableValueWithTake(string context, EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var result = db.Parent
				.Where(p => p.Value1 != null)
				.Select(p => new { p.ParentID, V = p.Value1 * 2 })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = db.Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => new
						{
							c.ChildID,
							Grand = db.GrandChild
								.Where(g => g.ChildID == c.ChildID)
								.OrderBy(g => g.GrandChildID * x.V!.Value)
								.Take(2)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Where(p => p.Value1 != null)
				.Select(p => new { p.ParentID, V = p.Value1 * 2 })
				.Distinct()
				.Select(x => new
				{
					x.ParentID,
					Kids = Child
						.Where(c => c.ParentID == x.ParentID)
						.Select(c => new
						{
							c.ChildID,
							Grand = GrandChild
								.Where(g => g.ChildID == c.ChildID)
								.OrderBy(g => g.GrandChildID * x.V!.Value)
								.Take(2)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.OrderBy(k => k.ChildID)
						.ToList(),
				})
				.OrderBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected, ComparerBuilder.GetEqualityComparer(expected));
		}

		static void AssertWindowKeyed(
			IEnumerable<(int ParentID, long Value, int[] Children)> result,
			IEnumerable<(int ParentID, long Value, int[] Children)> expected)
		{
			var actualList   = result
				.OrderBy(r => r.ParentID)
				.ToList();
			var expectedList = expected
				.OrderBy(r => r.ParentID)
				.ToList();

			actualList
				.Select(r => (r.ParentID, r.Value))
				.ShouldBe(expectedList.Select(r => (r.ParentID, r.Value)));

			for (var i = 0; i < actualList.Count; i++)
				actualList[i].Children
					.ShouldBe(expectedList[i].Children);
		}

		[Test]
		public void CteUnion_KeyedByRowNumber([SupportsAnalyticFunctionsContext] string context, [Values] bool keyByWindow)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query =
				from r in db.Parent.Select(p => new { p.ParentID, Rn = Sql.Window.RowNumber(w => w.OrderBy(p.ParentID)) })
				where r.Rn <= 3
				select new
				{
					r.ParentID,
					r.Rn,
					Children = db.Child
						.Where(c => c.ParentID == (keyByWindow ? r.Rn : r.ParentID))
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				};

			var result = query.ToList();

			// Sql.Window.* is server-side only, so AssertQuery cannot build the expected side.
			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select((p, i) => new { p.ParentID, Rn = i + 1L })
				.Where(r => r.Rn <= 3)
				.Select(r => (r.ParentID, r.Rn, Child
					.Where(c => c.ParentID == (keyByWindow ? r.Rn : r.ParentID))
					.Select(c => c.ChildID)
					.OrderBy(id => id)
					.ToArray()));

			AssertWindowKeyed(result.Select(r => (r.ParentID, r.Rn, r.Children.ToArray())), expected);
		}

		[Test]
		public void CteUnion_KeyedByRowNumber_OrderedByRowNumber([SupportsAnalyticFunctionsContext] string context, [Values] bool keyByWindow)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query =
				from r in db.Parent.Select(p => new { p.ParentID, Rn = Sql.Window.RowNumber(w => w.OrderByDesc(p.ParentID)) })
				where r.Rn <= 3
				orderby r.Rn
				select new
				{
					r.ParentID,
					r.Rn,
					Children = db.Child
						.Where(c => c.ParentID == (keyByWindow ? r.Rn : r.ParentID))
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				};

			var result = query.ToList();

			// Sql.Window.* is server-side only, so AssertQuery cannot build the expected side.
			var expected = Parent
				.OrderByDescending(p => p.ParentID)
				.Select((p, i) => new { p.ParentID, Rn = i + 1L })
				.Where(r => r.Rn <= 3)
				.Select(r => (r.ParentID, r.Rn, Child
					.Where(c => c.ParentID == (keyByWindow ? r.Rn : r.ParentID))
					.Select(c => c.ChildID)
					.OrderBy(id => id)
					.ToArray()))
				.ToList();

			result
				.Select(r => r.Rn)
				.ShouldBe(expected.Select(r => r.Rn));

			AssertWindowKeyed(result.Select(r => (r.ParentID, r.Rn, r.Children.ToArray())), expected);
		}

		[Test]
		public void CteUnion_NestedKeyedByRowNumber([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query =
				from p in db.Parent
				where p.ParentID <= 3
				select new
				{
					p.ParentID,
					Children = (
						from x in db.Child.Select(c => new { c.ParentID, c.ChildID, Rn = Sql.Window.RowNumber(w => w.OrderBy(c.ChildID)) })
						where x.ParentID == p.ParentID
						select new
						{
							x.ChildID,
							x.Rn,
							GrandChildren = db.GrandChild
								.Where(g => g.ParentID == x.Rn)
								.Select(g => g.GrandChildID)
								.OrderBy(id => id)
								.ToList(),
						})
						.ToList(),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.ParentID)
				.ToList();

			// Sql.Window.* is server-side only, so AssertQuery cannot build the expected side.
			var numbered = Child
				.OrderBy(c => c.ChildID)
				.Select((c, i) => new { c.ParentID, c.ChildID, Rn = i + 1L })
				.ToList();

			var expected = Parent
				.Where(p => p.ParentID <= 3)
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Children = numbered
						.Where(x => x.ParentID == p.ParentID)
						.Select(x => new
						{
							x.ChildID,
							x.Rn,
							GrandChildren = GrandChild
								.Where(g => g.ParentID == x.Rn)
								.Select(g => g.GrandChildID)
								.OrderBy(id => id)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			result
				.Select(r => r.ParentID)
				.ShouldBe(expected.Select(r => r.ParentID));

			for (var i = 0; i < result.Count; i++)
			{
				var actualChildren   = result[i].Children
					.OrderBy(c => c.ChildID)
					.ToList();
				var expectedChildren = expected[i].Children;

				actualChildren
					.Select(c => (c.ChildID, c.Rn))
					.ShouldBe(expectedChildren.Select(c => (c.ChildID, c.Rn)));

				for (var j = 0; j < actualChildren.Count; j++)
				{
					actualChildren[j].GrandChildren
						.ShouldBe(expectedChildren[j].GrandChildren);
				}
			}
		}

		[Test]
		public void CteUnion_KeyedByRank([SupportsAnalyticFunctionsContext] string context, [Values] bool keyByWindow)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query =
				// The buckets are spelled out: an integer division is not one on every database (Oracle, MySQL and ClickHouse
				// divide 1 / 3 to a fraction), and the ranks need ties.
				from r in db.Parent.Select(p => new { p.ParentID, Rank = Sql.Window.Rank(w => w.OrderBy(p.ParentID < 3 ? 0 : p.ParentID < 6 ? 1 : 2)) })
				select new
				{
					r.ParentID,
					r.Rank,
					Children = db.Child
						.Where(c => c.ParentID == (keyByWindow ? r.Rank : r.ParentID))
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				};

			var result = query.ToList();

			// Sql.Window.* is server-side only, so AssertQuery cannot build the expected side.
			var expected = Parent
				.Select(p => new { p.ParentID, Rank = 1L + Parent.Count(o => Bucket(o.ParentID) < Bucket(p.ParentID)) })
				.Select(r => (r.ParentID, r.Rank, Child
					.Where(c => c.ParentID == (keyByWindow ? r.Rank : r.ParentID))
					.Select(c => c.ChildID)
					.OrderBy(id => id)
					.ToArray()));

			AssertWindowKeyed(result.Select(r => (r.ParentID, r.Rank, r.Children.ToArray())), expected);

			static int Bucket(int parentId)
			{
				return parentId < 3 ? 0 : parentId < 6 ? 1 : 2;
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void CteUnion_KeyedBySumOver([SupportsAnalyticFunctionsContext] string context, [Values] bool keyByWindow)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query =
				from r in db.Parent.Select(p => new { p.ParentID, Total = Sql.Window.Sum(p.ParentID, w => w.OrderBy(p.ParentID)) })
				where r.Total <= 10
				select new
				{
					r.ParentID,
					r.Total,
					Children = db.Child
						.Where(c => c.ParentID == (keyByWindow ? r.Total : r.ParentID))
						.Select(c => c.ChildID)
						.OrderBy(id => id)
						.ToList(),
				};

			var result = query.ToList();

			// Sql.Window.* is server-side only, so AssertQuery cannot build the expected side.
			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Total = Parent
						.Where(o => o.ParentID <= p.ParentID)
						.Sum(o => o.ParentID),
				})
				.Where(r => r.Total <= 10)
				.Select(r => (r.ParentID, (long)r.Total, Child
					.Where(c => c.ParentID == (keyByWindow ? r.Total : r.ParentID))
					.Select(c => c.ChildID)
					.OrderBy(id => id)
					.ToArray()));

			AssertWindowKeyed(result.Select(r => (r.ParentID, (long)r.Total, r.Children.ToArray())), expected);
		}

		[Table]
		sealed class NullKeyChild
		{
			[Column, PrimaryKey] public int  Id        { get; set; }
			[Column]             public int? ParentKey { get; set; }
		}

		[Table]
		sealed class NullKeyStringParent
		{
			[Column, PrimaryKey]  public int     Id   { get; set; }
			[Column(Length = 10)] public string? Code { get; set; }
		}

		[Table]
		sealed class NullKeyStringChild
		{
			[Column, PrimaryKey]  public int     Id         { get; set; }
			[Column(Length = 10)] public string? ParentCode { get; set; }
		}

		static void AssertNullKeyed(
			IEnumerable<(int ParentID, int? Key, int?[] Children)> result,
			IEnumerable<(int ParentID, int? Key, int?[] Children)> expected)
		{
			var actualList   = result
				.OrderBy(r => r.ParentID)
				.ToList();
			var expectedList = expected
				.OrderBy(r => r.ParentID)
				.ToList();

			actualList
				.Select(r => (r.ParentID, r.Key))
				.ShouldBe(expectedList.Select(r => (r.ParentID, r.Key)));

			for (var i = 0; i < actualList.Count; i++)
			{
				actualList[i].Children
					.OrderBy(id => id)
					.ShouldBe(expectedList[i].Children.OrderBy(id => id));
			}
		}

		[Test]
		public void CteUnion_NullableParentKey(
			[DataSources(true)] string context,
			[Values(EagerLoadingStrategy.CteUnion, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					p.Value1,
					Children = db.GrandChild
						.Where(g => g.ParentID == p.Value1)
						.Select(g => g.GrandChildID)
						.ToList(),
				})
				.ToList();

			var expected = Parent
				.Select(p => (p.ParentID, p.Value1, GrandChild.Where(g => g.ParentID == p.Value1).Select(g => g.GrandChildID).ToArray()));

			AssertNullKeyed(result.Select(r => (r.ParentID, r.Value1, r.Children.ToArray())), expected);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ActiveIssue(6688, Configuration = TestProvName.AllClickHouse, ErrorMessage = "[*(1, 0)*",
			Details = "ClickHouse LAG over a non-Nullable column returns the type's default (0), not NULL, for the first row, and LAG is not given a toNullable argument when the result type is nullable.")]
		public void CteUnion_NullableWindowKey([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var query =
				from r in db.Parent.Select(p => new { p.ParentID, Prev = Sql.Window.Lag((int?)p.ParentID, w => w.OrderBy(p.ParentID)) })
				orderby r.ParentID
				select new
				{
					r.ParentID,
					r.Prev,
					Children = db.GrandChild
						.Where(g => g.ParentID == r.Prev)
						.Select(g => g.GrandChildID)
						.ToList(),
				};

			var result = query.ToList();

			var ordered  = Parent
				.OrderBy(p => p.ParentID)
				.ToList();
			var expected = ordered
				.Select((p, i) => (p.ParentID, Prev: i == 0 ? null : (int?)ordered[i - 1].ParentID))
				.Select(r => (r.ParentID, r.Prev, GrandChild.Where(g => g.ParentID == r.Prev).Select(g => g.GrandChildID).ToArray()));

			AssertNullKeyed(result.Select(r => (r.ParentID, r.Prev, r.Children.ToArray())), expected);
		}

		[Test]
		public void CteUnion_CompositeParentKeyWithNullMember([DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					p.Value1,
					Children = db.GrandChild
						.Where(g => g.ParentID == p.ParentID && g.ChildID == p.Value1 * 10 + 1)
						.Select(g => g.GrandChildID)
						.ToList(),
				})
				.ToList();

			var expected = Parent
				.Select(p => (p.ParentID, p.Value1, GrandChild.Where(g => g.ParentID == p.ParentID && g.ChildID == p.Value1 * 10 + 1).Select(g => g.GrandChildID).ToArray()));

			AssertNullKeyed(result.Select(r => (r.ParentID, r.Value1, r.Children.ToArray())), expected);
		}

		[Test]
		public void CteUnion_NestedNullableKey([DataSources(true)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Child
				.Where(c => c.ParentID <= 4)
				.Select(c => new
				{
					c.ChildID,
					Parents = db.Parent
						.Where(p => p.ParentID == c.ParentID)
						.Select(p => new
						{
							p.ParentID,
							p.Value1,
							Children = db.GrandChild
								.Where(g => g.ParentID == p.Value1)
								.Select(g => g.GrandChildID)
								.ToList(),
						})
						.ToList(),
				})
				.ToList();

			var expected = Child
				.Where(c => c.ParentID <= 4)
				.Select(c => new
				{
					c.ChildID,
					Parents = Parent
						.Where(p => p.ParentID == c.ParentID)
						.Select(p => (p.ParentID, p.Value1, GrandChild.Where(g => g.ParentID == p.Value1).Select(g => g.GrandChildID).ToArray()))
						.ToList(),
				})
				.OrderBy(c => c.ChildID)
				.ToList();

			var actual = result
				.OrderBy(c => c.ChildID)
				.ToList();

			actual
				.Select(c => c.ChildID)
				.ShouldBe(expected.Select(c => c.ChildID));

			for (var i = 0; i < actual.Count; i++)
			{
				AssertNullKeyed(actual[i].Parents.Select(p => (p.ParentID, p.Value1, p.Children.ToArray())), expected[i].Parents);
			}
		}

		[Test]
		public void CteUnion_NullParentKeyMatchesNullChildKey(
			[DataSources(true)] string context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls,
			[Values] EagerLoadingStrategy strategy)
		{
			// Parent.Value1 holds two NULLs: under LikeClr each of those parents gets the NULL-keyed children, and gets them once.
			NullKeyChild[] children =
			[
				new() { Id = 10, ParentKey = 1    },
				new() { Id = 11, ParentKey = null },
				new() { Id = 12, ParentKey = null },
				new() { Id = 13, ParentKey = 3    },
			];

			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseCompareNulls(compareNulls));

			using var tChild = db.CreateLocalTable(children);

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					p.Value1,
					Children = tChild
						.Where(c => c.ParentKey == p.Value1)
						.Select(c => (int?)c.Id)
						.ToList(),
				})
				.ToList();

			// CompareNulls.LikeClr matches a NULL parent key to the NULL child keys, as in C#; LikeSql matches nothing.
			var expected = Parent
				.Select(p => (p.ParentID, p.Value1, children
					.Where(c => compareNulls == CompareNulls.LikeClr ? c.ParentKey == p.Value1 : c.ParentKey != null && c.ParentKey == p.Value1)
					.Select(c => (int?)c.Id)
					.ToArray()));

			AssertNullKeyed(result.Select(r => (r.ParentID, r.Value1, r.Children.ToArray())), expected);
		}

		// HANA's LATERAL only correlates to a base-table field, and KeyedQuery's correlates to the literal VALUES key set
		// (linq2db#5940).
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		public void KeyedQuery_NullStringParentKeyWithTake(
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls,
			[Values] EagerLoadingStrategy strategy)
		{
			NullKeyStringParent[] parents =
			[
				new() { Id = 1, Code = "a"  },
				new() { Id = 2, Code = null },
				new() { Id = 3, Code = "c"  },
				new() { Id = 4, Code = null },
			];

			NullKeyStringChild[] children =
			[
				new() { Id = 10, ParentCode = "a"  },
				new() { Id = 11, ParentCode = "a"  },
				new() { Id = 12, ParentCode = "a"  },
				new() { Id = 20, ParentCode = null },
				new() { Id = 21, ParentCode = null },
				new() { Id = 22, ParentCode = null },
				new() { Id = 30, ParentCode = "c"  },
			];

			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseCompareNulls(compareNulls));

			using var tParent = db.CreateLocalTable(parents);
			using var tChild  = db.CreateLocalTable(children);

			// A per-parent Take keeps KeyedQuery on the VALUES key source even for a plain equality.
			var result = tParent
				.Select(p => new
				{
					p.Id,
					p.Code,
					Children = tChild
						.Where(c => c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.Take(2)
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = parents
				.Select(p => new
				{
					p.Id,
					p.Code,
					Children = children
						.Where(c => compareNulls == CompareNulls.LikeClr ? c.ParentCode == p.Code : c.ParentCode != null && c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.Take(2)
						.Select(c => new { c.Id })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => (r.Id, r.Code))
				.ShouldBe(expected.Select(r => (r.Id, r.Code)));

			for (var i = 0; i < result.Count; i++)
			{
				result[i].Children
					.OrderBy(c => c.Id)
					.ShouldBe(expected[i].Children);
			}
		}

		// HANA refuses the parent key read inside the LATERAL that takes each parent's children: KeyedQuery's LATERAL
		// correlates to the literal VALUES key set (linq2db#5940), and CteUnion's projects the outer key column.
		// MariaDB, Firebird 3, Informix, Oracle 11 and ClickHouse build KeyedQuery's VALUES key set as a UNION ALL of SELECTs,
		// and rendering it for this shape fails in BuildValuesAsSelectsUnion with or without a NULL key: a row of the key set
		// holds more values than the set has fields (linq2db#6690).
		[Test]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "correlated projection in LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.CteUnion)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "correlated projection in LATERAL",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.CteUnion)]
		[ThrowsForProvider(typeof(IndexOutOfRangeException), TestProvName.AllMariaDB, ProviderName.InformixDB2,
			ErrorMessage = "Index was outside the bounds of the array",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider(typeof(ArgumentOutOfRangeException), ProviderName.Firebird3, TestProvName.AllOracle11, TestProvName.AllClickHouse,
			ErrorMessage = "Index was out of range",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one
		// table or query".
		public void KeyedQuery_NullStringParentKeyReadInChild(
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls,
			[Values] EagerLoadingStrategy strategy)
		{
			NullKeyStringParent[] parents =
			[
				new() { Id = 1, Code = "a"  },
				new() { Id = 2, Code = null },
				new() { Id = 3, Code = "c"  },
				new() { Id = 4, Code = null },
			];

			NullKeyStringChild[] children =
			[
				new() { Id = 10, ParentCode = "a"  },
				new() { Id = 11, ParentCode = "a"  },
				new() { Id = 12, ParentCode = "a"  },
				new() { Id = 20, ParentCode = null },
				new() { Id = 21, ParentCode = null },
				new() { Id = 22, ParentCode = null },
				new() { Id = 30, ParentCode = "c"  },
			];

			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseCompareNulls(compareNulls));

			using var tParent = db.CreateLocalTable(parents);
			using var tChild  = db.CreateLocalTable(children);

			// The same with the parent key read in the child projection.
			var result = tParent
				.Select(p => new
				{
					p.Id,
					p.Code,
					Children = tChild
						.Where(c => c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.Take(2)
						.Select(c => new { c.Id, p.Code })
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = parents
				.Select(p => new
				{
					p.Id,
					p.Code,
					Children = children
						.Where(c => compareNulls == CompareNulls.LikeClr ? c.ParentCode == p.Code : c.ParentCode != null && c.ParentCode == p.Code)
						.OrderBy(c => c.Id)
						.Take(2)
						.Select(c => new { c.Id, p.Code })
						.ToList(),
				})
				.ToList();

			result
				.Select(r => (r.Id, r.Code))
				.ShouldBe(expected.Select(r => (r.Id, r.Code)));

			for (var i = 0; i < result.Count; i++)
			{
				result[i].Children
					.OrderBy(c => c.Id)
					.ShouldBe(expected[i].Children);
			}
		}

		// Native Access fails on the KeyedQuery fallback of a correlated collection: "Query input must contain at least one table or query".
		[Test]
		public void KeyedQuery_NullParentKeyNonNullableChildKey(
			[DataSources(true, TestProvName.AllNativeAccess)] string context,
			[Values(CompareNulls.LikeClr, CompareNulls.LikeSql)] CompareNulls compareNulls,
			[Values] EagerLoadingStrategy strategy,
			[Values] bool orKeyIsNull)
		{
			using var db = GetDataContext(context, o => o
				.UseDefaultEagerLoadingStrategy(strategy)
				.UseCompareNulls(compareNulls));

			// Child.ParentID is not nullable: `c.ParentID == p.Value1` matches nothing for a NULL parent key, while
			// `|| p.Value1 == null` matches every child for it.
			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					p.Value1,
					Children = db.Child
						.Where(c => c.ParentID == p.Value1 || orKeyIsNull && p.Value1 == null)
						.Select(c => (int?)c.ChildID)
						.ToList(),
				})
				.ToList();

			var expected = Parent
				.Select(p => (p.ParentID, p.Value1, Child
					.Where(c => c.ParentID == p.Value1 || orKeyIsNull && p.Value1 == null)
					.Select(c => (int?)c.ChildID)
					.ToArray()));

			AssertNullKeyed(result.Select(r => (r.ParentID, r.Value1, r.Children.ToArray())), expected);
		}
	}
}
