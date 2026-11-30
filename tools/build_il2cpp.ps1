# Convert the patched game DLLs to native code with Unity 2018.4.7f1's IL2CPP and compile for Android.
#   pwsh tools\build_il2cpp.ps1 [-Abi arm64-v8a] [-ConvertOnly]
# Inputs: same as assemble_apk.ps1, plus
#   work\unity-editor   Unity editor installer unpacked with 7z (for il2cpp.exe and the unityaot BCL)
#   work\android-ndk-r16b  Unity 2018.4's IL2CPP toolchain (r27c will not work)
# Output: work\il2cpp-out\<abi>\libil2cpp.so and work\il2cpp-out\<abi>\data (the IL2CPP Managed folder:
# global-metadata.dat, mono etc config, BCL resources). assemble_apk.ps1 -Backend il2cpp packs these.
# Strip here as a safety net; il2cpp may already strip Android output.
# NOTE: --dotnetprofile=net45 is required; the default (3.5) profile crashes in DelegateMethodsWriter.
# Mods (MelonLoader/AquaMai) are Mono-only: set LoadMods=0 in port.ini for an IL2CPP build.
param(
    [string]$Package = "$PSScriptRoot\..\..\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package",
    [string]$Abi = 'arm64-v8a',
    [switch]$ConvertOnly
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$Package = (Resolve-Path $Package).Path
$unity = (Resolve-Path -LiteralPath "$root\work\unity-android\`$INSTDIR`$_59_").Path
$ed = "$root\work\unity-editor\Editor\Data"
$il = "$ed\il2cpp\build\il2cpp.exe"
$ndk = "$root\work\android-ndk-r16b"
$arch = @{ 'arm64-v8a' = 'ARM64'; 'armeabi-v7a' = 'ARMv7'; 'x86' = 'x86' }[$Abi]
if (-not $arch) { throw "unsupported ABI $Abi" }
foreach ($p in $il, "$ndk\build\cmake\android.toolchain.cmake", "$root\work\patched-managed\Assembly-CSharp.dll") {
    if (-not (Test-Path $p)) { throw "missing input: $p" }
}

# 1. Stage the managed set: game DLLs, Unity's IL2CPP engine modules on top, our patched/fake
#    assemblies, and Unity's AOT-profile BCL replacing the desktop BCL (same layout IL2CPP expects).
$st = "$root\work\il2cpp-managed"
Remove-Item $st -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $st | Out-Null
Copy-Item "$Package\Sinmai_Data\Managed\*.dll" $st
Copy-Item "$unity\Variations\il2cpp\Managed\*.dll" $st -Force
Copy-Item "$root\work\patched-managed\*.dll" $st -Force
Copy-Item "$root\src\AMDaemonFake\bin\Release\net472\AMDaemon.NET.dll" $st -Force
Copy-Item "$root\src\SDStub\bin\Release\net472\System.Drawing.dll" $st -Force
$aot = "$ed\MonoBleedingEdge\lib\mono\unityaot"
foreach ($b in 'mscorlib', 'System', 'System.Core', 'System.Configuration', 'System.Security', 'System.Xml', 'I18N', 'I18N.CJK', 'Mono.Security') {
    Copy-Item "$aot\$b.dll" "$st\$b.dll" -Force
}
Remove-Item "$st\Mono.Posix.dll" -ErrorAction SilentlyContinue  # not in the AOT profile, nothing references it

# IL2CPP's BCL throws NotSupportedException for serial ports; Mono's does not. No hardware on Android.
dotnet run "$PSScriptRoot\patch_serialport.cs" -- "$st\System.dll"
if ($LASTEXITCODE) { throw 'patch_serialport failed' }

# IL2CPP needs direct EmptyLazy<T> instantiations for every LazyCollection<T> the fake returns
# (Defaults.Make uses reflection to find them). Fail the build rather than discover a missing one on device.
$gen = Get-Content "$PSScriptRoot\..\src\AMDaemonFake\Generated\AMDaemon.cs" -Raw
$hints = Get-Content "$PSScriptRoot\..\src\AMDaemonFake\Defaults.cs" -Raw
$lazyTypes = [regex]::Matches($gen, 'Defaults\.Of<global::AMDaemon\.LazyCollection<([^>]+)>>') | ForEach-Object {
    $_.Groups[1].Value -replace '^global::', '' -replace '^System\.UInt16$', 'ushort' -replace '^System\.UInt32$', 'uint'
} | Sort-Object -Unique
foreach ($t in $lazyTypes) {
    if ($hints -notmatch [regex]::Escape("EmptyLazy<$t>()")) { throw "missing IL2CPP EmptyLazy hint: $t" }
}
"IL2CPP AOT hints: $($lazyTypes.Count) LazyCollection types"

# 2. Convert + compile. --directory converts the whole staged set, including assemblies the game
#    loads by name (I18N.CJK for Japanese text), which a reference-closure-only conversion would miss.
$out = "$root\work\il2cpp-out\$Abi"
# always start clean so a rebuild never reuses objects from an older staged assembly set
Remove-Item "$out\cache", "$out\cpp", "$out\libil2cpp.so" -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $out | Out-Null
$arg = @('--convert-to-cpp', '--dotnetprofile=net45', '--emit-null-checks', '--enable-array-bounds-check',
    '--enable-divide-by-zero-check', '--platform=Android', "--architecture=$arch", '--configuration=Release',
    "--generatedcppdir=$out\cpp", "--data-folder=$out\data", "--symbols-folder=$out\symbols",
    "--cachedirectory=$out\cache", "--directory=$st")
if (-not $ConvertOnly) {
    # --libil2cpp-static is required: without it il2cpp first links the runtime alone into a
    # shared lib, which fails with undefined __start_il2cpp/__stop_il2cpp (those come from the
    # generated code's "il2cpp" section). Static mode does one link with everything included.
    $arg += @('--compile-cpp', '--libil2cpp-static', "--tool-chain-path=$ndk", "--outputpath=$out\libil2cpp.so")
}
& $il @arg 2>&1 | Tee-Object "$root\work\il2cpp-out\build-$Abi.log" | Select-Object -Last 15
if ($LASTEXITCODE) { throw "il2cpp failed ($LASTEXITCODE), see work\il2cpp-out\build-$Abi.log" }
if (-not $ConvertOnly) {
    $triple = @{ 'arm64-v8a' = 'aarch64-linux-android'; 'armeabi-v7a' = 'arm-linux-androideabi'; 'x86' = 'i686-linux-android' }[$Abi]
    & "$ndk\toolchains\$triple-4.9\prebuilt\windows-x86_64\bin\$triple-strip.exe" --strip-unneeded "$out\libil2cpp.so"
    "libil2cpp.so: {0:N1} MB" -f ((Get-Item "$out\libil2cpp.so").Length / 1MB)
}
"IL2CPP output: $out"
