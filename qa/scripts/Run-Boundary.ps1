<#
.SYNOPSIS
  Boundary Value Analysis (BVA) probes cho ETMS API. Chay bang tai khoan admin
  de co lap tang VALIDATION (400) khoi RBAC/scope. So HTTP status voi ky vong,
  ghi EVIDENCE (Markdown + JSON) vao evidence/runs/boundary-<timestamp>/.
  ASCII-only, chay tren Windows PowerShell 5.1 va PowerShell 7+.

.DESCRIPTION
  Rang buoc lay tu DataAnnotations (xem ../test-cases/TC-BOUNDARY.md).
  Ca "invalid" tra 400 o model-binding -> KHONG tao/sua du lieu.
  Ca "allowed" (bien tren hop le) co the tao ban ghi tien to SMOKE-BND -> don
  bang teardown-test-data.sql (khop SMOKE%).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\qa\scripts\Run-Boundary.ps1 -BaseUrl https://localhost:7154/api
  pwsh ./qa/scripts/Run-Boundary.ps1 -BaseUrl https://localhost:7154/api
#>
[CmdletBinding()]
param(
  [string]$BaseUrl = 'https://localhost:7154/api',
  [string]$OutRoot = '',
  [string]$AdminEmail = 'qa.admin@etms.local',
  [string]$AdminPwd = ''
)

$ErrorActionPreference = 'Stop'
$script:IsPS7 = $PSVersionTable.PSVersion.Major -ge 7

$scriptDir = $PSScriptRoot
if (-not $scriptDir) { $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $scriptDir) { $scriptDir = (Get-Location).Path }
if (-not $OutRoot) { $OutRoot = Join-Path $scriptDir '..\evidence\runs' }
if (-not $AdminPwd) { . (Join-Path $scriptDir 'Get-QaAccounts.ps1'); $qaAdmin=Get-QaAccount 'admin'; $AdminPwd=$qaAdmin.pwd }

if (-not $script:IsPS7) {
  try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}
  try {
    Add-Type @"
using System.Net;
public class QaCertBypassB {
  public static void Enable() { ServicePointManager.ServerCertificateValidationCallback = delegate { return true; }; }
}
"@
    [QaCertBypassB]::Enable()
  } catch { [Net.ServicePointManager]::ServerCertificateValidationCallback = { $true } }
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir = Join-Path $OutRoot "boundary-$stamp"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
function Write-Utf8 { param([string]$Path,[string[]]$Lines) [System.IO.File]::WriteAllText($Path, ($Lines -join "`n"), (New-Object System.Text.UTF8Encoding($true))) }

function Invoke-Status {
  param([string]$Method,[string]$Uri,[string]$Token,$Body)
  $headers = @{}
  if ($Token) { $headers['Authorization'] = "Bearer $Token" }
  $p = @{ Method=$Method; Uri=$Uri; Headers=$headers; UseBasicParsing=$true }
  if ($null -ne $Body) { $p['ContentType']='application/json'; $p['Body']=($Body | ConvertTo-Json -Depth 6) }
  if ($script:IsPS7) { $p['SkipCertificateCheck']=$true; $p['SkipHttpErrorCheck']=$true }
  try { $r = Invoke-WebRequest @p; return @{ status=[int]$r.StatusCode; content=[string]$r.Content } }
  catch {
    $resp = $_.Exception.Response
    if ($resp -and $resp.StatusCode) {
      $code=[int]$resp.StatusCode; $body=''
      try { $sr=New-Object System.IO.StreamReader($resp.GetResponseStream()); $body=$sr.ReadToEnd() } catch {}
      return @{ status=$code; content=$body }
    }
    return @{ status=0; content=$_.Exception.Message }
  }
}

# --- Login admin ---
$login = Invoke-Status 'POST' "$BaseUrl/auth/login" $null @{ email=$AdminEmail; password=$AdminPwd }
$token = $null
if ($login.status -eq 200 -and $login.content) { try { $token = ($login.content | ConvertFrom-Json).accessToken } catch {} }
if (-not $token) { Write-Host "Khong dang nhap duoc admin ($($login.status)). Dung." -ForegroundColor Red; exit 1 }

# --- Discover 1 task id admin truy cap duoc (cho comment/subtask) ---
$taskId = $null
$td = Invoke-Status 'GET' "$BaseUrl/tasks?page=1&pageSize=1" $token $null
if ($td.status -eq 200 -and $td.content) { try { $items=($td.content|ConvertFrom-Json).items; if ($items -and $items.Count -gt 0) { $taskId=$items[0].id } } catch {} }
$dummySub = '00000000-0000-0000-0000-0000000000ff'
$dummyUser = '00000000-0000-0000-0000-0000000000aa'

# --- Helpers de tao chuoi do dai co dinh ---
$s200 = ('a' * 200); $s201 = ('a' * 201); $s300 = ('a' * 300); $s301 = ('a' * 301)
$title300 = 'SMOKE-BND-' + ('a' * 290)   # dung 300 ky tu
$c10001 = ('a' * 10001)

