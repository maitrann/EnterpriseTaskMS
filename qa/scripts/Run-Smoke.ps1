<#
.SYNOPSIS
  Smoke test RBAC / authorization for ETMS API. Logs in all test accounts,
  runs an endpoint probe matrix, compares HTTP status vs expectations, then
  writes EVIDENCE (Markdown + JSON) into evidence/runs/<timestamp>/.

.DESCRIPTION
  Compatible with BOTH Windows PowerShell 5.1 AND PowerShell 7+.
  Oracle:
    - Negative RBAC case (missing permission / out of scope): must match exact code (401/403/404).
    - Allowed case: accept any "not blocked" code (200/201/204/400/409); fail only on 401/403.
  Script is ASCII-only to avoid PS5.1 code-page issues.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\qa\scripts\Invoke-ApiSmoke.ps1 -BaseUrl https://localhost:7154/api
  pwsh ./qa/scripts/Invoke-ApiSmoke.ps1 -BaseUrl https://localhost:7154/api
#>
[CmdletBinding()]
param(
  [string]$BaseUrl = 'https://localhost:7154/api',
  [string]$OutRoot = ''
)

$ErrorActionPreference = 'Stop'
$script:IsPS7 = $PSVersionTable.PSVersion.Major -ge 7

# Resolve script base dir robustly (PS5.1 may leave $PSScriptRoot empty in param defaults)
$scriptDir = $PSScriptRoot
if (-not $scriptDir) { $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $scriptDir) { $scriptDir = (Get-Location).Path }
if (-not $OutRoot) { $OutRoot = Join-Path $scriptDir '..\evidence\runs' }

