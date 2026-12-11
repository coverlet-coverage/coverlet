// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Coverlet.MTP.CommandLine;

internal static class CoverletOptionNames
{
  public const string Coverage = "coverlet";
  public const string Formats = "coverlet-output-format";
  public const string FilePrefix = "coverlet-file-prefix";
  public const string Include = "coverlet-include";
  public const string Exclude = "coverlet-exclude";
  public const string ExcludeByFile = "coverlet-exclude-by-file";
  public const string ExcludeByAttribute = "coverlet-exclude-by-attribute";
  public const string IncludeDirectory = "coverlet-include-directory";
  public const string SingleHit = "coverlet-single-hit";
  public const string IncludeTestAssembly = "coverlet-include-test-assembly";
  public const string SkipAutoProps = "coverlet-skip-auto-props";
  public const string DeterministicReport = "coverlet-deterministic-report";
  public const string DoesNotReturnAttribute = "coverlet-does-not-return-attribute";
  public const string ExcludeAssembliesWithoutSources = "coverlet-exclude-assemblies-without-sources";
  public const string Threshold = "coverlet-threshold";
  public const string ThresholdType = "coverlet-threshold-type";
  public const string ThresholdStat = "coverlet-threshold-stat";
}
