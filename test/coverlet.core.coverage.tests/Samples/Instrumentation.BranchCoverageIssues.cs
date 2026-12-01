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
}
