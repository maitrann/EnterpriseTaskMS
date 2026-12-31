# Runs the Playwright suite on a throw-away database, API and web server. Never reaches Supabase.
# Needs Microsoft Edge, Node.js and a trusted .NET development certificate (dotnet dev-certs https --trust).
[CmdletBinding()]
param(
    [string]$PostgresBin,
    # Passed on to Playwright, for example: -Arguments 'e2e/login.spec.ts' or -Arguments '-g TC-UI-TB'
    [string]$Arguments = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$names = 'ETMS_TEST_PG_BIN', 'ETMS_TEST_PLAYWRIGHT', 'ETMS_PW_ARGS'
$previous = @{}
foreach ($name in $names) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }

try {
    if (-not $PostgresBin) { $PostgresBin = $env:ETMS_TEST_PG_BIN }
    if (-not $PostgresBin) { $PostgresBin = Join-Path $root 'tools/integration-tests/node_modules/@embedded-postgres/windows-x64/native/bin' }
    if (-not (Test-Path -LiteralPath $PostgresBin)) { throw 'PostgreSQL binaries not found. Run scripts/Test-Integration.ps1 once, or pass -PostgresBin.' }
    foreach ($folder in 'enterprise-task-ms', 'qa/automation/playwright') {
        if (-not (Test-Path -LiteralPath (Join-Path $root "$folder/node_modules"))) { throw "Run 'npm ci' in $folder first." }
    }
    $env:ETMS_TEST_PG_BIN = (Resolve-Path -LiteralPath $PostgresBin).Path
    $env:ETMS_TEST_PLAYWRIGHT = '1'
    $env:ETMS_PW_ARGS = $Arguments
    # Built apart from the normal output, whose files a running API keeps locked.
    $output = Join-Path $root '.test-artifacts/bin'
    & dotnet build (Join-Path $root 'backend/EnterpriseTask/EnterpriseTask.Api.Tests') -o $output -v q -nologo
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    & dotnet test (Join-Path $output 'EnterpriseTask.Api.Tests.dll') --filter 'Category=Playwright'
    $code = $LASTEXITCODE
    $log = Join-Path $root '.test-artifacts/playwright/run.log'
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Encoding UTF8 -Tail 40 }
    exit $code
}
finally { foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) } }