# --- Dinh nghia probe: mode exact (phai dung expected) / allowed (khong 400/401/403) ---
$probes = @()
function Add-Probe { param($id,$name,$method,$path,$body,$expected,$mode='exact',$needTask=$false)
  $script:probes += @{ id=$id; name=$name; method=$method; path=$path; body=$body; expected=$expected; mode=$mode; needTask=$needTask }
}

# 1) List boundaries (GET /tasks)
Add-Probe 'TC-BND-01' 'pageSize=0'            'GET' '/tasks?pageSize=0'    $null @(400)
Add-Probe 'TC-BND-02' 'pageSize=1'            'GET' '/tasks?pageSize=1'    $null @(200)
Add-Probe 'TC-BND-03' 'pageSize=100'          'GET' '/tasks?pageSize=100'  $null @(200)
Add-Probe 'TC-BND-04' 'pageSize=101'          'GET' '/tasks?pageSize=101'  $null @(400)
Add-Probe 'TC-BND-05' 'page=0'                'GET' '/tasks?page=0'        $null @(400)
Add-Probe 'TC-BND-06' 'page=1'                'GET' '/tasks?page=1'        $null @(200)
Add-Probe 'TC-BND-07' 'page=100000 (deep)'    'GET' '/tasks?page=100000'   $null @(200)
Add-Probe 'TC-BND-08' 'search len=200'        'GET' "/tasks?search=$s200"  $null @(200)
Add-Probe 'TC-BND-09' 'search len=201'        'GET' "/tasks?search=$s201"  $null @(400)
Add-Probe 'TC-BND-10' 'statusIds=1&9'         'GET' '/tasks?statusIds=1&statusIds=9' $null @(200)
Add-Probe 'TC-BND-11' 'statusIds=10'          'GET' '/tasks?statusIds=10'  $null @(400)
Add-Probe 'TC-BND-13' 'sort invalid'          'GET' '/tasks?sort=zzz'      $null @(400)
Add-Probe 'TC-BND-14' 'direction invalid'     'GET' '/tasks?direction=sideways' $null @(400)
Add-Probe 'TC-BND-15' 'dueFrom>dueTo'         'GET' '/tasks?dueFrom=2026-12-31&dueTo=2026-01-01' $null @(400)

# 2) Create task validation (POST /tasks)
Add-Probe 'TC-BND-20' 'create title empty'    'POST' '/tasks' @{ title='' } @(400)
Add-Probe 'TC-BND-22' 'create title 301'      'POST' '/tasks' @{ title=$s301 } @(400)
Add-Probe 'TC-BND-23' 'create estHours=-0.01' 'POST' '/tasks' @{ title='SMOKE-BND-est'; estimatedHours=-0.01 } @(400)
Add-Probe 'TC-BND-24' 'create due<start'      'POST' '/tasks' @{ title='SMOKE-BND-date'; startDate='2026-12-10'; dueDate='2026-12-01' } @(400)
# Bien tren hop le: PHAI tao thanh cong (201/200). Dung mode exact de 404/409/500 bi FAIL
# thay vi PASS nham nhu allowed-mode cu (chi loai 400/401/403/0).
Add-Probe 'TC-BND-21' 'create title=300 (allowed)' 'POST' '/tasks' @{ title=$title300 } @(200,201)

# 3) Update task validation (PUT /tasks/{id}) - can taskId
Add-Probe 'TC-BND-31' 'update statusId missing' 'PUT' "/tasks/{TASK}" @{ title='SMOKE-BND-u'; progress=0; expectedRevision=0 } @(400) 'exact' $true
Add-Probe 'TC-BND-32' 'update expectedRevision missing' 'PUT' "/tasks/{TASK}" @{ title='SMOKE-BND-u'; statusId=1; progress=0 } @(400) 'exact' $true
Add-Probe 'TC-BND-33' 'update progress=-1'    'PUT' "/tasks/{TASK}" @{ title='x'; statusId=1; progress=-1; expectedRevision=0 } @(400) 'exact' $true
Add-Probe 'TC-BND-35' 'update progress=101'   'PUT' "/tasks/{TASK}" @{ title='x'; statusId=1; progress=101; expectedRevision=0 } @(400) 'exact' $true

# 4) Comment validation (POST /tasks/{id}/comments)
Add-Probe 'TC-BND-40' 'comment empty'         'POST' "/tasks/{TASK}/comments" @{ content='' } @(400) 'exact' $true
Add-Probe 'TC-BND-42' 'comment 10001'         'POST' "/tasks/{TASK}/comments" @{ content=$c10001 } @(400) 'exact' $true

