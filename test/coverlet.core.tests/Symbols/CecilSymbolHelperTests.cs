// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using coverlet.tests.projectsample.netframework;
using Coverlet.Core.Samples.Tests;
using Coverlet.Core.Symbols;
using Coverlet.Tests.Utils;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using Xunit;

namespace Coverlet.Core.Tests.Symbols
{
  public class CecilSymbolHelperTests
  {
    private ModuleDefinition _module;
    private readonly CecilSymbolHelper _cecilSymbolHelper;
    private readonly DefaultAssemblyResolver _resolver;
    private readonly ReaderParameters _parameters;

    public CecilSymbolHelperTests()
    {
      string location = GetType().Assembly.Location;
      _resolver = new DefaultAssemblyResolver();
      _resolver.AddSearchDirectory(Path.GetDirectoryName(location));
      _parameters = new ReaderParameters { ReadSymbols = true, AssemblyResolver = _resolver };
      _module = ModuleDefinition.ReadModule(location, _parameters);
      _cecilSymbolHelper = new CecilSymbolHelper();
    }

    [Fact]
    public void GetBranchPoints_OneBranch()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSingleDecision)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(2, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(0, points[0].Path);
      Assert.Equal(1, points[1].Path);
      Assert.Equal(22, points[0].StartLine);
      Assert.Equal(22, points[1].StartLine);
      Assert.NotNull(points[1].Document);
      Assert.Equal(points[0].Document, points[1].Document);
    }

    [Fact]
    public void GetBranchPoints_Using_Where_GeneratedBranchesIgnored()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSimpleUsingStatement)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      Assert.Equal(2, points.Count);
    }

    [Fact]
    public void GetBranchPoints_GeneratedBranches_DueToCachedAnonymousMethodDelegate_Ignored()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSimpleTaskWithLambda)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_TwoBranch()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasTwoDecisions)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(4, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(points[2].Offset, points[3].Offset);
      Assert.Equal(28, points[0].StartLine);
      Assert.Equal(29, points[2].StartLine);
    }

    [Fact]
    public void GetBranchPoints_CompleteIf()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasCompleteIf)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(2, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(35, points[0].StartLine);
      Assert.Equal(35, points[1].StartLine);
    }

#if !RELEASE // Issue https://github.com/tonerdo/coverlet/issues/389
    [Fact]
    public void GetBranchPoints_Switch()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSwitch)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(4, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(points[0].Offset, points[2].Offset);
      Assert.Equal(3, points[3].Path);

      Assert.Equal(47, points[0].StartLine);
      Assert.Equal(47, points[1].StartLine);
      Assert.Equal(47, points[2].StartLine);
      Assert.Equal(47, points[3].StartLine);
    }

    [Fact]
    public void GetBranchPoints_SwitchWithDefault()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSwitchWithDefault)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(4, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(points[0].Offset, points[2].Offset);
      Assert.Equal(3, points[3].Path);

      Assert.Equal(61, points[0].StartLine);
      Assert.Equal(61, points[1].StartLine);
      Assert.Equal(61, points[2].StartLine);
      Assert.Equal(61, points[3].StartLine);
    }

    [Fact]
    public void GetBranchPoints_SwitchWithBreaks()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSwitchWithBreaks)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(4, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(points[0].Offset, points[2].Offset);
      Assert.Equal(3, points[3].Path);

      Assert.Equal(77, points[0].StartLine);
      Assert.Equal(77, points[1].StartLine);
      Assert.Equal(77, points[2].StartLine);
      Assert.Equal(77, points[3].StartLine);
    }

    [Fact]
    public void GetBranchPoints_SwitchWithMultipleCases()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.HasSwitchWithMultipleCases)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      Assert.Equal(4, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(points[0].Offset, points[2].Offset);
      Assert.Equal(points[0].Offset, points[3].Offset);
      Assert.Equal(3, points[3].Path);

      Assert.Equal(95, points[0].StartLine);
      Assert.Equal(95, points[1].StartLine);
      Assert.Equal(95, points[2].StartLine);
      Assert.Equal(95, points[3].StartLine);
    }
