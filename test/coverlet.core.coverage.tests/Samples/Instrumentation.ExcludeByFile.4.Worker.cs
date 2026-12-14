// Remember to use full name because adding new using directives change line numbers

namespace Coverlet.Core.CoverageSamples.Tests
{
  // The static and instance constructors combine the field initializers of this file and of the generated file.
  public partial class WorkerWithGeneratedFileFirst
  {
    private static readonly string s_name = "worker";
    private readonly string _prefix = "prefix";

    public int Test()
    {
      LogStarted(s_name);
      return s_name.Length + _prefix.Length;
    }

    private partial void LogStarted(string name);
  }
}