# 5) Subtask validation (POST/PUT subtasks)
Add-Probe 'TC-BND-50' 'subtask title empty'   'POST' "/tasks/{TASK}/subtasks" @{ title='' } @(400) 'exact' $true
Add-Probe 'TC-BND-51' 'subtask title 301'     'POST' "/tasks/{TASK}/subtasks" @{ title=$s301 } @(400) 'exact' $true
Add-Probe 'TC-BND-52' 'subtask progress=-1'   'POST' "/tasks/{TASK}/subtasks" @{ title='SMOKE-BND-s'; progress=-1 } @(400) 'exact' $true
Add-Probe 'TC-BND-53' 'subtask progress=101'  'POST' "/tasks/{TASK}/subtasks" @{ title='SMOKE-BND-s'; progress=101 } @(400) 'exact' $true
Add-Probe 'TC-BND-54' 'subtask title blank (PUT)' 'PUT' "/tasks/{TASK}/subtasks/$dummySub" @{ title=' ' } @(400) 'exact' $true
Add-Probe 'TC-BND-55' 'subtask clearAssignee+assignee' 'PUT' "/tasks/{TASK}/subtasks/$dummySub" @{ clearAssignee=$true; assigneeId=$dummyUser } @(400) 'exact' $true
Add-Probe 'TC-BND-56' 'subtask clearDueDate+dueDate' 'PUT' "/tasks/{TASK}/subtasks/$dummySub" @{ clearDueDate=$true; dueDate='2026-12-31' } @(400) 'exact' $true
Add-Probe 'TC-BND-57' 'subtask progress/done disagree' 'PUT' "/tasks/{TASK}/subtasks/$dummySub" @{ progress=50; done=$true } @(400) 'exact' $true

# 6) Khac
Add-Probe 'TC-BND-62' 'route id not guid'     'GET' '/tasks/abc' $null @(404)
Add-Probe 'TC-BND-61' 'login missing fields'  'POST' '/auth/login' @{} @(400,401)

# --- Run ---
$rows = @()
foreach ($p in $probes) {
  $path = $p.path; $skip=$false
  if ($p.needTask) { if ($taskId) { $path = $path.Replace('{TASK}', $taskId) } else { $skip=$true } }
  $status=0
  if (-not $skip) {
    # login probe khong gui token
    $tok = if ($p.path -eq '/auth/login') { $null } else { $token }
    $r = Invoke-Status $p.method "$BaseUrl$path" $tok $p.body
    $status = $r.status
  }
  $pass=$false
  if (-not $skip) {
    if ($p.mode -eq 'exact') { $pass = ($p.expected -contains $status) }
    elseif ($p.mode -eq 'allowed') { $pass = ($status -ne 400 -and $status -ne 401 -and $status -ne 403 -and $status -ne 0) }
  }
  $result = if ($skip) {'SKIP'} elseif ($pass) {'PASS'} else {'FAIL'}
  $rows += [pscustomobject]@{ id=$p.id; name=$p.name; method=$p.method; path=$path; status=$status; expected=($p.expected -join '|'); mode=$p.mode; result=$result }
}

($rows | ConvertTo-Json -Depth 5) | Out-File (Join-Path $runDir 'boundary-results.json') -Encoding utf8

$pass=@($rows|Where-Object{$_.result -eq 'PASS'}).Count
$fail=@($rows|Where-Object{$_.result -eq 'FAIL'}).Count
$skip=@($rows|Where-Object{$_.result -eq 'SKIP'}).Count

$md=@()
$md += "# Boundary (BVA) Evidence $stamp"
$md += ""
$md += "- BaseUrl: ``$BaseUrl``"
$md += "- PowerShell: $($PSVersionTable.PSVersion)"
$md += "- Time: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')"
$md += "- Task id dung cho comment/subtask: $taskId"
$md += "- Ket qua: PASS $pass / FAIL $fail / SKIP $skip (tong $($rows.Count))"
$md += ""
$md += "| ID | Ca | Method | Path | Status | Expected | Mode | Ket qua |"
$md += "| --- | --- | :-: | --- | :-: | :-: | :-: | :-: |"
foreach ($r in $rows) {
  $shortPath = $r.path; if ($shortPath.Length -gt 60) { $shortPath = $shortPath.Substring(0,57) + '...' }
  $md += "| $($r.id) | $($r.name) | $($r.method) | ``$shortPath`` | $($r.status) | $($r.expected) | $($r.mode) | $($r.result) |"
}
$md += ""
$md += "> Moi ca so status voi danh sach expected (mode exact). Ca invalid ky vong 400 chay o validation nen khong tao/sua du lieu; ca bien tren hop le (BND-21) phai tra 201/200. SKIP = chua co task id de kiem comment/subtask."
Write-Utf8 -Path (Join-Path $runDir 'README.md') -Lines $md

Write-Host ""
Write-Host "==== BOUNDARY DONE ===="
Write-Host "PASS $pass / FAIL $fail / SKIP $skip (tong $($rows.Count))"
Write-Host "Evidence: $runDir"
if ($fail -gt 0) { Write-Host "Co FAIL - xem README.md trong run." -ForegroundColor Yellow }