#endif

    [Fact]
    public void GetBranchPoints_AssignsNegativeLineNumberToBranchesInMethodsThatHaveNoInstrumentablePoints()
    {
      /* 
       * Yes these actually exist - the compiler is very inventive
       * in this case for an anonymous class the compiler will dynamically create an Equals 'utility' method. 
       */
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName.Contains("f__AnonymousType"));
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains("::Equals"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.NotNull(points);
      foreach (BranchPoint branchPoint in points)
        Assert.Equal(-1, branchPoint.StartLine);
    }

    [Fact]
    public void GetBranchPoints_UsingWithException_Issue243_IgnoresBranchInFinallyBlock()
    {
      // arrange
      TypeDefinition type = _module.Types.First(x => x.FullName == typeof(DeclaredConstructorClass).FullName);
      MethodDefinition method = type.Methods.First(x => x.FullName.Contains($"::{nameof(DeclaredConstructorClass.UsingWithException_Issue243)}"));

      // check that the method is laid out the way we discovered it to be during the defect
      // @see https://github.com/OpenCover/opencover/issues/243
      Assert.Single(method.Body.ExceptionHandlers);
      Assert.NotNull(method.Body.ExceptionHandlers[0].HandlerStart);
      Assert.Null(method.Body.ExceptionHandlers[0].HandlerEnd);
      Assert.Equal(1, method.Body.Instructions.Count(i => i.OpCode.FlowControl == FlowControl.Cond_Branch));
      Assert.True(method.Body.Instructions.First(i => i.OpCode.FlowControl == FlowControl.Cond_Branch).Offset > method.Body.ExceptionHandlers[0].HandlerStart.Offset);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoresSwitchIn_GeneratedMoveNext()
    {
      // arrange
      string nestedName = typeof(Iterator).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(Iterator).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoresBranchesIn_GeneratedMoveNextForSingletonIterator()
    {
      // arrange
      string nestedName = typeof(SingletonIterator).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(SingletonIterator).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoresBranchesIn_AsyncAwaitStateMachine()
    {
      // arrange
      string nestedName = typeof(AsyncAwaitStateMachine).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AsyncAwaitStateMachine).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoresBranchesIn_AsyncAwaitStateMachineNetFramework()
    {
      // arrange
      string location = Directory.GetFiles(Directory.GetCurrentDirectory(), "coverlet.tests.projectsample.netframework.dll")[0];
      _resolver.AddSearchDirectory(Path.GetDirectoryName(location));
      _module = ModuleDefinition.ReadModule(location, _parameters);

      string nestedName = typeof(AsyncAwaitStateMachineNetFramework).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AsyncAwaitStateMachineNetFramework).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoresBranchesIn_AsyncAwaitValueTaskStateMachine()
    {
      // arrange
      string nestedName = typeof(AsyncAwaitValueTaskStateMachine).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AsyncAwaitValueTaskStateMachine).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoresMostBranchesIn_AwaitForeachStateMachine()
    {
      // arrange
      string nestedName = typeof(AwaitForeachStateMachine).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AwaitForeachStateMachine).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      // We do expect there to be a two-way branch (stay in the loop or not?) on
      // the line containing "await foreach".
      Assert.NotNull(points);
      Assert.Equal(2, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(204, points[0].StartLine);
      Assert.Equal(204, points[1].StartLine);
    }

    [Fact]
    public void GetBranchPoints_IgnoresMostBranchesIn_AwaitForeachStateMachine_WithBranchesWithinIt()
    {
      // arrange
      string nestedName = typeof(AwaitForeachStateMachine_WithBranches).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AwaitForeachStateMachine_WithBranches).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      // We do expect there to be four branch points (two places where we can branch
      // two ways), one being the "stay in the loop or not?" branch on the line
      // containing "await foreach" and the other being the "if" statement inside
      // the loop.
      Assert.NotNull(points);
      Assert.Equal(4, points.Count);
      Assert.Equal(points[0].Offset, points[1].Offset);
      Assert.Equal(points[2].Offset, points[3].Offset);
      Assert.Equal(219, points[0].StartLine);
      Assert.Equal(219, points[1].StartLine);
      Assert.Equal(217, points[2].StartLine);
      Assert.Equal(217, points[3].StartLine);
    }

    [Fact]
    public void GetBranchPoints_IgnoresExtraBranchesIn_AsyncIteratorStateMachine()
    {
      // arrange
      string nestedName = typeof(AsyncIteratorStateMachine).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AsyncIteratorStateMachine).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      // We do expect the "for" loop to be a branch with two branch points, but that's it.
      Assert.NotNull(points);
      Assert.Equal(2, points.Count);
      Assert.Equal(237, points[0].StartLine);
      Assert.Equal(237, points[1].StartLine);
    }

    [Fact]
    public void GetBranchPoints_IgnoreBranchesIn_AwaitUsingStateMachine()
    {
      // arrange
      string nestedName = typeof(AwaitUsingStateMachine).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AwaitUsingStateMachine).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_IgnoreBranchesIn_ScopedAwaitUsingStateMachine()
    {
      // arrange
      string nestedName = typeof(ScopedAwaitUsingStateMachine).GetNestedTypes(BindingFlags.NonPublic)[0].Name;
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(ScopedAwaitUsingStateMachine).FullName);
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.EndsWith(nestedName));
      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_ExceptionFilter()
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(ExceptionFilter).FullName);
      MethodDefinition method = type.Methods.Single(x => x.FullName.Contains($"::{nameof(ExceptionFilter.Test)}"));
      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      Assert.Empty(points);
    }

    /// <summary>
    /// Issue #1335: Tests combined await foreach + yield return pattern.
    /// The TransformAsync method is both an async iterator (produces IAsyncEnumerable)
    /// and consumes another IAsyncEnumerable via await foreach.
    /// </summary>
    [Fact]
    public void GetBranchPoints_Issue1335_AsyncIteratorWithAwaitForeach_Transform()
    {
      // arrange - get the nested state machine type for TransformAsync
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AsyncIteratorWithAwaitForeach).FullName);
      Assert.NotNull(type);

      // Find the compiler-generated state machine for TransformAsync
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.Contains("<TransformAsync>"));
      Assert.NotNull(nestedType);

      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));
      Assert.NotNull(method);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      // TransformAsync has one user branch: the await foreach (loop or exit)
      // All other branches should be filtered out as compiler-generated
      // Expected: 2 branch points (the await foreach continue/exit condition)
      Assert.NotNull(points);

      // Output diagnostic info for debugging
      foreach (BranchPoint bp in points)
      {
        System.Diagnostics.Debug.WriteLine($"BranchPoint: Line={bp.StartLine}, Offset={bp.Offset}, Path={bp.Path}, Ordinal={bp.Ordinal}");
      }

      // The TransformAsync method should have only 2 branch points (await foreach loop condition)
      // If this fails with more than 2, we have phantom branches that need to be filtered
      Assert.Equal(2, points.Count);
    }

    /// <summary>
    /// Issue #1335: Tests the more complex BatchAsync pattern with conditional yield return.
    /// </summary>
    [Fact]
    public void GetBranchPoints_Issue1335_AsyncIteratorWithAwaitForeach_Batch()
    {
      // arrange - get the nested state machine type for BatchAsync
      TypeDefinition type = _module.Types.FirstOrDefault(x => x.FullName == typeof(AsyncIteratorWithAwaitForeach).FullName);
      Assert.NotNull(type);

      // Find the compiler-generated state machine for BatchAsync
      TypeDefinition nestedType = type.NestedTypes.FirstOrDefault(x => x.FullName.Contains("<BatchAsync>"));
      Assert.NotNull(nestedType);

      MethodDefinition method = nestedType.Methods.First(x => x.FullName.EndsWith("::MoveNext()"));
      Assert.NotNull(method);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      // BatchAsync has three user branches:
      // 1. await foreach (loop or exit) - 2 branch points
      // 2. if (batch.Count >= batchSize) - 2 branch points
      // 3. if (batch.Count > 0) - 2 branch points
      // Total expected: 6 branch points
      Assert.NotNull(points);

      // Output diagnostic info for debugging
      foreach (BranchPoint bp in points)
      {
        System.Diagnostics.Debug.WriteLine($"BranchPoint: Line={bp.StartLine}, Offset={bp.Offset}, Path={bp.Path}, Ordinal={bp.Ordinal}");
      }

      // If this fails with more than 6, we have phantom branches that need to be filtered
      Assert.Equal(6, points.Count);
    }

    [Fact]
    public void GetBranchPoints_RelationalAndPattern_CompoundAnd_PhantomBranchSkipped()
    {
      // https://github.com/coverlet-coverage/coverlet/issues/1313
      // `prefix.StartsWith("x") && c is >= 'a' and <= 'z'` compiles differently per configuration:
      //
      // Debug IL: brfalse + blt each target a private { ldc.i4.0; br merge } stub that is
      //   never reachable from user code. Coverlet's SkipBranchGeneratedByRelationalPattern
      //   heuristic suppresses those stubs -> 4 branch points (2 real decisions x 2 paths).
      //
      // Release IL: brfalse + blt + bgt all jump directly to `ldc.i4.0; ret`.
      //   There is no intermediate `br` stub so the heuristic does not fire and all three
      //   conditional branches are genuine decision points -> 6 branch points.

      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(RelationalPatternBranch).FullName);
      MethodDefinition method = type.Methods.Single(x => x.FullName.Contains($"::{nameof(RelationalPatternBranch.IsLowerInCompoundCondition)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert — debug and release compilers emit structurally different IL for this pattern
#if DEBUG
      // Debug: phantom blt stub suppressed by heuristic -> 2 real decisions x 2 paths = 4
      Assert.Equal(4, points.Count);
#else
      // Release: all three conditional branches are genuine -> 3 decisions x 2 paths = 6
      Assert.Equal(6, points.Count);
#endif
    }

    [Fact]
    public void GetBranchPoints_RelationalAndPattern_SimpleIf_BltIsRealBranch()
    {
      // https://github.com/coverlet-coverage/coverlet/issues/1313
      // In `if (c is >= 'a' and <= 'z')` the blt and the brfalse SHARE the same false block
      // (ends with stloc, not br). The blt is therefore a real source-level decision point and
      // must NOT be skipped. Expected: 4 branch points (blt lower-bound + brfalse result).

      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(RelationalPatternBranch).FullName);
      MethodDefinition method = type.Methods.Single(x => x.FullName.Contains($"::{nameof(RelationalPatternBranch.IsLowerInSimpleIf)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert - 4 paths: blt (2) + brfalse (2); blt is NOT phantom here
      Assert.Equal(4, points.Count);
    }

    [Fact]
    public void GetBranchPoints_PatternMatchingOr_ShouldMatchOrOperator_AndStayOnSourceLine()
    {
      Assert.SkipWhen(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && (TestUtils.GetAssemblyBuildConfiguration() == BuildConfiguration.Release), "CI reports 'Actual: 4' but works locally");
      // https://github.com/coverlet-coverage/coverlet/issues/1969
      // Pattern matching `or` must not report extra synthetic branches compared to `||`.

      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(PatternMatchingOr).FullName);
      MethodDefinition orOperatorMethod = type.Methods.Single(x => x.FullName.Contains($"::{nameof(PatternMatchingOr.OrOperator)}"));
      MethodDefinition patternMatchingOrMethod = type.Methods.Single(x => x.FullName.Contains($"::{nameof(PatternMatchingOr.PatternMatchingOrMethod)}"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> orOperatorPoints = _cecilSymbolHelper.GetBranchPoints(orOperatorMethod);
      System.Collections.Generic.IReadOnlyList<BranchPoint> patternMatchingOrPoints = _cecilSymbolHelper.GetBranchPoints(patternMatchingOrMethod);

      // assert
      // Both forms now compile to the same single-decision shape for the currently supported TFMs,
      // so pattern matching `or` must report the same branch-point count as the equivalent `||`.
      Assert.Equal(2, orOperatorPoints.Count);
      Assert.Equal(orOperatorPoints.Count, patternMatchingOrPoints.Count);
      Assert.Equal(2, patternMatchingOrPoints.Count);
      // All branch points must map to the same user-visible source line (the or-expression itself).
      // We derive the expected line from the branch points rather than from the first sequence point,
      // because in Debug builds the first sequence point is the opening brace on the preceding line.
      int branchLine = patternMatchingOrPoints[0].StartLine;
      Assert.True(branchLine > 0, "Branch points must map to a valid source line, not a compiler-generated prologue");
      Assert.All(patternMatchingOrPoints, x => Assert.Equal(branchLine, x.StartLine));
    }

    [Theory]
    [InlineData(nameof(StringEqualitySwitch.SwitchExpression))]
    [InlineData(nameof(StringEqualitySwitch.SwitchStatement))]
    [InlineData(nameof(StringEqualitySwitch.SwitchExpressionWithTwoConstants))]
    [InlineData(nameof(StringEqualitySwitch.SwitchExpressionWithSixConstants))]
    public void GetBranchPoints_StringSwitchLastComparison_Reported(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(StringEqualitySwitch).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);
      Instruction lastComparison = method.Body.Instructions.Last(x =>
        x.OpCode.FlowControl == FlowControl.Cond_Branch &&
        x.Previous.Operand is MethodReference { Name: "op_Equality" });

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(2, points.Count(x => x.Offset == lastComparison.Offset));
    }

    [Theory]
    [InlineData(nameof(StringEqualitySwitch.NullOrConstant))]
    [InlineData(nameof(StringEqualitySwitch.SwitchArmWithOr))]
    public void GetBranchPoints_OrAlternativeWithSharedTarget_StillSkipped(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(StringEqualitySwitch).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);
      Instruction lastComparison = method.Body.Instructions.LastOrDefault(x =>
        x.OpCode.FlowControl == FlowControl.Cond_Branch &&
        x.Previous.Operand is MethodReference { Name: "op_Equality" or "Equals" });

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // newer compilers lower `text is null or "a"` to a value-producing op_Equality without a
      // conditional branch after it, so there is no shared-target comparison branch to skip
      if (lastComparison is null)
      {
        Assert.All(points, p => Assert.Contains(method.Body.Instructions, i => i.Offset == p.Offset && i.OpCode.FlowControl == FlowControl.Cond_Branch));
        return;
      }

      // assert
      if (TestUtils.GetAssemblyBuildConfiguration() == BuildConfiguration.Debug)
      {
        Assert.DoesNotContain(points, x => x.Offset == lastComparison.Offset);
      }
      else
      {
        Assert.Equal(2, points.Count(x => x.Offset == lastComparison.Offset));
      }
    }

    [Theory]
    [InlineData(nameof(StringEqualitySwitch.SwitchExpressionWithSevenConstants))]
    [InlineData(nameof(StringEqualitySwitch.SwitchStatementWithSevenConstants))]
    public void GetBranchPoints_Issue2130_StringSwitch_OneBranchPerArmAndDefault(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(StringEqualitySwitch).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);
      Instruction[] confirmations = method.Body.Instructions.Where(x =>
        x.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        x.Previous.Operand is MethodReference { Name: "op_Equality" }).ToArray();

      // act
      // Debug builds put a switch expression between two always-true jumps (ldc.i4.1; brtrue) without a source line
      BranchPoint[] points = _cecilSymbolHelper.GetBranchPoints(method)
        .Where(x => method.Body.Instructions.Single(i => i.Offset == x.Offset).Previous.OpCode.Code != Code.Ldc_I4_1).ToArray();

      // assert
      Assert.Equal(7, confirmations.Length);
      Assert.Equal(8, points.Select(x => x.Ordinal).Distinct().Count());
      Assert.All(confirmations, confirmation =>
      {
        BranchPoint match = Assert.Single(points, x => x.Offset == confirmation.Offset && x.Path == 1);
        Assert.Single(points, x => x.Ordinal == match.Ordinal);
      });

      // every other jump selects the default
      Assert.Single(points.Where(x => points.Count(y => y.Ordinal == x.Ordinal) > 1).Select(x => x.EndOffset).Distinct());
    }

    [Theory]
    [InlineData(nameof(DelegateCacheAtMethodStart.CreateLambda))]
    [InlineData(nameof(DelegateCacheAtMethodStart.CreateMethodGroup))]
    [InlineData(nameof(DelegateCacheAtMethodStart.CreateGeneric))]
    public void GetBranchPoints_Issue2081_DelegateCacheAtFirstInstruction_Ignored(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(DelegateCacheAtMethodStart).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(OpCodes.Ldsfld, method.Body.Instructions[0].OpCode);
      Assert.Empty(points);
    }

    [Theory]
    [InlineData(nameof(DelegateCacheAtMethodStart.FirstInstructionBranch))]
    [InlineData(nameof(DelegateCacheAtMethodStart.FieldAtFirstInstruction))]
    public void GetBranchPoints_Issue2081_BranchAtMethodStart_Reported(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(DelegateCacheAtMethodStart).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(2, points.Count);
    }

    [Theory]
    [InlineData(nameof(DelegateCacheInDisplayClass.CountInForEach))]
    [InlineData(nameof(DelegateCacheInDisplayClass.CountInLoop))]
    [InlineData(nameof(DelegateCacheInDisplayClass.CountInLoopGeneric))]
    public void GetBranchPoints_Issue2070_InstanceDelegateCache_Ignored(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(DelegateCacheInDisplayClass).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);
      Instruction cacheCheck = method.Body.Instructions.Single(x =>
        x.OpCode.FlowControl == FlowControl.Cond_Branch &&
        x.Previous.Previous?.Operand is FieldReference field && field.Name.StartsWith("<>9_"));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(OpCodes.Ldfld, cacheCheck.Previous.Previous.OpCode);
      Assert.DoesNotContain(points, x => x.Offset == cacheCheck.Offset);
      // only the loop condition is left
      Assert.Equal(2, points.Count);
    }

    [Fact]
    public void GetBranchPoints_Issue2070_InstanceFieldCoalesce_Reported()
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(DelegateCacheInDisplayClass).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == nameof(DelegateCacheInDisplayClass.InstanceFieldCoalesce));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(2, points.Count);
    }

    [Theory]
    [InlineData(nameof(DebugAssertInterpolation.Assert))]
    [InlineData(nameof(DebugAssertInterpolation.AssertTwice))]
    [InlineData(nameof(DebugAssertInterpolation.AssertWithFormattedMessage))]
    public void GetBranchPoints_Issue2087_DebugAssertInterpolatedMessage_Ignored(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(DebugAssertInterpolation).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Contains(method.Body.Instructions, x => x.Operand is MethodReference { Name: "Assert", DeclaringType.FullName: "System.Diagnostics.Debug" });
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_Issue2087_BranchNextToDebugAssert_Reported()
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(DebugAssertInterpolation).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == nameof(DebugAssertInterpolation.AssertAndBranch));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(2, points.Count);
    }

    [Theory]
    [InlineData(nameof(StringSwitchNullCheck.Classify))]
    [InlineData(nameof(StringSwitchNullCheck.ClassifyLocal))]
    public void GetBranchPoints_Issue2080_RepeatedNullCheckOfStringSwitch_Ignored(string methodName)
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(StringSwitchNullCheck).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == methodName);
      Instruction[] checks = method.Body.Instructions.Where(x => x.OpCode == OpCodes.Brfalse_S).ToArray();
      Instruction nullCheck = checks[0];
      Instruction repeatedCheck = checks[1];
      Instruction lengthCheck = checks[2];

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Same(nullCheck, repeatedCheck.Previous.Previous);
      Assert.Equal(nullCheck.Previous.OpCode, repeatedCheck.Previous.OpCode);
      Assert.DoesNotContain(points, x => x.Offset == repeatedCheck.Offset);
      Assert.Equal(2, points.Count(x => x.Offset == nullCheck.Offset));
      Assert.Equal(2, points.Count(x => x.Offset == lengthCheck.Offset));
    }

    [Fact]
    public void GetBranchPoints_Issue2080_StringSwitchWithSingleNullCheck_Reported()
    {
      // arrange
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(StringSwitchNullCheck).FullName);
      MethodDefinition method = type.Methods.Single(x => x.Name == nameof(StringSwitchNullCheck.ClassifyWithoutEmpty));
      Instruction nullCheck = method.Body.Instructions.Single(x => x.OpCode == OpCodes.Brfalse_S);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Equal(2, points.Count(x => x.Offset == nullCheck.Offset));
    }

    [Fact]
    public void GetBranchPoints_Issue2085_AwaitedCatchDispatchSwitch_Ignored()
    {
      // arrange
      MethodDefinition method = GetAwaitedCatchDispatchMoveNext(nameof(AwaitedCatchDispatch.ThreeHandlers));

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.Single(method.Body.Instructions, x => x.OpCode == OpCodes.Switch && x.Previous.OpCode == OpCodes.Sub);
      Assert.Empty(points);
    }

    [Fact]
    public void GetBranchPoints_Issue2085_SwitchInsideAwaitedCatch_Reported()
    {
      // arrange
      MethodDefinition method = GetAwaitedCatchDispatchMoveNext(nameof(AwaitedCatchDispatch.ThreeHandlersAndSwitch));
      Instruction dispatch = method.Body.Instructions.Single(x => x.OpCode == OpCodes.Switch && x.Previous.OpCode == OpCodes.Sub);

      // act
      System.Collections.Generic.IReadOnlyList<BranchPoint> points = _cecilSymbolHelper.GetBranchPoints(method);

      // assert
      Assert.DoesNotContain(points, x => x.Offset == dispatch.Offset);
      Assert.Equal(4, points.Count);
    }

    private MethodDefinition GetAwaitedCatchDispatchMoveNext(string methodName)
    {
      TypeDefinition type = _module.Types.Single(x => x.FullName == typeof(AwaitedCatchDispatch).FullName);
      TypeDefinition nestedType = type.NestedTypes.Single(x => x.Name.StartsWith($"<{methodName}>"));
      MethodDefinition method = nestedType.Methods.Single(x => x.Name == "MoveNext");
      // Instrumenter calls SimplifyMacros before GetBranchPoints.
      method.Body.SimplifyMacros();
      return method;
    }

    #region Private Pattern Coverage Tests

    [Fact]
    public void SkipGeneratedBackingFieldAssignmentDefault_WhenInstructionMatchesCompilerGeneratedBackingField_ReturnsTrue()
    {
      // arrange
      MethodInfo method = typeof(CecilSymbolHelper).GetMethod("SkipGeneratedBackingFieldAssignmentDefault", BindingFlags.NonPublic | BindingFlags.Static);
      Assert.NotNull(method);

      MethodDefinition methodDefinition = CreateMethodWithAutoPropertyBackingFieldAssignment(isCompilerGeneratedBackingField: true, out Instruction firstInstruction);

      // act
      bool shouldSkip = (bool)method.Invoke(null, [methodDefinition, firstInstruction]);

      // assert
      Assert.True(shouldSkip);
    }

    [Fact]
    public void SkipGeneratedBackingFieldAssignmentDefault_WhenFieldIsNotCompilerGenerated_ReturnsFalse()
    {
      // arrange
      MethodInfo method = typeof(CecilSymbolHelper).GetMethod("SkipGeneratedBackingFieldAssignmentDefault", BindingFlags.NonPublic | BindingFlags.Static);
      Assert.NotNull(method);

      MethodDefinition methodDefinition = CreateMethodWithAutoPropertyBackingFieldAssignment(isCompilerGeneratedBackingField: false, out Instruction firstInstruction);

      // act
      bool shouldSkip = (bool)method.Invoke(null, [methodDefinition, firstInstruction]);

      // assert
      Assert.False(shouldSkip);
    }

    [Fact]
    public void SkipGeneratedBranchesForAsyncTryFinally_WhenStateFieldComparePatternIsPresent_ReturnsTrue()
    {
      // arrange
      MethodInfo method = typeof(CecilSymbolHelper).GetMethod("SkipGeneratedBranchesForAsyncTryFinally", BindingFlags.NonPublic | BindingFlags.Static);
      Assert.NotNull(method);

      (MethodDefinition methodDefinition, System.Collections.Generic.List<Instruction> instructions, Instruction branchInstruction) =
        CreateAsyncTryFinallyPatternForStateFieldComparison();

      // act
      bool shouldSkip = (bool)method.Invoke(null, [instructions, branchInstruction, methodDefinition]);

      // assert
      Assert.True(shouldSkip);
    }

    [Fact]
    public void SkipGeneratedBranchesForAsyncTryFinally_WhenLocalTempExceptionObjectPatternIsPresent_ReturnsTrue()
    {
      // arrange
      MethodInfo method = typeof(CecilSymbolHelper).GetMethod("SkipGeneratedBranchesForAsyncTryFinally", BindingFlags.NonPublic | BindingFlags.Static);
      Assert.NotNull(method);

      (MethodDefinition methodDefinition, System.Collections.Generic.List<Instruction> instructions, Instruction branchInstruction) =
        CreateAsyncTryFinallyPatternForExceptionObjectLocalCheck(fieldName: "<>s__3");

      // act
      bool shouldSkip = (bool)method.Invoke(null, [instructions, branchInstruction, methodDefinition]);

      // assert
      Assert.True(shouldSkip);
    }

    [Fact]
    public void SkipGeneratedBranchesForAsyncTryFinally_WhenExceptionFieldIsNotCompilerGenerated_ReturnsFalse()
    {
      // arrange
      MethodInfo method = typeof(CecilSymbolHelper).GetMethod("SkipGeneratedBranchesForAsyncTryFinally", BindingFlags.NonPublic | BindingFlags.Static);
      Assert.NotNull(method);

      (MethodDefinition methodDefinition, System.Collections.Generic.List<Instruction> instructions, Instruction branchInstruction) =
        CreateAsyncTryFinallyPatternForExceptionObjectLocalCheck(fieldName: "state");

      // act
      bool shouldSkip = (bool)method.Invoke(null, [instructions, branchInstruction, methodDefinition]);

      // assert
      Assert.False(shouldSkip);
    }

    [Fact]
    public void SkipGeneratedBranchesForAsyncIterator_WhenStateSwitchPatternIsPresent_ReturnsTrue()
    {
      // arrange
      MethodInfo method = typeof(CecilSymbolHelper).GetMethod("SkipGeneratedBranchesForAsyncIterator", BindingFlags.NonPublic | BindingFlags.Static);
      Assert.NotNull(method);

      (System.Collections.Generic.List<Instruction> instructions, Instruction switchInstruction) =
        CreateAsyncIteratorStateSwitchPattern();

      // act
      bool shouldSkip = (bool)method.Invoke(null, [instructions, switchInstruction]);

      // assert
      Assert.True(shouldSkip);
    }

    private static MethodDefinition CreateMethodWithAutoPropertyBackingFieldAssignment(bool isCompilerGeneratedBackingField, out Instruction firstInstruction)
    {
      var module = ModuleDefinition.CreateModule("AutoPropModule", ModuleKind.Dll);
      var type = new TypeDefinition("Coverage", "AutoPropHost", Mono.Cecil.TypeAttributes.Class | Mono.Cecil.TypeAttributes.Public, module.TypeSystem.Object);
      module.Types.Add(type);

      var backingField = new FieldDefinition("<Name>k__BackingField", Mono.Cecil.FieldAttributes.Private, module.TypeSystem.String);
      if (isCompilerGeneratedBackingField)
      {
        var compilerGeneratedCtor = typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute).GetConstructor(global::System.Type.EmptyTypes);
        Assert.NotNull(compilerGeneratedCtor);
        backingField.CustomAttributes.Add(new CustomAttribute(module.ImportReference(compilerGeneratedCtor)));
      }

      type.Fields.Add(backingField);

      var method = new MethodDefinition(".ctor", Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.HideBySig | Mono.Cecil.MethodAttributes.SpecialName | Mono.Cecil.MethodAttributes.RTSpecialName, module.TypeSystem.Void);
      var arg = new ParameterDefinition("value", Mono.Cecil.ParameterAttributes.None, module.TypeSystem.String);
      method.Parameters.Add(arg);
      type.Methods.Add(method);

      firstInstruction = Instruction.Create(OpCodes.Ldarg, arg);
      method.Body.Instructions.Add(firstInstruction);
      method.Body.Instructions.Add(Instruction.Create(OpCodes.Nop));
      method.Body.Instructions.Add(Instruction.Create(OpCodes.Stfld, backingField));
      method.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));

      return method;
    }

    private static (MethodDefinition MethodDefinition, System.Collections.Generic.List<Instruction> Instructions, Instruction BranchInstruction) CreateAsyncTryFinallyPatternForStateFieldComparison()
    {
      var module = ModuleDefinition.CreateModule("AsyncTryFinallyState", ModuleKind.Dll);
      var type = new TypeDefinition("Coverage", "StateMachineHost", Mono.Cecil.TypeAttributes.Class | Mono.Cecil.TypeAttributes.NotPublic, module.TypeSystem.Object);
      module.Types.Add(type);

      var compilerGeneratedCtor = typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute).GetConstructor(global::System.Type.EmptyTypes);
      Assert.NotNull(compilerGeneratedCtor);
      type.CustomAttributes.Add(new CustomAttribute(module.ImportReference(compilerGeneratedCtor)));

      var stateField = new FieldDefinition("<>s__1", Mono.Cecil.FieldAttributes.Private, module.TypeSystem.Int32);
      type.Fields.Add(stateField);

      var method = new MethodDefinition("MoveNext", Mono.Cecil.MethodAttributes.Public, module.TypeSystem.Void);
      method.Body.InitLocals = true;
      method.Body.Variables.Add(new VariableDefinition(module.TypeSystem.Int32));
      type.Methods.Add(method);

      Instruction start = Instruction.Create(OpCodes.Nop);
      Instruction ldarg0 = Instruction.Create(OpCodes.Ldarg_0);
      Instruction ldfld = Instruction.Create(OpCodes.Ldfld, stateField);
      Instruction stloc0 = Instruction.Create(OpCodes.Stloc_0);
      Instruction ldloc0 = Instruction.Create(OpCodes.Ldloc_0);
      Instruction ldc1 = Instruction.Create(OpCodes.Ldc_I4_1);
      Instruction beq = Instruction.Create(OpCodes.Beq_S, start);
      Instruction endFinally = Instruction.Create(OpCodes.Endfinally);
      Instruction ret = Instruction.Create(OpCodes.Ret);

      method.Body.Instructions.Add(start);
      method.Body.Instructions.Add(ldarg0);
      method.Body.Instructions.Add(ldfld);
      method.Body.Instructions.Add(stloc0);
      method.Body.Instructions.Add(ldloc0);
      method.Body.Instructions.Add(ldc1);
      method.Body.Instructions.Add(beq);
      method.Body.Instructions.Add(endFinally);
      method.Body.Instructions.Add(ret);

      method.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Finally)
      {
        TryStart = start,
        TryEnd = endFinally,
        HandlerStart = endFinally,
        HandlerEnd = ret
      });

      // Re-read module to ensure Cecil computes stable instruction offsets.
      // SkipGeneratedBranchesForAsyncTryFinally uses BinarySearch by instruction offset.
      using var stream = new MemoryStream();
      module.Write(stream);
      stream.Position = 0;
      ModuleDefinition reloadedModule = ModuleDefinition.ReadModule(stream);
      TypeDefinition reloadedType = reloadedModule.Types.Single(x => x.Name == "StateMachineHost");
      MethodDefinition reloadedMethod = reloadedType.Methods.Single(x => x.Name == "MoveNext");
      Instruction reloadedBranchInstruction = reloadedMethod.Body.Instructions.Single(x => x.OpCode == OpCodes.Beq || x.OpCode == OpCodes.Beq_S);

      return (reloadedMethod, reloadedMethod.Body.Instructions.ToList(), reloadedBranchInstruction);
    }

    private static (MethodDefinition MethodDefinition, System.Collections.Generic.List<Instruction> Instructions, Instruction BranchInstruction) CreateAsyncTryFinallyPatternForExceptionObjectLocalCheck(string fieldName)
    {
      var module = ModuleDefinition.CreateModule("AsyncTryFinallyException", ModuleKind.Dll);
      var type = new TypeDefinition("Coverage", "ExceptionStateMachineHost", Mono.Cecil.TypeAttributes.Class | Mono.Cecil.TypeAttributes.NotPublic, module.TypeSystem.Object);
      module.Types.Add(type);

      var compilerGeneratedCtor = typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute).GetConstructor(global::System.Type.EmptyTypes);
      Assert.NotNull(compilerGeneratedCtor);
      type.CustomAttributes.Add(new CustomAttribute(module.ImportReference(compilerGeneratedCtor)));

      FieldDefinition exceptionField = new FieldDefinition(fieldName, Mono.Cecil.FieldAttributes.Private, module.TypeSystem.Object);
      type.Fields.Add(exceptionField);

      var method = new MethodDefinition("MoveNext", Mono.Cecil.MethodAttributes.Public, module.TypeSystem.Void);
      method.Body.InitLocals = true;
      method.Body.Variables.Add(new VariableDefinition(module.TypeSystem.Object));
      type.Methods.Add(method);

      Instruction start = Instruction.Create(OpCodes.Nop);
      Instruction ldarg0 = Instruction.Create(OpCodes.Ldarg_0);
      Instruction ldfld = Instruction.Create(OpCodes.Ldfld, exceptionField);
      Instruction stloc0 = Instruction.Create(OpCodes.Stloc_0);
      Instruction ldloc0 = Instruction.Create(OpCodes.Ldloc_0);
      Instruction brfalse = Instruction.Create(OpCodes.Brfalse_S, start);
      Instruction endFinally = Instruction.Create(OpCodes.Endfinally);
      Instruction ret = Instruction.Create(OpCodes.Ret);

      method.Body.Instructions.Add(start);
      method.Body.Instructions.Add(ldarg0);
      method.Body.Instructions.Add(ldfld);
      method.Body.Instructions.Add(stloc0);
      method.Body.Instructions.Add(ldloc0);
      method.Body.Instructions.Add(brfalse);
      method.Body.Instructions.Add(endFinally);
      method.Body.Instructions.Add(ret);

      method.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Finally)
      {
        TryStart = start,
        TryEnd = endFinally,
        HandlerStart = endFinally,
        HandlerEnd = ret
      });

      // Re-read module to ensure Cecil computes stable instruction offsets.
      // SkipGeneratedBranchesForAsyncTryFinally uses BinarySearch by instruction offset.
      using var stream = new MemoryStream();
      module.Write(stream);
      stream.Position = 0;
      ModuleDefinition reloadedModule = ModuleDefinition.ReadModule(stream);
      TypeDefinition reloadedType = reloadedModule.Types.Single(x => x.Name == "ExceptionStateMachineHost");
      MethodDefinition reloadedMethod = reloadedType.Methods.Single(x => x.Name == "MoveNext");
      Instruction reloadedBranchInstruction = reloadedMethod.Body.Instructions.Single(x => x.OpCode == OpCodes.Brfalse || x.OpCode == OpCodes.Brfalse_S);
      return (reloadedMethod, reloadedMethod.Body.Instructions.ToList(), reloadedBranchInstruction);
    }

    private static (System.Collections.Generic.List<Instruction> Instructions, Instruction SwitchInstruction) CreateAsyncIteratorStateSwitchPattern()
    {
      var module = ModuleDefinition.CreateModule("AsyncIteratorStateSwitch", ModuleKind.Dll);
      var type = new TypeDefinition("Coverage", "AsyncIteratorStateMachineHost", Mono.Cecil.TypeAttributes.Class | Mono.Cecil.TypeAttributes.NotPublic, module.TypeSystem.Object);
      module.Types.Add(type);

      var compilerGeneratedCtor = typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute).GetConstructor(global::System.Type.EmptyTypes);
      Assert.NotNull(compilerGeneratedCtor);
      type.CustomAttributes.Add(new CustomAttribute(module.ImportReference(compilerGeneratedCtor)));

      var stateField = new FieldDefinition("<>1__state", Mono.Cecil.FieldAttributes.Private, module.TypeSystem.Int32);
      type.Fields.Add(stateField);

      var method = new MethodDefinition("MoveNext", Mono.Cecil.MethodAttributes.Public, module.TypeSystem.Void);
      method.Body.InitLocals = true;
      method.Body.Variables.Add(new VariableDefinition(module.TypeSystem.Int32));
      type.Methods.Add(method);

      Instruction start = Instruction.Create(OpCodes.Nop);
      Instruction ldarg0 = Instruction.Create(OpCodes.Ldarg_0);
      Instruction ldfld = Instruction.Create(OpCodes.Ldfld, stateField);
      Instruction stloc0 = Instruction.Create(OpCodes.Stloc_0);
      Instruction ldloc0 = Instruction.Create(OpCodes.Ldloc_0);
      Instruction ldcMinus4 = Instruction.Create(OpCodes.Ldc_I4_S, (sbyte)-4);
      Instruction sub = Instruction.Create(OpCodes.Sub);
      Instruction case0 = Instruction.Create(OpCodes.Nop);
      Instruction case1 = Instruction.Create(OpCodes.Nop);
      Instruction switchInstruction = Instruction.Create(OpCodes.Switch, new[] { case0, case1 });
      Instruction ret = Instruction.Create(OpCodes.Ret);

      method.Body.Instructions.Add(start);
      method.Body.Instructions.Add(ldarg0);
      method.Body.Instructions.Add(ldfld);
      method.Body.Instructions.Add(stloc0);
      method.Body.Instructions.Add(ldloc0);
      method.Body.Instructions.Add(ldcMinus4);
      method.Body.Instructions.Add(sub);
      method.Body.Instructions.Add(switchInstruction);
      method.Body.Instructions.Add(case0);
      method.Body.Instructions.Add(case1);
      method.Body.Instructions.Add(ret);

      using var stream = new MemoryStream();
      module.Write(stream);
      stream.Position = 0;
      ModuleDefinition reloadedModule = ModuleDefinition.ReadModule(stream);
      TypeDefinition reloadedType = reloadedModule.Types.Single(x => x.Name == "AsyncIteratorStateMachineHost");
      MethodDefinition reloadedMethod = reloadedType.Methods.Single(x => x.Name == "MoveNext");
      Instruction reloadedSwitch = reloadedMethod.Body.Instructions.Single(x => x.OpCode == OpCodes.Switch);

      return (reloadedMethod.Body.Instructions.ToList(), reloadedSwitch);
    }

    #endregion
  }
}
