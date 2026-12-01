// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Coverlet.Core;
using Coverlet.Core.CoverageSamples.Tests;
using Coverlet.Core.Tests;
using Coverlet.Tests.Utils;
using Xunit;

namespace Coverlet.CoreCoverage.Tests
{
  public partial class CoverageTests : ExternalProcessExecutionTest
  {
    [Fact]
    public void Issue2080_StringSwitch_AfterNullCheck_DoesNotReportImpossibleBranch()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2080>(instance =>
          {
            Assert.Equal(0, (int)instance.Classify(null));
            Assert.Equal(1, (int)instance.Classify(""));
            Assert.Equal(2, (int)instance.Classify("a"));
            Assert.Equal(3, (int)instance.Classify("x"));
            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        var method = TestInstrumentationHelper.GetCoverageResult(path)
          .Document("Instrumentation.BranchCoverageIssues.cs")
          .Method("System.Int32 Coverlet.Core.CoverageSamples.Tests.Issue2080::Classify(System.String)");

        Assert.Equal(6, method.Branches.Count);
        Assert.All(method.Branches.Values, branch => Assert.True(branch.Hits > 0));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2081_CachedDelegatesAtFactoryEntry_AreNotReportedAsBranches()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2081>(instance =>
          {
            Type sampleType = instance.GetType();
            Func<int> lambda = (Func<int>)sampleType.GetMethod(nameof(Issue2081.CreateLambda)).Invoke(null, null);
            Assert.Equal(42, lambda());

            Action methodGroup = (Action)sampleType.GetMethod(nameof(Issue2081.CreateMethodGroup)).Invoke(null, null);
            methodGroup();

            Func<int> genericLambda = (Func<int>)sampleType
              .GetMethod(nameof(Issue2081.CreateGenericLambda))
              .MakeGenericMethod(typeof(int))
              .Invoke(null, null);
            Assert.Equal(0, genericLambda());

            Func<int, int> genericMethodGroup = (Func<int, int>)sampleType
              .GetMethod(nameof(Issue2081.CreateGenericMethodGroup))
              .MakeGenericMethod(typeof(int))
              .Invoke(null, null);
            Assert.Equal(42, genericMethodGroup(42));

            Func<int, int> genericLocalFunctionMethodGroup = (Func<int, int>)sampleType
              .GetMethod(nameof(Issue2081.CreateGenericLocalFunctionMethodGroup))
              .MakeGenericMethod(typeof(int))
              .Invoke(null, null);
            Assert.Equal(42, genericLocalFunctionMethodGroup(42));

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        string[] factoryMethods =
        [
          nameof(Issue2081.CreateLambda),
          nameof(Issue2081.CreateMethodGroup),
          nameof(Issue2081.CreateGenericLambda),
          nameof(Issue2081.CreateGenericMethodGroup),
          nameof(Issue2081.CreateGenericLocalFunctionMethodGroup)
        ];
        var branches = TestInstrumentationHelper.GetCoverageResult(path)
          .Document("Instrumentation.BranchCoverageIssues.cs")
          .Branches.Values
          .Where(branch => factoryMethods.Any(method => branch.Method.Contains($"::{method}", StringComparison.Ordinal)));

        Assert.Empty(branches);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2084_MergingOverflowingPositiveHitCounts_PreservesCoverage()
    {
      var result = new CoverageResult
      {
        Modules = CreateIssue2084Modules(int.MaxValue, 1 << 30, 1 << 30, 1)
      };

      result.Merge(CreateIssue2084Modules(1, 1 << 30, 1 << 30, 1));

      Method method = result.Modules["Repro.dll"]["Repro.cs"]["Program"]["Count"];
      Assert.Equal(int.MaxValue, method.Lines[21]);
      Assert.Equal(int.MaxValue, method.Lines[23]);
      Assert.Equal(int.MaxValue, method.Branches.Single(branch => branch.Path == 1).Hits);
      Assert.Equal(100, CoverageSummary.CalculateLineCoverage(result.Modules).Percent);
      Assert.Equal(100, CoverageSummary.CalculateBranchCoverage(result.Modules).Percent);
    }

    [Fact]
    public void Issue2087_DebugAssertWithInterpolatedMessage_HasNoFormattingBranch()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2087>(instance =>
          {
            Assert.Equal(42, (int)instance.Check(42));
            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        var method = TestInstrumentationHelper.GetCoverageResult(path)
          .Document("Instrumentation.BranchCoverageIssues.cs")
          .Method("System.Int32 Coverlet.Core.CoverageSamples.Tests.Issue2087::Check(System.Int32)");

        method.AssertLinesCovered(BuildConfiguration.Debug, (41, 1));
        method.ExpectedTotalNumberOfBranches(0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2082_TaskReturningDisposeAsync_DoesNotReportDisposalGuard()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2082>(async instance =>
          {
            InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunAsync());
            Assert.Equal("Task disposal", exception.Message);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunWithDecisionAsync(true));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunWithDecisionAsync(false));
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        var document = result.Document("Instrumentation.BranchCoverageIssues.cs");
        Assert.Contains(document.Lines.Values, line => line.Method.Contains("<RunAsync>", StringComparison.Ordinal) && line.Hits > 0);
        Assert.DoesNotContain(document.Branches.Values, branch => branch.Method.Contains("<RunAsync>", StringComparison.Ordinal));
        AssertReportedBranchCoverageIsComplete(result, "<RunAsync>");
        var decisions = document.Branches.Values.Where(branch => branch.Method.Contains("<RunWithDecisionAsync>", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, decisions.Length);
        Assert.All(decisions, branch => Assert.True(branch.Hits > 0));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2086_GenericResource_DoesNotReportDisposalGuard()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2086>(async instance =>
          {
            InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunAsync());
            Assert.Equal("Generic disposal", exception.Message);
            InvalidOperationException valueException = await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunValueTypeAsync());
            Assert.Equal("Value disposal", valueException.Message);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunWithDecisionAsync(true));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunWithDecisionAsync(false));
            await (Task)instance.RunUserNullCheckAsync(false);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunUserNullCheckAsync(true));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunClassConstrainedAsync());
            await (Task)instance.RunCatchThenNullCheckAsync(false);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task)instance.RunCatchThenNullCheckAsync(true));
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        var document = result.Document("Instrumentation.BranchCoverageIssues.cs");
        Assert.Contains(document.Lines.Values, line => line.Method.Contains("<RunGenericAsync>", StringComparison.Ordinal) && line.Hits > 0);
        Assert.DoesNotContain(document.Branches.Values, branch => branch.Method.Contains("<RunGenericAsync>", StringComparison.Ordinal));
        AssertReportedBranchCoverageIsComplete(result, "<RunGenericAsync>");
        var decisions = document.Branches.Values.Where(branch => branch.Method.Contains("<RunGenericWithDecisionAsync>", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, decisions.Length);
        Assert.All(decisions, branch => Assert.True(branch.Hits > 0));
        var userNullCheck = document.Branches.Values.Where(branch => branch.Method.Contains("<UserNullCheckAsync>", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, userNullCheck.Length);
        Assert.All(userNullCheck, branch => Assert.True(branch.Hits > 0));
        Assert.DoesNotContain(document.Branches.Values, branch => branch.Method.Contains("<RunClassConstrainedAsync>", StringComparison.Ordinal));
        AssertReportedBranchCoverageIsComplete(result, "<RunClassConstrainedAsync>");
        var catchThenNullCheck = document.Branches.Values.Where(branch => branch.Method.Contains("<CatchThenNullCheckAsync>", StringComparison.Ordinal) && branch.Number == 123).ToArray();
        Assert.Equal(2, catchThenNullCheck.Length);
        Assert.All(catchThenNullCheck, branch => Assert.True(branch.Hits > 0));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2077_AsyncLambdaAwaitUsingReturn_DoesNotReportReturnStateBranch()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2077>(async instance =>
          {
            Assert.Equal(1, await (Task<int>)instance.RunAsync(false));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task<int>)instance.RunAsync(true));
            Assert.Equal(1, await (Task<int>)instance.RunNamedAsync(false));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task<int>)instance.RunNamedAsync(true));
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        var document = result.Document("Instrumentation.BranchCoverageIssues.cs");
        foreach (string stateMachine in new[] { "<RunAsync>b__0", "<RunNamedAsync>" })
        {
          var decisions = document.Branches.Values.Where(branch => branch.Method.Contains(stateMachine, StringComparison.Ordinal)).ToArray();
          Assert.Equal(2, decisions.Length);
          Assert.All(decisions, branch => Assert.True(branch.Hits > 0));
          AssertReportedBranchCoverageIsComplete(result, stateMachine, expectedBranches: 2);
        }
      }
      finally
      {
        File.Delete(path);
      }
    }

