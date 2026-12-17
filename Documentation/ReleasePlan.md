# Release Plan

## Versioning strategy

Coverlet follows [Semantic Versioning 2.0.0](https://semver.org/#semantic-versioning-200):

- Increment MAJOR for incompatible API changes.
- Increment MINOR for backwards-compatible functionality.
- Increment PATCH for backwards-compatible bug fixes.
- Pre-release and build metadata labels may be used as described by SemVer.

Coverlet publishes these NuGet packages:

- `coverlet.msbuild`
- `coverlet.console`
- `coverlet.collector`
- `coverlet.MTP`

`coverlet.msbuild.tasks` is an assembly in the `coverlet.msbuild` package, not a separate package. Confirm the release pipeline's package list against the packages actually published before each release.

## Compare the latest release with a nightly build

Before a release, compare coverage results from the latest released version and the nightly build against a benchmark repository. This can reveal regressions that unit and integration tests may not catch.

The example below uses [Microsoft Kiota](https://github.com/microsoft/kiota), which uses Coverlet for coverage.

1. Clone the benchmark repository.
2. Check that its test projects use the latest released Coverlet package. If needed, follow the [installation instructions](https://github.com/coverlet-coverage/coverlet#installation).
3. Run the tests and retain the coverage report:
   ```shell
   dotnet test --collect:"XPlat Code Coverage"
   ```
4. Update the test projects to use the latest nightly build by following [ConsumeNightlyBuild.md](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/ConsumeNightlyBuild.md).
5. Rerun the tests with the same configuration.
6. Compare the reports and investigate material differences.

Also compare performance against the previous release using [BenchmarkHistory.md](BenchmarkHistory.md). Run both benchmarks on the same dedicated hardware and investigate material regressions.

## Release process

The `eng/azure-prep-release.yml` Azure DevOps pipeline is the source of truth for building, signing, SBOM generation, package creation, and validation. The release owner reviews the resulting artifacts and metadata before publishing to nuget.org.

### Prepare the release

1. Update `version.json`: remove the `-preview.{height}` suffix and set the intended release version.
2. Open a PR and merge the version change to `master`.
3. Check out the merged commit from the upstream repository, not a fork. Verify the repository and commit with `git log -5`; package metadata must point to the upstream repository.
4. Run the release preparation pipeline against that commit.

### Required pipeline order

The pipeline must run these steps in order:

1. Restore tools and dependencies, then build the release configuration with public release settings.
2. Create unsigned staging packages without rebuilding or generating the MSBuild-time SBOM. The package layouts include dependencies that do not necessarily come from the build output directory.
3. Extract each package, sign its Coverlet DLLs and executables and Mono.Cecil DLLs, and verify those Authenticode signatures and expected Coverlet assemblies. Other dependencies retain their original signatures, if any.
4. Generate an SPDX 2.2 SBOM for each signed package layout, using its NuGet ID and version, and embed it in that package. Repack without changing the signed binaries.
5. Sign each `.nupkg` without recursively signing its contents. Verify the NuGet signature and the packaged Coverlet and Mono.Cecil signatures.
6. Check the package inventory and compare SHA-1 and SHA-256 SBOM checksums against every DLL extracted from the signed packages. Validate the embedded SBOM with `sbom-tool`. Fail on missing or mismatched files. This addresses the reported symptom in [issue #2103](https://github.com/coverlet-coverage/coverlet/issues/2103); its historical cause has not been established.
7. Retain the packages, symbol packages, SBOMs, and validation results as pipeline artifacts. Only after validation, push packages and any symbol packages to the internal nightly feed. Publishing to nuget.org is a separate approved step.

**SBOM checksum rule:** signing changes assembly bytes. Generate the SBOM from the final signed package contents, and validate it against the DLLs extracted from the signed package. Do not modify those binaries after SBOM generation.

### Release review and publication

Before publishing, review:

- The source repository, commit, version, and package inventory.
- Successful signature verification for the packaged Coverlet and Mono.Cecil binaries and NuGet packages.
- SBOM presence and checksum agreement with the packaged DLLs.
- Package and symbol-package inventory, and package metadata including repository and project URLs, license, and deterministic-build information.
- The intended feed and publication approval.

Publish the approved `.nupkg` files to [nuget.org](https://www.nuget.org/). Publish symbol packages if they are part of the release. Do not publish `.snupkg` files as ordinary NuGet packages unless the selected publishing method explicitly supports symbol packages.

### Signing configuration

Configure the pipeline's `signingServiceConnection` parameter with an Azure Resource Manager service connection using workload identity federation. The `AzureCLI@2` task authenticates with that connection; the pinned `sign code artifact-signing` tool uses its Azure CLI credential. Grant the identity the Artifact Signing Certificate Profile Signer role for the profile. Configure pipeline variables `ArtifactSigningEndpoint`, `ArtifactSigningAccount`, and `ArtifactSigningCertificateProfile` with the Artifact Signing service endpoint, account name, and certificate profile. Do not put credentials in YAML or use a client secret. See the [Artifact Signing integration documentation](https://github.com/dotnet/sign/blob/main/docs/artifact-signing-integration.md) and [issue #1841](https://github.com/coverlet-coverage/coverlet/issues/1841).

The service connection, Artifact Signing account/profile, and internal feed permissions must be provisioned before running the pipeline. Retain the pipeline run and review the `release-packages` and `release-sboms` artifacts before the separate nuget.org publication.

## After the release

1. On the fork, align with upstream `master`.
2. Bump the patch version and restore the `-preview.{height}` suffix for nightly builds.
3. Create the release on the [Coverlet releases page](https://github.com/coverlet-coverage/coverlet/releases).
4. Update the [Release Plan](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/ReleasePlan.md) and [Changelog](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/Changelog.md) in a PR, then merge it.
