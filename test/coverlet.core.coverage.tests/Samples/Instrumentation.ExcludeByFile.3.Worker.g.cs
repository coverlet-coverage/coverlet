// Remember to use full name because adding new using directives change line numbers

namespace Coverlet.Core.CoverageSamples.Tests
{
  // Mimics the code that a source generator adds to the partial class below. This file sorts first.
  public partial class WorkerWithGeneratedFileFirst
  {
    private static readonly System.Action<string> s_logStartedCallback = Define(System.Environment.TickCount != 0 ? "Started {Name}" : "Started");
    private readonly int _level = System.Environment.TickCount != 0 ? 1 : 2;

    private static System.Action<string> Define(string message) => name => { };

    private partial void LogStarted(string name)
    {
      if (_level > 0)
      {
        s_logStartedCallback(name);
      }
    }
  }
}
