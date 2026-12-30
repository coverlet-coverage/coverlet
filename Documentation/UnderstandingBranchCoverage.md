# Understanding Branch Coverage in Coverlet

This document explains how Coverlet measures branch coverage, why compiler-generated code can affect reported branch counts, and how to interpret results when the compiled code differs from the C# source.

## How Coverlet Measures Branch Coverage

Coverlet is an **IL-based** (Intermediate Language) code coverage tool. It instruments compiled assemblies and analyzes the resulting execution data. The C# compiler can lower a single source construct into several IL instructions, including conditional branches that are not obvious from the source.

Coverlet identifies candidate branch outcomes in IL, maps them to source locations where possible, and filters recognized compiler-generated patterns. It also marks branches unreachable in the method's control-flow graph. These are different steps: a branch can be structurally reachable in the IL graph while its outcome is impossible for the method's values or exception flow.

### IL and source code

Common source constructs can produce conditional IL:

| Source construct | Common IL behavior |
| --- | --- |
| `if (condition)` | A conditional branch such as `brfalse` or `brtrue` |
| `&&` | Short-circuit conditional branches |
| `\|\|` | Short-circuit conditional branches |
| `??` | A null check |
| `?.` | A null check |

Compiler version, optimization settings, target framework, and language features can change the emitted IL. The examples below describe common patterns, not a guarantee of an exact branch count for every build.

## Common Branch Patterns

### 1. `if` without `else` ([issue #1786](https://github.com/coverlet-coverage/coverlet/issues/1786))

An `if` without an `else` still has two outcomes: enter the body or skip it.

```csharp
public void Example(bool condition)
{
    if (condition)  // Reports 2 branches
    {
        DoSomething();
    }
    // No else block
}
```

A simplified IL shape is:

```text
ldarg.1              // Load 'condition'
brfalse.s IL_000a    // Branch 1: Jump to continuation when false
call DoSomething     // Branch 0: Fall through into the body when true
IL_000a:             // Continuation point
ret
```

For this conditional instruction, the fall-through outcome corresponds to `condition == true`, and the jump outcome corresponds to `condition == false`. Branch ordinals identify outcomes in the compiled IL; do not assume ordinal 0 always means false or ordinal 1 always means true.

Both outcomes are source-level behavior and can be exercised independently:

```csharp
Example(true);   // Enter the body
Example(false);  // Skip the body
```

Earlier instrumentation could count a jump as taken when execution merely fell through to the same target. Coverlet's branch instrumentation was changed to track the taken edge separately in this pattern. The same principle matters when multiple branches share a target: a hit on one edge must not be attributed to another edge just because both lead to the same instruction.

For example, with a loop condition and a `break` that share a target, calling a method with one loop iteration should not mark the loop's later false outcome as executed. Calling it with zero iterations should not mark a conditional inside the loop body as hit. Branch hits represent executed edges, not just arrival at a common target ([issue #2078](https://github.com/coverlet-coverage/coverlet/issues/2078)).

---

### 2. Short-circuit operators ([issue #1751](https://github.com/coverlet-coverage/coverlet/issues/1751))

Consider:

```csharp
public void Example(bool a, bool b)
{
    if (a && b)  // Reports 4 branches
    {
        DoSomething();
    }
}
```

The compiler can emit one conditional branch for `a` and a second conditional branch for `b`. Each instruction has a jump and a fall-through outcome, so Coverlet can report four branch outcomes across the two instructions. These are IL edges, not four independent combinations of the source variables.

Three inputs are sufficient to exercise all four outcomes in this common lowering:

| Input | Outcomes exercised |
| --- | --- |
| `Example(false, true)` | `a` is false; `b` is skipped |
| `Example(true, false)` | `a` is true; `b` is false |
| `Example(true, true)` | `a` is true; `b` is true |

The exact report can vary with compiler lowering. The important point is that short-circuit evaluation means later conditions are not always evaluated.

---

### 3. Compound conditions

Compound conditions generally emit more branch outcomes as conditional operators are added. The following counts are illustrative for common compiler output:

