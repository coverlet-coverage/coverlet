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
}
