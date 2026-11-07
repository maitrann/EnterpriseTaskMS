# Shared local-only credentials for QA runners; never emit passwords to logs.
function Get-QaAccounts {
  param([switch]$AllowMissingPasswords)
  $qaRoot = Split-Path -Parent $PSScriptRoot
  $defaults = Get-Content -LiteralPath (Join-Path $qaRoot 'accounts.example.json') -Raw -Encoding UTF8 | ConvertFrom-Json
  $localPath = if ($env:ETMS_QA_ACCOUNTS_FILE) { $env:ETMS_QA_ACCOUNTS_FILE } else { Join-Path $qaRoot 'accounts.local.json' }
  $local = $null
  if (Test-Path -LiteralPath $localPath) {
    try { $local = Get-Content -LiteralPath $localPath -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { throw 'Cannot read local QA account configuration.' }
  }
  foreach ($property in $defaults.PSObject.Properties) {
    $key = $property.Name
    $entry = $property.Value
    $override = if ($local) { $local.PSObject.Properties[$key].Value } else { $null }
    $emailEnv = [Environment]::GetEnvironmentVariable('ETMS_QA_' + $key.ToUpperInvariant() + '_EMAIL')
    $passwordEnv = [Environment]::GetEnvironmentVariable('ETMS_QA_' + $key.ToUpperInvariant() + '_PASSWORD')
    $email = if ($emailEnv) { $emailEnv } elseif ($override.email) { $override.email } else { $entry.email }
    $password = if ($passwordEnv) { $passwordEnv } elseif ($override.pwd) { $override.pwd } else { '' }
    if (-not $AllowMissingPasswords -and -not $password) { throw "Configure qa/accounts.local.json or ETMS_QA_$($key.ToUpperInvariant())_PASSWORD for $key." }
    [pscustomobject]@{ key=$key; email=$email; pwd=$password; role=$entry.role }
  }
}
function Get-QaAccount {
  param([Parameter(Mandatory)][string]$Key)
  $account = @(Get-QaAccounts -AllowMissingPasswords | Where-Object { $_.key -eq $Key })
  if ($account.Count -ne 1 -or -not $account[0].pwd) { throw "Missing local QA credentials for $Key. Configure qa/accounts.local.json or the matching ETMS_QA_*_PASSWORD variable." }
  return $account[0]
}