| Expression | Approximate branch outcomes |
| --- | ---: |
| `if (a)` | 2 |
| `if (a && b)` | 4 |
| `if (a && b && c)` | 6 |
| `if (a \|\| b)` | 4 |
| `if (a \|\| b \|\| c)` | 6 |
| `if ((a && b) \|\| c)` | 6 |

Do not treat these as fixed counts across all compiler versions and build configurations. Inspect the coverage report and compiled IL when a result differs from the expected source-level decisions.

---

### 4. Null-conditional operator

```csharp
public int? Example(string? input)
{
    return input?.Length;  // Reports 2 branches
}
```

The compiler commonly emits a null check with two outcomes: `input` is null, or it is non-null and `Length` is read.

```csharp
Example("hello");  // Non-null outcome
Example(null);     // Null outcome
```

---

### 5. Null-coalescing operator

```csharp
public string Example(string? input)
{
    return input ?? "default";
}
```

The null-coalescing operator commonly emits a check with two outcomes:

```csharp
Example("value");  // Use input
Example(null);      // Use the fallback
```

---

### 6. Ternary operator

```csharp
public string Example(bool condition)
{
    return condition ? "yes" : "no";
}
```

The condition commonly produces two outcomes:

```csharp
Example(true);   // "yes"
Example(false);  // "no"
```

---

### 7. Pattern matching

Pattern matching can produce compiler-lowered branch shapes that differ from source-level intuition. The exact branch count depends on the generated IL and optimization.

#### Switch expression

```csharp
public string Example(object? obj)
{
    return obj switch
    {
        int i => $"Integer: {i}",
        string s => $"String: {s}",
        null => "Null",
        _ => "Unknown"
    };
}
```

Each pattern arm can produce one or more IL branch outcomes. Use test inputs that exercise the relevant arms, and interpret the report in light of the compiled IL rather than assuming a one-to-one mapping between arms and branches.

#### `is ... or ...` string pattern

```csharp
public bool Example(string text)
{
    return text is "hello" or "world";
}
```

