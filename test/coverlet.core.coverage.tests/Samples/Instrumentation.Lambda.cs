// Remember to use full name because adding new using directives change line numbers

using System.Linq;
using System.Threading.Tasks;

namespace Coverlet.Core.CoverageSamples.Tests
{
  public class Lambda_Issue343
  {
    protected T WriteToStream<T>(System.Func<System.IO.Stream, bool, T> getResultFunction)
    {
      using (var stream = new System.IO.MemoryStream())
      {
        var result = getResultFunction(stream, false);
        return result;
      }
    }

    public bool InvokeAnonymous()
    {
      return WriteToStream((stream, condition) =>
      {
        if (condition)
          stream.WriteByte(1);
        else
          stream.WriteByte(0);
        return condition;
      }
      );
    }

    public bool InvokeAnonymous_Test()
    {
      Lambda_Issue343 demoClass = new Lambda_Issue343();
      return demoClass.InvokeAnonymous();
    }

    protected async Task<T> WriteToStreamAsync<T>(System.Func<System.IO.Stream, bool, Task<T>> getResultFunction)
    {
      using (var stream = new System.IO.MemoryStream())
      {
        var result = await getResultFunction(stream, false);
        return result;
      }
    }

    async public Task<bool> InvokeAnonymousAsync()
    {
      return await WriteToStreamAsync(async (stream, condition) =>
      {
        if (condition)
          stream.WriteByte(1);
        else
          stream.WriteByte(0);
        return await Task.FromResult(condition);
      });
    }

    async public Task<bool> InvokeAnonymousAsync_Test()
    {
      Lambda_Issue343 demoClass = new Lambda_Issue343();
      return await demoClass.InvokeAnonymousAsync();
    }
  }

  public class Issue_730
  {
    async public Task Invoke()
    {
      await DoSomethingAsyncWithLinq(new object[100]);
    }
    async public Task DoSomethingAsyncWithLinq(System.Collections.Generic.IEnumerable<object> objects)
    {
      await Task.Delay(System.TimeSpan.FromMilliseconds(1));
      var selected = System.Linq.Enumerable.Select(objects, o => o);
      _ = System.Linq.Enumerable.ToArray(selected);
    }
  }

  public class Issue_760
  {
    public async Task<int> If()
    {
      var numbers = (System.Collections.Generic.IEnumerable<int>)new[] { 1, 2, 3, 4, 5 };
      var result = 0;
      if (numbers.Select(i => i * 2).Count() == 5)
      {
        result = 1;
      }
      await Task.Delay(100);
      return result;
    }

    public async Task<int> Foreach()
    {
      var numbers = (System.Collections.Generic.IEnumerable<int>)new[] { 1, 2, 3, 4, 5 };
      var sum = 0;
      foreach (var i in numbers.Select(n => n * 2))
      {
        sum += i;
      }
      await Task.Delay(100);
      return sum;
    }
  }

  public class Issue_1056
  {
    public void T1()
    {
      Do(x => WriteLine(x.GetType().Name));
      Do(x => WriteLine(x
          .GetType()
          .Name));
      Do2(x => x.GetType().Name.Length);
      Do2(x => x.GetType()
          .Name
          .Length);
    }

    private static void Do(System.Action<object> action)
    {
      action(new object());
    }

    private static object Do2(System.Func<object, object> func)
    {
      return func(new object());
    }

    public void WriteLine(string str) { }
  }

  public class Issue_1447
  {
    public System.Collections.Generic.IEnumerable<int> Query1()
    {
      return new[] { 1 }.Select(Map);
    }

    public System.Collections.Generic.IEnumerable<int> Query2()
    {
      return new[] { 1 }.Select(Map);
    }

    private static int Map(int row) => row + 1;
  }

  // Regression test sample for https://github.com/coverlet-coverage/coverlet/issues/1937
  // A lambda with a real branch assigned to a delegate property must not generate a phantom
  // branch from the compiler-generated delegate-cache null-check (brtrue.s on the <>9__ field).
  public class Issue_1937
  {
    public System.Func<string, bool> SecretFilter { get; set; }

    public void Configure()
    {
      SecretFilter = (secret) =>
      {
        if (secret.StartsWith("prefix_"))
          return true;
        return false;
      };
    }

    public void Test()
    {
      Configure();
      SecretFilter("prefix_test");
      SecretFilter("other");
    }
  }

  // Regression test sample for https://github.com/coverlet-coverage/coverlet/issues/2070
  // A capturing predicate created inside a loop is cached in an instance field of its display class.
  // The check of that field (ldfld, dup, brtrue.s) must not be reported as a branch.
  public class Issue_2070
  {
    public int CountMatches(string[] values, string prefix, int passes)
    {
      int count = 0;
      for (int i = 0; i < passes; i++)
      {
        count += values
          .Where(x => x.StartsWith(prefix) && x.Length > prefix.Length)
          .Count();
      }
      return count;
    }

    public void Test()
    {
      // A match, a failure of the first condition and a failure of the second one.
      CountMatches(new[] { "prefix_match", "other", "prefix_" }, "prefix_", 1);
    }
  }
}
