<#
.SYNOPSIS
  Full smoke for ETMS API: login (8 roles) + RBAC probes + IDOR/scope/confidential
  probes. Auto-discovers task IDs (prefers QA-* seed codes, falls back to any task
  per department). Writes EVIDENCE (Markdown + JSON) into evidence/runs/<timestamp>/.
  ASCII-only, works on Windows PowerShell 5.1 and PowerShell 7+.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\qa\scripts\Run-Smoke-Full.ps1 -BaseUrl https://localhost:7154/api
#>
[CmdletBinding()]
param(
  [string]$BaseUrl = 'https://localhost:7154/api',
  [string]$OutRoot = '',
  [string]$ConfTaskId = ''
)

$ErrorActionPreference = 'Stop'
$script:IsPS7 = $PSVersionTable.PSVersion.Major -ge 7

$scriptDir = $PSScriptRoot
if (-not $scriptDir) { $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $scriptDir) { $scriptDir = (Get-Location).Path }
if (-not $OutRoot) { $OutRoot = Join-Path $scriptDir '..\evidence\runs' }

if (-not $script:IsPS7) {
  try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}
  try {
    Add-Type @"
using System.Net;
public class QaCertBypass2 {
  public static void Enable() { ServicePointManager.ServerCertificateValidationCallback = delegate { return true; }; }
}
"@
    [QaCertBypass2]::Enable()
  } catch { [Net.ServicePointManager]::ServerCertificateValidationCallback = { $true } }
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir = Join-Path $OutRoot "full-$stamp"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null

function Write-Utf8 { param([string]$Path,[string[]]$Lines) [System.IO.File]::WriteAllText($Path, ($Lines -join "`n"), (New-Object System.Text.UTF8Encoding($true))) }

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

function Invoke-Status {
  param([string]$Method,[string]$Uri,[string]$Token,$Body)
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
      $code=[int]$resp.StatusCode; $body=''
      try { $sr=New-Object System.IO.StreamReader($resp.GetResponseStream()); $body=$sr.ReadToEnd() } catch {}
      return @{ status=$code; content=$body }
    }
    return @{ status=0; content=$_.Exception.Message }
  }
}
function Get-Json { param([string]$Uri,[string]$Token) $r=Invoke-Status 'GET' $Uri $Token $null; $o=$null; if($r.content){ try{$o=$r.content|ConvertFrom-Json}catch{} }; return @{ status=$r.status; obj=$o } }

# --- 1) Login ---
$tokens=@{}; $loginRows=@()
foreach ($a in $accounts) {
  $res = Invoke-Status 'POST' "$BaseUrl/auth/login" $null @{ email=$a.email; password=$a.pwd }
  $status=$res.status; $role=''; $token=$null
  if ($status -eq 200 -and $res.content) { try { $j=$res.content|ConvertFrom-Json; $token=$j.accessToken; $role=$j.user.role; $tokens[$a.key]=$token } catch {} }
  $expected = if ($a.key -eq 'locked') { 401 } else { 200 }
  $loginRows += [pscustomobject]@{ account=$a.key; email=$a.email; status=$status; expected=$expected; role=$role; pass=($status -eq $expected) }
}

# --- 2) RBAC probes ---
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
$probeRows=@()
foreach ($p in $probes) {
  $token = if ($p.acct) { $tokens[$p.acct] } else { $null }
  $skipped = ($p.acct -and -not $token); $status=0
  if (-not $skipped) { $r = Invoke-Status $p.method "$BaseUrl$($p.path)" $token $p.body; $status=$r.status }
  $pass=$false
  if (-not $skipped) {
    if ($p.mode -eq 'exact') { $pass = ($p.expected -contains $status) }
    elseif ($p.mode -eq 'allowed') { $pass = ($status -ne 401 -and $status -ne 403 -and $status -ne 0) }
  }
  $res2 = if ($skipped) {'SKIP'} elseif ($pass) {'PASS'} else {'FAIL'}
  $probeRows += [pscustomobject]@{ name=$p.name; account=$p.acct; method=$p.method; path=$p.path; status=$status; expected=($p.expected -join '|'); result=$res2 }
}

# --- 3) Discovery for IDOR/scope ---
$adminTok = $tokens['admin']
$itDept=$null; $hrDept=$null
$dep = Get-Json "$BaseUrl/departments" $adminTok
if ($dep.obj) { foreach ($d in $dep.obj) { if ($d.code -eq 'IT'){$itDept=$d.id}; if ($d.code -eq 'HR'){$hrDept=$d.id} } }
$allTasks = @()
$tr = Get-Json "$BaseUrl/tasks?page=1&pageSize=100" $adminTok
if ($tr.obj -and $tr.obj.items) { $allTasks = $tr.obj.items }
function Find-Code($c){ foreach($t in $allTasks){ if($t.code -eq $c){ return $t } } return $null }
function First-Dept($id){ if($null -eq $id){return $null}; foreach($t in $allTasks){ if($t.departmentId -eq $id){ return $t } } return $null }
$tIT = Find-Code 'QA-IT-001';      if (-not $tIT) { $tIT = First-Dept $itDept }
$tHR = Find-Code 'QA-HR-001';      if (-not $tHR) { $tHR = First-Dept $hrDept }
$tConf = Find-Code 'QA-IT-CONF-001'
$idIT = if($tIT){$tIT.id}else{$null}
$idHR = if($tHR){$tHR.id}else{$null}
$idConf = if($tConf){$tConf.id}else{$null}
if ($ConfTaskId) { $idConf = $ConfTaskId }

