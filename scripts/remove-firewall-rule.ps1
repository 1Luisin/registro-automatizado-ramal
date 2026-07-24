<#
.SYNOPSIS
Remove somente a regra de firewall gerenciada pelo SCMJF Telefonia.

.DESCRIPTION
Localiza a regra pelo nome interno e valida grupo e marcador de propriedade antes
de removê-la. É idempotente e aceita -WhatIf. Não remove regras por DisplayName.

.EXAMPLE
.\scripts\remove-firewall-rule.ps1 -WhatIf

.EXAMPLE
.\scripts\remove-firewall-rule.ps1
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
param(
    [ValidateNotNullOrEmpty()]
    [string] $RuleName = 'SCMJF-Telefonia-Eventos-Yealink'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ruleGroup = 'SCMJF Telefonia'
$ownershipMarker = 'Gerenciada pelo SCMJF Telefonia. Remova somente com remove-firewall-rule.ps1.'

function Test-IsAdministrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

Import-Module NetSecurity -ErrorAction Stop

$rule = Get-NetFirewallRule -Name $RuleName -ErrorAction SilentlyContinue
if ($null -eq $rule) {
    Write-Host "A regra '$RuleName' não existe. Nenhuma alteração foi necessária."
    return
}

if (@($rule).Count -ne 1) {
    throw "Foram encontradas várias regras com o nome interno '$RuleName'. Nenhuma foi removida."
}

if ($rule.Group -ne $ruleGroup -or $rule.Description -ne $ownershipMarker) {
    throw "A regra '$RuleName' não possui os marcadores do SCMJF Telefonia. Nenhuma regra foi removida."
}

if (-not $PSCmdlet.ShouldProcess("Firewall do Windows: $RuleName", 'Remover a regra de entrada do SCMJF Telefonia')) {
    return
}

if (-not (Test-IsAdministrator)) {
    throw 'A alteração do firewall exige administrador. Abra o PowerShell como administrador e execute novamente.'
}

Remove-NetFirewallRule -Name $RuleName
Write-Host "Regra removida: $RuleName"
Write-Host 'Banco, logs, backups e outras regras de firewall não foram alterados.'
