# Publishes Canopy with Native AOT and builds the Windows installer. Needs Inno Setup 6. Usage: setup.ps1 VERSION OUTPUT_DIR
param(
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Output
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$project = Split-Path $PSScriptRoot
$source = Join-Path $project 'bin/Windows'
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)

if (Test-Path $source) {
    Remove-Item $source -Recurse
}

dotnet publish $project -c Release -r win-x64 -o $source --nologo -v q "-p:Version=$Version"
Remove-Item (Join-Path $source '*.pdb')

$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
$arguments = @('/Qp', "/DVersion=$Version", "/DSource=$source", "/DOutput=$Output")

if ($Version.EndsWith('-dev')) {
    $arguments += '/DDevelopment'
}

& $compiler @arguments (Join-Path $PSScriptRoot 'setup.iss')