    private static void AssertReportedBranchCoverageIsComplete(CoverageResult result, string stateMachineName, int expectedBranches = 0)
    {
      Method method = result.Modules.Values
        .SelectMany(module => module.Values)
        .SelectMany(document => document.Values)
        .SelectMany(methods => methods)
        .Single(entry => entry.Key.Contains(stateMachineName, StringComparison.Ordinal))
        .Value;

      Assert.Equal(expectedBranches, method.Branches.Count);
      Assert.Equal(100, CoverageSummary.CalculateBranchCoverage(method.Branches).Percent);
    }

    private static Modules CreateIssue2084Modules(int headerLineHits, int bodyLineHits, int loopBranchHits, int exitBranchHits)
    {
      var method = new Method
      {
        Lines = new Lines
        {
          [21] = headerLineHits,
          [23] = bodyLineHits
        },
        Branches =
        [
          new BranchInfo { Line = 21, Offset = 16, EndOffset = 6, Path = 1, Ordinal = 1, Hits = loopBranchHits },
          new BranchInfo { Line = 21, Offset = 16, EndOffset = 6, Path = 0, Ordinal = 0, Hits = exitBranchHits }
        ]
      };

      return new Modules
      {
        ["Repro.dll"] = new Documents
        {
          ["Repro.cs"] = new Classes
          {
            ["Program"] = new Methods { ["Count"] = method }
          }
        }
      };
    }
  }
}
