using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Coverlet.Core.Attributes;
using Microsoft.VisualStudio.TestPlatform;

namespace Coverlet.Core.Samples.Tests
{
    class ConstructorNotDeclaredClass
    {
    }
    class DeclaredConstructorClass
    {
        DeclaredConstructorClass() { }

        public bool HasSingleDecision(string input)
        {
            if (input.Contains("test")) return true;
            return false;
        }

        public bool HasTwoDecisions(string input)
        {
            if (input.Contains("test")) return true;
            if (input.Contains("xxx")) return true;
            return false;
        }

        public bool HasCompleteIf(string input)
        {
            if (input.Contains("test"))
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        public bool HasSwitch(int input)
        {
            switch (input)
            {
                case 0:
                    return true;
                case 1:
                    return false;
                case 2:
                    return true;
            }
            return false;
        }

        public bool HasSwitchWithDefault(int input)
        {
            switch (input)
            {
                case 1:
                    return true;
                case 2:
                    return false;
                case 3:
                    return true;
                default:
                    return false;
            }
        }

        public bool HasSwitchWithBreaks(int input)
        {
            bool ret = false;
            switch (input)
            {
                case 1:
                    ret = true;
                    break;
                case 2:
                    ret = false;
                    break;
                case 3:
                    ret = true;
                    break;
            }

            return ret;
        }

        public int HasSwitchWithMultipleCases(int input)
        {
            switch (input)
            {
                case 1:
                    return -1;
                case 2:
                    return 2001;
                case 3:
                    return -5001;
                default:
                    return 7;
            }
        }

        public string HasSimpleUsingStatement()
        {
            string value;
            try
            {

            }
            finally
            {
                using (var stream = new MemoryStream())
                {
                    var x = stream.Length;
                    value = x > 1000 ? "yes" : "no";
                }
            }
            return value;
        }

        /// <summary>
        /// This method is used by a unit test that verifies the behavior of the instrumentation process on an assembly
        /// which is not instrumented. Excluding this method from code coverage prevents the bytecode for this reference
        /// method from getting modified prior to test execution so it retains its original form for the test. This is
        /// not a problem for the test because the instrumentation process only runs on assemblies which have not
        /// already been instrumented.
        /// </summary>
        [ExcludeFromCodeCoverage]
        public void HasSimpleTaskWithLambda()
        {
            var t = new Task(() => { });
        }

        public string UsingWithException_Issue243()
        {
            using (var ms = new MemoryStream()) // IL generates a finally block for using to dispose the stream
            {
                throw new Exception();
            }
        }
    }

    public class LinqIssue
    {
        public void Method()
        {
            var s = new ObservableCollection<string>();
            var x = (from a in s select new { a });
        }

        public object Property
        {
            get
            {
                var s = new ObservableCollection<string>();
                var x = (from a in s select new { a });
                return x;
            }
        }
    }

    public class Iterator
    {
        public IEnumerable<string> Fetch()
        {
            yield return "one";
            yield return "two";
        }
    }

    public class SingletonIterator
    {
        public IEnumerable<string> Fetch()
        {
            yield return "one";
        }
    }

    public class AsyncAwaitStateMachine
    {
        async public Task AsyncAwait()
        {
            await Task.CompletedTask;
        }
    }

    public class AsyncAwaitValueTaskStateMachine
    {
        async public ValueTask AsyncAwait()
        {
            await default(ValueTask);
        }
    }

    public class AwaitForeachStateMachine
    {
        async public ValueTask AsyncAwait(IAsyncEnumerable<int> ints)
        {
            await foreach (int i in ints)
            {
                await default(ValueTask);
            }
        }
    }

    public class AwaitForeachStateMachine_WithBranches
    {
        async public ValueTask<int> SumWithATwist(IAsyncEnumerable<int> ints)
        {
            int sum = 0;

            await foreach (int i in ints)
            {
                if (i > 0)
                {
                    sum += i;
                }
                else
                {
                    sum = 0;
                }
            }

            return sum;
        }
    }

