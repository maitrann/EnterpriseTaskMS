<#
.SYNOPSIS
  Lấy JWT access token của một tài khoản ETMS để dùng cho các lệnh curl/REST thủ công.
.EXAMPLE
  $t = ./Get-AuthToken.ps1 -BaseUrl https://localhost:7154/api -Email qa.admin@etms.local -Password $env:ETMS_QA_ADMIN_PASSWORD
  curl -k -H "Authorization: Bearer $t" https://localhost:7154/api/tasks
.NOTES
  Yêu cầu PowerShell 7 (pwsh) cho -SkipCertificateCheck.
#>
[CmdletBinding()]
param(
  [string]$BaseUrl = 'https://localhost:7154/api',
  [Parameter(Mandatory)][string]$Email,
  [Parameter(Mandatory)][string]$Password
)

$body = @{ email = $Email; password = $Password } | ConvertTo-Json
$resp = Invoke-RestMethod -Method Post -Uri "$BaseUrl/auth/login" `
  -ContentType 'application/json' -Body $body -SkipCertificateCheck
if (-not $resp.accessToken) { throw "Login thất bại cho $Email" }
Write-Verbose "Role: $($resp.user.role)"
return $resp.accessToken
