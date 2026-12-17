// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.IO;
using Coverlet.Core.Helpers;
using Microsoft.Extensions.DependencyModel;
using Xunit;

namespace Coverlet.Core.Tests.Helpers
{
  public class ProcessAssemblyHelperTests
  {
    private readonly ProcessAssemblyHelper _sut = new();

    [Fact]
    public void WhenGetLoadedAssemblyNamesThenReturnsNonEmptyList()
    {
      IReadOnlyList<string> result = _sut.GetLoadedAssemblyNames("SomeOtherAssembly");

      Assert.NotEmpty(result);
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesThenExcludesTestAssembly()
    {
      string testAssemblyName = "coverlet.core.tests";

      IReadOnlyList<string> result = _sut.GetLoadedAssemblyNames(testAssemblyName);

      Assert.DoesNotContain(testAssemblyName, result, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesThenExcludesTestAssemblyCaseInsensitive()
    {
      IReadOnlyList<string> result = _sut.GetLoadedAssemblyNames("COVERLET.CORE.TESTS");

      Assert.DoesNotContain("coverlet.core.tests", result, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesThenNoDuplicates()
    {
      IReadOnlyList<string> result = _sut.GetLoadedAssemblyNames("SomeOtherAssembly");

      var unique = new HashSet<string>(result, StringComparer.OrdinalIgnoreCase);
      Assert.Equal(unique.Count, result.Count);
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesThenAllNamesAreNonEmpty()
    {
      IReadOnlyList<string> result = _sut.GetLoadedAssemblyNames("SomeOtherAssembly");

      Assert.All(result, name => Assert.False(string.IsNullOrWhiteSpace(name)));
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesWithEmptyStringThenThrowsArgumentException()
    {
      Assert.Throws<ArgumentException>(() => _sut.GetLoadedAssemblyNames(string.Empty));
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesWithWhitespaceThenThrowsArgumentException()
    {
      Assert.Throws<ArgumentException>(() => _sut.GetLoadedAssemblyNames("   "));
    }

    [Theory]
    [InlineData("xunit", "[xunit]*")]
    [InlineData("coverlet.core", "[coverlet.core]*")]
    [InlineData("Serilog.Sinks.Console", "[Serilog.Sinks.Console]*")]
    [InlineData("Microsoft.Extensions.Configuration.Binder", "[Microsoft.Extensions.Configuration.Binder]*")]
    [InlineData("Microsoft.Testing.Extensions.MSBuild", "[Microsoft.Testing.Extensions.MSBuild]*")]
    [InlineData("MSS.Tools.xUnit", "[MSS.Tools.xUnit]*")]
    [InlineData("MSS.Tools.xUnit-Runner", "[MSS.Tools.xUnit-Runner]*")]
    public void WhenToExactExcludeFilterThenReturnsExactPattern(string assemblyName, string expectedFilter)
    {
      string result = ProcessAssemblyHelper.ToExactExcludeFilter(assemblyName);

      Assert.Equal(expectedFilter, result);
    }

    [Theory]
    // An exact filter that is already covered by a wildcard should be pruned.
    [InlineData(new[] { "[coverlet.*]*", "[coverlet.core]*" }, new[] { "[coverlet.*]*" })]
    // A wildcard is not pruned by itself.
    [InlineData(new[] { "[coverlet.*]*" }, new[] { "[coverlet.*]*" })]
    // An exact filter not covered by any wildcard is kept.
    [InlineData(new[] { "[coverlet.*]*", "[Serilog]*" }, new[] { "[coverlet.*]*", "[Serilog]*" })]
    // Deeper exact filter covered by parent wildcard.
    [InlineData(new[] { "[Microsoft.Extensions.*]*", "[Microsoft.Extensions.Logging]*" }, new[] { "[Microsoft.Extensions.*]*" })]
    // Exact filter where no matching wildcard exists is kept.
    [InlineData(new[] { "[xunit.v3.*]*", "[System.Runtime]*" }, new[] { "[xunit.v3.*]*", "[System.Runtime]*" })]
    public void WhenPruneRedundantFiltersThenRemovesExactFiltersCoveredByWildcard(string[] input, string[] expected)
    {
      IEnumerable<string> result = ProcessAssemblyHelper.PruneRedundantFilters(input);

      Assert.Equal(expected, result);
    }

    [Fact]
    public void WhenGetLoadedAssemblyNamesThenContainsKnownAssembly()
    {
      // Derive the expected name from a type that is definitely in the test process,
      // so this test stays valid if the xUnit package or assembly name ever changes.
      string expectedAssemblyName = typeof(FactAttribute).Assembly.GetName().Name!;

      IReadOnlyList<string> result = _sut.GetLoadedAssemblyNames("SomeOtherAssembly");

      Assert.Contains(expectedAssemblyName, result, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void WhenGetPackageAssemblyNamesThenUsesManagedAssetsAndSkipsProjectsAndTestAssembly()
    {
      RuntimeLibrary[] libraries =
      [
        new("package", "Package.With.Different.Name", "1.0.0", "", [
          new RuntimeAssetGroup("", ["lib/net8.0/Serilog.Sinks.Console.dll", "lib/net8.0/Other.exe", "lib/net8.0/_._"]),
          new RuntimeAssetGroup("win", ["runtimes/win/lib/net8.0/Platform.dll", "runtimes/win/lib/net8.0/MYTESTS.DLL"])
        ], [new RuntimeAssetGroup("win", ["runtimes/win/native/Native.dll"])], [], [], false),
        new("project", "MyProject", "1.0.0", "", [new RuntimeAssetGroup("", ["MyProject.dll"])], [], [], [], false)
      ];

      IEnumerable<string> result = ProcessAssemblyHelper.GetPackageAssemblyNames(libraries, "MyTests");

      Assert.Equal(["Serilog.Sinks.Console", "Other", "Platform"], result);
    }

    [Fact]
    public void WhenGetDepsJsonAssemblyNamesThenReturnsRuntimeAssemblyNamesAndSkipsProjectLibraries()
    {
      string testModuleDirectory = AppContext.BaseDirectory;
      string testAssemblyName = Path.GetFileNameWithoutExtension(typeof(ProcessAssemblyHelperTests).Assembly.Location);

      IReadOnlyList<string> result = _sut.GetDepsJsonAssemblyNames(testModuleDirectory, testAssemblyName);

      Assert.NotEmpty(result);
      Assert.DoesNotContain(testAssemblyName, result, StringComparer.OrdinalIgnoreCase);

      var unique = new HashSet<string>(result, StringComparer.OrdinalIgnoreCase);
      Assert.Equal(unique.Count, result.Count);

      IReadOnlySet<string> projectRuntimeLibraries = GetProjectRuntimeLibraryNames(testModuleDirectory);
      Assert.NotEmpty(projectRuntimeLibraries);
      Assert.All(projectRuntimeLibraries, projectName =>
        Assert.DoesNotContain(projectName, result, StringComparer.OrdinalIgnoreCase));
    }

    private static IReadOnlySet<string> GetProjectRuntimeLibraryNames(string testModuleDirectory)
    {
      var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      using var reader = new DependencyContextJsonReader();

      foreach (string depsFile in Directory.EnumerateFiles(testModuleDirectory, "*.deps.json"))
      {
        using FileStream stream = File.OpenRead(depsFile);
        DependencyContext context = reader.Read(stream);

        foreach (RuntimeLibrary lib in context.RuntimeLibraries)
        {
          if (lib.Type.Equals("project", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(lib.Name))
          {
            names.Add(lib.Name);
          }
        }
      }

      return names;
    }
  }
}
