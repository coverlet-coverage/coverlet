# Coverlet package defaults

This table compares the configuration options and documented defaults for the four Coverlet integrations. Each package column gives the option name followed by its default. “*Not documented*” means the referenced integration guide does not state a default; `-` means no corresponding option is listed for that integration. MTP command-line defaults apply only when no configuration file is present: an MTP configuration file is authoritative, so omitted settings do not receive built-in defaults. MTP command-line switches use the `--coverlet-` prefix to avoid conflicts with other Microsoft Testing Platform extensions; the corresponding configuration-file key is also shown where available.

| Configuration option | `coverlet.msbuild` | `coverlet.collector` (VSTest) | `coverlet.MTP` | Global tool (`coverlet.console`) |
| --- | --- | --- | --- | --- |
| Enable coverage collection | `/p:CollectCoverage=true` | `--collect:"XPlat Code Coverage"` | `--coverlet` | Invoke `coverlet` |
| Output format | `CoverletOutputFormat`<br>**`json`** | `Format`<br>**`cobertura`** | `--coverlet-output-format` / `Format`<br>CLI: **`json`**, **`cobertura`**<br>*no defaults in config-file mode* | `--format` / `-f`<br>**`json`** |
| Output file or name prefix | `CoverletOutput`<br>project root<br>report example `coverage.json` | VSTest results directory (`TestResults/<guid>`)<br>`coverage.cobertura.xml` | `--coverlet-file-prefix`<br>`none`<br>reports go to the `--results-directory` folder | `--output` / `-o`<br>*Not documented* |
| Include filters | `Include`<br>*Not documented* | `Include`<br>*none* (all coverable modules except excluded ones) | `--coverlet-include` / `Include`<br>`none` on CLI<br>no default in config-file mode | `--include`<br>*Not documented* |
| Include directories | *Not documented* | `IncludeDirectory`<br>*none* | `--coverlet-include-directory` / `IncludeDirectory`<br>*none* on CLI<br>*no default in config-file mode* | `--include-directory`<br>*Not documented* |
| Exclude filters | `Exclude`<br>*Not documented* | `Exclude`<br>`[coverlet.*]*`,<br>`[xunit.*]*`,<br>`[NUnit3.*]*`,<br>`[Microsoft.Testing.*]*`,<br>`[Microsoft.Testplatform.*]*`,<br>`[Microsoft.VisualStudio.TestPlatform.*]*`<br>*user filters are appended* | `--coverlet-exclude` / `Exclude`<br>CLI defaults:<br>`[coverlet.*]*`,<br>`[Microsoft.VisualStudio.TestPlatform.*]*`,<br>`[testhost*]*`<br>*plus runtime-discovered filters*<br> *config-file mode injects no defaults except `[coverlet.*]*`* | `--exclude`<br>*Not documented* |
| Exclude by attribute | `ExcludeByAttribute`<br>`ExcludeFromCodeCoverage` is intrinsically excluded<br>additional attributes *Not documented* as default | `ExcludeByAttribute`<br>*no additional attributes*<br>`ExcludeFromCoverageAttribute` and `ExcludeFromCodeCoverageAttribute`<br>*are always excluded* | `--coverlet-exclude-by-attribute` / `ExcludeByAttribute`<br>CLI defaults: `ExcludeFromCodeCoverage`, `ExcludeFromCodeCoverageAttribute`, `GeneratedCodeAttribute`, `CompilerGeneratedAttribute`<br>none injected in config-file mode | `--exclude-by-attribute`<br>*Not documented* |
| Exclude by source file | `ExcludeByFile`<br>*Not documented* | `ExcludeByFile`<br>none | `--coverlet-exclude-by-file` / `ExcludeByFile`<br>`none` on CLI<br>*no default in config-file mode* | `--exclude-by-file`<br>*Not documented* |
| Include test assembly | `IncludeTestAssembly`<br>**`false`** (set `true` to include) | `IncludeTestAssembly`<br>**`false`** | `--coverlet-include-test-assembly` / `IncludeTestAssembly`<br>**`false`** | `--include-test-assembly`<br>*Not documented* |
| Single hit per location | `SingleHit` <br>*Not documented* | `SingleHit`<br>**`false`** | `--coverlet-single-hit` / `SingleHit` <br>**`false`** | `--single-hit` <br>*Not documented* |
| Skip auto-properties | `SkipAutoProps`<br>*Not documented* | `SkipAutoProps`<br>`false` | `--coverlet-skip-auto-props` / `SkipAutoProps`<br>`false` | `--skipautoprops`<br>*Not documented* |
| Use SourceLink paths | `UseSourceLink`<br>**`false`** (enable with `true`) | `UseSourceLink`<br>**`false`** | `UseSourceLink`<br>**`false`** | `--use-source-link`<br>*Not documented* |
| Deterministic report | `DeterministicReport`<br>*Not documented* | `DeterministicReport`<br>**`false`** | `DeterministicReport`<br>**`false`** | *Not documented* |
| Does-not-return attributes | `DoesNotReturnAttribute`<br>*Not documented* | `DoesNotReturnAttribute`<br>none | `--coverlet-does-not-return-attribute` / `DoesNotReturnAttribute`<br>none on CLI; no default in config-file mode | `--does-not-return-attribute`<br>*Not documented* |
| Exclude assemblies without sources | `ExcludeAssembliesWithoutSources`<br>**`MissingAll`** | `ExcludeAssembliesWithoutSources`<br>**`MissingAll`** | `--coverlet-exclude-assemblies-without-sources` / `ExcludeAssembliesWithoutSources`<br>CLI: *+`None`*+; config key documentation: **`MissingAll`** (no injected default in config-file mode) | `--exclude-assemblies-without-sources`<br>**`MissingAll`** |
| Merge with existing report | `MergeWith`<br>*Not documented* | - | `MergeWith`<br>no default in config-file mode | `--merge-with`<br>*Not documented* |
| Coverage threshold | `Threshold`<br>*Not documented* | - | `--coverlet-threshold` / `Threshold`<br>*Not documented* | `--threshold`<br>*Not documented* |
| Threshold coverage type | `ThresholdType`<br>`line`, `branch`, and `method` | - | `--coverlet-threshold-type` / `ThresholdType`<br>CLI: `line`; config key documentation: `line` (no injected default in config-file mode) | `--threshold-type`<br>`line\|branch\|method` |
| Threshold statistic | `ThresholdStat`<br>`Minimum` | - | `--coverlet-threshold-stat` / `ThresholdStat`<br>CLI: `Minimum`; config key documentation: `Minimum` (no injected default in config-file mode) | `--threshold-stat` <br>**`Minimum`** |
| Instrument modules without local sources | `InstrumentModulesWithoutLocalSources` <br>*Not documented* | - | - | - |
| Verbosity/diagnostic | - | `--diag:"$(root)\artifacts\log\diag.log;tracelevel=verbose"` | `--diagnostic --diagnostic-verbosity trace` | `--diag <file>`<br>`--verbosity` / `-v`<br>**`Normal`** |
| Source mapping file | - | - | - | `--source-mapping-file` <br>*Not documented* |

## Sources

- [Coverlet.MTP integration](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/Coverlet.MTP.Integration.md)
- [MSBuild integration](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/MSBuildIntegration.md)
- [VSTest integration](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/VSTestIntegration.md)
- [Global tool](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/GlobalTool.md)