    public class AsyncIteratorStateMachine
    {
        async public IAsyncEnumerable<int> CreateSequenceAsync()
        {
            for (int i = 0; i < 100; ++i)
            {
                await Task.CompletedTask;
                yield return i;
            }
        }
    }

    public class AwaitUsingStateMachine
    {
        async public ValueTask HasAwaitUsing()
        {
            await using (var ms = new MemoryStream(System.Text.Encoding.ASCII.GetBytes("Boo")))
            {
            }
        }
    }

    public class ScopedAwaitUsingStateMachine
    {
        async public ValueTask HasScopedAwaitUsing()
        {
            await using var ms = new MemoryStream(System.Text.Encoding.ASCII.GetBytes("Boo"));
        }
    }

    [ExcludeFromCoverage]
    public class ClassExcludedByCoverletCodeCoverageAttr
    {

        public string Method(string input)
        {
            if (string.IsNullOrEmpty(input))
                throw new ArgumentException("Cannot be empty", nameof(input));

            return input;
        }
    }

    [ExcludeFromCodeCoverage]
    public class ClassExcludedByCodeAnalysisCodeCoverageAttr
    {
        public string Method(string input)
        {
            if (string.IsNullOrEmpty(input))
                throw new ArgumentException("Cannot be empty", nameof(input));

            return input;
        }
    }

    [TestSDKAutoGeneratedCode]
    public class ClassExcludedByAttrWithoutAttributeNameSuffix
    {
        public string Method(string input)
        {
            if (string.IsNullOrEmpty(input))
                throw new ArgumentException("Cannot be empty", nameof(input));

            return input;
        }
    }

    [Obsolete]
    public class ClassExcludedByObsoleteAttr
    {
        public string Method(string input)
        {
            if (string.IsNullOrEmpty(input))
                throw new ArgumentException("Cannot be empty", nameof(input));

            return input;
        }
    }

    public class ClassWithMethodExcludedByObsoleteAttr
    {
        [Obsolete]
        public string Method(string input)
        {
            if (string.IsNullOrEmpty(input))
                throw new ArgumentException("Cannot be empty", nameof(input));

            return input;
        }
    }

    public class ClassWithPropertyExcludedByObsoleteAttr
    {
        [Obsolete]
        public string Property { get; set; }
    }

    public class ClassWithSetterOnlyPropertyExcludedByObsoleteAttr
    {
        [Obsolete]
        public string Property
        {
            set => _ = string.Empty;
        }
    }

    public abstract class ClassWithEmptyMethod
    {
        public abstract void EmptyMethod();
    }

    public class ExceptionFilter
    {
        public void Test()
        {
            try
            {
                int a = 0;
                int b = 1;
                int c = b / a;
            }
            catch (Exception ex) when (True() && False())
            {
                Console.WriteLine(ex.Message);
            }
        }

        public bool True()
        {
            return true;
        }

        public bool False()
        {
            return false;
        }
    }

    /// <summary>
    /// Issue #1335: Reproduction case for combined await foreach + yield return.
    /// This pattern creates a method that is both an async iterator (produces IAsyncEnumerable)
    /// AND consumes another IAsyncEnumerable via await foreach.
    /// </summary>
    public class AsyncIteratorWithAwaitForeach
    {
        public async IAsyncEnumerable<int> CreateSequenceAsync(int count)
        {
            for (int i = 1; i <= count; i++)
            {
                await Task.CompletedTask;
                yield return i;
            }
        }

        /// <summary>
        /// This method is both an async iterator (yield return) and an async consumer (await foreach).
        /// The compiler generates a complex state machine that combines patterns from both.
        /// </summary>
        public async IAsyncEnumerable<List<int>> BatchAsync(IAsyncEnumerable<int> source, int batchSize)
        {
            List<int> batch = new(batchSize);
            await foreach (int item in source)
            {
                batch.Add(item);
                if (batch.Count >= batchSize)
                {
                    yield return batch;
                    batch = new List<int>(batchSize);
                }
            }
            if (batch.Count > 0)
            {
                yield return batch;
            }
        }

