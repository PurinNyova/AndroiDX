# Stages and pushes the MelonLoader mod stack (AquaMai) to the device game root.
# Binaries are NEVER committed to the repo; they are copied from the local PC install,
# which ships MelonLoader v0.6.4 net35 and AquaMai (Apache-2.0, MuNET-OSS/AquaMai).
# The staged AquaMai.dll gets its kernel32 console call neutered for Android first.
param(
    [string]$PackageDir = "D:\Games\maimai165\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package",
    [string]$Serial = "127.0.0.1:16384",
    [string]$DeviceRoot = "/sdcard/Android/data/com.maimaiport.sdez/files/game"
)
$ErrorActionPreference = "Stop"
$adb = "$PSScriptRoot\..\work\android-sdk\platform-tools\adb.exe"
if (!(Test-Path $adb)) { throw "adb not found: $adb (run push_boot_data.ps1 once first)" }

$stage = "$PSScriptRoot\..\work\mod-stage"
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$stage\Mods" | Out-Null
New-Item -ItemType Directory -Force "$stage\MelonLoader" | Out-Null

# MelonLoader managed stack. MelonStartScreen is GUI-only and never loaded by the port.
$net35 = Join-Path $PackageDir "MelonLoader\net35"
if (!(Test-Path (Join-Path $net35 "MelonLoader.dll"))) { throw "MelonLoader net35 not found in $net35" }
Get-ChildItem $net35 -Filter *.dll |
    Where-Object { $_.Name -ne "MelonStartScreen.dll" } |
    Copy-Item -Destination "$stage\MelonLoader"

if (!(Test-Path (Join-Path $PackageDir "Mods\AquaMai.dll"))) { throw "AquaMai.dll not found in $PackageDir\Mods" }
Copy-Item (Join-Path $PackageDir "Mods\AquaMai.dll") "$stage\Mods\AquaMai.dll"
dotnet run "$PSScriptRoot\patch_aquamai.cs" -- "$stage\Mods\AquaMai.dll"
if ($LASTEXITCODE -ne 0) { throw "patch_aquamai failed" }

# Stub MelonLoader's Rust-host internal calls (IsGame32Bit, GetStdHandle, NativeHook*,
# MonoLibrary.*, AssemblyManager.InstallHooks): nothing registers them on Android and the
# mod registration path blocks the main thread when it reaches one.
dotnet run "$PSScriptRoot\patch_melonloader.cs" -- "$stage\MelonLoader\MelonLoader.dll"
if ($LASTEXITCODE -ne 0) { throw "patch_melonloader failed" }

Copy-Item "$PSScriptRoot\AquaMai.device.toml" "$stage\AquaMai.toml"

# Safety net for strict-name binding: the managed System.Drawing stub also goes next to
# MelonLoader.dll, where PortMods' AssemblyResolve hook can serve it.
$sdStub = "$PSScriptRoot\..\src\SDStub\bin\Release\net472\System.Drawing.dll"
if (Test-Path $sdStub) { Copy-Item $sdStub "$stage\MelonLoader\System.Drawing.dll" }

& $adb -s $Serial shell mkdir -p "$DeviceRoot/Mods" "$DeviceRoot/MelonLoader"
& $adb -s $Serial push "$stage\MelonLoader\." "$DeviceRoot/MelonLoader/"
& $adb -s $Serial push "$stage\Mods\AquaMai.dll" "$DeviceRoot/Mods/AquaMai.dll"
& $adb -s $Serial push "$stage\AquaMai.toml" "$DeviceRoot/AquaMai.toml"
Write-Host "mod stack pushed: Mods/AquaMai.dll, MelonLoader/ (net35), AquaMai.toml"
