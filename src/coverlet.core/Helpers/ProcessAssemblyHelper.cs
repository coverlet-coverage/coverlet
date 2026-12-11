// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Coverlet.Core.Abstractions;
using Microsoft.Extensions.DependencyModel;

namespace Coverlet.Core.Helpers
{
  internal sealed class ProcessAssemblyHelper : IProcessAssemblyHelper
  {
    /// <inheritdoc/>
    public IReadOnlyList<string> GetLoadedAssemblyNames(string testAssemblyName)
    {
      if (string.IsNullOrWhiteSpace(testAssemblyName))
        throw new ArgumentException("Test assembly name must not be null or whitespace.", nameof(testAssemblyName));

      return AppDomain.CurrentDomain
        .GetAssemblies()
        .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
        .Select(a => a.GetName().Name)
        .Where(name => !string.IsNullOrWhiteSpace(name) &&
                       !name!.Equals(testAssemblyName, StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList()!;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> GetDepsJsonAssemblyNames(string testModuleDirectory, string testAssemblyName)
    {
      if (string.IsNullOrWhiteSpace(testModuleDirectory))
        throw new ArgumentException("Test module directory must not be null or whitespace.", nameof(testModuleDirectory));

      if (string.IsNullOrWhiteSpace(testAssemblyName))
        throw new ArgumentException("Test assembly name must not be null or whitespace.", nameof(testAssemblyName));

      var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

      using var reader = new DependencyContextJsonReader();
      foreach (string depsFile in Directory.EnumerateFiles(testModuleDirectory, "*.deps.json"))
      {
        try
        {
          using FileStream stream = File.OpenRead(depsFile);
          DependencyContext context = reader.Read(stream);

          names.UnionWith(GetPackageAssemblyNames(context.RuntimeLibraries, testAssemblyName));
        }
        catch (Exception)
        {
          // Best-effort; a corrupt or unreadable deps.json is not fatal.
        }
      }

      return [.. names];
    }

    internal static IEnumerable<string> GetPackageAssemblyNames(IEnumerable<RuntimeLibrary> libraries, string testAssemblyName)
    {
      return libraries
        .Where(lib => !lib.Type.Equals("project", StringComparison.OrdinalIgnoreCase))
        .SelectMany(lib => lib.RuntimeAssemblyGroups)
        .SelectMany(group => group.AssetPaths)
        .Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                       path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        .Select(Path.GetFileNameWithoutExtension)
        .Where(name => !string.IsNullOrWhiteSpace(name) &&
                       !name.Equals(testAssemblyName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Converts a simple assembly name to an exact coverlet exclude-filter pattern.
    /// </summary>
    internal static string ToExactExcludeFilter(string assemblyName)
    {
      return $"[{assemblyName}]*";
    }

    /// <summary>
    /// Removes exact-name filters from <paramref name="filters"/> that are already matched
    /// by a wildcard filter present in the same collection.
    /// For example <c>[coverlet.core]*</c> is redundant when <c>[coverlet.*]*</c> is present.
    /// </summary>
    internal static IEnumerable<string> PruneRedundantFilters(IEnumerable<string> filters)
    {
      // Collect wildcard filters of the form "[prefix.*]*"
      var wildcards = new HashSet<string>(
        filters.Where(f => f.EndsWith(".*]*", StringComparison.Ordinal)),
        StringComparer.OrdinalIgnoreCase);

      foreach (string filter in filters)
      {
        if (!filter.EndsWith(".*]*", StringComparison.Ordinal)
            && IsExactFilterCoveredByWildcard(filter, wildcards))
        {
          continue; // skip — already covered
        }

        yield return filter;
      }
    }

    // Checks whether an exact filter like "[coverlet.core]*" is already matched by
    // a wildcard like "[coverlet.*]*" in the wildcard set.
    private static bool IsExactFilterCoveredByWildcard(string filter, HashSet<string> wildcards)
    {
      // filter must be of the form "[AssemblyName]*"
      if (filter.Length < 4 || filter[0] != '[' || !filter.EndsWith("]*", StringComparison.Ordinal))
        return false;

      string name = filter.Substring(1, filter.Length - 3); // strip "[" and "]*"

      int dotIndex = name.LastIndexOf('.');
      while (dotIndex > 0)
      {
        string candidate = $"[{name.Substring(0, dotIndex)}.*]*";
        if (wildcards.Contains(candidate))
          return true;
        dotIndex = name.LastIndexOf('.', dotIndex - 1);
      }

      return false;
    }
  }
}
