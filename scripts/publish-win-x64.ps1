<#
.SYNOPSIS
Publica o SCMJF Telefonia para Windows x64.

.DESCRIPTION
Executa dotnet publish como Release, win-x64, self-contained e single-file por
padrão. A pasta de saída é substituída para impedir que arquivos obsoletos de
uma publicação anterior entrem no pacote. Use -WhatIf para exibir a operação
sem alterar a saída nem executar o SDK.

.PARAMETER Configuration
Configuração MSBuild. O padrão é Release.

.PARAMETER Runtime
Runtime Identifier de destino. O padrão suportado é win-x64.

.PARAMETER ProjectPath
Caminho absoluto ou relativo à raiz do repositório para o projeto WPF.

.PARAMETER OutputPath
Caminho absoluto ou relativo à raiz do repositório para a publicação.

.PARAMETER AppVersion
Versão numérica gravada no produto, assembly e arquivo executável. Use o mesmo
valor ao compilar o instalador.

.PARAMETER NoRestore
Encaminha --no-restore ao dotnet publish.

.PARAMETER FrameworkDependent
Gera publicação dependente do runtime em vez de self-contained. Esta opção não
é indicada para o pacote de distribuição oficial.

.PARAMETER DisableSingleFile
Desabilita PublishSingleFile. Use somente para diagnóstico de compatibilidade.

.EXAMPLE
.\scripts\publish-win-x64.ps1

.EXAMPLE
.\scripts\publish-win-x64.ps1 -WhatIf
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Low')]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [ValidatePattern('^win-(x64|arm64)$')]
    [string] $Runtime = 'win-x64',

    [ValidateNotNullOrEmpty()]
    [string] $ProjectPath = 'src\SCMJF.Telefonia.App\SCMJF.Telefonia.App.csproj',

    [ValidateNotNullOrEmpty()]
    [string] $OutputPath = 'artifacts\publish\win-x64',

    [ValidatePattern('^\d+\.\d+\.\d+(\.\d+)?$')]
    [string] $AppVersion = '1.0.0',

    [switch] $NoRestore,
    [switch] $FrameworkDependent,
    [switch] $DisableSingleFile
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

function Assert-SafeOutputPath {
    param(
        [Parameter(Mandatory = $true)]
        [string] $OutputFullPath,

        [Parameter(Mandatory = $true)]
        [string] $RepositoryRoot,

        [Parameter(Mandatory = $true)]
        [string] $ProjectFullPath
    )

    $comparison = [StringComparison]::OrdinalIgnoreCase
    $pathRoot = [System.IO.Path]::GetPathRoot($OutputFullPath)
    if ($OutputFullPath.Equals($pathRoot, $comparison) -or $OutputFullPath.Equals($RepositoryRoot, $comparison)) {
        throw "A pasta de publicação não pode ser a raiz do volume nem a raiz do repositório: $OutputFullPath"
    }

    $outputPrefix = $OutputFullPath.TrimEnd([System.IO.Path]::DirectorySeparatorChar, [System.IO.Path]::AltDirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
    if ($ProjectFullPath.StartsWith($outputPrefix, $comparison)) {
        throw "A pasta de publicação não pode conter o projeto-fonte: $OutputFullPath"
    }
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path -Path $PSScriptRoot -ChildPath '..'))
$projectFullPath = Resolve-RepositoryPath -Path $ProjectPath -RepositoryRoot $repositoryRoot
$outputFullPath = Resolve-RepositoryPath -Path $OutputPath -RepositoryRoot $repositoryRoot
$fileVersion = ConvertTo-FourPartVersion -Version $AppVersion

Assert-SafeOutputPath -OutputFullPath $outputFullPath -RepositoryRoot $repositoryRoot -ProjectFullPath $projectFullPath

if (-not (Test-Path -LiteralPath $projectFullPath -PathType Leaf)) {
    throw "Projeto não encontrado: $projectFullPath"
}

$dotnetCommand = Get-Command -Name 'dotnet' -CommandType Application -ErrorAction SilentlyContinue |
    Select-Object -First 1
if ($null -eq $dotnetCommand) {
    throw 'SDK .NET não encontrado no PATH. Instale o SDK .NET 10 por um canal aprovado.'
}

$selfContained = -not $FrameworkDependent.IsPresent
$singleFile = -not $DisableSingleFile.IsPresent
$arguments = @(
    'publish'
    $projectFullPath
    '--configuration', $Configuration
    '--runtime', $Runtime
    '--self-contained', $selfContained.ToString().ToLowerInvariant()
    '--output', $outputFullPath
    ('-p:PublishSingleFile=' + $singleFile.ToString().ToLowerInvariant())
    '-p:IncludeNativeLibrariesForSelfExtract=true'
    ('-p:Version=' + $AppVersion)
    ('-p:AssemblyVersion=' + $fileVersion)
    ('-p:FileVersion=' + $fileVersion)
    ('-p:InformationalVersion=' + $AppVersion)
    '-p:IncludeSourceRevisionInInformationalVersion=false'
    '-p:DebugType=None'
    '-p:DebugSymbols=false'
)

if ($NoRestore.IsPresent) {
    $arguments += '--no-restore'
}

$operation = "Substituir a saída e executar dotnet $($arguments -join ' ')"
if (-not $PSCmdlet.ShouldProcess($outputFullPath, $operation)) {
    return
}

if (Test-Path -LiteralPath $outputFullPath) {
    Write-Host "Removendo publicação anterior de '$outputFullPath'..."
    Remove-Item -LiteralPath $outputFullPath -Recurse -Force
}

Write-Host "Publicando SCMJF Telefonia $AppVersion em '$outputFullPath'..."
& $dotnetCommand.Source @arguments
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish terminou com código $LASTEXITCODE. A saída anterior contém os detalhes."
}

$expectedExecutable = Join-Path -Path $outputFullPath -ChildPath 'SCMJF.Telefonia.exe'
if (-not (Test-Path -LiteralPath $expectedExecutable -PathType Leaf)) {
    throw "A publicação terminou sem o executável esperado: $expectedExecutable"
}

$publishedFileVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($expectedExecutable).FileVersion
if ($publishedFileVersion -ne $fileVersion) {
    throw "O executável foi publicado com versão '$publishedFileVersion', mas era esperada '$fileVersion'."
}

$publishedSymbols = @(Get-ChildItem -LiteralPath $outputFullPath -Filter '*.pdb' -File -Recurse)
if ($publishedSymbols.Count -gt 0) {
    throw "A publicação operacional contém símbolos PDB inesperados: $($publishedSymbols.FullName -join ', ')"
}

$checksumPath = Join-Path -Path $outputFullPath -ChildPath 'SHA256SUMS.txt'
$checksum = (Get-FileHash -LiteralPath $expectedExecutable -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText(
    $checksumPath,
    "$checksum *SCMJF.Telefonia.exe$([Environment]::NewLine)",
    [System.Text.Encoding]::ASCII)

Write-Host "Publicação concluída: $expectedExecutable"
Write-Host "Versão do executável: $publishedFileVersion"
Write-Host "Checksum SHA-256: $checksumPath"
Write-Host 'Distribua a pasta completa quando houver arquivos auxiliares ao lado do executável.'
