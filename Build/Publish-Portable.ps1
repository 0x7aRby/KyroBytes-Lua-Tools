param([string]$OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/KyroBytes-win-x64'))
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$publishDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$projectFile = Join-Path $projectRoot 'XteamLuaTools.csproj'
& dotnet publish $projectFile -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $publishDirectory --nologo
if ($LASTEXITCODE -ne 0) { throw 'The portable release build failed.' }
$requiredFiles = @('XteamLuaTools.exe', 'LuaTools/unluac.jar', 'LuaTools/java/bin/java.exe', 'LuaTools/java/lib/modules', 'LuaTools/java/legal/java.base/LICENSE')
foreach ($version in @('51', '52', '53', '54')) { $requiredFiles += 'LuaTools/lua' + $version + '/luac.exe' }
foreach ($relative in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $publishDirectory $relative) -PathType Leaf)) { throw ('Missing release component: ' + $relative) }
}
Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $publishDirectory -Force
$manifest = @(Get-ChildItem -LiteralPath $publishDirectory -Recurse -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object FullName | ForEach-Object {
    $relative = $_.FullName.Substring($publishDirectory.Length + 1).Replace('\', '/')
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $relative
})
[IO.File]::WriteAllLines((Join-Path $publishDirectory 'SHA256SUMS.txt'), $manifest, [Text.UTF8Encoding]::new($false))
Write-Output ('Portable release created: ' + $publishDirectory)
