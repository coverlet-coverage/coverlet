// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Coverlet.MTP.CommandLine;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Logging;
using Moq;
using Xunit;

namespace Coverlet.MTP.Configuration.Tests;

public sealed class CoverageConfigurationTests
{
  private readonly Mock<ILogger> _mockLogger;
  private readonly Mock<ICommandLineOptions> _mockCommandLineOptions;

  public CoverageConfigurationTests()
  {
    _mockCommandLineOptions = new Mock<ICommandLineOptions>();
    _mockLogger = new Mock<ILogger>();
  }

  #region Constructor Tests

  [Fact]
  public void ConstructorWithNullLoggerDoesNotThrow()
  {
    var exception = Record.Exception(() => new CoverageConfiguration(_mockCommandLineOptions.Object, null));
    Assert.Null(exception);
  }

  [Fact]
  public void ConstructorWithValidParametersInitializesSuccessfully()
  {
    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    Assert.NotNull(config);
  }

  #endregion

  #region IsCoverageEnabled Tests

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void IsCoverageEnabledReturnsExpectedValue(bool isEnabled)
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.Coverage)).Returns(isEnabled);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    Assert.Equal(isEnabled, config.IsCoverageEnabled);
  }

  [Fact]
  public void IsCoverageEnabledCalledMultipleTimesReturnsSameValue()
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.Coverage)).Returns(true);
    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    bool result1 = config.IsCoverageEnabled;
    bool result2 = config.IsCoverageEnabled;

    Assert.Equal(result1, result2);
    _mockCommandLineOptions.Verify(x => x.IsOptionSet(CoverletOptionNames.Coverage), Times.Exactly(2));
  }

  #endregion

  #region GetOutputFormats Tests

  [Fact]
  public void GetOutputFormatsWhenFormatsOptionSetReturnsCustomFormats()
  {
    string[] expectedFormats = ["json", "lcov", "opencover"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions
   .Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Formats, out It.Ref<string[]?>.IsAny))
   .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? formats) =>
   {
     formats = expectedFormats;
     return true;
   }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetOutputFormats();

    Assert.Equal(expectedFormats, result);
  }

  [Fact]
  public void GetOutputFormatsWhenFormatsOptionNotSetReturnsDefaultFormats()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Formats, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? formats) =>
  {
    formats = null;
    return false;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetOutputFormats();

    Assert.Equal(2, result.Length);
    Assert.Contains("json", result);
    Assert.Contains("cobertura", result);
  }

  [Fact]
  public void GetOutputFormatsWithEmptyArrayReturnsDefaultFormats()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Formats, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? formats) =>
  {
    formats = [];
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetOutputFormats();

    Assert.Empty(result);
  }

  [Fact]
  public void GetOutputFormatsWithSingleFormatReturnsSingleFormat()
  {
    string[] expectedFormats = ["cobertura"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Formats, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? formats) =>
  {
    formats = expectedFormats;
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetOutputFormats();

    Assert.Single(result);
    Assert.Equal("cobertura", result[0]);
  }

  #endregion

  #region GetIncludeFilters Tests

  [Fact]
  public void GetIncludeFiltersWhenOptionSetReturnsFilters()
  {
    string[] expectedFilters = ["[MyAssembly]*", "[AnotherAssembly]*"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Include, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = expectedFilters;
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetIncludeFilters();

    Assert.Equal(expectedFilters, result);
  }

  [Fact]
  public void GetIncludeFiltersWhenOptionNotSetReturnsEmptyArray()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Include, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = null;
    return false;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetIncludeFilters();

    Assert.Empty(result);
  }

  [Fact]
  public void GetIncludeFiltersWithSpecialCharactersReturnsFiltersUnmodified()
  {
    string[] expectedFilters = ["[My.Assembly*]*", "[Another+Assembly]*"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Include, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = expectedFilters;
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetIncludeFilters();

    Assert.Equal(expectedFilters, result);
  }

  #endregion

  #region GetExcludeFilters Tests

  [Fact]
  public void GetExcludeFiltersWhenOptionSetMergesWithDefaults()
  {
    string[] customFilters = ["[CustomExclude]*"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Exclude, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = customFilters;
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeFilters();

    // Baseline filter is always present when CLI flag is used
    Assert.Contains("[coverlet.*]*", result);
    Assert.Contains("[CustomExclude]*", result);
  }

  [Fact]
  public void GetExcludeFiltersWhenOptionNotSetReturnsDefaults()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Exclude, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = null;
    return false;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeFilters();

    // Permanent baseline is always present
    Assert.Contains("[coverlet.*]*", result);
    // Dynamic discovery adds loaded-process assemblies on top of the baseline
    Assert.True(result.Length >= 1);
  }

  [Fact]
  public void GetExcludeFiltersRemovesDuplicates()
  {
    string[] customFilters = ["[coverlet.*]*", "[CustomExclude]*"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Exclude, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = customFilters;
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeFilters();

    // [coverlet.*]* appears in both the baseline and the custom list; must be deduplicated
    Assert.Single(result, f => f == "[coverlet.*]*");
    Assert.Contains("[CustomExclude]*", result);
  }

  [Fact]
  public void GetExcludeFiltersWithMultipleDuplicatesRemovesAllDuplicates()
  {
    string[] customFilters = ["[coverlet.*]*", "[MyFilter]*", "[CustomExclude]*", "[coverlet.*]*"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.Exclude, out It.Ref<string[]?>.IsAny))
  .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
  {
    filters = customFilters;
    return true;
  }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeFilters();

    // All duplicates must be removed regardless of how many times they appear
    Assert.Single(result, f => f == "[coverlet.*]*");
    Assert.Single(result, f => f == "[MyFilter]*");
    Assert.Single(result, f => f == "[CustomExclude]*");
  }

  #endregion

  #region GetExcludeByFileFilters Tests

  [Fact]
  public void GetExcludeByFileFiltersWhenOptionSetReturnsFilters()
  {
    string[] expectedFilters = ["**/Migrations/**", "**/Generated/**"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByFile, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
      {
        filters = expectedFilters;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByFileFilters();

    Assert.Equal(expectedFilters, result);
  }

  [Fact]
  public void GetExcludeByFileFiltersWhenOptionNotSetReturnsEmptyArray()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByFile, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
      {
        filters = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByFileFilters();

    Assert.Empty(result);
  }

  [Fact]
  public void GetExcludeByFileFiltersWithGlobPatternsReturnsFiltersUnmodified()
  {
    string[] expectedFilters = ["**/*.Designer.cs", "obj/**/*", "bin/**/*.g.cs"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByFile, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
      {
        filters = expectedFilters;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByFileFilters();

    Assert.Equal(expectedFilters, result);
  }

  [Fact]
  public void GetExcludeByFileFiltersWhenConfigFileSettingsPresentReturnsConfigFilters()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByFile, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
      {
        filters = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var configFileSettings = new CoverletMTPSettings
    {
      IsFromConfigFile = true,
      ExcludeSourceFiles = ["**/Generated/**", "**/Migrations/**"]
    };

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, configFileSettings, testModulePath: "/fake/path/test.dll", _mockLogger.Object);
    string[] result = config.GetExcludeByFileFilters();

    Assert.Equal(configFileSettings.ExcludeSourceFiles, result);
  }

  [Fact]
  public void GetExcludeByFileFiltersWhenCliAndConfigFileSetReturnsCliFilters()
  {
    string[] cliFilters = ["**/Cli/**"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByFile, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
      {
        filters = cliFilters;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var configFileSettings = new CoverletMTPSettings
    {
      IsFromConfigFile = true,
      ExcludeSourceFiles = ["**/Config/**"]
    };

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, configFileSettings, testModulePath: "/fake/path/test.dll", _mockLogger.Object);
    string[] result = config.GetExcludeByFileFilters();

    Assert.Equal(cliFilters, result);
  }

  #endregion

  #region GetExcludeByAttributeFilters Tests

  [Fact]
  public void GetExcludeByAttributeFiltersWhenOptionSetMergesWithDefaults()
  {
    string[] customAttributes = ["CustomExcludeAttribute"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = customAttributes;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByAttributeFilters();

    Assert.Contains("ExcludeFromCodeCoverage", result);
    Assert.Contains("ExcludeFromCodeCoverageAttribute", result);
    Assert.Contains("GeneratedCodeAttribute", result);
    Assert.Contains("CompilerGeneratedAttribute", result);
    Assert.Contains("CustomExcludeAttribute", result);
  }

  [Fact]
  public void GetExcludeByAttributeFiltersWhenOptionNotSetReturnsDefaults()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByAttributeFilters();

    Assert.Equal(4, result.Length);
    Assert.Contains("ExcludeFromCodeCoverage", result);
    Assert.Contains("ExcludeFromCodeCoverageAttribute", result);
    Assert.Contains("GeneratedCodeAttribute", result);
    Assert.Contains("CompilerGeneratedAttribute", result);
  }

  [Fact]
  public void GetExcludeByAttributeFiltersRemovesDuplicates()
  {
    string[] customAttributes = ["GeneratedCodeAttribute", "CustomAttribute"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = customAttributes;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByAttributeFilters();

    Assert.Equal(5, result.Length);
    Assert.Single(result, a => a == "GeneratedCodeAttribute");
  }

  [Fact]
  public void GetExcludeByAttributeFiltersWithFullyQualifiedNamesMergesCorrectly()
  {
    string[] customAttributes = ["System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = customAttributes;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetExcludeByAttributeFilters();

    Assert.Equal(5, result.Length); // 4 defaults + 1 custom
    Assert.Contains("System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute", result);
  }

  [Fact]
  public void GetExcludeByAttributeFiltersWhenCliAndConfigFileSetUsesCliDefaultsMerge()
  {
    string[] cliAttributes = ["CliOnlyAttribute"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeByAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = cliAttributes;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var configFileSettings = new CoverletMTPSettings
    {
      IsFromConfigFile = true,
      ExcludeAttributes = ["ConfigOnlyAttribute"]
    };

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, configFileSettings, testModulePath: "/fake/path/test.dll", _mockLogger.Object);
    string[] result = config.GetExcludeByAttributeFilters();

    Assert.Contains("ExcludeFromCodeCoverage", result);
    Assert.Contains("CompilerGeneratedAttribute", result);
    Assert.Contains("CliOnlyAttribute", result);
    Assert.DoesNotContain("ConfigOnlyAttribute", result);
  }

  #endregion

  #region GetIncludeDirectories Tests

  [Fact]
  public void GetIncludeDirectoriesWhenOptionSetReturnsDirectories()
  {
    string[] expectedDirectories = [@"C:\MyDir", @"C:\AnotherDir"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.IncludeDirectory, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? directories) =>
      {
        directories = expectedDirectories;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetIncludeDirectories();

    Assert.Equal(expectedDirectories, result);
  }

  [Fact]
  public void GetIncludeDirectoriesWhenOptionNotSetReturnsEmptyArray()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.IncludeDirectory, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? directories) =>
      {
        directories = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetIncludeDirectories();

    Assert.Empty(result);
  }

  [Fact]
  public void GetIncludeDirectoriesWithRelativePathsReturnsUnmodified()
  {
    string[] expectedDirectories = [@"..\src", @"./lib"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.IncludeDirectory, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? directories) =>
      {
        directories = expectedDirectories;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetIncludeDirectories();

    Assert.Equal(expectedDirectories, result);
  }

  [Fact]
  public void GetIncludeDirectoriesWhenConfigFileSettingsPresentReturnsConfigDirectories()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.IncludeDirectory, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? directories) =>
      {
        directories = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var configFileSettings = new CoverletMTPSettings
    {
      IsFromConfigFile = true,
      IncludeDirectories = ["/config/include1", "/config/include2"]
    };

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, configFileSettings, testModulePath: "/fake/path/test.dll", _mockLogger.Object);
    string[] result = config.GetIncludeDirectories();

    Assert.Equal(configFileSettings.IncludeDirectories, result);
  }

  #endregion

  #region Boolean Option Tests

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void UseSingleHitReturnsExpectedValue(bool isEnabled)
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.SingleHit)).Returns(isEnabled);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    Assert.Equal(isEnabled, config.UseSingleHit);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void IncludeTestAssemblyReturnsExpectedValue(bool isEnabled)
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.IncludeTestAssembly)).Returns(isEnabled);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    Assert.Equal(isEnabled, config.IncludeTestAssembly);
  }

  [Fact]
  public void SkipAutoPropsWhenOptionSetReturnsTrue()
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.SkipAutoProps)).Returns(true);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    Assert.True(config.SkipAutoProps);
  }

  [Fact]
  public void SkipAutoPropsWhenOptionNotSetReturnsDefaultFalse()
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.SkipAutoProps)).Returns(false);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    Assert.False(config.SkipAutoProps);
  }

  [Fact]
  public void ExcludeAssembliesWithoutSourcesWhenOptionSetReturnsAll()
  {
    string expectedOption = "All";
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.ExcludeAssembliesWithoutSources, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? filters) =>
      {
        filters = [expectedOption];
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string result = config.GetExcludeAssembliesWithoutSources();
    Assert.Equal(expectedOption, result);
  }

  [Fact]
  public void ExcludeAssembliesWithoutSourcesWhenOptionNotSetReturnsReturnsAll()
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.ExcludeAssembliesWithoutSources)).Returns(false);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    string result = config.GetExcludeAssembliesWithoutSources();
    Assert.Equal("None", result);
  }

  #endregion

  #region GetDoesNotReturnAttributes Tests

  [Fact]
  public void GetDoesNotReturnAttributesWhenOptionSetReturnsAttributes()
  {
    string[] expectedAttributes = ["DoesNotReturnAttribute", "ThrowsAttribute"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.DoesNotReturnAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = expectedAttributes;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetDoesNotReturnAttributes();

    Assert.Equal(expectedAttributes, result);
  }

  [Fact]
  public void GetDoesNotReturnAttributesWhenOptionNotSetReturnsEmptyArray()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.DoesNotReturnAttribute, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? attributes) =>
      {
        attributes = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string[] result = config.GetDoesNotReturnAttributes();

    Assert.Empty(result);
  }

  #endregion

  #region GetFilePrefix Tests

  [Fact]
  public void GetFilePrefixWhenOptionSetReturnsPrefix()
  {
    string[] expectedPrefix = ["MyProject"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? prefix) =>
      {
        prefix = expectedPrefix;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string? result = config.GetFilePrefix();

    Assert.Equal("MyProject", result);
  }

  [Fact]
  public void GetFilePrefixWhenOptionNotSetReturnsNull()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? prefix) =>
      {
        prefix = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string? result = config.GetFilePrefix();

    Assert.Null(result);
  }

  [Fact]
  public void GetFilePrefixWithEmptyArrayReturnsNull()
  {
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? prefix) =>
      {
        prefix = [];
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string? result = config.GetFilePrefix();

    Assert.Null(result);
  }

  [Fact]
  public void GetFilePrefixWithSpecialCharactersReturnsUnmodified()
  {
    string[] expectedPrefix = ["My-Project_v1.0"];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? prefix) =>
      {
        prefix = expectedPrefix;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string? result = config.GetFilePrefix();

    Assert.Equal("My-Project_v1.0", result);
  }

  [Theory]
  [InlineData("")]
  [InlineData("   ")]
  [InlineData("\t")]
  [InlineData("\n")]
  public void GetFilePrefixWithEmptyOrWhitespaceReturnsNull(string whitespaceValue)
  {
    string[] prefixArray = [whitespaceValue];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? prefix) =>
      {
        prefix = prefixArray;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string? result = config.GetFilePrefix();

    Assert.Null(result);
  }

  [Fact]
  public void GetFilePrefixWithLeadingTrailingWhitespaceReturnsTrimmed()
  {
    string[] expectedPrefix = ["  MyProject  "];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? prefix) =>
      {
        prefix = expectedPrefix;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);
    string? result = config.GetFilePrefix();

    Assert.Equal("MyProject", result);
  }

  #endregion

  #region GetTestAssemblyPath Tests

  [Fact]
  public void GetTestAssemblyPathReturnsNonNullString()
  {
    string result = CoverageConfiguration.GetTestAssemblyPath();

    Assert.NotNull(result);
    Assert.NotEmpty(result);
  }

  [Fact]
  public void GetTestAssemblyPathReturnsValidPath()
  {
    string result = CoverageConfiguration.GetTestAssemblyPath();

    // Should return either a file path or directory path
    Assert.True(
      File.Exists(result) || Directory.Exists(result),
      $"Path '{result}' should exist as either file or directory"
    );
  }

  [Fact]
  public void GetTestAssemblyPathCalledMultipleTimesReturnsConsistentValue()
  {
    string result1 = CoverageConfiguration.GetTestAssemblyPath();
    string result2 = CoverageConfiguration.GetTestAssemblyPath();

    Assert.Equal(result1, result2);
  }

  #endregion

  #region Logging Tests

  [Fact]
  public void LogConfigurationSummaryWithNullLoggerDoesNotThrow()
  {
    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, null);

    var exception = Record.Exception(config.LogConfigurationSummary);

    Assert.Null(exception);
  }

  [Fact]
  public void LogConfigurationSummaryWithValidLoggerLogsAllConfiguration()
  {
    // Arrange
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(It.IsAny<string>())).Returns(false);
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(It.IsAny<string>(), out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? value) =>
      {
        value = null;
        return false;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var configFileSettings = new CoverletMTPSettings
    {
      IsFromConfigFile = true,
      ReportFormats = ["json"],
      IncludeFilters = ["[MyAssembly]*"],
      ExcludeFilters = ["[coverlet.*]*", "[Excluded]*"],
      ExcludeSourceFiles = ["**/Generated/**"],
      ExcludeAttributes = ["MyExcludeAttribute"],
      IncludeDirectories = ["/tmp/include"],
      ExcludeAssembliesWithoutSources = "MissingAll"
    };

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, configFileSettings, testModulePath: "/fake/path/test.dll", _mockLogger.Object);

    // Act
    config.LogConfigurationSummary();

    // Assert - Verify representative information lines are logged
    _mockLogger.Verify(
      x => x.Log(
        It.IsAny<LogLevel>(),
        It.Is<string>(s => s.Contains("=== Coverlet Coverage Configuration ===")),
        It.IsAny<Exception?>(),
        It.IsAny<Func<string, Exception?, string>>()),
      Times.Once);

    _mockLogger.Verify(
      x => x.Log(
        It.IsAny<LogLevel>(),
        It.Is<string>(s => s.Contains("Output Formats: json")),
        It.IsAny<Exception?>(),
        It.IsAny<Func<string, Exception?, string>>()),
      Times.Once);

    _mockLogger.Verify(
      x => x.Log(
        It.IsAny<LogLevel>(),
        It.Is<string>(s => s.Contains("Include Directories: /tmp/include")),
        It.IsAny<Exception?>(),
        It.IsAny<Func<string, Exception?, string>>()),
      Times.Once);

    _mockLogger.Verify(
      x => x.Log(
        It.IsAny<LogLevel>(),
        It.Is<string>(s => s.Contains("========================================")),
        It.IsAny<Exception?>(),
        It.IsAny<Func<string, Exception?, string>>()),
      Times.Once);
  }

  #endregion

  #region Additional CoverageConfiguration Tests

  [Fact]
  public void DeterministicReportReturnsFalseWhenOptionNotSet()
  {
    // Arrange
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(It.IsAny<string>())).Returns(false);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    // Act
    bool result = config.DeterministicReport;

    // Assert
    Assert.False(result);
  }

  [Fact]
  public void DeterministicReportReturnsTrueWhenOptionSet()
  {
    // Arrange
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.DeterministicReport)).Returns(true);

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    // Act
    bool result = config.DeterministicReport;

    // Assert
    Assert.True(result);
  }

  [Theory]
  [InlineData(false, false, false)]
  [InlineData(false, true, true)]
  [InlineData(true, false, true)]
  [InlineData(true, true, true)]
  public void DeterministicReportUsesCommandLineOrConfigValue(bool optionSet, bool configValue, bool expected)
  {
    _mockCommandLineOptions.Setup(x => x.IsOptionSet(CoverletOptionNames.DeterministicReport)).Returns(optionSet);
    var settings = new CoverletMTPSettings { IsFromConfigFile = true, DeterministicReport = configValue };
    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, settings, testModulePath: null, _mockLogger.Object);

    Assert.Equal(expected, config.DeterministicReport);
  }

  [Fact]
  public void GetFilePrefixWithWhitespaceOnlyReturnsNull()
  {
    // Arrange
    string[] prefixOption = ["   "];
#pragma warning disable IDE0350 // Use implicitly typed lambda
    _mockCommandLineOptions.Setup(x => x.TryGetOptionArgumentList(CoverletOptionNames.FilePrefix, out It.Ref<string[]?>.IsAny))
      .Returns(new TryGetOptionArgumentListDelegate((string optionName, out string[]? value) =>
      {
        value = prefixOption;
        return true;
      }));
#pragma warning restore IDE0350 // Use implicitly typed lambda

    var config = new CoverageConfiguration(_mockCommandLineOptions.Object, _mockLogger.Object);

    // Act
    string? result = config.GetFilePrefix();

    // Assert
    Assert.Null(result);
  }

  #endregion

  // Helper delegate for Moq setup - must return bool to match TryGetOptionArgumentList signature
  private delegate bool TryGetOptionArgumentListDelegate(string optionName, out string[]? value);
}
