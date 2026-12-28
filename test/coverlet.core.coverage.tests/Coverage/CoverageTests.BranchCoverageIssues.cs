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

    [Fact]
    public void Issue2079_DynamicAwait_DoesNotReportGeneratedDispatchBranches()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2079>(async instance =>
          {
            var completed = new TaskCompletionSource<int>();
            completed.SetResult(1);
            Assert.Equal(1, await (Task<int>)instance.WaitDynamicAsync(completed));
            Assert.Equal(1, await (Task<int>)instance.WaitDynamicAsync(completed));
            Assert.Equal(1, await (Task<int>)instance.WaitTypedAsync(completed));
            Assert.Equal(1, await (Task<int>)instance.WaitDynamicWithDecisionAsync(completed, false));
            Assert.Equal(-1, await (Task<int>)instance.WaitDynamicWithDecisionAsync(completed, true));
            Assert.Equal(1, await (Task<int>)instance.DynamicConditionAsync(1));
            Assert.Equal(0, await (Task<int>)instance.DynamicConditionAsync(0));
            Assert.Equal(1, await (Task<int>)instance.DynamicConditionAroundAwaitAsync(false, completed.Task));
            Assert.Equal(0, await (Task<int>)instance.DynamicConditionAroundAwaitAsync(true, completed.Task));

            var pendingSource = new TaskCompletionSource<int>();
            Task<int> pending = (Task<int>)instance.WaitDynamicAsync(pendingSource);
            Assert.False(pending.IsCompleted);
            pendingSource.SetResult(2);
            Assert.Equal(2, await pending);

            var notifySource = new TaskCompletionSource<int>();
            Task<int> notifyPending = (Task<int>)instance.WaitDynamicNotifyAsync(notifySource.Task);
            Assert.False(notifyPending.IsCompleted);
            notifySource.SetResult(3);
            Assert.Equal(3, await notifyPending);
            Assert.Equal(3, await (Task<int>)instance.WaitDynamicNotifyAsync(notifySource.Task));
            var faulted = new TaskCompletionSource<int>();
            faulted.SetException(new InvalidOperationException("await failure"));
            InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => await (Task<int>)instance.WaitDynamicAsync(faulted));
            Assert.Equal("await failure", exception.Message);
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        AssertReportedBranchCoverageIsComplete(result, "<WaitDynamicAsync>");
        AssertReportedBranchCoverageIsComplete(result, "<WaitTypedAsync>");
        AssertReportedBranchCoverageIsComplete(result, "<WaitDynamicWithDecisionAsync>", expectedBranches: 2);
        AssertReportedBranchCoverageIsComplete(result, "<DynamicConditionAsync>", expectedBranches: 2);
        AssertReportedBranchCoverageIsComplete(result, "<DynamicConditionAroundAwaitAsync>", expectedBranches: 2);
        AssertReportedBranchCoverageIsComplete(result, "<WaitDynamicNotifyAsync>");
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2083_CustomAwaiter_DoesNotReportGeneratedCompletionBranch()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2083>(async instance =>
          {
            Assert.Equal(1, await (Task<int>)instance.ReadCustomAsync());
            Assert.Equal(1, await (Task<int>)instance.ReadValueTaskAsync());
            var source = new TaskCompletionSource<int>();
            Task<int> pending = (Task<int>)instance.ReadPendingCustomAsync(source.Task);
            Assert.False(pending.IsCompleted);
            source.SetResult(3);
            Assert.Equal(3, await pending);
            Assert.Equal(3, await (Task<int>)instance.ReadPendingCustomAsync(source.Task));
            Assert.Equal(1, await (Task<int>)instance.ReadWithDecisionAsync(true));
            Assert.Equal(2, await (Task<int>)instance.ReadWithDecisionAsync(false));
            Assert.Equal(1, await (Task<int>)instance.ReadSameAwaiterWithDecisionAsync(true));
            Assert.Equal(2, await (Task<int>)instance.ReadSameAwaiterWithDecisionAsync(false));
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        AssertReportedBranchCoverageIsComplete(result, "<ReadCustomAsync>");
        AssertReportedBranchCoverageIsComplete(result, "<ReadValueTaskAsync>");
        AssertReportedBranchCoverageIsComplete(result, "<ReadPendingCustomAsync>");
        AssertReportedBranchCoverageIsComplete(result, "<ReadWithDecisionAsync>", expectedBranches: 2);
        AssertReportedBranchCoverageIsComplete(result, "<ReadSameAwaiterWithDecisionAsync>", expectedBranches: 2);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2083_InheritedAwaiterMembers_DoNotReportCompletionBranch()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2083AwaiterInheritance>(async instance =>
          {
            Assert.Equal(11, await (Task<int>)instance.InheritedCompletionAsync());
            Assert.Equal(12, await (Task<int>)instance.InheritedResultAsync());
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        AssertReportedBranchCoverageIsComplete(result, "<InheritedCompletionAsync>");
        AssertReportedBranchCoverageIsComplete(result, "<InheritedResultAsync>");
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2083_ConstrainedGenericAwaiter_DoesNotReportCompletionBranch()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2083AwaiterInheritance>(async instance =>
          {
            Assert.Equal(13, await (Task<int>)instance.GenericValueAsync());
            Assert.Equal(14, await (Task<int>)instance.GenericReferenceAsync());
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        AssertReportedBranchCoverageIsComplete(result, "<GenericAwaiterAsync>");
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Theory]
    [InlineData(0, 0, 1, 0)]
    [InlineData(1, 0, 1, 1)]
    [InlineData(2, 0, 2, 2)]
    [InlineData(-1, -1, 1, 0)]
    public void Issue2078_LoopBranches_CountOnlyExecutedEdges(int input, int expectedResult, int loopEvaluations, int bodyEvaluations)
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2078>(instance =>
          {
            Assert.Equal(expectedResult, (int)instance.Count(input));
            Assert.Equal(expectedResult, (int)instance.CountInTry(input));
            Assert.Equal(expectedResult, (int)instance.CountInCatch(input));
            Assert.Equal(expectedResult, (int)instance.CountInFinally(input));
            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        CoverageResult result = TestInstrumentationHelper.GetCoverageResult(path);
        var document = result.Document("Instrumentation.BranchCoverageIssues.cs");
        foreach ((string methodName, int loopLine, int bodyLine) in new[] { ("Count", 346, 349), ("CountInTry", 361, 364), ("CountInCatch", 401, 404), ("CountInFinally", 421, 424) })
        {
          var method = document.Method($"System.Int32 Coverlet.Core.CoverageSamples.Tests.Issue2078::{methodName}(System.Int32)");
          var loop = method.Branches.Values.Where(branch => branch.Number == loopLine).ToArray();
          var body = method.Branches.Values.Where(branch => branch.Number == bodyLine).ToArray();
          Assert.Equal(4, method.Branches.Count);
          Assert.Equal(2, loop.Length);
          Assert.Equal(2, body.Length);
          Assert.Equal(loopEvaluations, loop.Sum(branch => branch.Hits));
          Assert.Equal(bodyEvaluations, body.Sum(branch => branch.Hits));
          Assert.Single(loop, branch => branch.Hits > 0);
          Assert.Equal(input <= 0 ? 0 : input == 1 ? 1 : 2, body.Count(branch => branch.Hits > 0));
          Assert.All(method.Branches.Values, branch => Assert.True(branch.IsReachable));
          Method reported = result.Modules.Values.SelectMany(module => module.Values).SelectMany(source => source.Values)
            .SelectMany(methods => methods).Single(entry => entry.Key == $"System.Int32 Coverlet.Core.CoverageSamples.Tests.Issue2078::{methodName}(System.Int32)").Value;
          Assert.Equal(input <= 0 ? 25 : input == 1 ? 50 : 75, CoverageSummary.CalculateBranchCoverage(reported.Branches).Percent);
        }
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Theory]
    [InlineData(-1, -1, 0)]
    [InlineData(0, 10, 1)]
    [InlineData(1, 10, 2)]
    [InlineData(2, 20, 3)]
    [InlineData(3, 30, 4)]
    public void Issue2078_SwitchWithSharedTarget_CountsOnlySelectedArm(int value, int expected, int pathTaken)
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2078>(instance =>
          {
            Assert.Equal(expected, (int)instance.SharedSwitch(value));
            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        var method = TestInstrumentationHelper.GetCoverageResult(path).Document("Instrumentation.BranchCoverageIssues.cs")
          .Method("System.Int32 Coverlet.Core.CoverageSamples.Tests.Issue2078::SharedSwitch(System.Int32)");
        Assert.Equal(5, method.Branches.Count);
        Assert.All(method.Branches.Values, branch => Assert.Equal(branch.Path == pathTaken ? 1 : 0, branch.Hits));
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_EveryArmAndDefault_AreCovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "OFF", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE", "Invalid" })
            {
              instance.Parse(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.Parse), expectedBranches: 8, expectedUncovered: 0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_DefaultNotTested_IsUncovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "OFF", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE" })
            {
              instance.Parse(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.Parse), expectedBranches: 8, expectedUncovered: 1);
      }
      finally
      {
        File.Delete(path);
      }
    }

    // "Oaa" takes the same length and first character steps as "OFF"
    [Fact]
    public void Issue2130_OneArmNotTested_IsUncovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "Oaa", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE", "Invalid", null })
            {
              instance.Parse(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.Parse), expectedBranches: 8, expectedUncovered: 1);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_LengthsWithGaps_AreCovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "a", "bcd", "efg", "hijk", "lmnopq", "rstuvw", "xyzabcd", "Something else" })
            {
              instance.LengthsWithGaps(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.LengthsWithGaps), expectedBranches: 8, expectedUncovered: 0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_TwoSwitches_AreCovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "OFF", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE", "Invalid" })
            {
              instance.TwoSwitches(text, "RED");
            }

            foreach (string text in new[] { "RED", "GREEN", "BLUE", "BLACK", "WHITE", "PINK", "BROWN", "Invalid" })
            {
              instance.TwoSwitches("OFF", text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.TwoSwitches), expectedBranches: 16, expectedUncovered: 0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    // Six more arms and "OFF" or "NONE", no text matched, and two outcomes each for the null and the empty check
    [Fact]
    public void Issue2130_LabelsNullAndEmpty_AreCovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "OFF", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE", "NONE", null, "", "Invalid" })
            {
              instance.LabelsNullAndEmpty(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.LabelsNullAndEmpty), expectedBranches: 12, expectedUncovered: 0);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_NullArmNotTested_IsUncovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "OFF", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE", "NONE", "", "Invalid" })
            {
              instance.LabelsNullAndEmpty(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.LabelsNullAndEmpty), expectedBranches: 12, expectedUncovered: 1);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_ComparisonInDefault_IsStillReported()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            foreach (string text in new[] { "OFF", "FATAL", "ERROR", "WARN", "INFO", "DEBUG", "TRACE", "Invalid" })
            {
              instance.DefaultWithOwnComparison(text);
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.DefaultWithOwnComparison), expectedBranches: 10, expectedUncovered: 1);
      }
      finally
      {
        File.Delete(path);
      }
    }

    [Fact]
    public void Issue2130_ShortSwitchDefaultsNotTested_AreUncovered()
    {
      string path = Path.GetTempFileName();
      try
      {
        FunctionExecutor.Run(async (string[] pathSerialize) =>
        {
          await TestInstrumentationHelper.Run<Issue2130>(instance =>
          {
            for (int number = 0; number < 5; number++)
            {
              instance.IntegerAndShortStringSwitches(number, true, "a");
              instance.IntegerAndShortStringSwitches(number, true, "b");
              instance.IntegerAndShortStringSwitches(number, false, "c");
              instance.IntegerAndShortStringSwitches(number, false, "d");
            }

            return Task.CompletedTask;
          }, persistPrepareResultToFile: pathSerialize[0]);
          return 0;
        }, [path]);

        AssertIssue2130Branches(path, nameof(Issue2130.IntegerAndShortStringSwitches), expectedBranches: 15, expectedUncovered: 2);
      }
      finally
      {
        File.Delete(path);
      }
    }

    private static void AssertIssue2130Branches(string path, string methodName, int expectedBranches, int expectedUncovered)
    {
      Method method = TestInstrumentationHelper.GetCoverageResult(path).Modules.Values
        .SelectMany(module => module.Values)
        .SelectMany(document => document.Values)
        .SelectMany(methods => methods)
        .Single(entry => entry.Key.Contains($"{nameof(Issue2130)}::{methodName}("))
        .Value;

      Assert.Equal(expectedBranches, method.Branches.Count);
      Assert.Equal(expectedUncovered, method.Branches.Count(branch => branch.Hits == 0));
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