Coverlet aligns this pattern with `text == "hello" || text == "world"` branch semantics. It treats the pattern as one source-level decision with a match outcome and a no-match outcome. For full coverage of this pattern, test at least one matching value and one value that matches neither alternative. A separate test for every listed string is not required by this branch model ([issue #1969](https://github.com/coverlet-coverage/coverlet/issues/1969)).

#### String `switch` null checks

String switch lowering can include a repeated null check in addition to the switch's source-level cases. Coverlet filters the recognized generated check so that exercising the switch cases does not leave an extra, impossible outcome reported as uncovered ([issue #2080](https://github.com/coverlet-coverage/coverlet/issues/2080)).

#### String `switch` with seven or more constants

From seven string constants the compiler looks a value up by its hash, or by its length and one character, before it compares the text. Coverlet does not report the steps of this lookup. It reports one branch per arm and one branch for the default. For full coverage, test every arm and one value that matches none of them ([issue #2130](https://github.com/coverlet-coverage/coverlet/issues/2130)).

---

## Compiler-Generated Branches

Compiler-generated IL can contain conditional paths that do not represent additional decisions in the source. Coverlet filters recognized patterns. The patterns below describe categories addressed by the implementation; they are not a promise that every compiler-generated branch is filtered in every compiler version or language construct.

| Compiler-generated pattern | How to interpret it | Related issue or filter |
| --- | --- | --- |
| Async iterator state-machine branches | State-machine bookkeeping can add IL branches beyond the source logic. | `SkipGeneratedBranchesForAsyncIterator` |
| `await foreach` disposal and exception handling | Enumerator disposal and generated exception paths can add branches. | `SkipGeneratedBranchesForAwaitForeach` |
| `await using` disposal | Generated disposal guards may appear on the `await using` line. The recognized patterns include disposal forms that can involve a pattern-based `DisposeAsync` returning `Task` and generic `IAsyncDisposable` resources with boxing/constrained calls. | `SkipGeneratedBranchesForAwaitUsing`; [#2082](https://github.com/coverlet-coverage/coverlet/issues/2082), [#2086](https://github.com/coverlet-coverage/coverlet/issues/2086) |
| Async lambda return state | An async lambda containing `await using` can have a generated return-state check attributed to an unconditional return. | [#2077](https://github.com/coverlet-coverage/coverlet/issues/2077) |
| Awaiter completion and dispatch | Awaiting can generate a completion check or continuation-interface dispatch. A path can be impossible for the awaitable in use, such as a custom awaiter whose `IsCompleted` always returns `true`; dynamic await can also produce generated dispatch paths. | [#2079](https://github.com/coverlet-coverage/coverlet/issues/2079), [#2083](https://github.com/coverlet-coverage/coverlet/issues/2083) |
| Exception handling in async methods | Awaited catch bodies can generate a catch flag or a handler-selector switch with a default outcome that cannot occur for the method's exception flow. Runtime async and ordinary async state machines can produce different IL shapes. | `SkipBranchGeneratedExceptionFilter`, `SkipBranchGeneratedFinallyBlock`; [#2074](https://github.com/coverlet-coverage/coverlet/issues/2074), [#2085](https://github.com/coverlet-coverage/coverlet/issues/2085) |
| Delegate caching | A compiler-generated delegate-cache check can appear at the first IL instruction. Its location does not make it a source-level decision. | `SkipLambdaCachedField`; [#2081](https://github.com/coverlet-coverage/coverlet/issues/2081) |
| Interpolated `Debug.Assert` message formatting | Interpolated-message formatting can introduce a generated branch separate from the assertion condition. | [#2087](https://github.com/coverlet-coverage/coverlet/issues/2087) |
| Exception filters | Compiler-generated paths for exception filters can be filtered. | `SkipBranchGeneratedExceptionFilter` |
| Finally blocks | Compiler-generated paths for `finally` blocks can be filtered. | `SkipBranchGeneratedFinallyBlock` |

For example, a method can be fully tested for its source-level success and failure cases while an async lambda's generated state flag still appears as a branch. Similarly, when disposal itself throws, the method's closing brace may correctly have no line hit even though the generated null guard around disposal is not a source-level decision.

Filtering is based on recognized IL patterns, not a general proof that all paths are or are not feasible. New compiler versions and language features can introduce new patterns. If an unexpected branch remains, report a minimal reproduction with the target framework, SDK/compiler version, build configuration, coverage output, and relevant IL if available: [Coverlet issues](https://github.com/coverlet-coverage/coverlet/issues).

---

## FAQ

### Why does a simple method show more branches than expected?

Coverlet measures branch outcomes in compiled IL, not just decisions visible in C#. Short-circuit operators, null checks, switch lowering, async state machines, and other compiler transformations can add or reshape IL branches. Some recognized compiler-generated patterns are filtered, so the final report is not necessarily a direct count of all branch instructions in the assembly.

### Is every reported branch a source-level decision that can be tested?

No. Some reported branches correspond to source-level decisions and should be tested for each meaningful outcome. Compiler-generated code can also contain paths that are structurally present in IL but impossible given the method's values or exception flow. Coverlet filters recognized generated patterns, but the filters are pattern-based and may need updates when compilers introduce new IL shapes.

The `IsReachable` value in Coverlet's branch data describes reachability in the method's control-flow graph. It does not by itself prove that an outcome is feasible for every possible value or state of the program.

### How can I get full branch coverage?

Exercise each meaningful source-level decision outcome. For common patterns:

1. For `if (a && b)`, cover `(true, true)`, `(true, false)`, and `(false, *)`.
2. For `if (a || b)`, cover `(false, false)`, `(false, true)`, and `(true, *)`.
3. For `text is "a" or "b"`, cover one matching value and one non-matching value.
4. For null checks, cover both null and non-null inputs where both are valid scenarios.

These are source-level test examples. The exact branch outcomes shown in reports can vary with compiler lowering and Coverlet's recognized generated-code filters.

### Should I aim for 100% branch coverage?

That depends on the project's requirements and risk. High-risk logic may justify a higher target; for other code, focus on meaningful scenarios and the decisions that matter to correctness. A percentage alone does not establish that tests cover the important behaviors.

### Can I exclude code from coverage?

You can exclude entire methods or classes with `ExcludeFromCodeCoverage`:

```csharp
[ExcludeFromCodeCoverage]
public void NotCovered() { }
```

For more granular filtering options, see the *Excluding From Coverage* section in the relevant integration guide:
- [Global Tool](GlobalTool.md#excluding-from-coverage)
- [MSBuild](MSBuildIntegration.md#excluding-from-coverage)
- [VSTest](VSTestIntegration.md#advanced-options-supported-via-runsettings)
- [MTP](Coverlet.MTP.Integration.md#excluding-from-coverage)

---

## Related Issues

- [#1786 - False positive branch coverage for `if` without `else`](https://github.com/coverlet-coverage/coverlet/issues/1786)
- [#1751 - False positive due to short-circuiting operators](https://github.com/coverlet-coverage/coverlet/issues/1751)
- [#1969 - Pattern matching `or` branch coverage alignment](https://github.com/coverlet-coverage/coverlet/issues/1969)
- [#2074 - Runtime async: an await in a catch adds a branch no test can reach (.NET 11.0)](https://github.com/coverlet-coverage/coverlet/issues/2074)
- [#2077 - Async lambda containing await using reports an unreachable branch on an unconditional return](https://github.com/coverlet-coverage/coverlet/issues/2077)
- [#2078 - Branch hit counts include paths that were never taken when a loop condition and break share targets](https://github.com/coverlet-coverage/coverlet/issues/2078)
- [#2079 - Dynamic await reports partial branch coverage for compiler-generated awaiter dispatch](https://github.com/coverlet-coverage/coverlet/issues/2079)
- [#2080 - Unreachable duplicate null check makes a fully exercised string switch report 83% branch coverage](https://github.com/coverlet-coverage/coverlet/issues/2080)
- [#2081 - Delegate-cache checks at the first IL instruction are reported as source branches](https://github.com/coverlet-coverage/coverlet/issues/2081)
- [#2082 - Pattern-based await using counts a generated disposal null guard when DisposeAsync returns Task](https://github.com/coverlet-coverage/coverlet/issues/2082)
- [#2083 - Custom statically typed awaitable adds an impossible IsCompleted branch to an unconditional await](https://github.com/coverlet-coverage/coverlet/issues/2083)
- [#2085 - Three awaited catch handlers leave an unreachable generated dispatch-switch branch in coverage](https://github.com/coverlet-coverage/coverlet/issues/2085)
- [#2086 - Generic IAsyncDisposable resource leaves a generated boxing/null-guard branch in await using coverage](https://github.com/coverlet-coverage/coverlet/issues/2086)
- [#2087 - Passing Debug.Assert with an interpolated message reports an unreachable formatting branch](https://github.com/coverlet-coverage/coverlet/issues/2087)

---

## Summary

| Behavior | Explanation |
| --- | --- |
| `if` without `else` has two outcomes | The condition can enter the body or skip it. |
| `&&` and `||` can produce multiple branch outcomes | Short-circuit evaluation emits multiple conditional IL edges. |
| `?.` and `??` commonly produce null-check outcomes | The compiler emits paths for null and non-null values. |
| Pattern matching can have compiler-dependent branch shapes | Switch lowering may add or remove IL branches; Coverlet filters recognized generated patterns. |
| Async code may contain generated branches | Await, exception handling, async lambdas, and asynchronous disposal can introduce IL paths beyond source-level decisions. |
| Branch hits correspond to executed edges | Shared destinations do not mean every incoming edge was executed. |

**Key takeaway:** Coverlet measures branch behavior in compiled IL and filters known compiler-generated patterns. Use the report to find meaningful source-level outcomes to test, while accounting for compiler-generated paths and the compiler/runtime version used to build the assembly.
