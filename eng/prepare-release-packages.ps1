#Requires -Version 7.0

<#
.SYNOPSIS
    Signs and validates the Coverlet release packages and their binaries.

.DESCRIPTION
    Extracts the unsigned staging packages, signs the Coverlet and Mono.Cecil
    binaries, and generates an SPDX SBOM from each signed package layout. It
    embeds the SBOM, repacks and signs each NuGet package, then verifies the
    signatures and SBOM checksums against the final package contents.

    Run on Windows with PowerShell 7 or later, the repository's .NET SDK and
    local tools restored, and an Azure CLI session authenticated to an Artifact
    Signing identity with permission to use the certificate profile. The input
    packages are replaced in place; staging directories must not already exist.

.PARAMETER PackageDir
    Directory containing the four unsigned staging NuGet packages.

.PARAMETER StagingDir
    Directory for extracted package contents and final-package verification.

.PARAMETER SbomDir
    Directory for retained SBOMs and validation results.

.PARAMETER SourceDir
    Repository root containing the restored project assets under artifacts\obj.

.PARAMETER Endpoint
    Regional Artifact Signing service endpoint.

.PARAMETER Account
    Artifact Signing account name.

.PARAMETER CertificateProfile
    Artifact Signing certificate profile name.
#>
param(
  [Parameter(Mandatory = $true)][string]$PackageDir,
  [Parameter(Mandatory = $true)][string]$StagingDir,
  [Parameter(Mandatory = $true)][string]$SbomDir,
  [Parameter(Mandatory = $true)][string]$SourceDir,
  [Parameter(Mandatory = $true)][string]$Endpoint,
  [Parameter(Mandatory = $true)][string]$Account,
  [Parameter(Mandatory = $true)][string]$CertificateProfile
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

foreach ($value in @($Endpoint, $Account, $CertificateProfile)) {
  if ([string]::IsNullOrWhiteSpace($value) -or $value -match '^\$\(.+\)$') { throw 'Artifact Signing endpoint, account, and certificate profile must be configured.' }
}

$packages = @(
  @{ Id = 'coverlet.console'; Assembly = 'coverlet.console.dll'; Project = 'coverlet.console' },
  @{ Id = 'coverlet.msbuild'; Assembly = 'coverlet.msbuild.tasks.dll'; Project = 'coverlet.msbuild.tasks' },
  @{ Id = 'coverlet.collector'; Assembly = 'coverlet.collector.dll'; Project = 'coverlet.collector' },
  @{ Id = 'coverlet.MTP'; Assembly = 'coverlet.MTP.dll'; Project = 'coverlet.MTP' }
)

# Sign files without re-signing container contents, which would invalidate the SBOM.
function Invoke-Signing([string[]]$Files) {
  & dotnet tool run sign -- code artifact-signing @Files --recurse-containers false --file-digest sha256 --description Coverlet --description-url 'https://github.com/coverlet-coverage/coverlet' --artifact-signing-endpoint $Endpoint --artifact-signing-account $Account --artifact-signing-certificate-profile $CertificateProfile --azure-credential-type azure-cli
  if ($LASTEXITCODE -ne 0) { throw "Signing failed with exit code $LASTEXITCODE." }
}

# Find the Coverlet and Mono.Cecil binaries selected for release signing.
function Get-ReleaseBinaries([string]$Directory) {
  return @(Get-ChildItem -LiteralPath $Directory -File -Recurse | Where-Object {
    ($_.Name -like 'coverlet*.dll') -or ($_.Name -like 'coverlet*.exe') -or ($_.Name -like 'Mono.Cecil*.dll')
  })
}

# Require the package's main assembly and core, and verify all selected signatures.
function Assert-Signatures([string]$Directory, [string]$ExpectedAssembly) {
  $binaries = @(Get-ReleaseBinaries $Directory)
  foreach ($required in @($ExpectedAssembly, 'coverlet.core.dll')) {
    if (-not ($binaries | Where-Object { $_.Name -ieq $required })) { throw "Missing $required in $Directory." }
  }
  foreach ($binary in $binaries) {
    $signature = Get-AuthenticodeSignature -LiteralPath $binary.FullName
    if ($signature.Status -ne 'Valid') { throw "Invalid Authenticode signature for $($binary.FullName): $($signature.Status) $($signature.StatusMessage)" }
  }
}

# ---------------------------------------------------------------------------
# 1. Check the package inventory and extract each unsigned staging package.
# ---------------------------------------------------------------------------
$files = @(Get-ChildItem -LiteralPath $PackageDir -File -Filter '*.nupkg')
if ($files.Count -ne $packages.Count) { throw "Expected $($packages.Count) NuGet packages, found $($files.Count)." }
$expectedVersion = $null
foreach ($package in $packages) {
  $matches = @($files | Where-Object { $_.Name -like "$($package.Id).*" })
  if ($matches.Count -ne 1) { throw "Expected exactly one package for $($package.Id), found $($matches.Count)." }
  $nupkg = $matches[0].FullName
  $stage = Join-Path $StagingDir $package.Id
  $verify = Join-Path $StagingDir "$($package.Id)-verify"
  if ((Test-Path -LiteralPath $stage) -or (Test-Path -LiteralPath $verify)) { throw "Staging directory already exists for $($package.Id)." }
  [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $stage)

  # Confirm package identity, common version, and unsigned staging state.
  $nuspecs = @(Get-ChildItem -LiteralPath $stage -File -Filter '*.nuspec')
  if ($nuspecs.Count -ne 1) { throw "Expected one nuspec in $nupkg." }
  [xml]$nuspec = Get-Content -LiteralPath $nuspecs[0].FullName -Raw
  $id = [string]$nuspec.package.metadata.id
  $version = [string]$nuspec.package.metadata.version
  if ($id -ine $package.Id -or [string]::IsNullOrWhiteSpace($version)) { throw "Unexpected package identity in $nupkg." }
  if ($null -eq $expectedVersion) { $expectedVersion = $version }
  if ($version -ne $expectedVersion -or $matches[0].Name -ine "$id.$version.nupkg") { throw "Unexpected package version or filename: $nupkg." }
  if (Test-Path -LiteralPath (Join-Path $stage '_manifest')) { throw "Unexpected build-time SBOM in $nupkg." }
  if (Test-Path -LiteralPath (Join-Path $stage '.signature.p7s')) { throw "Expected an unsigned staging package: $nupkg." }

  # -------------------------------------------------------------------------
  # 2. Sign and verify the binaries in the actual package layout.
  # -------------------------------------------------------------------------
  $binaries = @(Get-ReleaseBinaries $stage)
  if ($binaries.Count -eq 0) { throw "No release binaries in $nupkg." }
  Invoke-Signing @($binaries.FullName)
  Assert-Signatures $stage $package.Assembly

  # -------------------------------------------------------------------------
  # 3. Generate and embed the SBOM after signing changes the binary bytes.
  # -------------------------------------------------------------------------
  $sbomOutput = Join-Path $SbomDir $id
  $componentPath = Join-Path $SourceDir "artifacts\obj\$($package.Project)"
  if (-not (Test-Path -LiteralPath (Join-Path $componentPath 'project.assets.json'))) { throw "Missing restored assets for ${id}: $componentPath." }
  New-Item -ItemType Directory -Path $sbomOutput -Force | Out-Null
  & dotnet tool run sbom-tool -- generate -b $stage -bc $componentPath -m $sbomOutput -pn $id -pv $version -ps 'Coverlet' -mi 'SPDX:2.2'
  if ($LASTEXITCODE -ne 0) { throw "SBOM generation failed for $id with exit code $LASTEXITCODE." }
  $manifest = Join-Path $sbomOutput '_manifest\spdx_2.2\manifest.spdx.json'
  if (-not (Test-Path -LiteralPath $manifest)) { throw "Missing SBOM for $id." }
  Copy-Item -LiteralPath (Join-Path $sbomOutput '_manifest') -Destination $stage -Recurse

  # -------------------------------------------------------------------------
  # 4. Repack, sign, and verify the NuGet package without altering its contents.
  # -------------------------------------------------------------------------
  Remove-Item -LiteralPath $nupkg
  [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $nupkg)
  Invoke-Signing @($nupkg)
  & dotnet nuget verify $nupkg --all
  if ($LASTEXITCODE -ne 0) { throw "NuGet signature verification failed for $id with exit code $LASTEXITCODE." }

  # -------------------------------------------------------------------------
  # 5. Verify packaged signatures and compare every DLL with the embedded SBOM.
  # -------------------------------------------------------------------------
  [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $verify)
  if (-not (Test-Path -LiteralPath (Join-Path $verify '.signature.p7s'))) { throw "Missing NuGet signature in $nupkg." }
  Assert-Signatures $verify $package.Assembly
  $embeddedManifest = Join-Path $verify '_manifest\spdx_2.2\manifest.spdx.json'
  if (-not (Test-Path -LiteralPath $embeddedManifest)) { throw "Missing embedded SBOM in $nupkg." }
  $sbom = Get-Content -LiteralPath $embeddedManifest -Raw | ConvertFrom-Json
  $entries = @{}
  foreach ($entry in $sbom.files) {
    $name = $entry.fileName -replace '^\./', '' -replace '/', '\'
    if ($entries.ContainsKey($name)) { throw "Duplicate SBOM entry: $name." }
    $entries[$name] = $entry
  }
  $dlls = @(Get-ChildItem -LiteralPath $verify -Recurse -File -Filter '*.dll')
  if ($dlls.Count -eq 0) { throw "No DLLs found in $nupkg." }
  foreach ($dll in $dlls) {
    $relative = [System.IO.Path]::GetRelativePath($verify, $dll.FullName)
    if (-not $entries.ContainsKey($relative)) { throw "DLL missing from SBOM: $relative." }
    foreach ($algorithm in @('SHA1', 'SHA256')) {
      $checksum = @($entries[$relative].checksums | Where-Object { $_.algorithm -eq $algorithm })
      if ($checksum.Count -ne 1 -or (Get-FileHash -LiteralPath $dll.FullName -Algorithm $algorithm).Hash -ine $checksum[0].checksumValue) {
        throw "$algorithm checksum mismatch or missing for $relative in $id."
      }
    }
  }

  # Validate the complete SBOM against the extracted signed package.
  Remove-Item -LiteralPath (Join-Path $verify '.signature.p7s')
  & dotnet tool run sbom-tool -- validate -b $verify -o (Join-Path $sbomOutput 'validation.json') -mi 'SPDX:2.2'
  if ($LASTEXITCODE -ne 0) { throw "SBOM validation failed for $id with exit code $LASTEXITCODE." }
}
