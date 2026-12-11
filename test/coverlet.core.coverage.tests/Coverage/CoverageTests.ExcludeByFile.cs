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
          "Coverlet.Core.CoverageSamples.Tests.WorkerWithRegularFileFirst");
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
          "Coverlet.Core.CoverageSamples.Tests.WorkerWithGeneratedFileFirst");
      }
      finally
      {
        File.Delete(path);
      }
    }

    private static void AssertOnlyRegularFileIsReported(string resultPath, string regularFile, string excludedFile, string className)
    {
      CoverageResult result = TestInstrumentationHelper.GetCoverageResult(resultPath);

      string[] documents = result.InstrumentedResults.SelectMany(instrumenterResult => instrumenterResult.Documents.Keys).Select(Path.GetFileName).ToArray();
      Assert.DoesNotContain(excludedFile, documents);
      Assert.Contains(regularFile, documents);

      Document document = result.Document(regularFile);
      Assert.Contains(document.Lines.Values, line => line.Method.EndsWith("::.cctor()", StringComparison.Ordinal));
      Assert.Contains(document.Lines.Values, line => line.Method.EndsWith("::.ctor()", StringComparison.Ordinal));

      int[] lines = document.Lines.Where(x => x.Value.Class == className).Select(x => x.Value.Number).ToArray();
      document.AssertLinesCovered(BuildConfiguration.Debug, lines);
    }
  }
}
