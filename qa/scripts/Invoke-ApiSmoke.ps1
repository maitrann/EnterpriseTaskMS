<#
.SYNOPSIS
  Stable entry point for the QA RBAC smoke runner. Credentials are local/env only.
#>
[CmdletBinding()]
param([string]$BaseUrl='https://localhost:7154/api',[string]$OutRoot='')
& (Join-Path $PSScriptRoot 'Run-Smoke.ps1') @PSBoundParameters
