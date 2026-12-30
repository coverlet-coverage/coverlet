namespace Coverlet.Core.CoverageSamples.Tests
{
  public sealed class Issue2080
  {
    public int Classify(string text) => text switch
    {
      null => 0,
      "" => 1,
      "a" => 2,
      _ => 3
    };
  }

  public sealed class Issue2081
  {
    public static System.Func<int> CreateLambda() => () => 42;

    public static System.Action CreateMethodGroup() => Sink;

    public static System.Func<T> CreateGenericLambda<T>() => () => default;

    public static System.Func<T, T> CreateGenericMethodGroup<T>() => Identity;

    public static System.Func<T, T> CreateGenericLocalFunctionMethodGroup<T>()
    {
      static T IdentityLocal(T value) => value;
      return IdentityLocal;
    }

    private static void Sink()
    {
    }

    private static T Identity<T>(T value) => value;
  }

  public sealed class Issue2087
  {
    public int Check(int value)
    {
      System.Diagnostics.Debug.Assert(true, $"value={value}");
      return value;
    }
  }

  public sealed class Issue2082
  {
    public async System.Threading.Tasks.Task RunAsync()
    {
      await using var resource = new Resource();
    }

    public async System.Threading.Tasks.Task RunWithDecisionAsync(bool earlyReturn)
    {
      await using var resource = new Resource();
      if (earlyReturn)
      {
        return;
      }
      System.GC.KeepAlive(resource);
    }

    private sealed class Resource
    {
      public System.Threading.Tasks.Task DisposeAsync() => throw new System.InvalidOperationException("Task disposal");
    }
  }

  public sealed class Issue2086
  {
    public System.Threading.Tasks.Task RunAsync() => RunGenericAsync<Resource>();

    public System.Threading.Tasks.Task RunValueTypeAsync() => RunGenericAsync<ValueResource>();

    private static async System.Threading.Tasks.Task RunGenericAsync<T>() where T : System.IAsyncDisposable, new()
    {
      await using var resource = new T();
    }

    public System.Threading.Tasks.Task RunUserNullCheckAsync(bool present) => UserNullCheckAsync(present ? new Resource() : null);

    private static async System.Threading.Tasks.Task UserNullCheckAsync<T>(T resource) where T : System.IAsyncDisposable
    {
      if (resource is not null)
      {
        await resource.DisposeAsync();
      }
    }

    public System.Threading.Tasks.Task RunWithDecisionAsync(bool earlyReturn) => RunGenericWithDecisionAsync<Resource>(earlyReturn);

    private static async System.Threading.Tasks.Task RunGenericWithDecisionAsync<T>(bool earlyReturn) where T : System.IAsyncDisposable, new()
    {
      await using var resource = new T();
      if (earlyReturn)
      {
        return;
      }
      System.GC.KeepAlive(resource);
    }

    public System.Threading.Tasks.Task RunClassConstrainedAsync() => RunClassConstrainedAsync<Resource>();

    private static async System.Threading.Tasks.Task RunClassConstrainedAsync<T>() where T : class, System.IAsyncDisposable, new()
    {
      await using var resource = new T();
    }

    public System.Threading.Tasks.Task RunCatchThenNullCheckAsync(bool present) => CatchThenNullCheckAsync(present ? new Resource() : null);

    private static async System.Threading.Tasks.Task CatchThenNullCheckAsync<T>(T resource) where T : System.IAsyncDisposable
    {
      T copy = resource;
      int failures = 0;
      try
      {
        throw new System.ArgumentException("user");
      }
      catch (System.ArgumentException)
      {
        failures = 1;
      }
      if (copy is not null)
      {
        await copy.DisposeAsync();
      }
      System.GC.KeepAlive(failures);
    }

    public sealed class Resource : System.IAsyncDisposable
    {
      public System.Threading.Tasks.ValueTask DisposeAsync() => throw new System.InvalidOperationException("Generic disposal");
    }

    public struct ValueResource : System.IAsyncDisposable
    {
      public System.Threading.Tasks.ValueTask DisposeAsync() => throw new System.InvalidOperationException("Value disposal");
    }
  }

  public sealed class Issue2077
  {
    public async System.Threading.Tasks.Task<int> RunAsync(bool fail)
    {
      System.Func<System.Threading.Tasks.Task<int>> action = async () =>
      {
        await using var resource = new Resource();
        if (fail) throw new System.InvalidOperationException("Lambda failure");
        return 1;
      };
      return await action();
    }

    public async System.Threading.Tasks.Task<int> RunNamedAsync(bool fail)
    {
      await using var resource = new Resource();
      if (fail) throw new System.InvalidOperationException("Named failure");
      return 1;
    }

    private sealed class Resource : System.IAsyncDisposable
    {
      public System.Threading.Tasks.ValueTask DisposeAsync() => default;
    }
  }

  public sealed class Issue2079
  {
    public async System.Threading.Tasks.Task<int> WaitDynamicAsync(System.Threading.Tasks.TaskCompletionSource<int> source)
    {
      dynamic task = source.Task;
      return (int)await task;
    }

    public async System.Threading.Tasks.Task<int> WaitTypedAsync(System.Threading.Tasks.TaskCompletionSource<int> source)
    {
      System.Threading.Tasks.Task<int> task = source.Task;
      return await task;
    }

    public async System.Threading.Tasks.Task<int> WaitDynamicWithDecisionAsync(System.Threading.Tasks.TaskCompletionSource<int> source, bool negate)
    {
      dynamic task = source.Task;
      int result = (int)await task;
      if (negate)
      {
        return -result;
      }
      return result;
    }

    public async System.Threading.Tasks.Task<int> DynamicConditionAsync(dynamic value)
    {
      await System.Threading.Tasks.Task.Yield();
      if (value > 0)
      {
        return 1;
      }
      return 0;
    }

    public async System.Threading.Tasks.Task<int> WaitDynamicNotifyAsync(System.Threading.Tasks.Task<int> task)
    {
      dynamic awaitable = new NotifyAwaiter(task);
      return (int)await awaitable;
    }

    public async System.Threading.Tasks.Task<int> DynamicConditionAroundAwaitAsync(dynamic condition, System.Threading.Tasks.Task<int> task)
    {
      dynamic awaitable = task;
      if (!condition)
      {
        return (int)await awaitable;
      }
      return 0;
    }

    public readonly struct NotifyAwaiter : System.Runtime.CompilerServices.INotifyCompletion
    {
      private readonly System.Threading.Tasks.Task<int> _task;
      public NotifyAwaiter(System.Threading.Tasks.Task<int> task) => _task = task;
      public NotifyAwaiter GetAwaiter() => this;
      public bool IsCompleted => _task.IsCompleted;
      public int GetResult() => _task.GetAwaiter().GetResult();
      public void OnCompleted(System.Action continuation) => _task.GetAwaiter().OnCompleted(continuation);
    }
  }

  public sealed class Issue2083
  {
    public async System.Threading.Tasks.Task<int> ReadCustomAsync() => await new Ready();

    public async System.Threading.Tasks.Task<int> ReadValueTaskAsync() => await new System.Threading.Tasks.ValueTask<int>(1);

    public async System.Threading.Tasks.Task<int> ReadPendingCustomAsync(System.Threading.Tasks.Task<int> task) => await new Issue2079.NotifyAwaiter(task);

    public async System.Threading.Tasks.Task<int> ReadWithDecisionAsync(bool completed)
    {
      var awaiter = new SelectableAwaiter(completed);
      if (awaiter.IsCompleted)
      {
        return await new Ready();
      }
      await System.Threading.Tasks.Task.Yield();
      return 2;
    }

    public async System.Threading.Tasks.Task<int> ReadSameAwaiterWithDecisionAsync(bool completed)
    {
      var awaiter = new SelectableAwaiter(completed);
      if (awaiter.IsCompleted)
      {
        return await awaiter;
      }
      return 2;
    }

    public readonly struct Ready : System.Runtime.CompilerServices.INotifyCompletion
    {
      public Ready GetAwaiter() => this;
      public bool IsCompleted => true;
      public int GetResult() => 1;
      public void OnCompleted(System.Action continuation) => throw new System.InvalidOperationException();
    }

    private readonly struct SelectableAwaiter : System.Runtime.CompilerServices.INotifyCompletion
    {
      private readonly bool _completed;

      public SelectableAwaiter(bool completed) => _completed = completed;
      public SelectableAwaiter GetAwaiter() => this;
      public bool IsCompleted => _completed;
      public int GetResult() => 1;
      public void OnCompleted(System.Action continuation) => throw new System.InvalidOperationException();
    }
  }

  public sealed class Issue2083AwaiterInheritance
  {
    public async System.Threading.Tasks.Task<int> InheritedCompletionAsync() => await new CompletionDerived();

    public async System.Threading.Tasks.Task<int> InheritedResultAsync() => await new ResultDerived();

    public async System.Threading.Tasks.Task<int> GenericAwaiterAsync<T>(T awaiter) where T : IAwaiter => await new GenericAwaitable<T>(awaiter);

    public System.Threading.Tasks.Task<int> GenericValueAsync() => GenericAwaiterAsync(new ValueAwaiter());

    public System.Threading.Tasks.Task<int> GenericReferenceAsync() => GenericAwaiterAsync(new ReferenceAwaiter());

    public abstract class CompletionBase : System.Runtime.CompilerServices.INotifyCompletion
    {
      public bool IsCompleted => true;
      public void OnCompleted(System.Action continuation) => throw new System.InvalidOperationException();
    }

    public sealed class CompletionDerived : CompletionBase
    {
      public CompletionDerived GetAwaiter() => this;
      public int GetResult() => 11;
    }

    public abstract class ResultBase : System.Runtime.CompilerServices.INotifyCompletion
    {
      public int GetResult() => 12;
      public void OnCompleted(System.Action continuation) => throw new System.InvalidOperationException();
    }

    public sealed class ResultDerived : ResultBase
    {
      public ResultDerived GetAwaiter() => this;
      public bool IsCompleted => true;
    }

    public interface IAwaiter : System.Runtime.CompilerServices.INotifyCompletion
    {
      bool IsCompleted { get; }
      int GetResult();
    }

    public readonly struct GenericAwaitable<T> where T : IAwaiter
    {
      private readonly T _awaiter;
      public GenericAwaitable(T awaiter) => _awaiter = awaiter;
      public T GetAwaiter() => _awaiter;
    }

    public readonly struct ValueAwaiter : IAwaiter
    {
      public bool IsCompleted => true;
      public int GetResult() => 13;
      public void OnCompleted(System.Action continuation) => throw new System.InvalidOperationException();
    }

    public sealed class ReferenceAwaiter : IAwaiter
    {
      public bool IsCompleted => true;
      public int GetResult() => 14;
      public void OnCompleted(System.Action continuation) => throw new System.InvalidOperationException();
    }
  }

  public sealed class Issue2078
  {
    public int Count(int n)
    {
      while (n > 0)
      {
        n--;
        if (n == 0)
        {
          break;
        }
      }
      return n;
    }

    public int CountInTry(int n)
    {
      try
      {
        while (n > 0)
        {
          n--;
          if (n == 0)
          {
            break;
          }
        }
        return n;
      }
      finally
      {
        System.GC.KeepAlive(n);
      }
    }

    public int SharedSwitch(int value)
    {
      switch (value)
      {
        case 0:
        case 1:
          return 10;
        case 2:
          return 20;
        case 3:
          return 30;
        default:
          return -1;
      }
    }

    public int CountInCatch(int n)
    {
      try
      {
        throw new System.InvalidOperationException();
      }
      catch (System.InvalidOperationException)
      {
        while (n > 0)
        {
          n--;
          if (n == 0)
          {
            break;
          }
        }
      }
      return n;
    }

    public int CountInFinally(int n)
    {
      try
      {
        System.GC.KeepAlive(n);
      }
      finally
      {
        while (n > 0)
        {
          n--;
          if (n == 0)
          {
            break;
          }
        }
      }
      return n;
    }
  }

  public sealed class Issue2130
  {
    public int Parse(string text) => text switch
    {
      "OFF" => 0,
      "FATAL" => 1,
      "ERROR" => 2,
      "WARN" => 3,
      "INFO" => 4,
      "DEBUG" => 5,
      "TRACE" => 6,
      _ => -1
    };

    // No constant has two or five characters, so the length table has gaps that select the default
    public int LengthsWithGaps(string text) => text switch
    {
      "a" => 0,
      "bcd" => 1,
      "efg" => 2,
      "hijk" => 3,
      "lmnopq" => 4,
      "rstuvw" => 5,
      "xyzabcd" => 6,
      _ => -1
    };

    public int TwoSwitches(string first, string second)
    {
      int result = 0;
      switch (first)
      {
        case "OFF":
          result += 1;
          break;
        case "FATAL":
          result += 2;
          break;
        case "ERROR":
          result += 3;
          break;
        case "WARN":
          result += 4;
          break;
        case "INFO":
          result += 5;
          break;
        case "DEBUG":
          result += 6;
          break;
        case "TRACE":
          result += 7;
          break;
        default:
          result += 100;
          break;
      }

      switch (second)
      {
        case "RED":
          result += 10;
          break;
        case "GREEN":
          result += 20;
          break;
        case "BLUE":
          result += 30;
          break;
        case "BLACK":
          result += 40;
          break;
        case "WHITE":
          result += 50;
          break;
        case "PINK":
          result += 60;
          break;
        case "BROWN":
          result += 70;
          break;
        default:
          result += 200;
          break;
      }

      return result;
    }

    // The table of the integer switch is unrelated to the two short string switches
    public int IntegerAndShortStringSwitches(int number, bool first, string text)
    {
      int result = 0;
      switch (number)
      {
        case 0:
          result = 10;
          break;
        case 1:
          result = 20;
          break;
        case 2:
          result = 30;
          break;
        case 3:
          result = 40;
          break;
      }

      if (first)
      {
        switch (text)
        {
          case "a":
            result += 1;
            break;
          case "b":
            result += 2;
            break;
        }
      }
      else
      {
        switch (text)
        {
          case "c":
            result += 3;
            break;
          case "d":
            result += 4;
            break;
        }
      }

      return result;
    }

    public int LabelsNullAndEmpty(string text) => text switch
    {
      "OFF" or "NONE" => 0,
      "FATAL" => 1,
      "ERROR" => 2,
      "WARN" => 3,
      "INFO" => 4,
      "DEBUG" => 5,
      "TRACE" => 6,
      null => 7,
      "" => 8,
      _ => -1
    };

    public int DefaultWithOwnComparison(string text)
    {
      switch (text)
      {
        case "OFF":
          return 0;
        case "FATAL":
          return 1;
        case "ERROR":
          return 2;
        case "WARN":
          return 3;
        case "INFO":
          return 4;
        case "DEBUG":
          return 5;
        case "TRACE":
          return 6;
        default:
          return text == "OTHER" ? 7 : -1;
      }
    }
  }
}
