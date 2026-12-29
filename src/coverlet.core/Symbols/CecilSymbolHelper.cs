// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Coverlet.Core.Abstractions;
using Coverlet.Core.Extensions;

using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Collections.Generic;

namespace Coverlet.Core.Symbols
{
  internal class CecilSymbolHelper : ICecilSymbolHelper
  {
    private const int StepOverLineCode = 0xFEEFEE;
    // Create single instance, we cannot collide because we use full method name as key
    private readonly ConcurrentDictionary<string, int[]> _compilerGeneratedBranchesToExclude = new();
    private readonly ConcurrentDictionary<string, List<int>> _sequencePointOffsetToSkip = new();
    private readonly ConcurrentDictionary<string, HashSet<string>> _backingFieldCache = new();

    // Experimental: set COVERLET_EXPERIMENTAL_AUTOPROP_BACKING_FIELD_CACHE=1 to enable the
    // cached O(1) backing-field lookup instead of the default O(N) LINQ scan.
    // When the variable is absent or falsy the behaviour is identical to the current master branch.
    private static readonly bool s_useBackingFieldCache =
        IsExperimentalFlagSet("COVERLET_EXPERIMENTAL_AUTOPROP_BACKING_FIELD_CACHE");

    private static bool IsExperimentalFlagSet(string name)
    {
      string value = Environment.GetEnvironmentVariable(name);
      return !string.IsNullOrEmpty(value) &&
             value != "0" &&
             !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
    }

    // In case of nested compiler generated classes, only the root one presents the CompilerGenerated attribute.
    // So let's search up to the outermost declaring type to find the attribute
    private static bool IsCompilerGenerated(MethodDefinition methodDefinition)
    {
      TypeDefinition declaringType = methodDefinition.DeclaringType;
      while (declaringType != null)
      {
        if (declaringType.CustomAttributes.Any(ca => ca.AttributeType.FullName == typeof(CompilerGeneratedAttribute).FullName))
        {
          return true;
        }
        declaringType = declaringType.DeclaringType;
      }

      return false;
    }

    private static bool IsCompilerGenerated(FieldDefinition fieldDefinition)
    {
      // State machines of lambdas are nested in a display class and only the outermost type carries the attribute
      TypeDefinition declaringType = fieldDefinition.DeclaringType;
      while (declaringType != null)
      {
        if (declaringType.CustomAttributes.Any(ca => ca.AttributeType.FullName == typeof(CompilerGeneratedAttribute).FullName))
        {
          return true;
        }
        declaringType = declaringType.DeclaringType;
      }

      return false;
    }

    private static bool IsCompilerGeneratedField(Instruction instruction, out FieldDefinition field)
    {
      switch (instruction.Operand)
      {
        case FieldDefinition fieldDefinition when IsCompilerGenerated(fieldDefinition):
          field = fieldDefinition;
          return true;
        case FieldReference fieldReference when IsCompilerGenerated(fieldReference.Resolve()):
          field = fieldReference.Resolve();
          return true;
        default:
          field = null;
          return false;
      }
    }

    // .NET 11 runtime-async methods are marked MethodImplAttributes.Async (0x2000)
    // instead of being lowered to an IAsyncStateMachine. Mono.Cecil 0.11.6 has no
    // named enum value for the flag, so we test the raw bit.
    private const MethodImplAttributes RuntimeAsyncMethodImplFlag = (MethodImplAttributes)0x2000;

    private static bool IsRuntimeAsyncMethod(MethodDefinition methodDefinition)
    {
      return (methodDefinition.ImplAttributes & RuntimeAsyncMethodImplFlag) != 0;
    }

    private static bool IsMoveNextInsideAsyncStateMachine(MethodDefinition methodDefinition)
    {
      if (methodDefinition.FullName.EndsWith("::MoveNext()") && IsCompilerGenerated(methodDefinition))
      {
        foreach (InterfaceImplementation implementedInterface in methodDefinition.DeclaringType.Interfaces)
        {
          if (implementedInterface.InterfaceType.FullName == "System.Runtime.CompilerServices.IAsyncStateMachine")
          {
            return true;
          }
        }
      }

      return false;
    }

    private static bool IsMoveNextInsideAsyncIterator(MethodDefinition methodDefinition)
    {
      if (methodDefinition.FullName.EndsWith("::MoveNext()") && IsCompilerGenerated(methodDefinition))
      {
        foreach (InterfaceImplementation implementedInterface in methodDefinition.DeclaringType.Interfaces)
        {
          if (implementedInterface.InterfaceType.FullName.StartsWith("System.Collections.Generic.IAsyncEnumerator`1<"))
          {
            return true;
          }
        }
      }

      return false;
    }

    private static bool IsMoveNextInsideEnumerator(MethodDefinition methodDefinition)
    {
      if (!methodDefinition.FullName.EndsWith("::MoveNext()"))
      {
        return false;
      }

      if (methodDefinition.DeclaringType.CustomAttributes.Any(ca => ca.AttributeType.FullName == typeof(CompilerGeneratedAttribute).FullName))
      {
        foreach (InterfaceImplementation implementedInterface in methodDefinition.DeclaringType.Interfaces)
        {
          if (implementedInterface.InterfaceType.FullName == "System.Collections.IEnumerator")
          {
            return true;
          }
        }
      }

      return false;
    }

    private static bool IsMoveNextInsideAsyncStateMachineProlog(MethodDefinition methodDefinition)
    {
      /*
          int num = <>1__state;
          IL_0000: ldarg.0
          IL_0001: ldfld ...::'<>1__state'
          IL_0006: stloc.0
      */

      return (methodDefinition.Body.Instructions[0].OpCode == OpCodes.Ldarg_0 ||
              methodDefinition.Body.Instructions[0].OpCode == OpCodes.Ldarg) &&

              methodDefinition.Body.Instructions[1].OpCode == OpCodes.Ldfld &&
              ((methodDefinition.Body.Instructions[1].Operand is FieldDefinition fd && fd.Name == "<>1__state") ||
              (methodDefinition.Body.Instructions[1].Operand is FieldReference fr && fr.Name == "<>1__state")) &&

              (methodDefinition.Body.Instructions[2].OpCode == OpCodes.Stloc &&
              methodDefinition.Body.Instructions[2].Operand is VariableDefinition vd && vd.Index == 0) ||
              methodDefinition.Body.Instructions[2].OpCode == OpCodes.Stloc_0;
    }

    private static bool SkipMoveNextPrologueBranches(Instruction instruction)
    {
      /*
             If method is a generated MoveNext we'll skip first branches (could be a switch or a series of branches) 
             that check state machine value to jump to correct state (for instance after a true async call)
             Check if it's a Cond_Branch on state machine current value int num = <>1__state;
             We are on branch OpCode so we need to go back by max 3 operation to reach ldloc.0 the load of "num"
             Max 3 because we handle following patterns

              Swich

              // switch (num)
              IL_0007: ldloc.0                        2
              // (no C# code)
              IL_0008: switch (IL_0037, IL_003c, ...  1
              ...

              Single branch

              // if (num != 0)
              IL_0007: ldloc.0           2
              // (no C# code)
              IL_0008: brfalse.s IL_000c 1
              IL_000a: br.s IL_000e
              IL_000c: br.s IL_0049
              IL_000e: nop
              ...

              More tha one branch

              // if (num != 0)
              IL_0007: ldloc.0
              // (no C# code)
              IL_0008: brfalse.s IL_0012
              IL_000a: br.s IL_000c
              // if (num == 1)
              IL_000c: ldloc.0       3
              IL_000d: ldc.i4.1      2
              IL_000e: beq.s IL_0014 1
              // (no C# code)
              IL_0010: br.s IL_0019
              IL_0012: br.s IL_0060
              IL_0014: br IL_00e5
              IL_0019: nop
              ...

              so we know that current branch are checking that field and we're not interested in.
      */

      Instruction current = instruction.Previous;
      for (int instructionBefore = 3; instructionBefore > 0 && current.Previous != null; current = current.Previous, instructionBefore--)
      {
        if (
                (current.OpCode == OpCodes.Ldloc && current.Operand is VariableDefinition vo && vo.Index == 0) ||
                current.OpCode == OpCodes.Ldloc_0
            )
        {
          return true;
        }
      }
      return false;
    }

    private static bool SkipIsCompleteAwaiters(Instruction instruction)
    {
      // Skip get_IsCompleted to avoid unuseful branch due to async/await state machine
      if (
              instruction.Previous.Operand is MethodReference operand &&
              operand.Name == "get_IsCompleted" &&
              (
                  operand.DeclaringType.FullName.StartsWith("System.Runtime.CompilerServices.TaskAwaiter") ||
                  operand.DeclaringType.FullName.StartsWith("System.Runtime.CompilerServices.ValueTaskAwaiter") ||
                  operand.DeclaringType.FullName.StartsWith("System.Runtime.CompilerServices.ConfiguredTaskAwaitable") ||
                  operand.DeclaringType.FullName.StartsWith("System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable")
              )
              &&
              (
                  operand.DeclaringType.Scope.Name == "System.Runtime" ||
                  operand.DeclaringType.Scope.Name == "netstandard" ||
                  operand.DeclaringType.Scope.Name == "mscorlib" ||
                  operand.DeclaringType.Scope.Name == "System.Threading.Tasks" ||
                  operand.DeclaringType.Scope.Name == "System.Threading.Tasks.Extensions"
              )
         )
      {
        return true;
      }
      return false;
    }

    private static bool SkipDynamicCallSiteCache(Instruction branch)
    {
      /*
          Dynamic call-site initialization (Release):

          ldsfld    CallSite<T> <>o__N::<>p__M
          brtrue.s  USE_SITE
          ...       // construct binder
          call      CallSite<T>::Create(CallSiteBinder)
          stsfld    CallSite<T> <>o__N::<>p__M
        USE_SITE:
          ...

          Debug branches to initialization with brfalse and uses an unconditional branch to USE_SITE.
          The loaded and stored fields must be the same call site.
      */
      if (branch.Previous?.OpCode != OpCodes.Ldsfld || branch.Previous.Operand is not FieldReference field ||
          !field.Name.StartsWith("<>p__", StringComparison.Ordinal) ||
          !field.DeclaringType.Name.StartsWith("<>o__", StringComparison.Ordinal) ||
          field.FieldType is not GenericInstanceType site || site.ElementType.FullName != "System.Runtime.CompilerServices.CallSite`1" ||
          branch.Operand is not Instruction target)
      {
        return false;
      }

      Instruction initialization;
      Instruction continuation;
      if (branch.OpCode.Code is Code.Brtrue or Code.Brtrue_S)
      {
        initialization = branch.Next;
        continuation = target;
      }
      else if (branch.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
               branch.Next?.OpCode.Code is Code.Br or Code.Br_S && branch.Next.Operand is Instruction jump)
      {
        initialization = target;
        continuation = jump;
      }
      else
      {
        return false;
      }

      bool createsCallSite = false;
      for (Instruction current = initialization; current is not null && current.Offset < continuation.Offset; current = current.Next)
      {
        if (current.OpCode == OpCodes.Call && current.Operand is MethodReference method &&
            method.Name == "Create" && method.DeclaringType is GenericInstanceType type &&
            type.ElementType.FullName == "System.Runtime.CompilerServices.CallSite`1")
        {
          createsCallSite = true;
        }
        if (createsCallSite && current.OpCode == OpCodes.Stsfld && current.Operand is FieldReference stored &&
            stored.FullName == field.FullName)
        {
          return true;
        }
      }

      return false;
    }

    private static bool IsAwaitSuspensionBlock(Instruction branch, out Instruction target)
    {
      /*
          Await completion branches over the suspension and resume paths:

          brtrue.s  COMPLETED
          ...
          stfld     int32 <StateMachine>::<>1__state
          ...
          stfld     <Awaiter> <StateMachine>::<>u__N
          ...
          call      <Builder>::AwaitOnCompleted<...>(...) // or AwaitUnsafeOnCompleted
          leave     EXIT
          ...       // resume: reload awaiter and reset state
        COMPLETED:
          ...

          Only the state store, awaiter store and continuation registration between the branch
          and its target are required by this helper.
      */
      target = branch.Operand as Instruction;
      if (branch.OpCode.Code is not (Code.Brtrue or Code.Brtrue_S) || target is null || target.Offset <= branch.Offset)
      {
        return false;
      }

      bool storesState = false;
      bool storesAwaiter = false;
      bool registersContinuation = false;
      for (Instruction current = branch.Next; current is not null && current.Offset < target.Offset; current = current.Next)
      {
        if (current.OpCode == OpCodes.Stfld && current.Operand is FieldReference field)
        {
          storesState |= field.Name == "<>1__state";
          storesAwaiter |= field.Name.StartsWith("<>u__", StringComparison.Ordinal);
        }
        if (current.OpCode == OpCodes.Call && current.Operand is GenericInstanceMethod method &&
            method.Name is "AwaitOnCompleted" or "AwaitUnsafeOnCompleted" && method.GenericArguments.Count == 2)
        {
          registersContinuation = true;
        }
      }

      return storesState && storesAwaiter && registersContinuation;
    }

    private static bool SkipCustomAwaitCompletion(Instruction branch)
    {
      /*
          A statically typed custom awaiter has the same completion check as a framework awaiter:

          ldloca.s  V_awaiter                 // or ldloc for a reference awaiter
          constrained. T                     // optional, for a generic awaiter
          callvirt  bool Awaiter::get_IsCompleted()
          brtrue.s  COMPLETED                // generated branch
          ...                                // see IsAwaitSuspensionBlock
        COMPLETED:
          ldloca.s  V_awaiter                 // same local, possibly with intervening loads
          constrained. T                     // optional
          callvirt  Awaiter::GetResult()

          Either member can be inherited, so their declaring types may differ. Matching the
          receiver and completed path distinguishes the generated check from a user-written
          condition on IsCompleted.
      */
      if (branch.Previous?.Operand is not MethodReference getter ||
          branch.Previous.OpCode.Code is not (Code.Call or Code.Callvirt) || getter.Name != "get_IsCompleted" ||
          getter.ReturnType.FullName != "System.Boolean" || getter.Parameters.Count != 0 ||
          !IsAwaitSuspensionBlock(branch, out Instruction target))
      {
        return false;
      }

      Instruction checkedAwaiter = GetReceiverLoad(branch.Previous);
      if (checkedAwaiter is null ||
          !(TryGetLocalIndex(checkedAwaiter, isAddress: true, out int checkedIndex) ||
            TryGetLocalIndex(checkedAwaiter, isAddress: false, out checkedIndex)))
      {
        return false;
      }

      // The completed path reloads the same awaiter and invokes GetResult, not user code.
      for (Instruction current = target; current is not null && current.Offset < target.Offset + 20; current = current.Next)
      {
        Instruction resultReceiver = GetReceiverLoad(current);
        if (current.OpCode.Code is Code.Call or Code.Callvirt && current.Operand is MethodReference result &&
            result.Name == "GetResult" && result.Parameters.Count == 0 && resultReceiver is not null &&
            (TryGetLocalIndex(resultReceiver, isAddress: true, out int resultIndex) ||
             TryGetLocalIndex(resultReceiver, isAddress: false, out resultIndex)) && resultIndex == checkedIndex)
        {
          return true;
        }
        if (current.OpCode.FlowControl is FlowControl.Cond_Branch or FlowControl.Branch or FlowControl.Return)
        {
          break;
        }
      }

      return false;

      static Instruction GetReceiverLoad(Instruction call)
      {
        Instruction previous = call.Previous;
        return previous?.OpCode == OpCodes.Constrained ? previous.Previous : previous;
      }
    }

