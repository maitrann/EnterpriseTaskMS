<#
.SYNOPSIS
  P2-01 probes: comment / mention / internal-note visibility cho ETMS API.
  Kiem chung tren Supabase that: internal-note che voi watcher/out-of-scope;
  mention user khong co quyen bi tu choi va KHONG cap quyen; reply sai visibility bi chan;
  scope-before-paging; boundary content. ASCII-only, Windows PowerShell 5.1 + PS7.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\qa\scripts\Run-Comments.ps1 -BaseUrl https://localhost:7154/api
#>
[CmdletBinding()]
param(
  [string]$BaseUrl='https://localhost:7154/api',
  [string]$OutRoot=''
)
$ErrorActionPreference='Stop'
$script:IsPS7=$PSVersionTable.PSVersion.Major -ge 7
$scriptDir=$PSScriptRoot
if(-not $scriptDir){$scriptDir=Split-Path -Parent $MyInvocation.MyCommand.Path}
if(-not $scriptDir){$scriptDir=(Get-Location).Path}
if(-not $OutRoot){$OutRoot=Join-Path $scriptDir '..\evidence\runs'}

if(-not $script:IsPS7){
  try{[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12}catch{}
  try{
    Add-Type @"
using System.Net;
public class QaCertBypassC { public static void Enable(){ ServicePointManager.ServerCertificateValidationCallback=delegate{return true;}; } }
"@
    [QaCertBypassC]::Enable()
  }catch{[Net.ServicePointManager]::ServerCertificateValidationCallback={$true}}
}

$stamp=Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir=Join-Path $OutRoot "comments-$stamp"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
function Write-Utf8{param([string]$Path,[string[]]$Lines)[System.IO.File]::WriteAllText($Path,($Lines -join "`n"),(New-Object System.Text.UTF8Encoding($true)))}

function Invoke-Api{
  param([string]$Method,[string]$Uri,[string]$Token,$Body)
  $headers=@{}; if($Token){$headers['Authorization']="Bearer $Token"}
  $p=@{Method=$Method;Uri=$Uri;Headers=$headers;UseBasicParsing=$true}
  if($null -ne $Body){$p['ContentType']='application/json';$p['Body']=($Body|ConvertTo-Json -Depth 6)}
  if($script:IsPS7){$p['SkipCertificateCheck']=$true;$p['SkipHttpErrorCheck']=$true}
  try{$r=Invoke-WebRequest @p;return @{status=[int]$r.StatusCode;content=[string]$r.Content}}
  catch{
    $resp=$_.Exception.Response
    if($resp -and $resp.StatusCode){$code=[int]$resp.StatusCode;$b=''
      try{$sr=New-Object System.IO.StreamReader($resp.GetResponseStream());$b=$sr.ReadToEnd()}catch{}
      return @{status=$code;content=$b}}
    return @{status=0;content=$_.Exception.Message}
  }
}
function Login{
  param([string]$Email,[string]$Pwd)
  $r=Invoke-Api 'POST' "$BaseUrl/auth/login" $null @{email=$Email;password=$Pwd}
  if($r.status -ne 200){Write-Host "Login fail $Email ($($r.status))" -ForegroundColor Red; return $null}
  $j=$r.content|ConvertFrom-Json
  return @{token=$j.accessToken; id=$j.user.id; email=$Email}
}

# --- Tai khoan: local/env only ---
. (Join-Path $scriptDir 'Get-QaAccounts.ps1')
$qaAccount=Get-QaAccount 'admin'
$admin=Login $qaAccount.email $qaAccount.pwd
$qaAccount=Get-QaAccount 'empIt'
$empIt=Login $qaAccount.email $qaAccount.pwd
$qaAccount=Get-QaAccount 'watcher'
$watcher=Login $qaAccount.email $qaAccount.pwd
$qaAccount=Get-QaAccount 'mgrIt'
$mgrIt=Login $qaAccount.email $qaAccount.pwd
$qaAccount=Get-QaAccount 'mgrHr'
$mgrHr=Login $qaAccount.email $qaAccount.pwd
$qaAccount=Get-QaAccount 'empHr'
$empHr=Login $qaAccount.email $qaAccount.pwd
if(-not $admin -or -not $empIt -or -not $watcher){Write-Host "Thieu tai khoan bat buoc. Dung." -ForegroundColor Red; exit 1}

# --- Phong IT ---
$itDept=1
$depRes=Invoke-Api 'GET' "$BaseUrl/departments" $admin.token $null
if($depRes.status -eq 200){$deps=$depRes.content|ConvertFrom-Json; $it=$deps|Where-Object{("$($_.code)").ToUpper() -eq 'IT'}|Select-Object -First 1; if($it){$itDept=$it.id}}

# --- Task QA moi: assignee=empIt, watcher=watcher ---
$taskBody=@{title=("QA-P201-"+$stamp); departmentId=$itDept; assigneeId=$empIt.id; watcherIds=@($watcher.id); taskType='feature'; priorityId=2; dueDate='2026-12-31'}
$tc=Invoke-Api 'POST' "$BaseUrl/tasks" $admin.token $taskBody
if($tc.status -lt 200 -or $tc.status -ge 300){Write-Host "Tao task that bai ($($tc.status)): $($tc.content)" -ForegroundColor Red; exit 1}
$taskId=($tc.content|ConvertFrom-Json).id
$cmUrl="$BaseUrl/tasks/$taskId/comments"

# --- Seed 1 public + 1 internal (admin) ---
$pub=Invoke-Api 'POST' $cmUrl $admin.token @{content='PUB public comment';isInternal=$false}
$int=Invoke-Api 'POST' $cmUrl $admin.token @{content='INT internal note';isInternal=$true}
$intId=if($int.status -ge 200 -and $int.status -lt 300){($int.content|ConvertFrom-Json).id}else{$null}

$script:rows=@()
function Check{param($id,$desc,$cond,$detail='')
  $res=if($cond){'PASS'}else{'FAIL'}
  $script:rows+=[pscustomobject]@{id=$id;desc=$desc;result=$res;detail=$detail}
}
function GetComments{param($tok) return Invoke-Api 'GET' ("$($cmUrl)?page=1&pageSize=50") $tok $null}

Check 'CMT-01' 'Admin tao public + internal comment -> 201/201' (($pub.status -ge 200 -and $pub.status -lt 300) -and ($int.status -ge 200 -and $int.status -lt 300)) "pub=$($pub.status) int=$($int.status)"

$r=GetComments $empIt.token; $j=if($r.status -eq 200){$r.content|ConvertFrom-Json}else{$null}
Check 'CMT-02' 'Primary assignee (empIt): thay ca 2, canWriteInternal=true' ($r.status -eq 200 -and $j -and [int]$j.total -eq 2 -and $j.canWriteInternal) "status=$($r.status) total=$($j.total) cwi=$($j.canWriteInternal)"

$r=GetComments $watcher.token; $j=if($r.status -eq 200){$r.content|ConvertFrom-Json}else{$null}
$noInt=($j -ne $null) -and (@($j.items|Where-Object{$_.isInternal}).Count -eq 0)
Check 'CMT-03' 'Watcher: chi thay public (total=1), khong thay internal, canWriteInternal=false' ($r.status -eq 200 -and $j -and [int]$j.total -eq 1 -and $noInt -and (-not $j.canWriteInternal)) "status=$($r.status) total=$($j.total) cwi=$($j.canWriteInternal)"

$r=GetComments $mgrIt.token; $j=if($r.status -eq 200){$r.content|ConvertFrom-Json}else{$null}
Check 'CMT-04' 'Manager IT (in-scope): thay ca 2' ($r.status -eq 200 -and $j -and [int]$j.total -eq 2) "status=$($r.status) total=$($j.total)"

$r=GetComments $mgrHr.token
Check 'CMT-05' 'Manager HR (out-of-scope): 404' ($r.status -eq 404) "status=$($r.status)"

$r=GetComments $empHr.token
Check 'CMT-06' 'Employee HR (unrelated): 404' ($r.status -eq 404) "status=$($r.status)"

$r=Invoke-Api 'POST' $cmUrl $watcher.token @{content='watcher internal attempt';isInternal=$true}
Check 'CMT-07' 'Watcher POST internal -> 403' ($r.status -eq 403) "status=$($r.status)"

$r=Invoke-Api 'POST' $cmUrl $empHr.token @{content='empHr attempt';isInternal=$false}
Check 'CMT-08' 'Employee HR POST comment (khong co quyen task) -> 404' ($r.status -eq 404) "status=$($r.status)"

$r=Invoke-Api 'POST' $cmUrl $admin.token @{content='mention ineligible';isInternal=$true;mentionedUserIds=@($empHr.id)}
Check 'CMT-09' 'Mention user khong co quyen (empHr) -> 409' ($r.status -eq 409) "status=$($r.status)"

$r=GetComments $empHr.token
Check 'CMT-10' 'Sau mention, empHr van 404 (mention KHONG cap quyen)' ($r.status -eq 404) "status=$($r.status)"

$r=Invoke-Api 'POST' $cmUrl $admin.token @{content='mention eligible';isInternal=$false;mentionedUserIds=@($empIt.id)}
Check 'CMT-11' 'Mention user co quyen (empIt) -> 201' ($r.status -ge 200 -and $r.status -lt 300) "status=$($r.status)"

if($intId){
  $r=Invoke-Api 'POST' $cmUrl $admin.token @{content='reply wrong visibility';isInternal=$false;parentCommentId=$intId}
  Check 'CMT-12' 'Reply sai visibility (public reply len internal) -> 409' ($r.status -eq 409) "status=$($r.status)"
}else{Check 'CMT-12' 'Reply sai visibility' $false 'khong co intId'}

$rc=Invoke-Api 'GET' ("$cmUrl/mention-candidates?isInternal=true&page=1&pageSize=100") $admin.token $null
$jc=if($rc.status -eq 200){$rc.content|ConvertFrom-Json}else{$null}
$wInInt=($jc -ne $null) -and (@($jc.items|Where-Object{$_.id -eq $watcher.id}).Count -gt 0)
$rc2=Invoke-Api 'GET' ("$cmUrl/mention-candidates?isInternal=false&page=1&pageSize=100") $admin.token $null
$jc2=if($rc2.status -eq 200){$rc2.content|ConvertFrom-Json}else{$null}
$wInPub=($jc2 -ne $null) -and (@($jc2.items|Where-Object{$_.id -eq $watcher.id}).Count -gt 0)
Check 'CMT-13' 'Mention picker: internal LOAI watcher, public CO watcher' ($rc.status -eq 200 -and $rc2.status -eq 200 -and (-not $wInInt) -and $wInPub) "int=$($rc.status) pub=$($rc2.status) wInInt=$wInInt wInPub=$wInPub"

Invoke-Api 'POST' $cmUrl $admin.token @{content='PUB2';isInternal=$false} | Out-Null
Invoke-Api 'POST' $cmUrl $admin.token @{content='PUB3';isInternal=$false} | Out-Null
Invoke-Api 'POST' $cmUrl $admin.token @{content='INT2';isInternal=$true} | Out-Null
$r=GetComments $watcher.token; $j=if($r.status -eq 200){$r.content|ConvertFrom-Json}else{$null}
$pubItems=@($j.items|Where-Object{-not $_.isInternal}).Count
$onlyPublic=($j -ne $null) -and (@($j.items|Where-Object{$_.isInternal}).Count -eq 0)
Check 'CMT-14' 'Scope-before-paging: watcher total chi dem public, khong lo internal' ($r.status -eq 200 -and $onlyPublic -and [int]$j.total -eq $pubItems) "total=$($j.total) pubItems=$pubItems"

$rEmpty=Invoke-Api 'POST' $cmUrl $admin.token @{content='';isInternal=$false}
$big=('a'*10001)
$rBig=Invoke-Api 'POST' $cmUrl $admin.token @{content=$big;isInternal=$false}
Check 'CMT-15' 'Boundary content rong + >10000 -> 400/400' ($rEmpty.status -eq 400 -and $rBig.status -eq 400) "empty=$($rEmpty.status) big=$($rBig.status)"

# --- Ket qua ---
($script:rows|ConvertTo-Json -Depth 5)|Out-File (Join-Path $runDir 'comment-results.json') -Encoding utf8
$pass=@($script:rows|Where-Object{$_.result -eq 'PASS'}).Count
$fail=@($script:rows|Where-Object{$_.result -eq 'FAIL'}).Count
$md=@()
$md+="# P2-01 Comments/Mention/Visibility Evidence $stamp"
$md+=""
$md+="- BaseUrl: ``$BaseUrl``"
$md+="- PowerShell: $($PSVersionTable.PSVersion)"
$md+="- Task QA: $taskId"
$md+="- Ket qua: PASS $pass / FAIL $fail (tong $($script:rows.Count))"
$md+=""
$md+="| ID | Mo ta | Ket qua | Chi tiet |"
$md+="| --- | --- | :-: | --- |"
foreach($r in $script:rows){$md+="| $($r.id) | $($r.desc) | $($r.result) | $($r.detail) |"}
$md+=""
$md+="> Task QA-P201-* se duoc don bang teardown (khop 'QA-%'). Comment la immutable (khong xoa duoc qua API)."
Write-Utf8 (Join-Path $runDir 'README.md') $md

Write-Host ""
Write-Host "==== P2-01 COMMENTS DONE ===="
Write-Host "PASS $pass / FAIL $fail (tong $($script:rows.Count))"
Write-Host "Evidence: $runDir"
if($fail -gt 0){Write-Host "Co FAIL - xem README.md trong run." -ForegroundColor Yellow}
