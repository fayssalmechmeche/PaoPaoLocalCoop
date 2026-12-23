# Builds the package to share: Package\output\PaoPaoLocalCoop_v<version>.zip
# Players extract it into the game folder and have nothing else to install.
# Prerequisites: the mod is built (dotnet build CoopLocal -c Release), and Package\bepinex_base contains an unmodified
# BepInEx 6 IL2CPP win-x64 release plus BepInEx\unity-libs\*.dll (the Unity base libraries, extracted).
# The package contains no .exe and no nested archive.
param([string]$Base = "$PSScriptRoot\bepinex_base")

$ErrorActionPreference = 'Stop'
$modRoot = Split-Path $PSScriptRoot
$Base = (Resolve-Path $Base).Path.TrimEnd('\')
$version = ([regex]::Match((Get-Content "$modRoot\CoopLocal\Plugin.cs" -Raw), 'Version = "([^"]+)"')).Groups[1].Value
$zip = "$PSScriptRoot\output\PaoPaoLocalCoop_v$version.zip"
New-Item -ItemType Directory -Force "$PSScriptRoot\output" | Out-Null
if (Test-Path $zip) { Remove-Item $zip }

$files = [ordered]@{
    'PaoPaoLocalCoop_README.txt'    = "$PSScriptRoot\docs\README.txt"
    'PaoPaoLocalCoop_LICENSES.txt'  = "$PSScriptRoot\docs\LICENSES.txt"
    'BepInEx/plugins/CoopLocal.dll' = "$modRoot\CoopLocal\bin\Release\net6.0\CoopLocal.dll"
    'BepInEx/config/BepInEx.cfg'    = "$PSScriptRoot\config\BepInEx.cfg" # console disabled, no download
}
foreach ($f in 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version') { $files[$f] = "$Base\$f" }
foreach ($d in 'dotnet', 'BepInEx\core', 'BepInEx\unity-libs') {
    Get-ChildItem "$Base\$d" -Recurse -File | Where-Object Extension -ne '.zip' | ForEach-Object {
        $files[$_.FullName.Substring($Base.Length + 1).Replace('\', '/')] = $_.FullName
    }
}
if ($files.Keys -match '\.(exe|zip|7z|rar)$') { throw 'The package must not contain an executable or an archive.' }

# Not Compress-Archive: Windows PowerShell 5 writes "\" in the paths, which is not valid in a zip.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in $files.GetEnumerator()) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.Value, $f.Key) | Out-Null
    }
}
finally { $archive.Dispose() }
"{0}: {1:N1} MB ({2} files)" -f $zip, ((Get-Item $zip).Length / 1MB), $files.Count
"SHA-256: " + (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
