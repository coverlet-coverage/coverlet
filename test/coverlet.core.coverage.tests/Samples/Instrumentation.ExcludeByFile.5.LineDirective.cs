// Remember to use full name because adding new using directives change line numbers

namespace Coverlet.Core.CoverageSamples.Tests
{
  // The body of the if statement, including its opening brace, is mapped to an excluded file through a #line directive.
  // The condition itself stays in this file.
  public class BranchIntoExcludedFile
  {
    public int Test(int value)
    {
      if (value > 0)
#line 100 "/Generated/Instrumentation.ExcludeByFile.5.Mapped.g.cs"
      {
        value++;
      }
#line default

      return value;
    }
  }
}