        /// <summary>
        /// Simpler case: transform each item (await foreach + yield return, no conditional yield)
        /// </summary>
        public async IAsyncEnumerable<int> TransformAsync(IAsyncEnumerable<int> source)
        {
            await foreach (int item in source)
            {
                yield return item * 2;
            }
        }
    }
    // Sample for https://github.com/coverlet-coverage/coverlet/issues/1313
    // The phantom blt branch only arises when `is >= A and <= B` is used inside a compound `&&`
    // expression. In that case the compiler emits a PRIVATE `ldc.i4.0 + br` block for the lower-
    // bound short-circuit that is not shared with the outer `&&` false block.
    // In a standalone `if (c is >= A and <= B)` the lower-bound block IS shared (ends in stloc),
    // so the blt is a real branch that must not be skipped.
    public class RelationalPatternBranch
    {
        // Compound && with relational `and` pattern.
        // The blt for the lower bound generates a PRIVATE `ldc.i4.0 + br` (phantom).
        // Expected: 4 branch points (outer brfalse + inner brfalse), NOT 6.
        public bool IsLowerInCompoundCondition(string prefix, char c)
        {
            if (prefix.StartsWith("x") && c is >= 'a' and <= 'z')
            {
                return true;
            }

            return false;
        }

        // Standalone if with relational `and` pattern.
        // The blt and brfalse share the same false block; blt IS a real branch.
        // Expected: 4 branch points (blt lower-bound + brfalse result).
        public bool IsLowerInSimpleIf(char c)
        {
            if (c is >= 'a' and <= 'z')
            {
                return true;
            }

            return false;
        }
    }

    // Sample for https://github.com/coverlet-coverage/coverlet/issues/2045
    // Local functions are compiled by Roslyn as regular methods on the declaring type,
    // decorated with [CompilerGeneratedAttribute]. Since that attribute is part of the
    // default ExcludeByAttribute list, the local function body must still be instrumented.
    public class ClassWithLocalFunction
    {
        public static void TestCapacity(uint capacity)
        {
            if (capacity < 16)
            {
                Throw(capacity);
            }

            static void Throw(uint capacity)
            {
                throw new ArgumentException($"Capacity must be >= 16. Actual value was {capacity}.");
            }
        }
    }

    // Sample for https://github.com/coverlet-coverage/coverlet/issues/2081
    // In each Create* method the cached delegate field load (ldsfld) is the first
    // IL instruction, followed by dup and brtrue.s.
    public class DelegateCacheAtMethodStart
    {
        public static Func<int> CreateLambda() => () => 42;

        public static Func<int, int> CreateMethodGroup() => Map;

        public static Func<T> CreateGeneric<T>() where T : new() => () => new T();

        public static int FirstInstructionBranch(bool value) => value ? 1 : 2;

        // Same ldsfld, dup, brtrue.s shape on an ordinary field: a real branch.
        public static object FieldAtFirstInstruction() => s_value ?? new object();

        private static object s_value = null;

        private static int Map(int value) => value + 1;
    }

    // Sample for https://github.com/coverlet-coverage/coverlet/issues/2070
    // A capturing lambda inside a loop (a foreach collection expression counts) is
    // cached in an instance field of its display class (ldfld, dup, brtrue.s).
    public class DelegateCacheInDisplayClass
    {
        private object _value = null;

        public int CountInForEach(IEnumerable<int> values, int limit)
        {
            int count = 0;
            foreach (int value in values.Where(x => x < limit))
            {
                count++;
            }

            return count;
        }

        public int CountInLoop(IEnumerable<int> values, int limit)
        {
            int count = 0;
            for (int i = 0; i < 2; i++)
            {
                count += values.Count(x => x < limit);
            }

            return count;
        }

        public int CountInLoopGeneric<T>(IEnumerable<T> values, T item)
        {
            int count = 0;
            for (int i = 0; i < 2; i++)
            {
                count += values.Count(x => x.Equals(item));
            }

            return count;
        }

        // Same ldfld, dup, brtrue.s shape on an ordinary field: a real branch.
        public object InstanceFieldCoalesce() => _value ?? new object();
    }
}