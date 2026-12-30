# Verify or restore the exact unluac release used by the application.
[CmdletBinding()]
param([string] $ToolsDirectory = (Join-Path $PSScriptRoot 'LuaTools'))
$ErrorActionPreference = 'Stop'
$taskExpectedHash = '98be0fa84ac73ca66dce2842a2e4512226f4c611b6500dc96415571fc5538fcc'
$taskSourceUrl = 'https://downloads.sourceforge.net/project/unluac/Unstable/unluac_2025_12_23.jar'
$taskDestination = Join-Path ([IO.Path]::GetFullPath($ToolsDirectory)) 'unluac.jar'
function Test-RecoveryJar([string] $Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $taskExpectedHash) { return $false }
    $taskArchive = [IO.Compression.ZipFile]::OpenRead($Path)
    try { return $null -ne $taskArchive.GetEntry('unluac/Main.class') }
    finally { $taskArchive.Dispose() }
}
if (Test-RecoveryJar $taskDestination) {
    Write-Output 'unluac 1.2.3.569 verified; no download needed.'
    exit 0
}
New-Item -ItemType Directory -Path $ToolsDirectory -Force | Out-Null
$taskPartial = $taskDestination + '.' + [Guid]::NewGuid().ToString('N') + '.download'
try {
    Invoke-WebRequest -Uri $taskSourceUrl -OutFile $taskPartial -TimeoutSec 120 -MaximumRedirection 5
    if (!(Test-RecoveryJar $taskPartial)) { throw 'SHA-256 verification failed. Nothing was installed.' }
    Move-Item -LiteralPath $taskPartial -Destination $taskDestination -Force
    Write-Output 'Installed and verified unluac 1.2.3.569.'
}
finally {
    if (Test-Path -LiteralPath $taskPartial) { Remove-Item -LiteralPath $taskPartial -Force }
}