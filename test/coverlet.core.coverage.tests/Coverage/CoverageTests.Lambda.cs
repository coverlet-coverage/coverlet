// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.IO;
using System.Threading.Tasks;
using Coverlet.Core;
using Coverlet.Core.CoverageSamples.Tests;
using Coverlet.Core.Tests;
using Coverlet.Tests.Utils;
using Xunit;

namespace Coverlet.CoreCoverage.Tests
{
  public partial class CoverageTests
  {
    [Fact]
    public void Lambda_Issue343()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Lambda_Issue343>(async instance =>
                  {
                    instance.InvokeAnonymous_Test();
                    await (Task<bool>)instance.InvokeAnonymousAsync_Test();
                  }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path)
        .Document("Instrumentation.Lambda.cs")
        .AssertLinesCoveredAllBut(BuildConfiguration.Debug, 24, 52)
        .AssertBranchesCovered(BuildConfiguration.Debug,
        // Expected branches
        (23, 0, 0),
        (23, 1, 1),
        (51, 0, 0),
        (51, 1, 1)
        );
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void AsyncAwait_Issue_730()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Issue_730>(async instance =>
                  {
                    await (Task)instance.Invoke();
                  },
                  persistPrepareResultToFile: pathSerialize[0]);

          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path)
        .Document("Instrumentation.Lambda.cs")
        .AssertLinesCovered(BuildConfiguration.Debug, (73, 1), (74, 1), (75, 101), (76, 1), (77, 1))
        .ExpectedTotalNumberOfBranches(BuildConfiguration.Debug, 0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Lambda_Issue760()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Issue_760>(async instance =>
                  {
                    await (Task)instance.If();
                    await (Task)instance.Foreach();
                  },
                  persistPrepareResultToFile: pathSerialize[0]);

          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path)
        .Document("Instrumentation.Lambda.cs")
        .AssertLinesCoveredFromTo(BuildConfiguration.Debug, 83, 92)
        .AssertLinesCoveredFromTo(BuildConfiguration.Debug, 95, 104);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue_1056()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Issue_1056>(instance =>
                  {
                    instance.T1();
                    return Task.CompletedTask;
                  },
                  persistPrepareResultToFile: pathSerialize[0]);

          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path)
        .Document("Instrumentation.Lambda.cs")
        .AssertLinesCoveredFromTo(BuildConfiguration.Debug, 110, 119)
        .AssertLinesCoveredFromTo(BuildConfiguration.Debug, 122, 124)
        .AssertLinesCoveredFromTo(BuildConfiguration.Debug, 127, 129)
        .AssertLinesCoveredFromTo(BuildConfiguration.Debug, 131, 131)
        .AssertLinesCovered(BuildConfiguration.Debug, (110, 1), (111, 2), (112, 2), (113, 2), (114, 2), (115, 2), (116, 2), (117, 2), (118, 2), (119, 1),
                            (122, 2), (123, 2), (124, 2),
                            (127, 2), (128, 2), (129, 2),
                            (131, 4));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue_1447()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Issue_1447>(instance =>
            {
              instance.Query1();
              instance.Query2();
              return Task.CompletedTask;
            },
            persistPrepareResultToFile: pathSerialize[0]);

          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path).GenerateReport(show: true)
          .Document("Instrumentation.Lambda.cs")
          .AssertLinesCovered((138, 1), (143, 1))
          .ExpectedTotalNumberOfBranches(0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue_1937()
    {
      // Regression test: the compiler-generated delegate-cache null-check branch (brtrue.s on the
      // <>9__ cached-lambda field) must NOT appear as a phantom branch in coverage results.
      // Only the real user-code `if` branch inside the lambda (line 160) should be reported,
      // with both paths hit: ordinal 0 (false/fall-through, "other" input) and
      // ordinal 1 (true/taken, "prefix_test" input).
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Issue_1937>(instance =>
            {
              instance.Test();
              return Task.CompletedTask;
            },
            persistPrepareResultToFile: pathSerialize[0]);

          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path)
          .Document("Instrumentation.Lambda.cs")
          // Exactly one branch point: the user-code `if` on line 160.
          // No phantom branch from the compiler-generated delegate-cache null-check.
          .ExpectedTotalNumberOfBranches(BuildConfiguration.Debug, 1)
          // Both paths of the `if` must be hit exactly once.
          .AssertBranchesCovered(BuildConfiguration.Debug, (160, 0, 1), (160, 1, 1));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue_2070()
    {
      // Regression test: the delegate-cache check of a capturing lambda (ldfld on the <>9__ field
      // of its display class) must not be reported, while the short-circuit paths of the predicate are.
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          CoveragePrepareResult coveragePrepareResult = await TestInstrumentationHelper.Run<Issue_2070>(instance =>
            {
              instance.Test();
              return Task.CompletedTask;
            },
            persistPrepareResultToFile: pathSerialize[0]);

          return 0;
        }, [path]);

        TestInstrumentationHelper.GetCoverageResult(path)
          .Document("Instrumentation.Lambda.cs")
          // The `for` on line 182 and the `&&` on line 185.
          // No branch for the delegate-cache check on line 184.
          .ExpectedTotalNumberOfBranches(2)
          // Predicate: the first condition holds for two elements and fails for one.
          .AssertBranchesCovered((182, 0, 1), (182, 1, 1), (185, 0, 2), (185, 1, 1));
      }
      finally
      {
        File.Delete(path);
      }
    }
  }
}
