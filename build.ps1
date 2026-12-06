param([string]$Version = '3.1.0.0', [string]$Output = 'out')
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw 'Version must have four numeric components.' }
$original = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AssemblyInfo.cs'))
try {
    $updated = [regex]::Replace($original, 'AssemblyFileVersion\("[^"]+"\)', ('AssemblyFileVersion("' + $Version + '")'))
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'AssemblyInfo.cs'), $updated)
    dotnet build (Join-Path $PSScriptRoot 'SlicerProfileManager.csproj') --configuration Release --output $Output
    if ($LASTEXITCODE -ne 0) { throw 'Windows executable build failed.' }
} finally {
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'AssemblyInfo.cs'), $original)
}
