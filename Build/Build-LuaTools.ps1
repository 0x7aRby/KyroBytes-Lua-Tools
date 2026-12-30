param([string]$Destination = (Join-Path $PSScriptRoot '../LuaTools'))
$ErrorActionPreference = 'Stop'
# Run in an x64 Visual Studio developer PowerShell with cl.exe on PATH.
if (-not (Get-Command cl.exe -ErrorAction SilentlyContinue)) { throw 'Start an x64 Visual Studio developer PowerShell first.' }
$Destination = [IO.Path]::GetFullPath($Destination)
$specifications = @(
    @{ version = '5.1.5'; directory = 'lua51'; sha256 = '2640fc56a795f29d28ef15e13c34a47e223960b0240e8cb0a82d9b0738695333' },
    @{ version = '5.2.4'; directory = 'lua52'; sha256 = 'b9e2e4aad6789b3b63a056d442f7b39f0ecfca3ae0f1fc0ae4e9614401b69f4b' },
    @{ version = '5.3.6'; directory = 'lua53'; sha256 = 'fc5fd69bb8736323f026672b1b7235da613d7177e72558893a0bdcd320466d60' },
    @{ version = '5.4.9'; directory = 'lua54'; sha256 = '2335b6c582a52654f94612bf10d2f4672805d05329aa6568b1d8cd9e5c6fb8e6' }
)
$buildDirectory = Join-Path ([IO.Path]::GetTempPath()) ('KyroBytes-Lua-Build-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $buildDirectory | Out-Null
$artifacts = @()
foreach ($spec in $specifications) {
    $url = 'https://www.lua.org/ftp/lua-' + $spec.version + '.tar.gz'
    $archive = Join-Path $buildDirectory ('lua-' + $spec.version + '.tar.gz')
    Invoke-WebRequest -Uri $url -OutFile $archive -UseBasicParsing
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant() -ne $spec.sha256) {
        throw ('Source checksum mismatch: ' + $spec.version)
    }
    & tar.exe -xzf $archive -C $buildDirectory
    if ($LASTEXITCODE -ne 0) { throw ('Source extraction failed: ' + $spec.version) }
    Push-Location -LiteralPath (Join-Path $buildDirectory ('lua-' + $spec.version + '/src'))
    try {
        $common = @(Get-ChildItem -Filter '*.c' | Where-Object { $_.Name -notin @('lua.c', 'luac.c', 'print.c') } | ForEach-Object { $_.Name })
        & cl.exe /nologo /O2 /MT /D_CRT_SECURE_NO_WARNINGS /c $common
        if ($LASTEXITCODE -ne 0) { throw ('Compilation failed: ' + $spec.version) }
        $objects = @(Get-ChildItem -Filter '*.obj' | ForEach-Object { $_.Name })
        & cl.exe /nologo /O2 /MT /D_CRT_SECURE_NO_WARNINGS lua.c $objects /Fe:lua.exe /link /INCREMENTAL:NO
        if ($LASTEXITCODE -ne 0) { throw ('Interpreter link failed: ' + $spec.version) }
        $compilerSources = @('luac.c')
        if (Test-Path -LiteralPath 'print.c') { $compilerSources += 'print.c' }
        & cl.exe /nologo /O2 /MT /D_CRT_SECURE_NO_WARNINGS $compilerSources $objects /Fe:luac.exe /link /INCREMENTAL:NO
        if ($LASTEXITCODE -ne 0) { throw ('Compiler link failed: ' + $spec.version) }
        $target = Join-Path $Destination $spec.directory
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        Copy-Item -LiteralPath 'lua.exe', 'luac.exe' -Destination $target -Force
        $artifacts += [ordered]@{ version = $spec.version; directory = $spec.directory; sourceUrl = $url; sourceSha256 = $spec.sha256;
            luaSha256 = (Get-FileHash -LiteralPath (Join-Path $target 'lua.exe') -Algorithm SHA256).Hash.ToLowerInvariant();
            luacSha256 = (Get-FileHash -LiteralPath (Join-Path $target 'luac.exe') -Algorithm SHA256).Hash.ToLowerInvariant() }
    } finally { Pop-Location }
}
[ordered]@{ architecture = 'win-x64'; source = 'Unmodified official Lua sources'; compiler = 'MSVC /O2 /MT /D_CRT_SECURE_NO_WARNINGS'; runtimes = $artifacts } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Destination 'lua-manifest.json') -Encoding UTF8
Write-Output ('Built official Lua tools in ' + $Destination)
Write-Output ('Build sources retained at ' + $buildDirectory)