$discovery = [pscustomobject]@{
  itDeptId=$itDept; hrDeptId=$hrDept;
  idIT=$idIT; idIT_code=$(if($tIT){$tIT.code}else{$null});
  idHR=$idHR; idHR_code=$(if($tHR){$tHR.code}else{$null});
  idConf=$idConf; adminTaskCount=$allTasks.Count
}

# --- 4) IDOR / scope / confidential probes ---
$script:idorRows=@()
function Idor-Exact { param($name,$acct,$method,$fullPath,$body,$expected)
  $token = if($acct){$tokens[$acct]}else{$null}
  if (($acct -and -not $token) -or (-not $fullPath)) { $script:idorRows += [pscustomobject]@{ name=$name; account=$acct; method=$method; path=$fullPath; status=0; expected=($expected -join '|'); result='SKIP'; detail='missing token or id' }; return }
  $r = Invoke-Status $method "$BaseUrl$fullPath" $token $body
  $pass = ($expected -contains $r.status)
  $script:idorRows += [pscustomobject]@{ name=$name; account=$acct; method=$method; path=$fullPath; status=$r.status; expected=($expected -join '|'); result=$(if($pass){'PASS'}else{'FAIL'}); detail='' }
}
function Idor-Info { param($name,$acct,$fullPath)
  $token = if($acct){$tokens[$acct]}else{$null}
  if (($acct -and -not $token) -or (-not $fullPath)) { $script:idorRows += [pscustomobject]@{ name=$name; account=$acct; method='GET'; path=$fullPath; status=0; expected='observe'; result='SKIP'; detail='missing token or id' }; return }
  $r = Invoke-Status 'GET' "$BaseUrl$fullPath" $token $null
  $script:idorRows += [pscustomobject]@{ name=$name; account=$acct; method='GET'; path=$fullPath; status=$r.status; expected='observe'; result='INFO'; detail='' }
}

if ($idIT) {
  Idor-Exact 'admin GET IT task (sanity 200)' 'admin' 'GET' "/tasks/$idIT" $null @(200)
  Idor-Exact 'mgrIt GET own-dept IT task (200)' 'mgrIt' 'GET' "/tasks/$idIT" $null @(200)
  Idor-Exact 'IDOR mgrHr GET IT task ->404' 'mgrHr' 'GET' "/tasks/$idIT" $null @(404)
  Idor-Exact 'IDOR empHr GET IT task ->404' 'empHr' 'GET' "/tasks/$idIT" $null @(404)
  Idor-Exact 'IDOR empHr PUT IT task ->404/403' 'empHr' 'PUT' "/tasks/$idIT" @{ title='IDOR-noop'; statusId=1; progress=0; expectedRevision=0 } @(404,403)
}
if ($idHR) {
  Idor-Exact 'IDOR mgrIt GET HR task ->404' 'mgrIt' 'GET' "/tasks/$idHR" $null @(404)
}
if ($idConf) {
  Idor-Exact 'admin GET confidential (200)' 'admin' 'GET' "/tasks/$idConf" $null @(200)
  Idor-Exact 'IDOR mgrHr GET confidential ->404' 'mgrHr' 'GET' "/tasks/$idConf" $null @(404)
  Idor-Exact 'IDOR empHr GET confidential ->404' 'empHr' 'GET' "/tasks/$idConf" $null @(404)
  Idor-Info  'OBSERVE mgrIt GET confidential (in-scope)' 'mgrIt' "/tasks/$idConf"
  Idor-Info  'OBSERVE empIt GET confidential (in-scope, unrelated)' 'empIt' "/tasks/$idConf"
}

# list-leak: mgrHr must not see IT tasks; mgrIt must not see HR tasks
function Leak-Check { param($name,$acct,$otherDeptId,$codePrefix)
  $token=$tokens[$acct]
  if (-not $token) { $script:idorRows += [pscustomobject]@{ name=$name; account=$acct; method='GET'; path='/tasks?pageSize=100'; status=0; expected='leak=0'; result='SKIP'; detail='no token' }; return }
  $lr = Get-Json "$BaseUrl/tasks?page=1&pageSize=100" $token
  $items=@(); if ($lr.obj -and $lr.obj.items) { $items=$lr.obj.items }
  $leak = @($items | Where-Object { ($_.code -like "$codePrefix*") -or ($otherDeptId -and $_.departmentId -eq $otherDeptId) })
  $total = if ($lr.obj) { $lr.obj.total } else { '' }
  $script:idorRows += [pscustomobject]@{ name=$name; account=$acct; method='GET'; path='/tasks?pageSize=100'; status=$lr.status; expected='leak=0'; result=$(if($leak.Count -eq 0){'PASS'}else{'FAIL'}); detail="leak=$($leak.Count); total=$total" }
}
Leak-Check 'scope-leak mgrHr sees IT?' 'mgrHr' $itDept 'QA-IT'
Leak-Check 'scope-leak mgrIt sees HR?' 'mgrIt' $hrDept 'QA-HR'