    private static bool IsDynamicAwaitCompletion(Instruction branch)
    {
      /*
          Dynamic await obtains and converts IsCompleted through call sites:

          ldstr     "IsCompleted"
          ...                                // initialize and invoke dynamic call sites
          callvirt  Func<CallSite, object, bool>::Invoke(...)
          brtrue.s  COMPLETED                // generated completion branch
          ...                                // store state and awaiter
          ...                                // AwaitOnCompleted<INotifyCompletion, ...>
          ...                                // AwaitUnsafeOnCompleted<ICriticalNotifyCompletion, ...>
          ...                                // resume path
        COMPLETED:
          ...                                // dynamic GetResult call site

          The helper requires both continuation forms and the GetResult call site at the target.
      */
      if (branch.Previous?.OpCode != OpCodes.Callvirt || branch.Previous.Operand is not MethodReference invoke ||
          invoke.Name != "Invoke" || !invoke.DeclaringType.FullName.StartsWith("System.Func`3<System.Runtime.CompilerServices.CallSite,", StringComparison.Ordinal) ||
          !IsAwaitSuspensionBlock(branch, out Instruction target))
      {
        return false;
      }

      bool safe = false;
      bool critical = false;
      for (Instruction current = branch.Next; current is not null && current.Offset < target.Offset; current = current.Next)
      {
        if (current.OpCode == OpCodes.Call && current.Operand is GenericInstanceMethod method && method.GenericArguments.Count == 2)
        {
          safe |= method.Name == "AwaitOnCompleted" && method.GenericArguments[0].FullName == "System.Runtime.CompilerServices.INotifyCompletion";
          critical |= method.Name == "AwaitUnsafeOnCompleted" && method.GenericArguments[0].FullName == "System.Runtime.CompilerServices.ICriticalNotifyCompletion";
        }
      }

      if (!safe || !critical || !IsDynamicGetResultSite(target))
      {
        return false;
      }

      for (Instruction current = branch.Previous; current is not null; current = current.Previous)
      {
        if (current.OpCode == OpCodes.Ldstr && current.Operand is string name && name == "IsCompleted")
        {
          return true;
        }
        if (current.OpCode.FlowControl is FlowControl.Return or FlowControl.Throw)
        {
          break;
        }
      }

      return false;
    }

    private static bool IsDynamicGetResultSite(Instruction target)
    {
      /*
          The completed dynamic-await path starts by initializing the GetResult call site:

        COMPLETED:
          ldarg.0                            // present in Debug, absent in Release
          ldsfld    CallSite<T> <>o__N::<>p__M
          brtrue.s  USE_SITE                 // Debug uses brfalse followed by br
          ...
          ldstr     "GetResult"
          ...
          call      CallSite<T>::Create(CallSiteBinder)
          stsfld    CallSite<T> <>o__N::<>p__M
        USE_SITE:
          ...
      */
      Instruction load = target.OpCode.Code is Code.Ldarg_0 or Code.Ldarg or Code.Ldarg_S ? target.Next : target;
      Instruction guard = load?.Next;
      if (load?.OpCode != OpCodes.Ldsfld || guard is null || !SkipDynamicCallSiteCache(guard))
      {
        return false;
      }

      Instruction initialization = guard.OpCode.Code is Code.Brtrue or Code.Brtrue_S ? guard.Next : (Instruction)guard.Operand;
      Instruction continuation = guard.OpCode.Code is Code.Brtrue or Code.Brtrue_S ? (Instruction)guard.Operand : (Instruction)guard.Next.Operand;
      for (Instruction current = initialization; current is not null && current.Offset < continuation.Offset; current = current.Next)
      {
        if (current.OpCode == OpCodes.Ldstr && current.Operand is string name && name == "GetResult")
        {
          return true;
        }
      }

      return false;
    }

    private static bool SkipDynamicAwaitBranch(Instruction branch)
    {
      /*
          In addition to the completion branch, dynamic await selects a continuation interface:

          ldloc     V_awaiter
          isinst    System.Runtime.CompilerServices.ICriticalNotifyCompletion
          stloc     V_critical
          ...
          ldloc     V_critical
          brtrue.s  CRITICAL                 // generated interface-selection branch
          ldloc     V_awaiter
          castclass System.Runtime.CompilerServices.INotifyCompletion
          ...
          call      <Builder>::AwaitOnCompleted<INotifyCompletion, ...>(...)
          br.s      CONTINUE
        CRITICAL:
          ...
          call      <Builder>::AwaitUnsafeOnCompleted<ICriticalNotifyCompletion, ...>(...)

          Both local identities must agree, and the branch must lie inside a recognized dynamic
          await completion block. Debug may store the state machine in a local before the test.
      */
      if (IsDynamicAwaitCompletion(branch))
      {
        return true;
      }

      if (branch.OpCode.Code is not (Code.Brtrue or Code.Brtrue_S) ||
          branch.Operand is not Instruction target || branch.Next?.Next?.OpCode != OpCodes.Castclass ||
          branch.Next.Next.Operand is not TypeReference cast || cast.FullName != "System.Runtime.CompilerServices.INotifyCompletion")
      {
        return false;
      }

      if (branch.Previous is null || !TryGetLocalIndex(branch.Previous, isAddress: false, out int testedIndex) ||
          !TryGetLocalIndex(branch.Next, isAddress: false, out int awaiterIndex))
      {
        return false;
      }

      bool testsCriticalAwaiter = false;
      for (Instruction current = branch.Previous.Previous; current is not null; current = current.Previous)
      {
        if (current.OpCode == OpCodes.Isinst && current.Operand is TypeReference type &&
            type.FullName == "System.Runtime.CompilerServices.ICriticalNotifyCompletion" &&
            current.Previous is not null && TryGetLocalIndex(current.Previous, isAddress: false, out int checkedAwaiterIndex) &&
            checkedAwaiterIndex == awaiterIndex && current.Next is not null &&
            TryGetStoredLocalIndex(current.Next, out int storedIndex) && storedIndex == testedIndex)
        {
          testsCriticalAwaiter = true;
        }
        if (current.Operand is Instruction end && end.Offset > target.Offset && IsDynamicAwaitCompletion(current))
        {
          return testsCriticalAwaiter;
        }
      }

      return false;
    }

    private static bool SkipLambdaCachedField(Instruction instruction)
    {
      /*
          Lambda cached field pattern

          IL_0074: ldloca.s 1
          IL_0076: call instance void [System.Runtime]System.Runtime.CompilerServices.TaskAwaiter::GetResult()
          IL_007b: nop
          IL_007c: ldarg.0
          IL_007d: ldarg.0
          IL_007e: ldfld class [System.Runtime]System.Collections.Generic.IEnumerable`1<object> Coverlet.Core.Samples.Tests.Issue_730/'<DoSomethingAsyncWithLinq>d__1'::objects
          IL_0083: ldsfld class [System.Runtime]System.Func`2<object, object> Coverlet.Core.Samples.Tests.Issue_730/'<>c'::'<>9__1_0'
          IL_0088: dup
          IL_0089: brtrue.s IL_00a2 -> CHECK IF CACHED FIELD IS NULL OR JUMP TO DELEGATE USAGE

          (INIT STATIC FIELD)
          IL_008b: pop
          IL_008c: ldsfld class Coverlet.Core.Samples.Tests.Issue_730/'<>c' Coverlet.Core.Samples.Tests.Issue_730/'<>c'::'<>9'
          IL_0091: ldftn instance object Coverlet.Core.Samples.Tests.Issue_730/'<>c'::'<DoSomethingAsyncWithLinq>b__1_0'(object)
          IL_0097: newobj instance void class [System.Runtime]System.Func`2<object, object>::.ctor(object, native int)
          IL_009c: dup
          IL_009d: stsfld class [System.Runtime]System.Func`2<object, object> Coverlet.Core.Samples.Tests.Issue_730/'<>c'::'<>9__1_0'

          (USE DELEGATE FIELD)
          IL_00a2: call class [System.Runtime]System.Collections.Generic.IEnumerable`1<!!1> [System.Linq]System.Linq.Enumerable::Select<object, object>(class [System.Runtime]System.Collections.Generic.IEnumerable`1<!!0>, class [System.Runtime]System.Func`2<!!0, !!1>)

          A capturing lambda is cached in an instance field of its display class, so the check uses ldfld

          IL_002c: ldloc.0
          IL_002d: ldfld class [System.Runtime]System.Func`2<int32, bool> C/'<>c__DisplayClass0_0'::'<>9__0'
          IL_0032: dup
          IL_0033: brtrue.s IL_004c
       */

      Instruction current = instruction.Previous;
      for (int instructionBefore = 2; instructionBefore > 0 && current != null; current = current.Previous, instructionBefore--)
      {
        // LambdaCacheField  https://github.com/dotnet/roslyn/blob/e704ca635bd6de70a0250e34c4567c7a28fa9f6d/src/Compilers/CSharp/Portable/Symbols/Synthesized/GeneratedNameKind.cs#L31
        // https://github.com/dotnet/roslyn/blob/master/src/Compilers/CSharp/Portable/Symbols/Synthesized/GeneratedNames.cs#L145
        // Cecil may surface the operand as FieldDefinition or FieldReference depending on whether the type is in the
        // same module (FieldDefinition) or referenced from another assembly (FieldReference). Both must be handled.
        if ((current.OpCode == OpCodes.Ldsfld || current.OpCode == OpCodes.Ldfld) && IsLambdaCachedField(current.Operand))
        {
          return true;
        }
      }
      return false;
    }

    private static bool IsLambdaCachedField(object operand) =>
      operand switch
      {
        FieldDefinition fd when fd.Name.StartsWith("<>9_") && IsCompilerGenerated(fd) => true,
        FieldReference fr when fr.Name.StartsWith("<>9_") && IsCompilerGenerated(fr.Resolve()) => true,
        _ => false
      };

    private static bool SkipDelegateCacheField(Instruction instruction)
    {
      /*
          Delegate cached field pattern (e.g. method groups)

          IL_0001: ldc.i4.1
          IL_0002: newarr       [System.Runtime]System.Int32
          IL_0007: dup
          IL_0008: ldc.i4.0
          IL_0009: ldc.i4.1
          IL_000a: stelem.i4
          IL_000b: ldsfld       class [System.Runtime]System.Func`2<int32, int32> Coverlet.Core.Samples.Tests.Issue_1447/'<>O'::'<0>__Map'
          IL_0010: dup
          IL_0011: brtrue.s     IL_0026 -> CHECK IF CACHED FIELD IS NULL OR JUMP TO DELEGATE USAGE

          IL_0013: pop
          IL_0014: ldnull
          IL_0015: ldftn        int32 Coverlet.Core.Samples.Tests.Issue_1447::Map(int32)
          IL_001b: newobj       instance void class [System.Runtime]System.Func`2<int32, int32>::.ctor(object, native int)
          IL_0020: dup
          IL_0021: stsfld       class [System.Runtime]System.Func`2<int32, int32> Coverlet.Core.Samples.Tests.Issue_1447/'<>O'::'<0>__Map'

          (USE DELEGATE FIELD)
          IL_0026: call         class [System.Runtime]System.Collections.Generic.IEnumerable`1<!!1> [System.Linq]System.Linq.Enumerable::Select<int32, int32>(class [System.Runtime] System.Collections.Generic.IEnumerable`1<!!0>, class [System.Runtime] System.Func`2<!!0, !!1>)
       */

      Instruction current = instruction.Previous;
      for (int instructionBefore = 2; instructionBefore > 0 && current != null; current = current.Previous, instructionBefore--)
      {
        // https://github.com/dotnet/roslyn/blob/main/src/Compilers/CSharp/Portable/Symbols/Synthesized/GeneratedNames.cs#L513
        // Cecil may surface the operand as FieldDefinition or FieldReference. Both must be handled.
        if (current.OpCode == OpCodes.Ldsfld && IsDelegateCachedField(current.Operand))
        {
          return true;
        }
      }
      return false;
    }

    private static bool IsDelegateCachedField(object operand) =>
      operand switch
      {
        FieldDefinition fd when Regex.IsMatch(fd.Name, "^<\\d+>__") && IsCompilerGenerated(fd) => true,
        FieldReference fr when Regex.IsMatch(fr.Name, "^<\\d+>__") && IsCompilerGenerated(fr.Resolve()) => true,
        _ => false
      };

    private static bool SkipGeneratedBranchForExceptionRethrown(List<Instruction> instructions, Instruction instruction)
    {
      /* 
          In case of exception re-thrown inside the catch block, 
          the compiler generates a branch to check if the exception reference is null.

          // Debug version:
          IL_00b4: isinst [System.Runtime]System.Exception
          IL_00b9: stloc.s 6
          IL_00bb: ldloc.s 6
          IL_00bd: brtrue.s IL_00c6

          // Release version:
          IL_008A: isinst[System.Runtime]System.Exception
          IL_008F: dup
          IL_0090: brtrue.s IL_0099

          So we can go back to previous instructions and skip this branch if recognize that type of code block.
          There are differences between debug and release configuration so we just look for the highlights.
      */

      int branchIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());

      return new[] { 2, 3 }.Any(x => branchIndex >= x &&
                                     instructions[branchIndex - x].OpCode == OpCodes.Isinst &&
                                     instructions[branchIndex - x].Operand is TypeReference tr &&
                                     tr.FullName == "System.Exception")
          &&
          // check for throw opcode after branch
          instructions.Count - branchIndex >= 3 &&
          instructions[branchIndex + 1].OpCode == OpCodes.Ldarg &&
          instructions[branchIndex + 2].OpCode == OpCodes.Ldfld &&
          instructions[branchIndex + 3].OpCode == OpCodes.Throw;
    }

