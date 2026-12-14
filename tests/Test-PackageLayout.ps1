$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$testParent = [IO.Path]::GetFullPath((Join-Path $projectRoot '.codex-build'))
$testRoot = Join-Path $testParent ('package-layout-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null

function Write-Fixture([string]$RelativePath, [string]$Content) {
    $path = Join-Path $testRoot $RelativePath
    New-Item -ItemType Directory -Path (Split-Path -Parent $path) -Force | Out-Null
    [IO.File]::WriteAllText($path, $Content)
}

try {
    Copy-Item -LiteralPath (Join-Path $projectRoot 'package.ps1') -Destination $testRoot
    Write-Fixture 'tools/Ensure-BepInEx.ps1' "param([string]`$Destination)"
    Write-Fixture 'build.ps1' "param([string]`$Configuration, [string]`$GameRoot, [string]`$ArtifactsPath)"
    Write-Fixture 'src/XingyiStarry.Mp/XingyiStarryMpPlugin.cs' 'public const string PluginVersion = "0.0.0-test";'
    Write-Fixture 'config/relay-default.cfg' '[test fixture]'
    Write-Fixture 'Uninstall-XingyiStarry-MP.bat' 'test-only uninstall fixture'
    $dlls = @('XingyiStarry.Mp.dll', 'XingyiStarry.Mp.Protocol.dll', 'Google.Protobuf.dll',
        'System.Buffers.dll', 'System.Memory.dll', 'System.Numerics.Vectors.dll',
        'System.Runtime.CompilerServices.Unsafe.dll')
    foreach ($dll in $dlls) { Write-Fixture "dist/BepInEx/plugins/XingyiStarry.Mp/$dll" "test-only payload: $dll" }
    Write-Fixture '.deps/BepInEx_win_x64_5.4.23.5/BepInEx/core/BepInEx.dll' 'test-only runtime'
    Write-Fixture '.deps/BepInEx_win_x64_5.4.23.5/doorstop_config.ini' 'test-only doorstop config'
    Write-Fixture '.deps/BepInEx_win_x64_5.4.23.5/winhttp.dll' 'test-only doorstop binary'

    & (Join-Path $testRoot 'package.ps1')
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $prefix = 'XingyiStarry-MP-0.0.0-test'
    foreach ($suffix in @('', '-with-BepInEx', '-annw')) {
        $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $testRoot "releases/$prefix$suffix.zip"))
        try {
            $files = @($archive.Entries | Where-Object { $_.Name } | ForEach-Object { $_.FullName.Replace('\', '/') })
            $expected = @($dlls | ForEach-Object { "BepInEx/plugins/XingyiStarry.Mp/$_" }) + 'BepInEx/config/xingyistarry.mp.cfg'
            if ($suffix -ne '-annw') { $expected += 'Uninstall-XingyiStarry-MP.bat' }
            if ($suffix -eq '-with-BepInEx') { $expected += @('BepInEx/core/BepInEx.dll', 'doorstop_config.ini', 'winhttp.dll') }
            if (Compare-Object ($expected | Sort-Object) ($files | Sort-Object)) { throw "Unexpected payload in $suffix archive." }
            foreach ($dll in $dlls) {
                $entry = $archive.GetEntry("BepInEx/plugins/XingyiStarry.Mp/$dll")
                $reader = [IO.StreamReader]::new($entry.Open())
                try { if ($reader.ReadToEnd() -cne "test-only payload: $dll") { throw 'Payload bytes changed.' } }
                finally { $reader.Dispose() }
            }
        } finally { $archive.Dispose() }
    }
    Write-Host 'All three package layouts passed with synthetic payloads; no game directory was used.'
} finally {
    $resolvedTestRoot = [IO.Path]::GetFullPath($testRoot)
    if (-not $resolvedTestRoot.StartsWith($testParent + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove a test directory outside $testParent"
    }
    Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force
}