# --- 5) Write evidence ---
($loginRows | ConvertTo-Json -Depth 5) | Out-File (Join-Path $runDir 'login-results.json') -Encoding utf8
($probeRows | ConvertTo-Json -Depth 5) | Out-File (Join-Path $runDir 'probe-results.json') -Encoding utf8
($script:idorRows  | ConvertTo-Json -Depth 5) | Out-File (Join-Path $runDir 'idor-results.json') -Encoding utf8
($discovery | ConvertTo-Json -Depth 5) | Out-File (Join-Path $runDir 'discovery.json') -Encoding utf8

$loginPass=@($loginRows|Where-Object{$_.pass}).Count
$pPass=@($probeRows|Where-Object{$_.result -eq 'PASS'}).Count
$pFail=@($probeRows|Where-Object{$_.result -eq 'FAIL'}).Count
$pSkip=@($probeRows|Where-Object{$_.result -eq 'SKIP'}).Count
$iPass=@($script:idorRows|Where-Object{$_.result -eq 'PASS'}).Count
$iFail=@($script:idorRows|Where-Object{$_.result -eq 'FAIL'}).Count
$iSkip=@($script:idorRows|Where-Object{$_.result -eq 'SKIP'}).Count
$iInfo=@($script:idorRows|Where-Object{$_.result -eq 'INFO'}).Count

$md=@()
$md += "# Full Smoke Evidence $stamp"
$md += ""
$md += "- BaseUrl: ``$BaseUrl``"
$md += "- PowerShell: $($PSVersionTable.PSVersion)"
$md += "- Time: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')"
$md += "- Login: $loginPass/$($loginRows.Count)"
$md += "- RBAC probes: PASS $pPass / FAIL $pFail / SKIP $pSkip"
$md += "- IDOR/scope probes: PASS $iPass / FAIL $iFail / SKIP $iSkip / INFO $iInfo"
$md += ""
$md += "## Discovery"
$md += ""
$md += "| Key | Value |"
$md += "| --- | --- |"
$md += "| IT deptId | $($discovery.itDeptId) |"
$md += "| HR deptId | $($discovery.hrDeptId) |"
$md += "| IT task id (code) | $($discovery.idIT) ($($discovery.idIT_code)) |"
$md += "| HR task id (code) | $($discovery.idHR) ($($discovery.idHR_code)) |"
$md += "| Confidential task id | $($discovery.idConf) |"
$md += "| admin task count | $($discovery.adminTaskCount) |"
$md += ""
$md += "## Login per account"
$md += ""
$md += "| Account | Email | Status | Expected | Role | Result |"
$md += "| --- | --- | :-: | :-: | --- | :-: |"
foreach ($r in $loginRows) { $md += "| $($r.account) | $($r.email) | $($r.status) | $($r.expected) | $($r.role) | $(if($r.pass){'PASS'}else{'FAIL'}) |" }
$md += ""
$md += "## RBAC probes"
$md += ""
$md += "| Case | Account | Method | Path | Status | Expected | Result |"
$md += "| --- | --- | :-: | --- | :-: | :-: | :-: |"
foreach ($r in $probeRows) { $md += "| $($r.name) | $($r.account) | $($r.method) | ``$($r.path)`` | $($r.status) | $($r.expected) | $($r.result) |" }
$md += ""
$md += "## IDOR / scope / confidential probes"
$md += ""
$md += "| Case | Account | Method | Path | Status | Expected | Result | Detail |"
$md += "| --- | --- | :-: | --- | :-: | :-: | :-: | --- |"
foreach ($r in $script:idorRows) { $md += "| $($r.name) | $($r.account) | $($r.method) | ``$($r.path)`` | $($r.status) | $($r.expected) | $($r.result) | $($r.detail) |" }
$md += ""
$md += "> INFO rows (in-scope confidential access) are observations, not pass/fail: they reveal whether confidential tasks are concealed from in-scope manager/employee. A cross-department actor (mgrHr/empHr) returning 200 on any task would be a real leak (FAIL)."
Write-Utf8 -Path (Join-Path $runDir 'README.md') -Lines $md

Write-Host ""
Write-Host "==== FULL SMOKE DONE ===="
Write-Host "Login       : $loginPass/$($loginRows.Count)"
Write-Host "RBAC        : PASS $pPass / FAIL $pFail / SKIP $pSkip"
Write-Host "IDOR/scope  : PASS $iPass / FAIL $iFail / SKIP $iSkip / INFO $iInfo"
Write-Host "Evidence    : $runDir"
if (($pFail + $iFail) -gt 0) { Write-Host "Some checks FAILED - see README.md in the run folder." -ForegroundColor Yellow }
