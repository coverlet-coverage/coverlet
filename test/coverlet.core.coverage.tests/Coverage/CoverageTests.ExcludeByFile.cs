// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Coverlet.Core;
using Coverlet.Core.CoverageSamples.Tests;
using Coverlet.Core.Instrumentation;
using Coverlet.Core.Tests;
using Coverlet.Tests.Utils;
using Xunit;

namespace Coverlet.CoreCoverage.Tests
{
  public partial class CoverageTests
  {
    // The static and instance constructors of the sample classes contain sequence points (and branches) from both a regular
    // source file and an excluded one. Which file comes first depends on the order in which the compiler receives the files,
    // so both situations are tested: nothing from the excluded file may be reported, and everything from the regular file must.

    [Fact]
    public void ExcludeByFile_ConstructorsCombiningFieldInitializers_RegularFileFirst()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<WorkerWithRegularFileFirst>(async instance =>
              {
                await Task.CompletedTask;
                Assert.NotEqual(0, (int)instance.Test());
              }, persistPrepareResultToFile: pathSerialize[0], excludeSourceFiles: ["**/Instrumentation.ExcludeByFile.*.g.cs"]);

          return 0;

        }, [path]);

        AssertOnlyRegularFileIsReported(path, "Instrumentation.ExcludeByFile.1.Worker.cs", "Instrumentation.ExcludeByFile.2.Worker.g.cs",
          "Coverlet.Core.CoverageSamples.Tests.WorkerWithRegularFileFirst", [9, 10]);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void ExcludeByFile_ConstructorsCombiningFieldInitializers_GeneratedFileFirst()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<WorkerWithGeneratedFileFirst>(async instance =>
              {
                await Task.CompletedTask;
                Assert.NotEqual(0, (int)instance.Test());
              }, persistPrepareResultToFile: pathSerialize[0], excludeSourceFiles: ["**/Instrumentation.ExcludeByFile.*.g.cs"]);

          return 0;

        }, [path]);

        AssertOnlyRegularFileIsReported(path, "Instrumentation.ExcludeByFile.4.Worker.cs", "Instrumentation.ExcludeByFile.3.Worker.g.cs",
          "Coverlet.Core.CoverageSamples.Tests.WorkerWithGeneratedFileFirst", [8, 9]);
      }
      finally
      {
        File.Delete(path);
      }
    }

    private static void AssertOnlyRegularFileIsReported(string resultPath, string regularFile, string excludedFile, string className, int[] initializerLines)
    {
      CoverageResult result = TestInstrumentationHelper.GetCoverageResult(resultPath);

      string[] documents = result.InstrumentedResults.SelectMany(instrumenterResult => instrumenterResult.Documents.Keys).Select(Path.GetFileName).ToArray();
      Assert.DoesNotContain(excludedFile, documents);
      Assert.Contains(regularFile, documents);

      Document document = result.Document(regularFile);
      Assert.Contains(document.Lines.Values, line => line.Method.EndsWith("::.cctor()", StringComparison.Ordinal));
      Assert.Contains(document.Lines.Values, line => line.Method.EndsWith("::.ctor()", StringComparison.Ordinal));

      int[] lines = document.Lines.Where(x => x.Value.Class == className).Select(x => x.Value.Number).ToArray();
      // The hand-written initializers must be instrumented explicitly, they cannot be derived from the result itself.
      Assert.All(initializerLines, number => Assert.Contains(number, lines));
      document.AssertLinesCovered(BuildConfiguration.Debug | BuildConfiguration.Release, lines);
    }

    [Fact]
    public void ExcludeByFile_BranchDestinationInExcludedFile_KeepsBranchesOfRegularFile()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<BranchIntoExcludedFile>(async instance =>
              {
                await Task.CompletedTask;
                Assert.Equal(2, (int)instance.Test(1));
              }, persistPrepareResultToFile: pathSerialize[0], excludeSourceFiles: ["**/Instrumentation.ExcludeByFile.5.Mapped.g.cs"]);

          return 0;

        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        string[] documents = result.InstrumentedResults.SelectMany(instrumenterResult => instrumenterResult.Documents.Keys).Select(Path.GetFileName).ToArray();
        Assert.DoesNotContain("Instrumentation.ExcludeByFile.5.Mapped.g.cs", documents);

        Document document = result.Document("Instrumentation.ExcludeByFile.5.LineDirective.cs");

        // The if statement lives in the regular file, only its body is mapped to the excluded file: both branch paths must be reported.
        Assert.Equal(2, document.Branches.Count(branch => branch.Key.Line == 11));
        document.AssertBranchesCovered(BuildConfiguration.Debug | BuildConfiguration.Release, (11, 0, 1), (11, 1, 0));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void ExcludeByFile_ConditionInExcludedFile_ReportsOnlyLinesOfRegularFile()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<ConditionInExcludedFile>(async instance =>
              {
                await Task.CompletedTask;
                Assert.Equal(2, (int)instance.Test(1));
              }, persistPrepareResultToFile: pathSerialize[0], excludeSourceFiles: ["**/Instrumentation.ExcludeByFile.6.Mapped.g.cs"]);

          return 0;

        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        string[] documents = result.InstrumentedResults.SelectMany(instrumenterResult => instrumenterResult.Documents.Keys).Select(Path.GetFileName).ToArray();
        Assert.DoesNotContain("Instrumentation.ExcludeByFile.6.Mapped.g.cs", documents);

        // The branch belongs to the excluded file, so it is not reported, while the lines of the regular file still are.
        Document document = result.Document("Instrumentation.ExcludeByFile.6.ConditionInExcludedFile.cs");
        Assert.Empty(document.Branches);
        document.AssertLinesCovered(BuildConfiguration.Debug | BuildConfiguration.Release, 14, 17);
      }
      finally
      {
        File.Delete(path);
      }
    }
  }
}
