<#
.SYNOPSIS
Cria a regra de entrada do SCMJF Telefonia no Firewall do Windows.

.DESCRIPTION
Cria uma regra TCP restrita aos IPs exatos informados e aos perfis Domain/Private.
O script é idempotente, não substitui uma regra divergente e exige elevação apenas
quando uma alteração será aplicada. Use -WhatIf antes da execução elevada.

.PARAMETER LocalPort
Porta TCP local do receptor. O padrão é 8088.

.PARAMETER RemoteAddress
Um ou mais endereços IPv4 exatos dos telefones. Faixas e Any são recusados.

.PARAMETER Profile
Perfis permitidos. Somente Domain e Private são aceitos.

.EXAMPLE
.\scripts\configure-firewall.ps1 -WhatIf

.EXAMPLE
.\scripts\configure-firewall.ps1 -LocalPort 8088 -RemoteAddress 172.18.93.168
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
param(
    [ValidateRange(1, 65535)]
    [int] $LocalPort = 8088,

    [ValidateNotNullOrEmpty()]
    [string[]] $RemoteAddress = @('172.18.93.168'),

    [ValidateSet('Domain', 'Private')]
    [string[]] $Profile = @('Domain', 'Private'),

    [ValidateNotNullOrEmpty()]
    [string] $DisplayName = 'SCMJF Telefonia - Eventos Yealink',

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

function Compare-StringSet {
    param(
        [string[]] $Left,
        [string[]] $Right
    )

    $normalizedLeft = @($Left | ForEach-Object { $_.ToString().Trim().ToLowerInvariant() } | Sort-Object -Unique)
    $normalizedRight = @($Right | ForEach-Object { $_.ToString().Trim().ToLowerInvariant() } | Sort-Object -Unique)
    return @((Compare-Object -ReferenceObject $normalizedLeft -DifferenceObject $normalizedRight)).Count -eq 0
}

Import-Module NetSecurity -ErrorAction Stop

$validatedRemoteAddresses = @()
foreach ($candidate in $RemoteAddress) {
    $parsedAddress = $null
    if (-not [System.Net.IPAddress]::TryParse($candidate.Trim(), [ref] $parsedAddress) -or
        $parsedAddress.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork) {
        throw "Endereço remoto inválido: '$candidate'. Informe um IPv4 exato; faixas, nomes e Any não são aceitos."
    }

    $validatedRemoteAddresses += $parsedAddress.ToString()
}
$validatedRemoteAddresses = @($validatedRemoteAddresses | Sort-Object -Unique)
$validatedProfiles = @($Profile | Sort-Object -Unique)

$existingRule = Get-NetFirewallRule -Name $RuleName -ErrorAction SilentlyContinue
if ($null -ne $existingRule) {
    if (@($existingRule).Count -ne 1) {
        throw "Foram encontradas várias regras com o nome interno '$RuleName'. Corrija-as manualmente antes de continuar."
    }

    if ($existingRule.Group -ne $ruleGroup -or $existingRule.Description -ne $ownershipMarker) {
        throw "A regra '$RuleName' existe, mas não possui os marcadores do SCMJF Telefonia. Nenhuma alteração foi feita."
    }

    $portFilter = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $existingRule
    $addressFilter = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $existingRule
    $actualProfiles = @(($existingRule.Profile.ToString() -split ',') | ForEach-Object { $_.Trim() })
    $protocolIsTcp = $portFilter.Protocol.ToString() -in @('TCP', '6')
    $configurationMatches =
        $existingRule.Enabled.ToString() -eq 'True' -and
        $existingRule.Direction.ToString() -eq 'Inbound' -and
        $existingRule.Action.ToString() -eq 'Allow' -and
        $protocolIsTcp -and
        $portFilter.LocalPort.ToString() -eq $LocalPort.ToString() -and
        (Compare-StringSet -Left @($addressFilter.RemoteAddress) -Right $validatedRemoteAddresses) -and
        (Compare-StringSet -Left $actualProfiles -Right $validatedProfiles)

    if ($configurationMatches) {
        Write-Host "A regra '$DisplayName' já existe com a configuração solicitada. Nenhuma alteração foi necessária."
        return
    }

    throw "A regra gerenciada '$RuleName' já existe com configuração diferente. Use remove-firewall-rule.ps1, revise a mudança e crie-a novamente. Nenhuma alteração foi feita."
}

$description = "TCP/$LocalPort; perfis $($validatedProfiles -join ','); origens $($validatedRemoteAddresses -join ',')."
if (-not $PSCmdlet.ShouldProcess("Firewall do Windows: $RuleName", "Permitir $description")) {
    return
}

if (-not (Test-IsAdministrator)) {
    throw 'A alteração do firewall exige administrador. Abra o PowerShell como administrador e execute novamente.'
}

New-NetFirewallRule `
    -Name $RuleName `
    -DisplayName $DisplayName `
    -Description $ownershipMarker `
    -Group $ruleGroup `
    -Direction Inbound `
    -Action Allow `
    -Enabled True `
    -Protocol TCP `
    -LocalPort $LocalPort `
    -Profile $validatedProfiles `
    -RemoteAddress $validatedRemoteAddresses | Out-Null

Write-Host "Regra criada: $DisplayName"
Write-Host "Porta TCP local: $LocalPort"
Write-Host "Perfis: $($validatedProfiles -join ', ')"
Write-Host "IPs remotos: $($validatedRemoteAddresses -join ', ')"
