<#
.SYNOPSIS
Compila o instalador Inno Setup do SCMJF Telefonia.

.DESCRIPTION
Localiza o ISCC.exe, valida a publicação e compila o arquivo .iss. O script não
instala o Inno Setup e não baixa dependências. Use -PublishFirst para executar a
publicação antes do instalador e -WhatIf para visualizar as operações.

.PARAMETER AppVersion
Versão numérica no formato 1.2.3 ou 1.2.3.4.

.PARAMETER IsccPath
Caminho explícito para ISCC.exe. Quando omitido, procura no PATH e nos diretórios
padrão do Inno Setup 6.

.PARAMETER PublishPath
Pasta absoluta ou relativa à raiz que contém SCMJF.Telefonia.exe.

.PARAMETER OutputPath
Pasta absoluta ou relativa à raiz para SCMJF-Telefonia-Setup.exe.

.PARAMETER PublishFirst
Executa scripts/publish-win-x64.ps1 antes de compilar.

.PARAMETER SkipWhenUnavailable
Retorna sem erro quando ISCC.exe não estiver instalado. Útil em CI que apenas
valida restore/build/test/publish.

.EXAMPLE
.\scripts\build-installer.ps1 -AppVersion 1.0.0 -PublishFirst
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Low')]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(\.\d+)?$')]
    [string] $AppVersion = '1.0.0',

    [string] $IsccPath,

    [ValidateNotNullOrEmpty()]
    [string] $PublishPath = 'artifacts\publish\win-x64',

    [ValidateNotNullOrEmpty()]
    [string] $OutputPath = 'artifacts\installer',

    [switch] $PublishFirst,
    [switch] $SkipWhenUnavailable
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-RepositoryPath {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Path,

        [Parameter(Mandatory = $true)]
        [string] $RepositoryRoot
    )

    if ([System.IO.Path]::IsPathRooted($Path)) {
        return [System.IO.Path]::GetFullPath($Path)
    }

    return [System.IO.Path]::GetFullPath((Join-Path -Path $RepositoryRoot -ChildPath $Path))
}

function ConvertTo-FourPartVersion {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Version
    )

    $parts = @($Version.Split('.') | ForEach-Object { [int]::Parse($_, [Globalization.CultureInfo]::InvariantCulture) })
    if ($parts.Count -eq 3) {
        $parts += 0
    }

    if (@($parts | Where-Object { $_ -lt 0 -or $_ -gt 65535 }).Count -gt 0) {
        throw "Cada componente da versão deve estar entre 0 e 65535: $Version"
    }

    return ($parts -join '.')
}

function Find-InnoCompiler {
    param([string] $ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        $resolvedExplicitPath = [System.IO.Path]::GetFullPath($ExplicitPath)
        if (-not (Test-Path -LiteralPath $resolvedExplicitPath -PathType Leaf)) {
            throw "ISCC.exe não encontrado no caminho informado: $resolvedExplicitPath"
        }

        return $resolvedExplicitPath
    }

    $pathCommand = Get-Command -Name 'ISCC.exe' -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($null -ne $pathCommand) {
        return $pathCommand.Source
    }

    $candidates = @()
    if (-not [string]::IsNullOrWhiteSpace(${env:ProgramFiles(x86)})) {
        $candidates += Join-Path -Path ${env:ProgramFiles(x86)} -ChildPath 'Inno Setup 6\ISCC.exe'
    }
    if (-not [string]::IsNullOrWhiteSpace($env:ProgramFiles)) {
        $candidates += Join-Path -Path $env:ProgramFiles -ChildPath 'Inno Setup 6\ISCC.exe'
    }

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return [System.IO.Path]::GetFullPath($candidate)
        }
    }

    return $null
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path -Path $PSScriptRoot -ChildPath '..'))
$publishFullPath = Resolve-RepositoryPath -Path $PublishPath -RepositoryRoot $repositoryRoot
$outputFullPath = Resolve-RepositoryPath -Path $OutputPath -RepositoryRoot $repositoryRoot
$installerScript = Join-Path -Path $repositoryRoot -ChildPath 'installer\SCMJF-Telefonia.iss'
$publishScript = Join-Path -Path $PSScriptRoot -ChildPath 'publish-win-x64.ps1'
$expectedFileVersion = ConvertTo-FourPartVersion -Version $AppVersion

if (-not (Test-Path -LiteralPath $installerScript -PathType Leaf)) {
    throw "Projeto do instalador não encontrado: $installerScript"
}

if ($PublishFirst.IsPresent) {
    if (-not $PSCmdlet.ShouldProcess($publishFullPath, 'Publicar o aplicativo antes de compilar o instalador')) {
        return
    }

    & $publishScript -OutputPath $publishFullPath -AppVersion $AppVersion
}

$publishedExecutable = Join-Path -Path $publishFullPath -ChildPath 'SCMJF.Telefonia.exe'
if (-not (Test-Path -LiteralPath $publishedExecutable -PathType Leaf)) {
    throw "Executável publicado não encontrado: $publishedExecutable. Execute scripts\publish-win-x64.ps1 primeiro."
}

$publishedFileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($publishedExecutable).FileVersion
if ($publishedFileVersion -ne $expectedFileVersion) {
    throw "A versão do executável publicado é '$publishedFileVersion', mas o instalador solicitado é '$expectedFileVersion'. Publique novamente com -AppVersion $AppVersion."
}

$compiler = Find-InnoCompiler -ExplicitPath $IsccPath
if ($null -eq $compiler) {
    $message = 'Inno Setup 6 (ISCC.exe) não foi encontrado. Instale-o por um canal aprovado ou informe -IsccPath.'
    if ($SkipWhenUnavailable.IsPresent) {
        Write-Warning $message
        return
    }

    throw $message
}

$arguments = @(
    "/DMyAppVersion=$AppVersion"
    "/DPublishDir=$publishFullPath"
    "/DOutputDir=$outputFullPath"
    $installerScript
)

if (-not $PSCmdlet.ShouldProcess($outputFullPath, "Compilar $installerScript com $compiler")) {
    return
}

Write-Host "Compilando instalador versão $AppVersion..."
$expectedInstaller = Join-Path -Path $outputFullPath -ChildPath 'SCMJF-Telefonia-Setup.exe'
if (Test-Path -LiteralPath $expectedInstaller -PathType Leaf) {
    Remove-Item -LiteralPath $expectedInstaller -Force
}

& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe terminou com código $LASTEXITCODE. A saída anterior contém os detalhes."
}

if (-not (Test-Path -LiteralPath $expectedInstaller -PathType Leaf)) {
    throw "A compilação terminou sem o instalador esperado: $expectedInstaller"
}

$installerFileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($expectedInstaller).FileVersion
if ($installerFileVersion -ne $expectedFileVersion) {
    throw "O instalador foi gerado com versão '$installerFileVersion', mas era esperada '$expectedFileVersion'."
}

Write-Host "Instalador concluído: $expectedInstaller"
Write-Host "Versão coerente entre aplicativo e instalador: $expectedFileVersion"
Write-Warning 'O instalador não possui assinatura digital. Aplique assinatura institucional antes da distribuição, quando disponível.'
