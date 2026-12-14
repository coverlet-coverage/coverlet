// Remember to use full name because adding new using directives change line numbers

namespace Coverlet.Core.CoverageSamples.Tests
{
  // The condition of the if statement is mapped to an excluded file through a #line directive. Its body stays in this file.
  public class ConditionInExcludedFile
  {
    public int Test(int value)
    {
#line 100 "/Generated/Instrumentation.ExcludeByFile.6.Mapped.g.cs"
      if (value > 0)
      {
#line default
        value++;
      }

      return value;
    }
  }
}
