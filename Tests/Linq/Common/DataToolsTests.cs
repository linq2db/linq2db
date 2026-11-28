using System.Globalization;
using System.Text;

using LinqToDB.Internal.DataProvider;

using NUnit.Framework;

namespace Tests.Common
{
	[TestFixture]
	public class DataToolsTests
	{
		static readonly object?[] _convertStringToSqlTestData =
		{
			new object?[] { ""        , null   , null, "''"                                               },
			new object?[] { ""        , "START", null, "START''"                                          },
			new object?[] { "test"    , null   , null, "'test'"                                           },
			new object?[] { "test"    , "START", null, "START'test'"                                      },
			new object?[] { "\0"      , null   , null, "chr(0)"                                           },
			new object?[] { "\0"      , "START", null, "chr(0)"                                           },
			new object?[] { "'"       , null   , null, "''''"                                             },
			new object?[] { "'"       , "START", null, "START''''"                                        },
			new object?[] { "te\0st"  , null   , null, "'te' & chr(0) & 'st'"                             },
			new object?[] { "te\0st"  , "START", null, "START'te' & chr(0) & START'st'"                   },
			new object?[] { "te'st"   , null   , null, "'te''st'"                                         },
			new object?[] { "te'st"   , "START", null, "START'te''st'"                                    },
			new object?[] { "te\0\0st", null   , null, "'te' & chr(0) & chr(0) & 'st'"                    },
			new object?[] { "te\0\0st", "START", null, "START'te' & chr(0) & chr(0) & START'st'"          },
			new object?[] { "te''st"  , null   , null, "'te''''st'"                                       },
			new object?[] { "te''st"  , "START", null, "START'te''''st'"                                  },
			new object?[] { "te\0"    , null   , null, "'te' & chr(0)"                                    },
			new object?[] { "te\0"    , "START", null, "START'te' & chr(0)"                               },
			new object?[] { "te'"     , null   , null, "'te'''"                                           },
			new object?[] { "te'"     , "START", null, "START'te'''"                                      },
			new object?[] { "\0st"    , null   , null, "chr(0) & 'st'"                                    },
			new object?[] { "\0st"    , "START", null, "chr(0) & START'st'"                               },
			new object?[] { "'te"     , null   , null, "'''te'"                                           },
			new object?[] { "'te"     , "START", null, "START'''te'"                                      },
			new object?[] { "\0\0"    , null   , null, "chr(0) & chr(0)"                                  },
			new object?[] { "\0\0"    , "START", null, "chr(0) & chr(0)"                                  },
			new object?[] { "''"      , null   , null, "''''''"                                           },
			new object?[] { "''"      , "START", null, "START''''''"                                      },
			new object?[] { "\0'\0'\0", null   , null, "chr(0) & '''' & chr(0) & '''' & chr(0)"           },
			new object?[] { "\0'\0'\0", "START", null, "chr(0) & START'''' & chr(0) & START'''' & chr(0)" },

			new object?[] { "\r"      , null   , new[] { '\r', '\n' }, "chr(13)"                                   },
			new object?[] { "\n"      , "START", new[] { '\r', '\n' }, "chr(10)"                                   },
			new object?[] { "te\rst"  , null   , new[] { '\r', '\n' }, "'te' & chr(13) & 'st'"                     },
			new object?[] { "te\nst"  , "START", new[] { '\r', '\n' }, "START'te' & chr(10) & START'st'"           },
			new object?[] { "te\r\nst", null   , new[] { '\r', '\n' }, "'te' & chr(13) & chr(10) & 'st'"           },
			new object?[] { "te\n\rst", "START", new[] { '\r', '\n' }, "START'te' & chr(10) & chr(13) & START'st'" },
			new object?[] { "te\r"    , null   , new[] { '\r', '\n' }, "'te' & chr(13)"                            },
			new object?[] { "te\n"    , "START", new[] { '\r', '\n' }, "START'te' & chr(10)"                       },
			new object?[] { "\rst"    , null   , new[] { '\r', '\n' }, "chr(13) & 'st'"                            },
			new object?[] { "\nst"    , "START", new[] { '\r', '\n' }, "chr(10) & START'st'"                       },
			new object?[] { "\0\r\0"  , null   , new[] { '\r', '\n' }, "chr(0) & chr(13) & chr(0)"                 },
			new object?[] { "\0\n\0"  , "START", new[] { '\r', '\n' }, "chr(0) & chr(10) & chr(0)"                 },
			new object?[] { "'\r'"    , null   , new[] { '\r', '\n' }, "'''' & chr(13) & ''''"                     },
			new object?[] { "'\n'"    , "START", new[] { '\r', '\n' }, "START'''' & chr(10) & START''''"           },
		};

		private static readonly object?[] _escapeUnterminatedBracketTestData =
		{
			new object?[] { "["      , "[[]"      },
			new object?[] { "[0]"    , "[0]"      },
			new object?[] { "[0-9]"  , "[0-9]"    },
			new object?[] { ""       , ""         },
			new object?[] { null     , null       },
			new object?[] { "[6"     , "[[]6"     },
			new object?[] { "6["     , "6[[]"     },
			new object?[] { "6[5]"   , "6[5]"     },
			new object?[] { "[4]6[5]", "[4]6[5]"  },
			new object?[] { "[4]6[5" , "[4]6[[]5" },
			new object?[] { "[[]"    , "[[]"      }
		};

		[TestCaseSource(nameof(_escapeUnterminatedBracketTestData))]
		public void EscapeUnterminatedBracket(string testString, string expectedResult)
		{
#pragma warning disable CS0618 // obsolete: kept public, its behaviour is pinned here
			Assert.That(DataTools.EscapeUnterminatedBracket(testString), Is.EqualTo(expectedResult));
#pragma warning restore CS0618
		}

		[TestCaseSource(nameof(_convertStringToSqlTestData))]
		public void ConvertStringToSql(string testString, string startPrefix, char[] extraEscapes, string expected)
		{
			var sb = new StringBuilder();

			DataTools.ConvertStringToSql(
				sb,
				"&",
				startPrefix,
				(strb, c) => strb.AppendFormat("chr({0})", c.ToString(CultureInfo.InvariantCulture)),
				testString,
				extraEscapes);

			Assert.That(sb.ToString(), Is.EqualTo(expected));
		}
	}
}
