[CmdletBinding()]
param(
    # Supply PostgreSQL binaries explicitly on Linux/macOS or to avoid the download.
    [string]$PostgresBin,
    [switch]$NoRestore,
    [switch]$Browser
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repositoryRoot 'backend/EnterpriseTask/EnterpriseTask.slnx'
$previousBin = $env:ETMS_TEST_PG_BIN
$previousBrowser = $env:ETMS_TEST_BROWSER
$runningOnWindows = [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform(
    [System.Runtime.InteropServices.OSPlatform]::Windows)

try {
    if (-not $PostgresBin) { $PostgresBin = $previousBin }
    if (-not $PostgresBin) {
        if (-not $runningOnWindows -or [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
            throw 'Supply -PostgresBin with the directory containing initdb, postgres and pg_ctl on this platform.'
        }
        $toolDirectory = Join-Path $repositoryRoot 'tools/integration-tests'
        $PostgresBin = Join-Path $toolDirectory 'node_modules/@embedded-postgres/windows-x64/native/bin'
        if (-not (Test-Path -LiteralPath (Join-Path $PostgresBin 'initdb.exe'))) {
            & npm.cmd ci --prefix $toolDirectory --no-audit --no-fund
            if ($LASTEXITCODE -ne 0) { throw 'Portable PostgreSQL installation failed.' }
        }
    }

    $env:ETMS_TEST_PG_BIN = (Resolve-Path -LiteralPath $PostgresBin).Path
    if ($Browser) { $env:ETMS_TEST_BROWSER = '1' }
    $binarySuffix = if ($runningOnWindows) { '.exe' } else { '' }
    foreach ($binary in @('initdb', 'postgres', 'pg_ctl')) {
        if (-not (Test-Path -LiteralPath (Join-Path $env:ETMS_TEST_PG_BIN ($binary + $binarySuffix)))) {
            throw "Missing PostgreSQL test binary: $binary"
        }
    }
    if (-not $NoRestore) {
        & dotnet restore $solution
        if ($LASTEXITCODE -ne 0) { throw 'Backend dependency restore failed.' }
    }
    # Run the entire backend baseline, including integration tests (no silent skips).
    & dotnet test $solution --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Backend baseline/integration tests failed.' }
}
finally {
    $env:ETMS_TEST_PG_BIN = $previousBin
    $env:ETMS_TEST_BROWSER = $previousBrowser
}