    private bool SkipGeneratedBranchesForExceptionHandlers(MethodDefinition methodDefinition, Instruction instruction, List<Instruction> bodyInstructions)
    {
      /*
          This method is used to parse compiler generated code inside async state machine and find branches generated for exception catch blocks.
          There are differences between debug and release configuration. Also variations of the shown examples exist e.g. multiple catch blocks, 
          nested catch blocks... Therefore we just look for the highlights.
          Typical generated code for catch block is:

          // Debug version:
          catch ...
          {
              // (no C# code)
              IL_0028: stloc.2
              // object obj2 = <>s__1 = obj;
              IL_0029: ldarg.0
              // (no C# code)
              IL_002a: ldloc.2
              IL_002b: stfld object ...::'<>s__1'
              // <>s__2 = 1;
              IL_0030: ldarg.0
              IL_0031: ldc.i4.1
              IL_0032: stfld int32 ...::'<>s__2'      <- store 1 into <>s__2
              // (no C# code)
              IL_0037: leave.s IL_0039
          } // end handle

          // int num2 = <>s__2;
          IL_0039: ldarg.0
          IL_003a: ldfld int32 ...::'<>s__2'          <- load <>s__2 value and check if 1
          IL_003f: stloc.3
          // if (num2 == 1)
          IL_0040: ldloc.3
          IL_0041: ldc.i4.1
          IL_0042: beq.s IL_0049                      <- BRANCH : if <>s__2 value is 1 go to exception handler code
          IL_0044: br IL_00d6                         
          IL_0049: nop                                <- start exception handler code

          // Release version:
          catch ...
          {
              IL_001D: stloc.3
              IL_001E: ldarg.0
              IL_001F: ldloc.3
              IL_0020: stfld     object Coverlet.Core.Samples.Tests.CatchBlock / '<ParseAsync>d__0'::'<>7__wrap1'
              IL_0025: ldc.i4.1
              IL_0026: stloc.2
              IL_0027: leave.s IL_0029
          } // end handler

          IL_0029: ldloc.2
          IL_002A: ldc.i4.1
          IL_002B: bne.un.s IL_00AC


          In case of multiple catch blocks as
          try
          {
          }
          catch (ExceptionType1)
          {
          }
          catch (ExceptionType2)
          {
          }

          generated IL contains multiple branches:

          // Debug version:
          catch ...(type1)
          {
              ...
          }
          catch ...(type2)
          {
              ...
          }
          // int num2 = <>s__2;
          IL_0039: ldarg.0
          IL_003a: ldfld int32 ...::'<>s__2'          <- load <>s__2 value and check if 1
          IL_003f: stloc.3
          // if (num2 == 1)
          IL_0040: ldloc.3
          IL_0041: ldc.i4.1
          IL_0042: beq.s IL_0049                      <- BRANCH 1 (type 1)
          IL_0044: br IL_00d6                         

          // if (num2 == 2)
          IL_0067: ldloc.s 4
          IL_0069: ldc.i4.2
          IL_006a: beq IL_0104                        <- BRANCH 2 (type 2)

          // (no C# code)
          IL_006f: br IL_0191

          // Release version:
          catch ...(type1)
          {
              ...
          }
          catch ...(type2)
          {
              ...
          }
          IL_003E: ldloc.2
          IL_003F: ldc.i4.1
          IL_0040: beq.s IL_004E

          IL_0042: ldloc.2/
          IL_0043: ldc.i4.2
          IL_0044: beq IL_00CD

          IL_0049: br IL_0147
      */
      if (!_compilerGeneratedBranchesToExclude.ContainsKey(methodDefinition.FullName))
      {
        var detectedBranches = new List<int>();
        Collection<ExceptionHandler> handlers = methodDefinition.Body.ExceptionHandlers;

        int numberOfCatchBlocks = 1;
        foreach (ExceptionHandler handler in handlers)
        {
          if (handlers.Any(h => h.HandlerStart == handler.HandlerEnd))
          {
            // In case of multiple consecutive catch block
            numberOfCatchBlocks++;
            continue;
          }

          int currentIndex = bodyInstructions.BinarySearch(handler.HandlerEnd, new InstructionByOffsetComparer());

          // With three or more awaited catch blocks the compiler picks the handler body with a single switch
          // instead of beq/bne.un, so its default target can't be reached:
          //
          // Debug:   ldarg.0 / ldfld '<>s__2' / stloc / ldloc / ldc.i4.1 / sub / switch (...)
          // Release: ldloc.2 / ldc.i4.1 / sub / switch (...)
          int switchIndex = currentIndex < 0 ? 0 : Enumerable.Range(currentIndex + 3, 4).FirstOrDefault(x =>
              x < bodyInstructions.Count &&
              bodyInstructions[x].OpCode == OpCodes.Switch &&
              bodyInstructions[x - 1].OpCode == OpCodes.Sub &&
              bodyInstructions[x - 2].OpCode == OpCodes.Ldc_I4 && (int)bodyInstructions[x - 2].Operand == 1 &&
              bodyInstructions[x - 3].OpCode == OpCodes.Ldloc);

          if (switchIndex > 0)
          {
            detectedBranches.Add(bodyInstructions[switchIndex].Offset);
            continue;
          }

          for (int i = 0; i < numberOfCatchBlocks; i++)
          {
            // We expect the first branch after the end of the handler to be no more than five instructions away.
            int firstBranchIndex = currentIndex + Enumerable.Range(1, 5).FirstOrDefault(x =>
                currentIndex + x < bodyInstructions.Count &&
                bodyInstructions[currentIndex + x].OpCode == OpCodes.Beq ||
                bodyInstructions[currentIndex + x].OpCode == OpCodes.Bne_Un);

            if (bodyInstructions.Count - firstBranchIndex > 2 &&
                bodyInstructions[firstBranchIndex - 1].OpCode == OpCodes.Ldc_I4 &&
                bodyInstructions[firstBranchIndex - 2].OpCode == OpCodes.Ldloc)
            {
              detectedBranches.Add(bodyInstructions[firstBranchIndex].Offset);
            }

            currentIndex = firstBranchIndex;
          }
        }

        _compilerGeneratedBranchesToExclude.TryAdd(methodDefinition.FullName, [.. detectedBranches]);
      }

      return _compilerGeneratedBranchesToExclude[methodDefinition.FullName].Contains(instruction.Offset);
    }

    private static bool SkipGeneratedBranchesForAwaitForeach(List<Instruction> instructions, Instruction instruction)
    {
      // An "await foreach" causes four additional branches to be generated
      // by the compiler.  We want to skip the last three, but we want to
      // keep the first one.
      //
      // (1) At each iteration of the loop, a check that there is another
      //     item in the sequence.  This is a branch that we want to keep,
      //     because it's basically "should we stay in the loop or not?",
      //     which is germane to code coverage testing.
      // (2) A check near the end for whether the IAsyncEnumerator was ever
      //     obtained, so it can be disposed.
      // (3) A check for whether an exception was thrown in the most recent
      //     loop iteration.
      // (4) A check for whether the exception thrown in the most recent
      //     loop iteration has (at least) the type System.Exception.
      //
      // If we're looking at any of the last three of those four branches,
      // we should be skipping it.

      int currentIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());

      return CheckForAsyncEnumerator(instructions, instruction, currentIndex) ||
             CheckIfExceptionThrown(instructions, instruction, currentIndex) ||
             CheckThrownExceptionType(instructions, instruction, currentIndex);

      // The pattern for the "should we stay in the loop or not?", which we don't
      // want to skip (so we have no method to try to find it), looks like this:
      //
      // IL_0111: ldloca.s 4
      // IL_0113: call instance !0 valuetype [System.Private.CoreLib]System.Runtime.CompilerServices.ValueTaskAwaiter`1<bool>::GetResult()
      // IL_0118: brtrue IL_0047
      //
      // In Debug mode, there are additional things that happen in between
      // the "call" and branch, but it's the same idea either way: branch
      // if GetResult() returned true.

      static bool CheckForAsyncEnumerator(List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // We're looking for the following pattern, which checks whether a
        // compiler-generated field of type IAsyncEnumerator<> is null.
        //
        // IL_012b: ldarg.0
        // IL_012c: ldfld class [System.Private.CoreLib]System.Collections.Generic.IAsyncEnumerator`1<int32> AwaitForeachStateMachine/'<AsyncAwait>d__0'::'<>7__wrap1'
        // IL_0131: brfalse.s IL_0196

        if (instruction.OpCode != OpCodes.Brfalse &&
            instruction.OpCode != OpCodes.Brfalse_S)
        {
          return false;
        }

        if (currentIndex >= 2 &&
            (instructions[currentIndex - 2].OpCode == OpCodes.Ldarg ||
             instructions[currentIndex - 2].OpCode == OpCodes.Ldarg_0) &&
            instructions[currentIndex - 1].OpCode == OpCodes.Ldfld &&
            IsCompilerGeneratedField(instructions[currentIndex - 1], out FieldDefinition field) &&
            field.FieldType.FullName.StartsWith("System.Collections.Generic.IAsyncEnumerator")
           )
        {
          return true;
        }

        return false;
      }

      static bool CheckIfExceptionThrown(List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // Here, we want to find a pattern where we're checking whether a
        // compiler-generated field of type Object is null.  To narrow our
        // search down and reduce the odds of false positives, we'll also
        // expect a call to GetResult() to precede the loading of the field's
        // value.  The basic pattern looks like this:
        //
        // IL_018f: ldloca.s 2
        // IL_0191: call instance void [System.Private.CoreLib]System.Runtime.CompilerServices.ValueTaskAwaiter::GetResult()
        // IL_0196: ldarg.0
        // IL_0197: ldfld object AwaitForeachStateMachine/'<AsyncAwait>d__0'::'<>7__wrap2'
        // IL_019c: stloc.s 6
        // IL_019e: ldloc.s 6
        // IL_01a0: brfalse.s IL_01b9
        //
        // Variants are possible (e.g., a "dup" instruction instead of a
        // "stloc.s" and "ldloc.s" pair), so we'll just look for the
        // highlights.

        if (instruction.OpCode != OpCodes.Brfalse &&
            instruction.OpCode != OpCodes.Brfalse_S)
        {
          return false;
        }

        // We expect the field to be loaded no more than thre instructions before
        // the branch, so that's how far we're willing to search for it.
        int minFieldIndex = Math.Max(0, currentIndex - 3);

        for (int i = currentIndex - 1; i >= minFieldIndex; --i)
        {
          if (instructions[i].OpCode == OpCodes.Ldfld &&
              IsCompilerGeneratedField(instructions[i], out FieldDefinition field) &&
              field.FieldType.FullName == "System.Object")
          {
            // We expect the call to GetResult() to be no more than four
            // instructions before the loading of the field's value.
            int minCallIndex = Math.Max(0, i - 4);

            for (int j = i - 1; j >= minCallIndex; --j)
            {
              if (instructions[j].OpCode == OpCodes.Call &&
                  instructions[j].Operand is MethodReference callRef &&
                  callRef.DeclaringType.FullName.StartsWith("System.Runtime.CompilerServices") &&
                  callRef.DeclaringType.FullName.Contains("TaskAwait") &&
                  callRef.Name == "GetResult")
              {
                return true;
              }
            }
          }
        }

        return false;
      }