# --- Ignore self-signed https cert (localhost) on PS5.1 ---
if (-not $script:IsPS7) {
  try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}
  try {
    Add-Type @"
using System.Net;
public class QaCertBypass {
  public static void Enable() {
    ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };
  }
}
"@
    [QaCertBypass]::Enable()
  } catch {
    [Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
  }
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir = Join-Path $OutRoot "smoke-$stamp"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null

function Write-Utf8 {
  param([string]$Path, [string[]]$Lines)
  [System.IO.File]::WriteAllText($Path, ($Lines -join "`n"), (New-Object System.Text.UTF8Encoding($true)))
}

# --- Test accounts (match ../01-test-accounts.md) ---
$accounts = @(
  @{ key='admin';    email='qa.admin@etms.local';       pwd='Qa!Admin2026' }
  @{ key='director'; email='qa.director@etms.local';    pwd='Qa!Director2026' }
  @{ key='mgrIt';    email='qa.manager.it@etms.local';  pwd='Qa!Manager2026' }
  @{ key='mgrHr';    email='qa.manager.hr@etms.local';  pwd='Qa!Manager2026' }
  @{ key='empIt';    email='qa.employee.it@etms.local'; pwd='Qa!Employee2026' }
  @{ key='empHr';    email='qa.employee.hr@etms.local'; pwd='Qa!Employee2026' }
  @{ key='watcher';  email='qa.watcher@etms.local';     pwd='Qa!Watcher2026' }
  @{ key='locked';   email='qa.locked@etms.local';      pwd='Qa!Locked2026' }
)

# Call API, return @{ status=<int>; content=<string> } for both PS5.1 and PS7
function Invoke-Status {
  param([string]$Method, [string]$Uri, [string]$Token, $Body)
  $headers = @{}
  if ($Token) { $headers['Authorization'] = "Bearer $Token" }
  $p = @{ Method=$Method; Uri=$Uri; Headers=$headers; UseBasicParsing=$true }
  if ($null -ne $Body) { $p['ContentType']='application/json'; $p['Body']=($Body | ConvertTo-Json -Depth 6) }
  if ($script:IsPS7) { $p['SkipCertificateCheck']=$true; $p['SkipHttpErrorCheck']=$true }
  try {
    $r = Invoke-WebRequest @p
    return @{ status=[int]$r.StatusCode; content=[string]$r.Content }
  } catch {
    $resp = $_.Exception.Response
    if ($resp -and $resp.StatusCode) {
      $code = [int]$resp.StatusCode
      $body = ''
      try { $sr = New-Object System.IO.StreamReader($resp.GetResponseStream()); $body = $sr.ReadToEnd() } catch {}
      return @{ status=$code; content=$body }
    }
    return @{ status=0; content=$_.Exception.Message }
  }
}

# --- 1) Login all accounts ---
$tokens = @{}
$loginRows = @()
foreach ($a in $accounts) {
  $res = Invoke-Status -Method 'POST' -Uri "$BaseUrl/auth/login" -Token $null -Body @{ email=$a.email; password=$a.pwd }
  $status = $res.status; $role=''; $token=$null
  if ($status -eq 200 -and $res.content) {
    try { $j = $res.content | ConvertFrom-Json; $token=$j.accessToken; $role=$j.user.role; $tokens[$a.key]=$token } catch {}
  }
  $expected = if ($a.key -eq 'locked') { 401 } else { 200 }
  $loginRows += [pscustomobject]@{ account=$a.key; email=$a.email; status=$status; expected=$expected; role=$role; pass=($status -eq $expected) }
}

# --- 2) Probe matrix. mode 'exact' = must equal expected; 'allowed' = must NOT be 401/403 ---
$probes = @(
  @{ name='no-token GET /tasks';           acct=$null;      method='GET';  path='/tasks';                             body=$null; mode='exact';   expected=@(401) }
  @{ name='no-token GET /users';           acct=$null;      method='GET';  path='/users';                             body=$null; mode='exact';   expected=@(401) }
  @{ name='admin GET /me';                 acct='admin';    method='GET';  path='/auth/me';                           body=$null; mode='exact';   expected=@(200) }
  @{ name='admin GET /tasks';              acct='admin';    method='GET';  path='/tasks?page=1&pageSize=25';          body=$null; mode='exact';   expected=@(200) }
  @{ name='mgrIt GET /tasks';              acct='mgrIt';    method='GET';  path='/tasks?page=1&pageSize=25';          body=$null; mode='exact';   expected=@(200) }
  @{ name='empIt GET /tasks';              acct='empIt';    method='GET';  path='/tasks?page=1&pageSize=25';          body=$null; mode='exact';   expected=@(200) }
  @{ name='watcher GET /tasks';            acct='watcher';  method='GET';  path='/tasks?page=1&pageSize=25';          body=$null; mode='exact';   expected=@(200) }
  @{ name='mgrIt pageSize=101 ->400';      acct='mgrIt';    method='GET';  path='/tasks?pageSize=101';                body=$null; mode='exact';   expected=@(400) }
  @{ name='mgrIt POST /tasks allowed';     acct='mgrIt';    method='POST'; path='/tasks';                             body=@{ title='SMOKE-create'; departmentId=1; priorityId=2 }; mode='allowed'; expected=@(200,201,400,409) }
  @{ name='watcher POST /tasks ->403';     acct='watcher';  method='POST'; path='/tasks';                             body=@{ title='SMOKE-should-403' }; mode='exact'; expected=@(403) }
  @{ name='admin GET /users';              acct='admin';    method='GET';  path='/users?page=1&pageSize=10';          body=$null; mode='exact';   expected=@(200) }
  @{ name='director GET /users ->403';     acct='director'; method='GET';  path='/users';                             body=$null; mode='exact';   expected=@(403) }
  @{ name='mgrIt GET /users ->403';        acct='mgrIt';    method='GET';  path='/users';                             body=$null; mode='exact';   expected=@(403) }
  @{ name='admin GET /roles';              acct='admin';    method='GET';  path='/roles';                             body=$null; mode='exact';   expected=@(200) }
  @{ name='empIt GET /roles ->403';        acct='empIt';    method='GET';  path='/roles';                             body=$null; mode='exact';   expected=@(403) }
  @{ name='admin GET /departments';        acct='admin';    method='GET';  path='/departments';                       body=$null; mode='exact';   expected=@(200) }
  @{ name='mgrIt GET /departments ->403';  acct='mgrIt';    method='GET';  path='/departments';                       body=$null; mode='exact';   expected=@(403) }
  @{ name='mgrIt POST /departments ->403'; acct='mgrIt';    method='POST'; path='/departments';                       body=@{ companyId=1; code='X'; name='X' }; mode='exact'; expected=@(403) }
  @{ name='empIt GET /departments/cards';  acct='empIt';    method='GET';  path='/departments/cards';                 body=$null; mode='exact';   expected=@(200) }
  @{ name='mgrIt GET /projects';           acct='mgrIt';    method='GET';  path='/projects?page=1';                   body=$null; mode='exact';   expected=@(200) }
  @{ name='empHr GET /inter-dept-req';     acct='empHr';    method='GET';  path='/inter-department-requests?page=1';  body=$null; mode='exact';   expected=@(200) }
  @{ name='anon GET /health/database';     acct=$null;      method='GET';  path='/health/database';                   body=$null; mode='exact';   expected=@(200) }
)

$probeRows = @()
foreach ($p in $probes) {
  $token = if ($p.acct) { $tokens[$p.acct] } else { $null }
  $skipped = ($p.acct -and -not $token)
  $status = 0
  if (-not $skipped) { $r = Invoke-Status -Method $p.method -Uri "$BaseUrl$($p.path)" -Token $token -Body $p.body; $status = $r.status }
  $pass = $false
  if (-not $skipped) {
    if ($p.mode -eq 'exact') { $pass = ($p.expected -contains $status) }
    elseif ($p.mode -eq 'allowed') { $pass = ($status -ne 401 -and $status -ne 403 -and $status -ne 0) }
  }
  $result = if ($skipped) { 'SKIP' } elseif ($pass) { 'PASS' } else { 'FAIL' }
  $probeRows += [pscustomobject]@{ name=$p.name; account=$p.acct; method=$p.method; path=$p.path; status=$status; expected=($p.expected -join '|'); mode=$p.mode; result=$result }
}

# --- 3) Write evidence ---
($loginRows | ConvertTo-Json -Depth 5) | Out-File -FilePath (Join-Path $runDir 'login-results.json') -Encoding utf8
($probeRows | ConvertTo-Json -Depth 5) | Out-File -FilePath (Join-Path $runDir 'probe-results.json') -Encoding utf8

$loginPass = @($loginRows | Where-Object { $_.pass }).Count
$probePass = @($probeRows | Where-Object { $_.result -eq 'PASS' }).Count
$probeFail = @($probeRows | Where-Object { $_.result -eq 'FAIL' }).Count
$probeSkip = @($probeRows | Where-Object { $_.result -eq 'SKIP' }).Count

$md = @()
$md += "# Smoke RBAC Evidence $stamp"
$md += ""
$md += "- BaseUrl: ``$BaseUrl``"
$md += "- PowerShell: $($PSVersionTable.PSVersion)"
$md += "- Time: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')"
$md += "- Login pass: $loginPass/$($loginRows.Count)"
$md += "- Probe: PASS $probePass / FAIL $probeFail / SKIP $probeSkip (total $($probeRows.Count))"
$md += ""
$md += "## Login per account"
$md += ""
$md += "| Account | Email | Status | Expected | Role | Result |"
$md += "| --- | --- | :-: | :-: | --- | :-: |"
foreach ($r in $loginRows) { $md += "| $($r.account) | $($r.email) | $($r.status) | $($r.expected) | $($r.role) | $(if($r.pass){'PASS'}else{'FAIL'}) |" }
$md += ""
$md += "## Authorization probes"
$md += ""
$md += "| Case | Account | Method | Path | Status | Expected | Result |"
$md += "| --- | --- | :-: | --- | :-: | :-: | :-: |"
foreach ($r in $probeRows) { $md += "| $($r.name) | $($r.account) | $($r.method) | ``$($r.path)`` | $($r.status) | $($r.expected) | $($r.result) |" }
$md += ""
$md += "> Note: mode 'allowed' only fails on 401/403; 200/201/204/400/409 all pass the authorization gate."
Write-Utf8 -Path (Join-Path $runDir 'README.md') -Lines $md

Write-Host ""
Write-Host "==== SMOKE DONE ===="
Write-Host "Login pass : $loginPass/$($loginRows.Count)"
Write-Host "Probe      : PASS $probePass / FAIL $probeFail / SKIP $probeSkip"
Write-Host "Evidence   : $runDir"
if ($probeFail -gt 0) { Write-Host "Some probes FAILED - see README.md in the run folder." -ForegroundColor Yellow }
