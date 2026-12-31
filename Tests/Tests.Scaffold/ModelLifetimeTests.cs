using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

using LinqToDB.Scaffold;

using NUnit.Framework;

using Shouldly;

using Tests.Scaffold.Harness;

using static Tests.Scaffold.Harness.TestSchema;

namespace Tests.Scaffold
{
	[TestFixture]
	public sealed class ModelLifetimeTests
	{
		sealed class ModelTracker : ScaffoldInterceptors
		{
			public List<WeakReference> Models { get; } = [];

			public override void AfterSourceCodeGenerated(FinalDataModel model)
			{
				foreach (var entity in model.Entities)
				{
					Models.Add(new(entity.Class));

					foreach (var column in entity.Columns)
						Models.Add(new(column.Property));
				}
			}
		}

		[Test]
		public void ModelIsCollectedAfterGeneration([Values] ScaffoldLanguage language)
		{
			var models = Generate(language);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			// two classes with two columns each
			models.Count.ShouldBe(6);
			models
				.Count(static m => m.IsAlive)
				.ShouldBe(0);
		}

		// separate frame: debug build keeps locals alive till the end of method
		[MethodImpl(MethodImplOptions.NoInlining)]
		static List<WeakReference> Generate(ScaffoldLanguage language)
		{
			var tracker = new ModelTracker();
			var schema  = ProviderProfile.SQLite.CreateSchema();

			schema.AddTable("Parent", [Col("Id", "int"), Col("Name", "text")], primaryKey: ["Id"]);
			schema.AddTable("Child" , [Col("Id", "int"), Col("ParentId", "int")], primaryKey: ["Id"]);

			Generator.Generate(
				$"{nameof(ModelLifetimeTests)}_{language}",
				language,
				ProviderProfile.SQLite,
				schema,
				static options => options.DataModel.GenerateIEquatable = true,
				tracker);

			return tracker.Models;
		}
	}
}