      static bool CheckThrownExceptionType(List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // In this case, we're looking for a branch generated by the compiler to
        // check whether a previously-thrown exception has (at least) the type
        // System.Exception, the pattern for which looks like this:
        //
        // IL_01db: ldloc.s 7
        // IL_01dd: isinst [System.Private.CoreLib]System.Exception
        // IL_01e2: stloc.s 9
        // IL_01e4: ldloc.s 9
        // IL_01e6: brtrue.s IL_01eb
        //
        // Once again, variants are possible here, such as a "dup" instruction in
        // place of the "stloc.s" and "ldloc.s" pair, and we'll reduce the odds of
        // a false positive by requiring a "ldloc.s" instruction to precede the
        // "isinst" instruction.

        if (instruction.OpCode != OpCodes.Brtrue &&
            instruction.OpCode != OpCodes.Brtrue_S)
        {
          return false;
        }

        int minTypeCheckIndex = Math.Max(1, currentIndex - 3);

        for (int i = currentIndex - 1; i >= minTypeCheckIndex; --i)
        {
          if (instructions[i].OpCode == OpCodes.Isinst &&
              instructions[i].Operand is TypeReference typeRef &&
              typeRef.FullName == "System.Exception" &&
              (instructions[i - 1].OpCode == OpCodes.Ldloc ||
               instructions[i - 1].OpCode == OpCodes.Ldloc_S ||
               instructions[i - 1].OpCode == OpCodes.Ldloc_0 ||
               instructions[i - 1].OpCode == OpCodes.Ldloc_1 ||
               instructions[i - 1].OpCode == OpCodes.Ldloc_2 ||
               instructions[i - 1].OpCode == OpCodes.Ldloc_3))
          {
            return true;
          }
        }

        return false;
      }
    }

    private static bool SkipGeneratedBranchesForAwaitUsing(MethodDefinition methodDefinition, List<Instruction> instructions, Instruction instruction)
    {
      int currentIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());

      return CheckForSkipDisposal(methodDefinition, instructions, instruction, currentIndex) ||
             CheckForCleanup(instructions, instruction, currentIndex);

      // The compiler captures an exception thrown by the body of an "await using" in a catch-all (System.Object) handler.
      // User-written catch blocks use a specific exception type, so they can't be mistaken for it.
      static bool IsInSynthesizedCatchAll(MethodDefinition methodDefinition, Instruction leave)
      {
        foreach (ExceptionHandler handler in methodDefinition.Body.ExceptionHandlers)
        {
          if (handler.HandlerType == ExceptionHandlerType.Catch && handler.CatchType?.FullName == "System.Object" &&
              handler.HandlerStart is not null && leave.Offset >= handler.HandlerStart.Offset &&
              (handler.HandlerEnd is null || leave.Offset < handler.HandlerEnd.Offset))
          {
            return true;
          }
        }

        return false;
      }

      static bool CheckForSkipDisposal(MethodDefinition methodDefinition, List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // The async state machine generated for an "await using" contains a branch
        // that checks whether the call to DisposeAsync() needs to be skipped.
        // As it turns out, the pattern is a little different in Debug and Release
        // configurations, but the idea is the same in either case:
        //
        // * Check whether the IAsyncDisposable that's being managed by the "await
        //   using" is null.  If so, skip the call to DisposeAsync().  If not,
        //   make the call.
        //
        // To avoid other places where this pattern is used, we'll require it to be
        // preceded by the tail end of a try/catch generated by the compiler.
        //
        // The primary difference between the Debug and Release versions of this
        // pattern are where that IAsyncDisposable is stored.  In Debug mode, it's
        // in a field; in Release mode, it's in a local variable.  So what we'll
        // look for, generally, is a brfalse instruction that checks a value,
        // followed shortly by reloading that same value and calling DisposeAsync()
        // on it, preceded shortly by a store into a compiler-generated field and
        // a "leave" instruction.
        //
        // Debug version:
        // IL_0041: stfld object Coverlet.Core.Samples.Tests.AwaitUsing/'<HasAwaitUsing>d__0'::'<>s__2'
        // IL_0046: leave.s IL_0048
        // IL_0048: ldarg.0
        // IL_0049: ldfld class [System.Private.CoreLib]System.IO.MemoryStream Coverlet.Core.Samples.Tests.AwaitUsing/'<HasAwaitUsing>d__0'::'<ms>5__1'
        // IL_004e: brfalse.s IL_00b9
        // IL_0050: ldarg.0
        // IL_0051: ldfld class [System.Private.CoreLib]System.IO.MemoryStream Coverlet.Core.Samples.Tests.AwaitUsing/'<HasAwaitUsing>d__0'::'<ms>5__1'
        // IL_0056: callvirt instance valuetype [System.Private.CoreLib]System.Threading.Tasks.ValueTask [System.Private.CoreLib]System.IAsyncDisposable::DisposeAsync()
        //
        // Release version:
        // IL_0032: stfld object Coverlet.Core.Samples.Tests.AwaitUsing/'<HasAwaitUsing>d__0'::'<>7__wrap1'
        // IL_0037: leave.s IL_0039
        // IL_0039: ldloc.1
        // IL_003a: brfalse.s IL_0098
        // IL_003c: ldloc.1
        // IL_003d: callvirt instance valuetype [System.Private.CoreLib]System.Threading.Tasks.ValueTask [System.Private.CoreLib]System.IAsyncDisposable::DisposeAsync()

        if (instruction.OpCode != OpCodes.Brfalse &&
            instruction.OpCode != OpCodes.Brfalse_S)
        {
          return false;
        }

        if (currentIndex < 1)
        {
          return false;
        }

        bool isFollowedByDisposeAsync = IsGenericDisposalGuard(instruction);

        if (!isFollowedByDisposeAsync && instructions[currentIndex - 1].OpCode == OpCodes.Ldfld)
        {
          if (!IsCompilerGeneratedField(instructions[currentIndex - 1], out FieldDefinition field)) return false;

          int maxReloadFieldIndex = Math.Min(currentIndex + 2, instructions.Count - 2);

          for (int i = currentIndex + 1; i <= maxReloadFieldIndex; ++i)
          {
            if (instructions[i].OpCode == OpCodes.Ldfld &&
                IsCompilerGeneratedField(instructions[i], out FieldDefinition reloadedField) &&
                field.Equals(reloadedField) && IsSupportedDisposalCall(instructions[i + 1]))
            {
              isFollowedByDisposeAsync = true;
              break;
            }
          }
        }
        else if (!isFollowedByDisposeAsync && currentIndex + 2 < instructions.Count &&
                 TryGetLocalIndex(instructions[currentIndex - 1], isAddress: false, out int checkedIndex) &&
                 TryGetLocalIndex(instructions[currentIndex + 1], isAddress: false, out int reloadedIndex) &&
                 checkedIndex == reloadedIndex && IsSupportedDisposalCall(instructions[currentIndex + 2]))
        {
          isFollowedByDisposeAsync = true;
        }

        if (isFollowedByDisposeAsync)
        {
          int minLeaveIndex = Math.Max(1, currentIndex - (instruction.Previous.OpCode == OpCodes.Box ? 5 : 4));

          for (int i = currentIndex - 1; i >= minLeaveIndex; --i)
          {
            if ((instructions[i].OpCode == OpCodes.Leave ||
                 instructions[i].OpCode == OpCodes.Leave_S) &&
                instructions[i - 1].OpCode == OpCodes.Stfld &&
                IsCompilerGeneratedField(instructions[i - 1], out FieldDefinition _) &&
                IsInSynthesizedCatchAll(methodDefinition, instructions[i])
                )
            {
              return true;
            }
          }
        }

        return false;
      }

      static bool IsSupportedDisposalCall(Instruction instruction) =>
        instruction.OpCode == OpCodes.Callvirt && instruction.Operand is MethodReference method &&
        method.Name == "DisposeAsync" && method.Parameters.Count == 0 &&
        (method.ReturnType.FullName == typeof(ValueTask).FullName || method.ReturnType.FullName == typeof(Task).FullName);

      static bool IsGenericDisposalGuard(Instruction branch)
      {
        Instruction box = branch.Previous;
        Instruction checkedValue = box?.Previous;
        if (box?.OpCode != OpCodes.Box || box.Operand is not GenericParameter genericType || checkedValue is null)
        {
          return false;
        }

        Instruction reload = branch.Next;
        bool sameReceiver = false;
        if (reload is not null && reload.OpCode.Code is Code.Ldarg_0 or Code.Ldarg or Code.Ldarg_S)
        {
          Instruction checkedReceiver = checkedValue.Previous;
          sameReceiver = checkedReceiver is not null && checkedReceiver.OpCode == reload.OpCode &&
            Equals(checkedReceiver.Operand, reload.Operand);
          reload = reload.Next;
        }

        if (reload is null)
        {
          return false;
        }

        // Unconstrained or struct-constrained T: the resource is reloaded by address and called with "constrained. T".
        // Class-constrained T: the resource is reloaded by value, boxed again and called without "constrained.".
        bool sameFieldResource = sameReceiver && checkedValue.OpCode == OpCodes.Ldfld &&
          IsCompilerGeneratedField(checkedValue, out FieldDefinition checkedField) &&
          reload.Operand is FieldReference && IsCompilerGeneratedField(reload, out FieldDefinition reloadedField) &&
          checkedField.Equals(reloadedField);

        bool isLocalResource = TryGetLocalIndex(checkedValue, isAddress: false, out int checkedIndex);
        bool byAddress = (sameFieldResource && reload.OpCode == OpCodes.Ldflda) ||
          (isLocalResource && TryGetLocalIndex(reload, isAddress: true, out int addressIndex) && checkedIndex == addressIndex);
        bool byValue = (sameFieldResource && reload.OpCode == OpCodes.Ldfld) ||
          (isLocalResource && TryGetLocalIndex(reload, isAddress: false, out int valueIndex) && checkedIndex == valueIndex);

        Instruction call;
        if (byAddress)
        {
          Instruction constrained = reload.Next;
          if (constrained?.OpCode != OpCodes.Constrained || !Equals(genericType, constrained.Operand))
          {
            return false;
          }

          call = constrained.Next;
        }
        else if (byValue)
        {
          Instruction reloadBox = reload.Next;
          if (reloadBox?.OpCode != OpCodes.Box || !Equals(genericType, reloadBox.Operand))
          {
            return false;
          }

          call = reloadBox.Next;
        }
        else
        {
          return false;
        }

        return call?.OpCode == OpCodes.Callvirt &&
          call.Operand is MethodReference method && method.DeclaringType.FullName == "System.IAsyncDisposable" &&
          method.Name == "DisposeAsync" && method.Parameters.Count == 0 && method.ReturnType.FullName == typeof(ValueTask).FullName &&
          branch.Operand is Instruction target && target.Offset > call.Offset;
      }

      static bool CheckForCleanup(List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // The pattern we're looking for here is this:
        //
        // IL_00c6: ldloc.s 5
        // IL_00c8: call class [System.Private.CoreLib]System.Runtime.ExceptionServices.ExceptionDispatchInfo [System.Private.CoreLib]System.Runtime.ExceptionServices.ExceptionDispatchInfo::Capture(class [System.Private.CoreLib]System.Exception)
        // IL_00cd: callvirt instance void [System.Private.CoreLib]System.Runtime.ExceptionServices.ExceptionDispatchInfo::Throw()
        // IL_00d2: nop
        // IL_00d3: ldarg.0
        // IL_00d4: ldfld int32 Coverlet.Core.Samples.Tests.AwaitUsing/'<Issue914_Repro_Example1>d__2'::'<>s__3'
        // IL_00d9: stloc.s 6
        // IL_00db: ldloc.s 6
        // IL_00dd: ldc.i4.1
        // IL_00de: beq.s IL_00e2
        // IL_00e0: br.s IL_00e4
        // IL_00e2: leave.s IL_0115
        //
        // It appears that this pattern is not generated in every "await using",
        // but only in an "await using" without curly braces (i.e., that is
        // scoped to the end of the method).  It's also a slightly different
        // pattern in Release vs. Debug (bne.un.s instead of beq.s followed by
        // br.s).  To be as safe as we can, we'll expect an ldc.i4 to precede
        // the branch, then we want a load from a compiler-generated field within
        // a few instructions before that, then we want an exception to be
        // rethrown before that.

        if (instruction.OpCode != OpCodes.Beq &&
            instruction.OpCode != OpCodes.Beq_S &&
            instruction.OpCode != OpCodes.Bne_Un &&
            instruction.OpCode != OpCodes.Bne_Un_S)
        {
          return false;
        }

        if (currentIndex >= 1 &&
            (instructions[currentIndex - 1].OpCode == OpCodes.Ldc_I4 ||
             instructions[currentIndex - 1].OpCode == OpCodes.Ldc_I4_1))
        {
          int minLoadFieldIndex = Math.Max(1, currentIndex - 5);

          for (int i = currentIndex - 2; i >= minLoadFieldIndex; --i)
          {
            if (instructions[i].OpCode == OpCodes.Ldfld && IsCompilerGeneratedField(instructions[i], out FieldDefinition _))
            {
              int minRethrowIndex = Math.Max(0, i - 4);

              for (int j = i - 1; j >= minRethrowIndex; --j)
              {
                if (instructions[j].OpCode == OpCodes.Callvirt &&
                    instructions[j].Operand is MethodReference method &&
                    method.DeclaringType.FullName == "System.Runtime.ExceptionServices.ExceptionDispatchInfo" &&
                    method.Name == "Throw")
                {
                  return true;
                }
              }
            }
          }
        }

        return false;
      }
    }

    // https://docs.microsoft.com/en-us/archive/msdn-magazine/2019/november/csharp-iterating-with-async-enumerables-in-csharp-8
    private static bool SkipGeneratedBranchesForAsyncIterator(List<Instruction> instructions, Instruction instruction)
    {
      // There are two branch patterns that we want to eliminate in the
      // MoveNext() method in compiler-generated async iterators.
      //
      // (1) A "switch" instruction near the beginning of MoveNext() that checks
      //     the state machine's current state and jumps to the right place.
      // (2) A check that the compiler-generated field "<>w__disposeMode" is false,
      //     which is used to know whether the enumerator has been disposed (so it's
      //     necessary not to iterate any further).  This is done in more than one
      //     place, but we always want to skip it.

      int currentIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());

      return CheckForStateSwitch(instructions, instruction, currentIndex) ||
             DisposeCheck(instructions, instruction, currentIndex);

      static bool CheckForStateSwitch(List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // The pattern we're looking for here is this one:
        //
        // IL_0000: ldarg.0
        // IL_0001: ldfld int32 Test.AsyncEnumerableStateMachine/'<CreateSequenceAsync>d__0'::'<>1__state'
        // IL_0006: stloc.0
        // .try
        // {
        //     IL_0007: ldloc.0
        //     IL_0008: ldc.i4.s -4
        //     IL_000a: sub
        //     IL_000b: switch (IL_0026, IL_002b, IL_002f, IL_002f, IL_002d)
        //
        // The "switch" instruction is the branch we want to skip.  To eliminate
        // false positives, we'll search back for the "ldfld" of the compiler-
        // generated "<>1__state" field, making sure it precedes it within five
        // instructions.  To be safe, we'll also require a "ldarg.0" instruction
        // before the "ldfld".

        if (instruction.OpCode != OpCodes.Switch)
        {
          return false;
        }

        int minLoadStateFieldIndex = Math.Max(1, currentIndex - 5);

        for (int i = currentIndex - 1; i >= minLoadStateFieldIndex; --i)
        {
          if (instructions[i].OpCode == OpCodes.Ldfld &&
              instructions[i].Operand is FieldDefinition field &&
              IsCompilerGenerated(field) && field.FullName.EndsWith("__state") &&
              (instructions[i - 1].OpCode == OpCodes.Ldarg ||
               instructions[i - 1].OpCode == OpCodes.Ldarg_0))
          {
            return true;
          }
        }

        return false;
      }

      static bool DisposeCheck(List<Instruction> instructions, Instruction instruction, int currentIndex)
      {
        // Within the compiler-generated async iterator, there are at least a
        // couple of places where we find this pattern, in which the async
        // iterator is checking whether it's been disposed, so it'll know to
        // stop iterating.
        //
        // IL_0024: ldarg.0
        // IL_0025: ldfld bool Test.AsyncEnumerableStateMachine/'<CreateSequenceAsync>d__0'::'<>w__disposeMode'
        // IL_002a: brfalse.s IL_0031
        //
        // We'll eliminate these wherever they appear.  It's reasonable to just
        // look for a "brfalse" or "brfalse.s" instruction, preceded immediately
        // by "ldfld" of the compiler-generated "<>w__disposeMode" field.

        if (instruction.OpCode != OpCodes.Brfalse &&
            instruction.OpCode != OpCodes.Brfalse_S)
        {
          return false;
        }

        if (currentIndex >= 2 &&
            instructions[currentIndex - 1].OpCode == OpCodes.Ldfld &&
            IsCompilerGeneratedField(instructions[currentIndex - 1], out FieldDefinition field) &&
            field.FullName.EndsWith("__disposeMode") &&
            (instructions[currentIndex - 2].OpCode == OpCodes.Ldarg ||
             instructions[currentIndex - 2].OpCode == OpCodes.Ldarg_0))
        {
          return true;
        }

        return false;
      }
    }

    private static bool SkipGeneratedBranchesForEnumeratorCancellationAttribute(List<Instruction> instructions, Instruction instruction)
    {
      // For async-enumerable methods an additional cancellation token despite the default one can be passed.
      // The EnumeratorCancellation attribute marks the parameter whose value is received by GetAsyncEnumerator(CancellationToken).
      // Therefore the compiler generates the field x__combinedTokens and generates some additional branch points.
      //
      // IL_0118: ldarg.0
      // IL_0119: ldfld     class [System.Runtime]System.Threading.CancellationTokenSource Issue1275.AwaitForeachReproduction/'<AsyncEnumerable>d__1'::'<>x__combinedTokens'
      // IL_011e: brfalse.s IL_0133
      //
      // We'll eliminate these wherever they appear.  It's reasonable to just look for a "brfalse" or "brfalse.s" instruction, preceded
      // immediately by "ldfld" of the compiler-generated "<>x__combinedTokens" field.

      int branchIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());

      if (instruction.OpCode != OpCodes.Brfalse &&
          instruction.OpCode != OpCodes.Brfalse_S)
      {
        return false;
      }

      if (branchIndex >= 2 &&
      instructions[branchIndex - 1].OpCode == OpCodes.Ldfld &&
      IsCombinedCancellationTokensField(instructions[branchIndex - 1].Operand) &&
      (instructions[branchIndex - 2].OpCode == OpCodes.Ldarg ||
       instructions[branchIndex - 2].OpCode == OpCodes.Ldarg_0))
      {
        return true;
      }
      return false;
    }

    private static bool IsCombinedCancellationTokensField(object operand) =>
      operand switch
      {
        FieldDefinition { FieldType.FullName: "System.Threading.CancellationTokenSource" } field
          when field.FullName.EndsWith("x__combinedTokens") => true,
        FieldReference { FieldType.FullName: "System.Threading.CancellationTokenSource" } fieldRef
          when fieldRef.FullName.EndsWith("x__combinedTokens") => true,
        _ => false
      };

    // https://github.com/dotnet/roslyn/blob/master/docs/compilers/CSharp/Expression%20Breakpoints.md
    private static bool SkipExpressionBreakpointsBranches(Instruction instruction) => instruction.Previous is not null && instruction.Previous.OpCode == OpCodes.Ldc_I4 &&
                                                                                      instruction.Previous.Operand is int operandValue && operandValue == 1 &&
                                                                                      instruction.Next is not null && instruction.Next.OpCode == OpCodes.Nop &&
                                                                                      instruction.Operand == instruction.Next?.Next;

    /// <summary>
    /// Computes the instructions reachable from the method entry using control-flow edges:
    /// branch targets, the next instruction unless control transfers unconditionally
    /// (br, leave, ret, jmp, throw, rethrow, endfinally, endfilter), and the filter and handler
    /// entries of every exception handler whose try block is reachable.
    /// </summary>
    /// <param name="body">Method body to analyze.</param>
    /// <returns>Set of reachable instructions.</returns>
    private static HashSet<Instruction> ComputeReachableInstructions(MethodBody body)
    {
      var reached = new HashSet<Instruction>();
      if (body.Instructions.Count == 0)
      {
        return reached;
      }

      var work = new Stack<Instruction>();

      void Visit(Instruction instruction)
      {
        if (instruction is not null && reached.Add(instruction))
        {
          work.Push(instruction);
        }
      }

      Visit(body.Instructions[0]);

      bool grew = true;
      while (grew)
      {
        while (work.Count > 0)
        {
          Instruction instruction = work.Pop();
          switch (instruction.OpCode.FlowControl)
          {
            case FlowControl.Branch:
              Visit(instruction.Operand as Instruction);
              break;
            case FlowControl.Cond_Branch:
              if (instruction.Operand is Instruction conditionalTarget)
              {
                Visit(conditionalTarget);
              }
              else if (instruction.Operand is Instruction[] switchTargets)
              {
                foreach (Instruction switchTarget in switchTargets)
                {
                  Visit(switchTarget);
                }
              }

              Visit(instruction.Next);
              break;
            case FlowControl.Return:
            case FlowControl.Throw:
              break;
            case FlowControl.Call when instruction.OpCode.Code == Code.Jmp:
              // jmp leaves the method; Cecil classifies it as a call
              break;
            default:
              Visit(instruction.Next);
              break;
          }
        }

        // Handlers are entered from their try block, not by a branch
        grew = false;
        foreach (ExceptionHandler exceptionHandler in body.ExceptionHandlers)
        {
          if (!reached.Contains(exceptionHandler.TryStart))
          {
            continue;
          }

          int before = reached.Count;
          Visit(exceptionHandler.FilterStart);
          Visit(exceptionHandler.HandlerStart);
          grew |= reached.Count != before;
        }
      }

      return reached;
    }

    public IReadOnlyList<BranchPoint> GetBranchPoints(MethodDefinition methodDefinition)
    {
      var list = new List<BranchPoint>();
      if (methodDefinition is null)
      {
        return list;
      }

      uint ordinal = 0;
      var instructions = methodDefinition.Body.Instructions.ToList();
      HashSet<Instruction> reachableInstructions = ComputeReachableInstructions(methodDefinition.Body);

      Dictionary<Instruction, StringSwitchDispatch> stringSwitchDispatches = FindStringSwitchDispatches(instructions);

      bool isAsyncStateMachineMoveNext = IsMoveNextInsideAsyncStateMachine(methodDefinition);
      bool isRuntimeAsyncMethod = IsRuntimeAsyncMethod(methodDefinition);
      bool isMoveNextInsideAsyncStateMachineProlog = isAsyncStateMachineMoveNext && IsMoveNextInsideAsyncStateMachineProlog(methodDefinition);
      bool isMoveNextInsideAsyncIterator = isAsyncStateMachineMoveNext && IsMoveNextInsideAsyncIterator(methodDefinition);

      // State machine for enumerator uses `brfalse.s`/`beq` or `switch` opcode depending on how many `yield` we have in the method body.
      // For more than one `yield` a `switch` is emitted so we should only skip the first branch. In case of a single `yield` we need to
      // skip the first two branches to avoid reporting a phantom branch. The first branch (`brfalse.s`) jumps to the `yield`ed value,
      // the second one (`beq`) exits the enumeration.
      bool skipFirstBranch = IsMoveNextInsideEnumerator(methodDefinition);
      bool skipSecondBranch = false;

      foreach (Instruction instruction in instructions.Where(instruction => instruction.OpCode.FlowControl == FlowControl.Cond_Branch))
      {
        try
        {
          if (skipFirstBranch)
          {
            skipFirstBranch = false;
            skipSecondBranch = instruction.OpCode.Code != Code.Switch;
            continue;
          }

          if (skipSecondBranch)
          {
            skipSecondBranch = false;
            continue;
          }

          if (stringSwitchDispatches.TryGetValue(instruction, out StringSwitchDispatch stringSwitchDispatch))
          {
            SequencePoint switchSeqPt = FindClosestInstructionWithSequencePoint(methodDefinition.Body, instruction).Maybe(i => methodDefinition.DebugInformation.GetSequencePoint(i));
            BuildPointsForStringSwitch(list, stringSwitchDispatch, instruction, switchSeqPt, ref ordinal, reachableInstructions.Contains(instruction));
            continue;
          }

          if (isMoveNextInsideAsyncStateMachineProlog)
          {
            if (SkipMoveNextPrologueBranches(instruction) || SkipIsCompleteAwaiters(instruction) ||
                SkipCustomAwaitCompletion(instruction) || SkipDynamicAwaitBranch(instruction) || SkipDynamicCallSiteCache(instruction))
            {
              continue;
            }
          }

          if (SkipExpressionBreakpointsBranches(instruction))
          {
            continue;
          }

          if (SkipLambdaCachedField(instruction) || SkipDelegateCacheField(instruction))
          {
            continue;
          }

          if (isAsyncStateMachineMoveNext || isRuntimeAsyncMethod)
          {
            if (SkipGeneratedBranchesForExceptionHandlers(methodDefinition, instruction, instructions) ||
                SkipGeneratedBranchForExceptionRethrown(instructions, instruction) ||
                SkipGeneratedBranchesForAwaitForeach(instructions, instruction) ||
                SkipGeneratedBranchesForAwaitUsing(methodDefinition, instructions, instruction) ||
                SkipGeneratedBranchesForAsyncTryFinally(instructions, instruction, methodDefinition))
            {
              continue;
            }
          }

          if (isMoveNextInsideAsyncIterator)
          {
            if (SkipGeneratedBranchesForAsyncIterator(instructions, instruction))
            {
              continue;
            }
          }

          if (SkipGeneratedBranchesForEnumeratorCancellationAttribute(instructions, instruction))
          {
            continue;
          }

          if (SkipBranchGeneratedExceptionFilter(instruction, methodDefinition))
          {
            continue;
          }

          if (SkipBranchGeneratedFinallyBlock(instruction, methodDefinition))
          {
            continue;
          }

          if (SkipBranchGeneratedByPatternMatchingOr(instructions, instruction))
          {
            continue;
          }

          if (SkipBranchGeneratedByRelationalPattern(instruction))
          {
            continue;
          }

          if (SkipBranchGeneratedByDebugAssertInterpolatedMessage(instruction))
          {
            continue;
          }

          if (SkipRepeatedNullOrZeroCheck(methodDefinition, instructions, instruction))
          {
            continue;
          }

          int pathCounter = 0;

          // store branch origin offset
          int branchOffset = instruction.Offset;
          SequencePoint closestSeqPt = FindClosestInstructionWithSequencePoint(methodDefinition.Body, instruction).Maybe(i => methodDefinition.DebugInformation.GetSequencePoint(i));
          int branchingInstructionLine = closestSeqPt.Maybe(x => x.StartLine, -1);
          string document = closestSeqPt.Maybe(x => x.Document.Url);

          if (instruction.Next == null)
          {
            return list;
          }

          if (!BuildPointsForConditionalBranch(list, instruction, branchingInstructionLine, document, branchOffset, pathCounter, instructions, ref ordinal, methodDefinition, reachableInstructions.Contains(instruction)))
          {
            return list;
          }
        }
        catch (Exception)
        {
          continue;
        }
      }
      return list;
    }

    private static bool BuildPointsForConditionalBranch(List<BranchPoint> list, Instruction instruction,
        int branchingInstructionLine, string document, int branchOffset, int pathCounter,
        List<Instruction> instructions, ref uint ordinal, MethodDefinition methodDefinition, bool branchInstructionReachable)
    {
      // Add Default branch (Path=0)

      // Follow else/default instruction
      Instruction @else = instruction.Next;

      List<int> pathOffsetList = GetBranchPath(@else);

      // add Path 0
      var path0 = new BranchPoint
      {
        StartLine = branchingInstructionLine,
        Document = document,
        Offset = branchOffset,
        Ordinal = ordinal++,
        Path = pathCounter++,
        OffsetPoints =
              pathOffsetList.Count > 1
                  ? pathOffsetList.GetRange(0, pathOffsetList.Count - 1)
                  : [],
        EndOffset = pathOffsetList.Last(),
        // Every path of a branch is reachable exactly when the branch instruction is reachable
        IsReachable = branchInstructionReachable
      };

      // Add Conditional Branch (Path=1)
      if (instruction.OpCode.Code != Code.Switch)
      {
        // Follow instruction at operand
        if (instruction.Operand is not Instruction @then)
          return false;

        ordinal = BuildPointsForBranch(list, then, branchingInstructionLine, document, branchOffset,
            ordinal, pathCounter, path0, instructions, methodDefinition);
      }
      else // instruction.OpCode.Code == Code.Switch
      {
        if (instruction.Operand is not Instruction[] branchInstructions || branchInstructions.Length == 0)
          return false;

        ordinal = BuildPointsForSwitchCases(list, path0, branchInstructions, branchingInstructionLine,
            document, branchOffset, ordinal, ref pathCounter);
      }
      return true;
    }

    private static uint BuildPointsForBranch(List<BranchPoint> list, Instruction then, int branchingInstructionLine, string document,
        int branchOffset, uint ordinal, int pathCounter, BranchPoint path0, List<Instruction> instructions, MethodDefinition methodDefinition)
    {
      List<int> pathOffsetList1 = GetBranchPath(@then);

      // Add path 1
      var path1 = new BranchPoint
      {
        StartLine = branchingInstructionLine,
        Document = document,
        Offset = branchOffset,
        Ordinal = ordinal++,
        Path = pathCounter,
        OffsetPoints =
              pathOffsetList1.Count > 1
                  ? pathOffsetList1.GetRange(0, pathOffsetList1.Count - 1)
                  : [],
        EndOffset = pathOffsetList1.Last(),
        IsReachable = path0.IsReachable
      };

      // only add branch if branch does not match a known sequence 
      // e.g. auto generated field assignment
      // or encapsulates at least one sequence point
      int[] offsets =
            [
                path0.Offset,
                path0.EndOffset,
                path1.Offset,
                path1.EndOffset
            ];

      Code[][] ignoreSequences =
            [
                // we may need other samples
                [Code.Brtrue_S, Code.Pop, Code.Ldsfld, Code.Ldftn, Code.Newobj, Code.Dup, Code.Stsfld, Code.Newobj], // CachedAnonymousMethodDelegate field allocation 
            ];

      int bs = offsets.Min();
      int be = offsets.Max();

      var range = instructions.Where(i => (i.Offset >= bs) && (i.Offset <= be)).ToList();

      bool match = ignoreSequences
          .Where(ignoreSequence => range.Count >= ignoreSequence.Length)
          .Any(ignoreSequence => range.Zip(ignoreSequence, (instruction, code) => instruction.OpCode.Code == code).All(x => x));

      int count = range
          .Count(i => methodDefinition.DebugInformation.GetSequencePoint(i) != null);

      if (!match || count > 0)
      {
        list.Add(path0);
        list.Add(path1);
      }
      return ordinal;
    }

    private static uint BuildPointsForSwitchCases(List<BranchPoint> list, BranchPoint path0, Instruction[] branchInstructions,
        int branchingInstructionLine, string document, int branchOffset, uint ordinal, ref int pathCounter)
    {
      int counter = pathCounter;
      list.Add(path0);
      // Add Conditional Branches (Path>0)
      list.AddRange(branchInstructions.Select(GetBranchPath)
          .Select(pathOffsetList1 => new BranchPoint
          {
            StartLine = branchingInstructionLine,
            Document = document,
            Offset = branchOffset,
            Ordinal = ordinal++,
            Path = counter++,
            OffsetPoints =
                  pathOffsetList1.Count > 1
                      ? pathOffsetList1.GetRange(0, pathOffsetList1.Count - 1)
                      : [],
            EndOffset = pathOffsetList1.Last(),
            IsReachable = path0.IsReachable
          }));
      pathCounter = counter;
      return ordinal;
    }

    public bool SkipNotCoverableInstruction(MethodDefinition methodDefinition, Instruction instruction) =>
        SkipNotCoverableInstructionAfterExceptionRethrowInsiceCatchBlock(methodDefinition, instruction) ||
        SkipExpressionBreakpointsSequences(methodDefinition, instruction);

    /*
       Need to skip instrumentation after exception re-throw inside catch block (only for async state machine MoveNext())
       es:
       try 
       {
           ...
       }
       catch
       {
           await ...
           throw; 
       } // need to skip instrumentation here

       We can detect this type of code block by searching for method ExceptionDispatchInfo.Throw() inside the compiled IL
       ...
       // ExceptionDispatchInfo.Capture(ex).Throw();
       IL_00c6: ldloc.s 6
       IL_00c8: call class [System.Runtime]System.Runtime.ExceptionServices.ExceptionDispatchInfo [System.Runtime]System.Runtime.ExceptionServices.ExceptionDispatchInfo::Capture(class [System.Runtime]System.Exception)
       IL_00cd: callvirt instance void [System.Runtime]System.Runtime.ExceptionServices.ExceptionDispatchInfo::Throw()
       // NOT COVERABLE
       IL_00d2: nop
       IL_00d3: nop
       ...

       In case of nested code blocks inside catch we need to detect also goto calls
       ...
       // ExceptionDispatchInfo.Capture(ex).Throw();
       IL_00d3: ldloc.s 7
       IL_00d5: call class [System.Runtime]System.Runtime.ExceptionServices.ExceptionDispatchInfo [System.Runtime]System.Runtime.ExceptionServices.ExceptionDispatchInfo::Capture(class [System.Runtime]System.Exception)
       IL_00da: callvirt instance void [System.Runtime]System.Runtime.ExceptionServices.ExceptionDispatchInfo::Throw()
       // NOT COVERABLE
       IL_00df: nop
       IL_00e0: nop
       IL_00e1: br.s IL_00ea
       ...
       // NOT COVERABLE
       IL_00ea: nop                
       IL_00eb: br.s IL_00ed
       ...
   */
    public bool SkipNotCoverableInstructionAfterExceptionRethrowInsiceCatchBlock(MethodDefinition methodDefinition, Instruction instruction)
    {
      if (!IsMoveNextInsideAsyncStateMachine(methodDefinition))
      {
        return false;
      }

      if (instruction.OpCode != OpCodes.Nop)
      {
        return false;
      }

      // detect if current instruction is not coverable
      Instruction prev = GetPreviousNoNopInstruction(instruction);
      if (prev != null &&
          prev.OpCode == OpCodes.Callvirt &&
          prev.Operand is MethodReference mr && mr.FullName == "System.Void System.Runtime.ExceptionServices.ExceptionDispatchInfo::Throw()")
      {
        return true;
      }

      // find the caller of current instruction and detect if not coverable
      prev = instruction.Previous;
      while (prev != null)
      {
        if (prev.Operand is Instruction i && (i.Offset == instruction.Offset || i.Offset == prev.Next.Offset)) // caller
        {
          prev = GetPreviousNoNopInstruction(prev);
          break;
        }
        prev = prev.Previous;
      }

      return prev != null &&
          prev.OpCode == OpCodes.Callvirt &&
          prev.Operand is MethodReference mr1 && mr1.FullName == "System.Void System.Runtime.ExceptionServices.ExceptionDispatchInfo::Throw()";

      // local helper
      static Instruction GetPreviousNoNopInstruction(Instruction i)
      {
        Instruction instruction = i.Previous;
        while (instruction != null)
        {
          if (instruction.OpCode != OpCodes.Nop)
          {
            return instruction;
          }
          instruction = instruction.Previous;
        }

        return null;
      }
    }

    private bool SkipExpressionBreakpointsSequences(MethodDefinition methodDefinition, Instruction instruction)
    {
      if (_sequencePointOffsetToSkip.ContainsKey(methodDefinition.FullName) && _sequencePointOffsetToSkip[methodDefinition.FullName].Contains(instruction.Offset) && instruction.OpCode == OpCodes.Nop)
      {
        return true;
      }
      /* 
         Sequence to skip https://github.com/dotnet/roslyn/blob/master/docs/compilers/CSharp/Expression%20Breakpoints.md
         // if (1 == 0)
         // sequence point: (line 33, col 9) to (line 40, col 10) in C:\git\coverletfork\test\coverlet.core.tests\Samples\Instrumentation.SelectionStatements.cs
         IL_0000: ldc.i4.1
         IL_0001: brtrue.s IL_0004
         // if (value is int)
         // sequence point: (line 34, col 9) to (line 40, col 10) in C:\git\coverletfork\test\coverlet.core.tests\Samples\Instrumentation.SelectionStatements.cs
         IL_0003: nop
          // sequence point: hidden
          ...
       */
      if (
              instruction.OpCode == OpCodes.Ldc_I4 && instruction.Operand is int operandValue && operandValue == 1 &&
              instruction.Next?.OpCode == OpCodes.Brtrue &&
              instruction.Next?.Next?.OpCode == OpCodes.Nop &&
              instruction.Next?.Operand == instruction.Next?.Next?.Next &&
              methodDefinition.DebugInformation.GetSequencePoint(instruction.Next?.Next) is not null
          )
      {
        if (!_sequencePointOffsetToSkip.ContainsKey(methodDefinition.FullName))
        {
          _sequencePointOffsetToSkip.TryAdd(methodDefinition.FullName, []);
        }
        _sequencePointOffsetToSkip[methodDefinition.FullName].Add(instruction.Offset);
        _sequencePointOffsetToSkip[methodDefinition.FullName].Add(instruction.Next.Offset);
        _sequencePointOffsetToSkip[methodDefinition.FullName].Add(instruction.Next.Next.Offset);
      }

      return false;
    }

    public bool SkipInlineAssignedAutoProperty(bool skipAutoProps, MethodDefinition methodDefinition, Instruction instruction)
    {
      if (!skipAutoProps || !methodDefinition.IsConstructor || instruction.OpCode != OpCodes.Ldarg)
      {
        return false;
      }
      return SkipGeneratedBackingFieldAssignment(methodDefinition, instruction);
    }

    private bool SkipGeneratedBackingFieldAssignment(MethodDefinition methodDefinition, Instruction instruction)
    {
      /*
          For inline initialization of properties the compiler generates a field that is set in the constructor of the class. 
          To skip this we search for compiler generated fields that are set in the constructor.

          .field private string '<SurName>k__BackingField'
          .custom instance void [System.Runtime]System.Runtime.CompilerServices.CompilerGeneratedAttribute::.ctor() = (
              01 00 00 00
          )

          .method public hidebysig specialname rtspecialname 
          instance void .ctor () cil managed 
          {
              IL_0000: ldarg.0
              IL_0001: ldsfld    string[System.Runtime] System.String::Empty
              IL_0006: stfld     string TestRepro.ClassWithPropertyInit::'<SurName>k__BackingField'
              ...
          }
          ...
      */
      return s_useBackingFieldCache
          ? SkipGeneratedBackingFieldAssignmentCached(methodDefinition, instruction)
          : SkipGeneratedBackingFieldAssignmentDefault(methodDefinition, instruction);
    }

    /// <summary>
    /// Original O(N) implementation — used when the experimental cache flag is not set.
    /// Behaviour is identical to the master branch.
    /// </summary>
    private static bool SkipGeneratedBackingFieldAssignmentDefault(MethodDefinition methodDefinition, Instruction instruction)
    {
      IEnumerable<FieldDefinition> autogeneratedBackingFields = methodDefinition.DeclaringType.Fields.Where(x =>
          x.CustomAttributes.Any(ca => ca.AttributeType.FullName.Equals(typeof(CompilerGeneratedAttribute).FullName)) &&
          x.FullName.EndsWith("k__BackingField", StringComparison.Ordinal));

      return instruction.OpCode == OpCodes.Ldarg &&
             instruction.Next?.Next?.OpCode == OpCodes.Stfld &&
             instruction.Next?.Next?.Operand is FieldReference fr &&
             autogeneratedBackingFields.Select(x => x.FullName).Contains(fr.FullName);
    }

    /// <summary>
    /// Experimental O(1) implementation — enabled by setting the environment variable
    /// <c>COVERLET_EXPERIMENTAL_AUTOPROP_BACKING_FIELD_CACHE=1</c>.
    /// Caches the set of backing-field names per declaring type so the per-field LINQ scan
    /// is paid at most once per type across all constructor instructions.
    /// </summary>
    private bool SkipGeneratedBackingFieldAssignmentCached(MethodDefinition methodDefinition, Instruction instruction)
    {
      if (instruction.Next?.Next?.OpCode != OpCodes.Stfld ||
          instruction.Next?.Next?.Operand is not FieldReference fr)
        return false;

      // The 2-arg GetOrAdd overload is used instead of the 3-arg (state-param) overload to
      // stay compatible with .NET Standard 2.0 (the 3-arg overload requires .NET Standard 2.1+).
      TypeDefinition declaringType = methodDefinition.DeclaringType;
      string cacheKey = $"{declaringType.Module.Mvid}:{declaringType.FullName}";
      HashSet<string> backingFields = _backingFieldCache.GetOrAdd(
          cacheKey,
          _ =>
          {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (FieldDefinition f in declaringType.Fields)
            {
              if (f.FullName.EndsWith("k__BackingField", StringComparison.Ordinal) &&
                  f.CustomAttributes.Any(ca => ca.AttributeType.FullName == typeof(CompilerGeneratedAttribute).FullName))
              {
                set.Add(f.FullName);
              }
            }
            return set;
          });

      return backingFields.Contains(fr.FullName); // O(1) lookup instead of O(N) linear scan
    }

    private static bool SkipBranchGeneratedExceptionFilter(Instruction branchInstruction, MethodDefinition methodDefinition)
    {
      if (!methodDefinition.Body.HasExceptionHandlers)
        return false;

      // a generated filter block will have no sequence points in its range
      var handlers = methodDefinition.Body.ExceptionHandlers
          .Where(e => e.HandlerType == ExceptionHandlerType.Filter)
          .ToList();

      foreach (ExceptionHandler exceptionHandler in handlers)
      {
        Instruction startFilter = exceptionHandler.FilterStart;
        Instruction endFilter = startFilter;

        while (endFilter != null && endFilter.OpCode != OpCodes.Endfilter)
        {
          endFilter = endFilter.Next;
        }

        if (branchInstruction.Offset >= startFilter.Offset && branchInstruction.Offset <= endFilter.Offset)
        {
          return true;
        }
      }

      return false;
    }

    private static bool SkipBranchGeneratedFinallyBlock(Instruction branchInstruction, MethodDefinition methodDefinition)
    {
      if (!methodDefinition.Body.HasExceptionHandlers)
        return false;

      // a generated finally block will have no sequence points in its range
      var handlers = methodDefinition.Body.ExceptionHandlers
          .Where(e => e.HandlerType == ExceptionHandlerType.Finally)
          .ToList();

      return handlers
          .Where(e => branchInstruction.Offset >= e.HandlerStart.Offset)
          .Where(e => branchInstruction.Offset < e.HandlerEnd.Maybe(h => h.Offset, GetOffsetOfNextEndfinally(methodDefinition.Body, e.HandlerStart.Offset)))
          .OrderByDescending(h => h.HandlerStart.Offset) // we need to work inside out
          .Any(eh => !(methodDefinition.DebugInformation.GetSequencePointMapping()
              .Where(i => i.Value.StartLine != StepOverLineCode)
              .Any(i => i.Value.Offset >= eh.HandlerStart.Offset && i.Value.Offset < eh.HandlerEnd.Maybe(h => h.Offset, GetOffsetOfNextEndfinally(methodDefinition.Body, eh.HandlerStart.Offset)))));
    }

    private static bool SkipGeneratedBranchesForAsyncTryFinally(List<Instruction> instructions, Instruction instruction, MethodDefinition methodDefinition)
    {
      /*
          When an async method contains a try-finally block with an await statement in the finally block,
          the compiler generates special patterns in the async state machine's MoveNext method.
          These patterns check for exception state and manage finally block execution.
          
          The compiler generates branches to check if the finally block should execute and branches
          that manage the await continuation within the finally block. These branches are implementation
          details and should not affect coverage metrics.

          Typical pattern for async try-finally with await in finally block:
          
          Debug version:
          IL_xxxx: ldarg.0
          IL_xxxx: ldfld int32 '<StateMachine>'::'<>s__X'  // Exception state field
          IL_xxxx: stloc.s Y
          IL_xxxx: ldloc.s Y
          IL_xxxx: ldc.i4.1
          IL_xxxx: beq.s IL_yyyy                            // BRANCH: Check if exception state is set
          
          OR for finally block execution check:
          
          IL_xxxx: ldarg.0
          IL_xxxx: ldfld object '<StateMachine>'::'<>s__X'  // Exception object field
          IL_xxxx: brfalse.s IL_yyyy                        // BRANCH: Check if exception exists
          
          These branches are not user code and should be excluded from coverage.
      */

      if (!methodDefinition.Body.HasExceptionHandlers)
        return false;

      // Check if this is a branch instruction that should be skipped
      if (instruction.OpCode != OpCodes.Beq &&
          instruction.OpCode != OpCodes.Beq_S &&
          instruction.OpCode != OpCodes.Brfalse &&
          instruction.OpCode != OpCodes.Brfalse_S &&
          instruction.OpCode != OpCodes.Brtrue &&
          instruction.OpCode != OpCodes.Brtrue_S)
      {
        return false;
      }

      int branchIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());
      if (branchIndex < 2)
        return false;

      // Pattern 1: Check for exception state value comparison
      // ldloc.s Y / ldc.i4.1 / beq.s
      if ((instruction.OpCode == OpCodes.Beq || instruction.OpCode == OpCodes.Beq_S) &&
          branchIndex >= 2 &&
          instructions[branchIndex - 1].OpCode == OpCodes.Ldc_I4_1 &&
          (instructions[branchIndex - 2].OpCode == OpCodes.Ldloc ||
           instructions[branchIndex - 2].OpCode == OpCodes.Ldloc_S ||
           instructions[branchIndex - 2].OpCode == OpCodes.Ldloc_0 ||
           instructions[branchIndex - 2].OpCode == OpCodes.Ldloc_1 ||
           instructions[branchIndex - 2].OpCode == OpCodes.Ldloc_2 ||
           instructions[branchIndex - 2].OpCode == OpCodes.Ldloc_3))
      {
        // Look back further to see if this local was loaded from a compiler-generated exception state field
        // Pattern: ldarg.0 / ldfld <>s__X / stloc.s Y
        int minSearchIndex = Math.Max(0, branchIndex - 6);
        for (int i = branchIndex - 3; i >= minSearchIndex; i--)
        {
          if (instructions[i].OpCode == OpCodes.Ldfld &&
              IsCompilerGeneratedField(instructions[i], out FieldDefinition field) &&
              (field.FieldType.FullName == "System.Int32" && field.Name.StartsWith("<>s__")) &&
              i >= 1 &&
              (instructions[i - 1].OpCode == OpCodes.Ldarg_0 || instructions[i - 1].OpCode == OpCodes.Ldarg))
          {
            // Check if we're near a finally handler
            var finallyHandlers = methodDefinition.Body.ExceptionHandlers
                .Where(e => e.HandlerType == ExceptionHandlerType.Finally)
                .ToList();

            if (finallyHandlers.Any())
            {
              return true;
            }
          }
        }
      }

      // Pattern 2: Check for exception object null check.
      // Handles two sub-patterns emitted by the compiler:
      //
      //   Sub-pattern A - direct (field loaded straight before branch):
      //     ldarg.0 / ldfld <>s__X (Object/Exception) / brfalse.s
      //
      //   Sub-pattern B - via local (Issue #1337): emitted when the finally block contains a
      //   real async await (e.g. File.WriteAllTextAsync). The compiler stores the field value
      //   into a temp local and then tests the local, inserting a stloc/ldloc pair:
      //     ldarg.0 / ldfld <>s__X / stloc.s V / ldloc.s V / brfalse.s
      int exFieldLdfldIndex = -1;
      if (instruction.OpCode == OpCodes.Brfalse || instruction.OpCode == OpCodes.Brfalse_S ||
          instruction.OpCode == OpCodes.Brtrue || instruction.OpCode == OpCodes.Brtrue_S)
      {
        // Sub-pattern A: field loaded directly before the branch
        if (branchIndex >= 2 &&
            instructions[branchIndex - 1].OpCode == OpCodes.Ldfld)
        {
          exFieldLdfldIndex = branchIndex - 1;
        }
        // Sub-pattern B: field stored in local then loaded before the branch
        else if (branchIndex >= 4 &&
                 (instructions[branchIndex - 1].OpCode == OpCodes.Ldloc ||
                  instructions[branchIndex - 1].OpCode == OpCodes.Ldloc_S ||
                  instructions[branchIndex - 1].OpCode == OpCodes.Ldloc_0 ||
                  instructions[branchIndex - 1].OpCode == OpCodes.Ldloc_1 ||
                  instructions[branchIndex - 1].OpCode == OpCodes.Ldloc_2 ||
                  instructions[branchIndex - 1].OpCode == OpCodes.Ldloc_3) &&
                 (instructions[branchIndex - 2].OpCode == OpCodes.Stloc ||
                  instructions[branchIndex - 2].OpCode == OpCodes.Stloc_S ||
                  instructions[branchIndex - 2].OpCode == OpCodes.Stloc_0 ||
                  instructions[branchIndex - 2].OpCode == OpCodes.Stloc_1 ||
                  instructions[branchIndex - 2].OpCode == OpCodes.Stloc_2 ||
                  instructions[branchIndex - 2].OpCode == OpCodes.Stloc_3) &&
                 instructions[branchIndex - 3].OpCode == OpCodes.Ldfld)
        {
          exFieldLdfldIndex = branchIndex - 3;
        }
      }

      if (exFieldLdfldIndex >= 1 &&
          IsCompilerGeneratedField(instructions[exFieldLdfldIndex], out FieldDefinition exField) &&
          (exField.FieldType.FullName == "System.Object" || exField.FieldType.FullName == "System.Exception") &&
          exField.Name.StartsWith("<>s__") &&
          (instructions[exFieldLdfldIndex - 1].OpCode == OpCodes.Ldarg_0 || instructions[exFieldLdfldIndex - 1].OpCode == OpCodes.Ldarg))
      {
        // The five conditions above (brfalse/brtrue opcode, <>s__X field name, Object/Exception field type,
        // ldarg.0 predecessor) uniquely identify this compiler-generated null-check.
        // Note: async try/finally blocks compile to Catch (not Finally) IL exception handlers, so
        // checking for ExceptionHandlerType.Finally would always return false here.
        return true;
      }

      return false;
    }

    // https://github.com/coverlet-coverage/coverlet/issues/1969
    // When using `is` with `or` pattern (e.g. `x is "hello" or "world"`) the compiler
    // emits a dedicated short-circuit conditional branch that targets an intermediate
    // `ldc.i4 0` (constant false) + unconditional `br` block used to merge the boolean result.
    // Unlike the classic `||` operator which only generates one branch point, pattern matching
    // with `or` generates an additional synthetic branch that is NOT semantically reachable
    // during normal execution. This intermediate block is only reachable when ALL pattern
    // alternatives fail, but the outer short-circuit already bypasses it.
    //
    // Example IL generated for `x is "hello" or "world"`:
    //   IL_0000: ldarg.0                               ; load string to test
    //   IL_0001: ldstr "hello"
    //   IL_0006: call bool String::Equals(...)
    //   IL_000b: brtrue IL_0017                        ; BRANCH 1: matches "hello"
    //   IL_000d: ldarg.0
    //   IL_000e: ldstr "world"
    //   IL_0013: call bool String::Equals(...)
    //   IL_0018: brtrue IL_0017                        ; BRANCH 2: matches "world"
    //   IL_001a: ldc.i4.0                              ; FALSE constant block (unreachable)
    //   IL_001b: br IL_0019                            ; SYNTHETIC BRANCH: short-circuit to merge
    //   IL_001d: ldc.i4.1                              ; merge point
    //
    // Detection heuristic (after SimplifyMacros()):
    //   1. The instruction is a conditional branch (brtrue, brtrue.s).
    //   2. The instruction immediately preceding it is a call to String.op_Equality or String.Equals.
    //   3. The instruction immediately following it (the fall-through path) is an unconditional
    //      branch (br, br.s) — meaning this brtrue is the last alternative in the `or` chain
    //      and falls through directly to the synthetic "false" path.
    private static bool SkipBranchGeneratedByPatternMatchingOr(List<Instruction> instructions, Instruction instruction)
    {
      // Only brtrue / brtrue.s are used to jump to the shared true-result block when a
      // pattern-matching `or` alternative matches.
      Code code = instruction.OpCode.Code;
      if (code != Code.Brtrue && code != Code.Brtrue_S)
        return false;

      // The previous instruction must be a string-equality call that feeds this branch.
      int branchIndex = instructions.BinarySearch(instruction, new InstructionByOffsetComparer());
      if (branchIndex < 1)
        return false;

      Instruction prevInstruction = instructions[branchIndex - 1];
      if (prevInstruction.OpCode != OpCodes.Call && prevInstruction.OpCode != OpCodes.Callvirt)
        return false;

      if (prevInstruction.Operand is not MethodReference methodRef)
        return false;

      if (methodRef.DeclaringType.FullName != "System.String")
        return false;

      if (methodRef.Name is not ("op_Equality" or "Equals"))
        return false;

      // For pattern-matching `or`, keep the FIRST conditional branch in the chain and skip the
      // later ones. This matches the already-correct `||` operator behavior: the first decision
      // site alone is sufficient to distinguish "matched first alternative" vs "continue/fall
      // through to the rest of the expression".
      //
      // Example Debug IL for `text is "hello" or "world"`:
      //   call  String::op_Equality         ; compare "hello"
      //   brtrue.s  -> ldc.i4.1            ; KEPT:   reached by both "hello" and "world"
      //   call  String::op_Equality         ; compare "world"
      //   brtrue.s  -> ldc.i4.1            ; SKIPPED: later branch in same `or` chain
      //   br.s -> ldc.i4.0                 ; unconditional false path
      //
      // The terminal branch is identified by an unconditional jump on the fall-through path.
      // That final branch is the synthetic one to exclude; earlier chained branches are kept.
      // Release builds can insert NOPs between the conditional branch and the terminal jump,
      // so we walk to the next non-NOP instruction before checking flow control.
      Instruction next = instruction.Next;
      while (next is not null && next.OpCode == OpCodes.Nop)
      {
        next = next.Next;
      }

      if (next is null || next.OpCode.FlowControl != FlowControl.Branch)
        return false;

      // Only an `or` alternative shares its target with another conditional branch of the chain
      // (the `brtrue.s` of "hello" above, or the `brfalse.s` of `null` in `text is null or "a"`).
      // A string switch with its own arm per constant has the same shape in Debug but a distinct
      // target, and its last comparison is the only decision between that arm and the default arm:
      //
      //   call  String::op_Equality         ; compare "a"
      //   brtrue.s  -> ldc.i4.2            ; "a" => 2, the only branch of the switch
      //   br.s -> ldc.i4.3                 ; _ => 3
      return instruction.Operand is Instruction target &&
        instructions.Exists(other => other != instruction &&
          other.OpCode.FlowControl == FlowControl.Cond_Branch &&
          other.Operand == target);
    }

    // https://github.com/coverlet-coverage/coverlet/issues/2130
    // From seven string constants the compiler no longer compares them one after another. It first
    // selects a candidate by hash (Debug) or by length and one character (Release), and then confirms it:
    //
    //   call    ComputeStringHash          |  call    String::get_Length
    //   stloc   key                        |  stloc   key
    //   ldloc   key; ldc <hash>; beq ...   |  ldloc   key; ldc 3; sub; switch (...)
    //                                      |  ldloc   text; ldc 0; call String::get_Chars; stloc key; ...
    //   ldloc   text; ldstr "OFF"; call String::op_Equality
    //   brtrue  <arm>
    //   br      <default>
    //
    // Only two kinds of outcome exist in the source: an arm was selected, or the default was. The jumps
    // between the steps of the lookup are not reported. All jumps to one destination share one ordinal, so
    // they are counted as one branch: it is covered when any of them was taken, and uncovered when none was.
    private sealed class StringSwitchDispatch
    {
      public Instruction Default { get; set; }
      public int Confirmations { get; set; }
      public Dictionary<Instruction, List<StringSwitchEdge>> Branches { get; } = [];
      public Dictionary<(bool isMatch, Instruction destination), uint> Ordinals { get; } = [];
    }

    // IsMatch: the text was confirmed to be equal to a constant
    private readonly struct StringSwitchEdge
    {
      public StringSwitchEdge(int path, Instruction target, bool isMatch)
      {
        Path = path;
        Target = target;
        IsMatch = isMatch;
      }

      public int Path { get; }
      public Instruction Target { get; }
      public bool IsMatch { get; }
    }

    // A switch with fewer constants is lowered to plain comparisons, which are reported as they are.
    // One of the seven constants can be the empty string, which needs no confirmation.
    private const int MinimumStringSwitchConfirmations = 6;

    private static Dictionary<Instruction, StringSwitchDispatch> FindStringSwitchDispatches(List<Instruction> instructions)
    {
      var dispatches = new Dictionary<Instruction, StringSwitchDispatch>();
      Dictionary<Instruction, int> incomingBranches = null;

      foreach (Instruction instruction in instructions)
      {
        if (!IsStringSwitchKeyComputation(instruction))
          continue;

        incomingBranches ??= CountIncomingBranches(instructions);
        if (!TryReadStringSwitchDispatch(instruction, incomingBranches, out StringSwitchDispatch dispatch))
          continue;

        foreach (Instruction branch in dispatch.Branches.Keys)
        {
          dispatches[branch] = dispatch;
        }
      }

      return dispatches;
    }

    private static bool IsStringSwitchKeyComputation(Instruction instruction) =>
      instruction.OpCode.FlowControl == FlowControl.Call && instruction.Operand is MethodReference method &&
      (method.Name == "ComputeStringHash" || (method.Name == "get_Length" && method.DeclaringType.FullName == "System.String"));

    private static Dictionary<Instruction, int> CountIncomingBranches(List<Instruction> instructions)
    {
      var incomingBranches = new Dictionary<Instruction, int>();
      foreach (Instruction branch in instructions.Where(x => x.OpCode.FlowControl == FlowControl.Cond_Branch))
      {
        foreach (Instruction target in GetBranchTargets(branch))
        {
          Instruction destination = FollowUnconditionalBranches(target);
          if (destination is null)
            continue;

          incomingBranches.TryGetValue(destination, out int count);
          incomingBranches[destination] = count + 1;
        }
      }

      return incomingBranches;
    }

    // The index of a target is the path of the branch point: 0 is the fall-through
    private static List<Instruction> GetBranchTargets(Instruction branch)
    {
      var targets = new List<Instruction> { branch.Next };
      if (branch.Operand is Instruction target)
        targets.Add(target);
      else if (branch.Operand is Instruction[] switchTargets)
        targets.AddRange(switchTargets);

      return targets;
    }

    private static Instruction FollowUnconditionalBranches(Instruction instruction)
    {
      var visited = new HashSet<Instruction>();
      while (instruction?.OpCode.Code is Code.Br or Code.Br_S && instruction.Operand is Instruction target && visited.Add(instruction))
      {
        instruction = target;
      }

      return instruction;
    }

    private static bool TryReadStringSwitchDispatch(Instruction keyComputation, Dictionary<Instruction, int> incomingBranches, out StringSwitchDispatch dispatch)
    {
      dispatch = new StringSwitchDispatch();

      if (!TryGetStoredLocalIndex(keyComputation.Next, out int keyIndex))
        return false;

      // The text is an argument, a local, or a field of a state machine
      Instruction loadText = keyComputation.Previous;
      if (loadText?.OpCode.Code == Code.Ldfld)
        loadText = loadText.Previous;

      if (loadText is null || !TrySkipTextLoad(loadText, loadText, out Instruction afterLoad) || afterLoad != keyComputation)
        return false;

      ReadNullCheck(loadText, incomingBranches, dispatch);

      var pending = new Stack<(Instruction start, int keyIndex)>();
      pending.Push((keyComputation.Next.Next, keyIndex));
      while (pending.Count > 0)
      {
        (Instruction start, int currentKey) = pending.Pop();
        if (!TryReadStringSwitchStep(start, loadText, ref currentKey, out Instruction branch, out bool isConfirmation) ||
            dispatch.Branches.ContainsKey(branch))
        {
          return false;
        }

        var edges = new List<StringSwitchEdge>();
        List<Instruction> targets = GetBranchTargets(branch);
        int matchPath = !isConfirmation ? -1 : IsBranchOnFalse(branch) ? 0 : 1;
        for (int path = 0; path < targets.Count; path++)
        {
          if (path == matchPath)
          {
            edges.Add(new StringSwitchEdge(path, targets[path], true));
            continue;
          }

          Instruction destination = FollowUnconditionalBranches(targets[path]);
          if (destination is null)
            return false;

          // A step of the lookup is entered from one place. The default is entered from many, so a
          // comparison written at the start of the default arm is not mistaken for another step.
          int destinationKey = currentKey;
          if (incomingBranches[destination] == 1 && TryReadStringSwitchStep(destination, loadText, ref destinationKey, out _, out _))
          {
            pending.Push((destination, currentKey));
            continue;
          }

          edges.Add(new StringSwitchEdge(path, destination, false));
          if (isConfirmation)
          {
            dispatch.Default ??= destination;
            if (dispatch.Default != destination)
              return false;
          }
        }

        if (isConfirmation)
          dispatch.Confirmations++;

        dispatch.Branches.Add(branch, edges);
      }

      return dispatch.Default is not null && dispatch.Confirmations >= MinimumStringSwitchConfirmations;
    }

    // String.Length needs a null check in front of it: `ldloc text; brfalse <default>`
    private static void ReadNullCheck(Instruction loadText, Dictionary<Instruction, int> incomingBranches, StringSwitchDispatch dispatch)
    {
      Instruction nullCheck = loadText.Previous;
      if (nullCheck is null || !IsBranchOnFalse(nullCheck) || !incomingBranches.TryGetValue(loadText, out int count) || count != 1)
        return;

      Instruction checkedLoad = nullCheck.Previous;
      if (checkedLoad?.OpCode.Code == Code.Ldfld)
        checkedLoad = checkedLoad.Previous;

      if (checkedLoad is null || !TrySkipTextLoad(checkedLoad, loadText, out Instruction afterLoad) || afterLoad != nullCheck)
        return;

      dispatch.Branches.Add(nullCheck, [new StringSwitchEdge(1, FollowUnconditionalBranches((Instruction)nullCheck.Operand), false)]);
    }

    // Reads one step of the lookup, which ends with a conditional branch:
    //   ldloc text; ldstr <constant>; call String::op_Equality; brtrue            (confirmation)
    //   [ldloc text; ldc <index>; call String::get_Chars; stloc key;] ldloc key; [ldc <value>; [sub;]] <branch>
    private static bool TryReadStringSwitchStep(Instruction start, Instruction loadText, ref int keyIndex, out Instruction branch, out bool isConfirmation)
    {
      branch = null;
      isConfirmation = false;

      Instruction current = SkipNops(start);
      if (TrySkipTextLoad(current, loadText, out Instruction afterLoad))
      {
        if (afterLoad?.OpCode.Code == Code.Ldstr)
        {
          branch = afterLoad.Next?.Next;
          isConfirmation = true;
          return IsStringCall(afterLoad.Next, "op_Equality") && branch?.OpCode.Code is Code.Brtrue or Code.Brtrue_S or Code.Brfalse or Code.Brfalse_S;
        }

        if (!IsInt32Constant(afterLoad) || !IsStringCall(afterLoad.Next, "get_Chars") || !TryGetStoredLocalIndex(afterLoad.Next.Next, out keyIndex))
          return false;

        current = SkipNops(afterLoad.Next.Next.Next);
      }

      if (current is null || !TryGetLocalIndex(current, isAddress: false, out int comparedIndex) || comparedIndex != keyIndex)
        return false;

      current = current.Next;
      if (IsInt32Constant(current))
      {
        current = current.Next;
        if (current?.OpCode.Code == Code.Sub)
          current = current.Next;
      }

      branch = current;
      return branch?.OpCode.FlowControl == FlowControl.Cond_Branch;
    }

    private static bool TrySkipTextLoad(Instruction instruction, Instruction loadText, out Instruction next)
    {
      next = null;
      if (instruction is null || !IsArgumentOrLocalLoad(instruction) ||
          instruction.OpCode != loadText.OpCode || !Equals(instruction.Operand, loadText.Operand))
      {
        return false;
      }

      next = instruction.Next;
      if (loadText.Next?.OpCode.Code != Code.Ldfld)
        return next?.OpCode.Code != Code.Ldfld;

      if (next?.OpCode.Code != Code.Ldfld || ((FieldReference)next.Operand).FullName != ((FieldReference)loadText.Next.Operand).FullName)
        return false;

      next = next.Next;
      return true;
    }

    private static Instruction SkipNops(Instruction instruction)
    {
      while (instruction?.OpCode.Code == Code.Nop)
      {
        instruction = instruction.Next;
      }

      return instruction;
    }

    private static bool IsStringCall(Instruction instruction, string methodName) =>
      instruction?.OpCode.FlowControl == FlowControl.Call && instruction.Operand is MethodReference method &&
      method.Name == methodName && method.DeclaringType.FullName == "System.String";

    private static bool IsInt32Constant(Instruction instruction) =>
      instruction?.OpCode.Code is Code.Ldc_I4 or Code.Ldc_I4_S or Code.Ldc_I4_M1 or Code.Ldc_I4_0 or Code.Ldc_I4_1 or Code.Ldc_I4_2 or
        Code.Ldc_I4_3 or Code.Ldc_I4_4 or Code.Ldc_I4_5 or Code.Ldc_I4_6 or Code.Ldc_I4_7 or Code.Ldc_I4_8;

    private static void BuildPointsForStringSwitch(List<BranchPoint> list, StringSwitchDispatch dispatch, Instruction branch,
        SequencePoint sequencePoint, ref uint ordinal, bool branchInstructionReachable)
    {
      foreach (StringSwitchEdge edge in dispatch.Branches[branch])
      {
        if (!dispatch.Ordinals.TryGetValue((edge.IsMatch, edge.Target), out uint edgeOrdinal))
        {
          edgeOrdinal = ordinal++;
          dispatch.Ordinals.Add((edge.IsMatch, edge.Target), edgeOrdinal);
        }

        List<int> pathOffsetList = GetBranchPath(GetBranchTargets(branch)[edge.Path]);
        list.Add(new BranchPoint
        {
          StartLine = sequencePoint.Maybe(x => x.StartLine, -1),
          Document = sequencePoint.Maybe(x => x.Document.Url),
          Offset = branch.Offset,
          Ordinal = edgeOrdinal,
          Path = edge.Path,
          OffsetPoints = pathOffsetList.GetRange(0, pathOffsetList.Count - 1),
          EndOffset = pathOffsetList.Last(),
          IsReachable = branchInstructionReachable
        });
      }
    }

    // https://github.com/coverlet-coverage/coverlet/issues/2087
    // `Debug.Assert(condition, $"...")` binds the message to Debug.AssertInterpolatedStringHandler.
    // Its constructor receives the condition and sets the `out bool shouldAppend` argument only
    // when the condition is false, and the compiler then emits a branch on shouldAppend around
    // the Append calls:
    //
    //   ldloca     shouldAppend
    //   call       instance void Debug/AssertInterpolatedStringHandler::.ctor(int32, int32, bool, bool&)
    //   ldloc      shouldAppend
    //   brfalse    <skip the Append calls>
    //
    // Debug builds construct the handler with `newobj` and store it before the load:
    //
    //   ldloca     shouldAppend
    //   newobj     instance void Debug/AssertInterpolatedStringHandler::.ctor(int32, int32, bool, bool&)
    //   stloc      handler
    //   ldloc      shouldAppend
    //   brfalse    <skip the Append calls>
    //
    // The formatting path runs only when the assertion fails, so a passing test suite can never
    // cover it. The condition itself is not a branch of the method, so nothing else is hidden.
    private static bool SkipBranchGeneratedByDebugAssertInterpolatedMessage(Instruction instruction)
    {
      if (instruction.OpCode.Code != Code.Brfalse && instruction.OpCode.Code != Code.Brfalse_S)
        return false;

      Instruction loadShouldAppend = instruction.Previous;
      if (loadShouldAppend is null || !TryGetLocalIndex(loadShouldAppend, isAddress: false, out int shouldAppendIndex))
        return false;

      Instruction constructorCall = loadShouldAppend.Previous;
      if (constructorCall is not null && IsStoreLocal(constructorCall.OpCode.Code))
      {
        constructorCall = constructorCall.Previous;
      }

      if (constructorCall is null ||
          (constructorCall.OpCode.Code != Code.Call && constructorCall.OpCode.Code != Code.Newobj) ||
          constructorCall.Operand is not MethodReference { Name: ".ctor" } constructor ||
          constructor.DeclaringType.FullName != "System.Diagnostics.Debug/AssertInterpolatedStringHandler")
      {
        return false;
      }

      // The last constructor argument is the address of the same shouldAppend local.
      Instruction loadShouldAppendAddress = constructorCall.Previous;
      return loadShouldAppendAddress is not null &&
             TryGetLocalIndex(loadShouldAppendAddress, isAddress: true, out int addressIndex) &&
             addressIndex == shouldAppendIndex;
    }

    private static bool IsStoreLocal(Code code) =>
      code is Code.Stloc or Code.Stloc_S or Code.Stloc_0 or Code.Stloc_1 or Code.Stloc_2 or Code.Stloc_3;

    private static bool TryGetStoredLocalIndex(Instruction instruction, out int index)
    {
      index = instruction.OpCode.Code switch
      {
        Code.Stloc_0 => 0,
        Code.Stloc_1 => 1,
        Code.Stloc_2 => 2,
        Code.Stloc_3 => 3,
        Code.Stloc or Code.Stloc_S when instruction.Operand is VariableDefinition variable => variable.Index,
        _ => -1
      };
      return index >= 0;
    }

    private static bool TryGetLocalIndex(Instruction instruction, bool isAddress, out int index)
    {
      index = instruction.OpCode.Code switch
      {
        Code.Ldloc_0 when !isAddress => 0,
        Code.Ldloc_1 when !isAddress => 1,
        Code.Ldloc_2 when !isAddress => 2,
        Code.Ldloc_3 when !isAddress => 3,
        Code.Ldloc or Code.Ldloc_S when !isAddress => ((VariableDefinition)instruction.Operand).Index,
        Code.Ldloca or Code.Ldloca_S when isAddress => ((VariableDefinition)instruction.Operand).Index,
        _ => -1
      };

      return index >= 0;
    }

    // https://github.com/coverlet-coverage/coverlet/issues/2080
    // A string switch with a `null` arm, a `""` arm and another constant is lowered to two null
    // checks of the same argument or local in a row:
    //
    //   ldarg.0
    //   brfalse    <null arm>
    //   ldarg.0
    //   brfalse    <compare with the other constants>   // can't be taken
    //   ldarg.0
    //   call       instance int32 System.String::get_Length()
    //   brfalse    <"" arm>
    //
    // When the second check can only be reached by falling through the first one, the value was
    // just found to be non-zero and nothing ran in between, so its taken outcome is impossible.
    private static bool SkipRepeatedNullOrZeroCheck(MethodDefinition methodDefinition, List<Instruction> instructions, Instruction instruction)
    {
      if (!IsBranchOnFalse(instruction))
        return false;

      Instruction secondLoad = instruction.Previous;
      Instruction firstCheck = secondLoad?.Previous;
      Instruction firstLoad = firstCheck?.Previous;
      if (firstLoad is null || !IsBranchOnFalse(firstCheck) || !IsArgumentOrLocalLoad(secondLoad) ||
          secondLoad.OpCode != firstLoad.OpCode || !Equals(secondLoad.Operand, firstLoad.Operand))
      {
        return false;
      }

      // The second load must be reachable only from the first check's fall-through.
      foreach (Instruction other in instructions)
      {
        if (other.Operand == secondLoad ||
            (other.Operand is Instruction[] targets && Array.IndexOf(targets, secondLoad) >= 0))
        {
          return false;
        }
      }

      foreach (ExceptionHandler handler in methodDefinition.Body.ExceptionHandlers)
      {
        if (handler.TryStart == secondLoad || handler.HandlerStart == secondLoad || handler.FilterStart == secondLoad)
          return false;
      }

      return true;
    }

    private static bool IsBranchOnFalse(Instruction instruction) =>
      instruction.OpCode.Code is Code.Brfalse or Code.Brfalse_S;

    private static bool IsArgumentOrLocalLoad(Instruction instruction) =>
      instruction.OpCode.Code is Code.Ldarg or Code.Ldarg_S or Code.Ldarg_0 or Code.Ldarg_1 or Code.Ldarg_2 or Code.Ldarg_3 or
        Code.Ldloc or Code.Ldloc_S or Code.Ldloc_0 or Code.Ldloc_1 or Code.Ldloc_2 or Code.Ldloc_3;

    // https://github.com/coverlet-coverage/coverlet/issues/1313
    // When using `is` with a relational `and` pattern (e.g. `x is >= A and <= B`) the compiler
    // emits a dedicated short-circuit conditional branch (blt, bgt, etc.) that targets an
    // intermediate `ldc.i4 0` (constant false) + unconditional `br` block used to merge the
    // boolean result.  Unlike classic `&&` short-circuit paths, this compiler-generated block is
    // NOT shared with any outer conditional branch, so it is only reachable when the lower-bound
    // (or upper-bound) check fails on its own.  In typical test suites the outer `&&` short-circuit
    // already bypasses this range entirely, leaving the phantom branch permanently uncovered and
    // producing a misleadingly lower branch-coverage rate.
    //
    // Detection heuristic (after SimplifyMacros()):
    //   1. The instruction is a relational conditional branch (blt, bgt, ble, bge, or the unsigned
    //      variants), which are the opcodes Roslyn uses when lowering relational patterns.
    //   2. Its taken target is `ldc.i4 0` (a constant false push).
    //   3. That `ldc.i4 0` is immediately followed by an unconditional `br`, meaning this is
    //      an intermediate boolean-merge block and not a real source-level decision point.
    private static bool SkipBranchGeneratedByRelationalPattern(Instruction instruction)
    {
      // Accept both macro (.s) and non-macro forms because GetBranchPoints may be called on
      // unsimplified IL (SimplifyMacros is applied by Instrumenter before calling this, but
      // unit tests may invoke GetBranchPoints directly on raw method bodies).
      Code code = instruction.OpCode.Code;
      if (code != Code.Blt && code != Code.Blt_S &&
          code != Code.Bgt && code != Code.Bgt_S &&
          code != Code.Ble && code != Code.Ble_S &&
          code != Code.Bge && code != Code.Bge_S &&
          code != Code.Blt_Un && code != Code.Blt_Un_S &&
          code != Code.Bgt_Un && code != Code.Bgt_Un_S &&
          code != Code.Ble_Un && code != Code.Ble_Un_S &&
          code != Code.Bge_Un && code != Code.Bge_Un_S)
      {
        return false;
      }

      if (instruction.Operand is not Instruction target)
        return false;

      // Target must push the constant false.  Handle both the macro form (ldc.i4.0 / Ldc_I4_0)
      // and the simplified form (ldc.i4 0 / Ldc_I4 with operand 0).
      Code targetCode = target.OpCode.Code;
      if (targetCode == Code.Ldc_I4_0)
      {
        // macro form - operand is implicit
      }
      else if (targetCode == Code.Ldc_I4 && target.Operand is int targetValue && targetValue == 0)
      {
        // simplified form - operand is explicit
      }
      else
      {
        return false;
      }

      // The constant-false block must be followed by an unconditional branch (br or br.s) back
      // to the boolean-merge point.  This distinguishes the private compiler-generated block of
      // the relational `and` pattern from a classic short-circuit block that ends with stloc /
      // brfalse / ret.
      Instruction afterTarget = target.Next;
      if (afterTarget is null || afterTarget.OpCode.FlowControl != FlowControl.Branch)
        return false;

      return true;
    }

    private static int GetOffsetOfNextEndfinally(MethodBody body, int startOffset)
    {
      int lastOffset = body.Instructions.LastOrDefault().Maybe(i => i.Offset, int.MaxValue);
      return body.Instructions.FirstOrDefault(i => i.Offset >= startOffset && i.OpCode.Code == Code.Endfinally).Maybe(i => i.Offset, lastOffset);
    }

    private static List<int> GetBranchPath(Instruction instruction)
    {
      var offsetList = new List<int>();

      if (instruction != null)
      {
        Instruction point = instruction;
        offsetList.Add(point.Offset);
        while (point.OpCode == OpCodes.Br || point.OpCode == OpCodes.Br_S)
        {
          if (point.Operand is Instruction nextPoint)
          {
            point = nextPoint;
            offsetList.Add(point.Offset);
          }
          else
          {
            break;
          }
        }
      }

      return offsetList;
    }

    private static Instruction FindClosestInstructionWithSequencePoint(MethodBody methodBody, Instruction instruction)
    {
      var sequencePointsInMethod = methodBody.Instructions.Where(i => HasValidSequencePoint(i, methodBody.Method)).ToList();
      if (!sequencePointsInMethod.Any())
        return null;
      int idx = sequencePointsInMethod.BinarySearch(instruction, new InstructionByOffsetComparer());
      Instruction prev;
      if (idx < 0)
      {
        // no exact match, idx corresponds to the next, larger element
        int lower = Math.Max(~idx - 1, 0);
        prev = sequencePointsInMethod[lower];
      }
      else
      {
        // exact match, idx corresponds to the match
        prev = sequencePointsInMethod[idx];
      }

      return prev;
    }

    private static bool HasValidSequencePoint(Instruction instruction, MethodDefinition methodDefinition)
    {
      SequencePoint sp = methodDefinition.DebugInformation.GetSequencePoint(instruction);
      return sp != null && sp.StartLine != StepOverLineCode;
    }

    private class InstructionByOffsetComparer : IComparer<Instruction>
    {
      public int Compare(Instruction x, Instruction y)
      {
        return x.Offset.CompareTo(y.Offset);
      }
    }
  }
}
