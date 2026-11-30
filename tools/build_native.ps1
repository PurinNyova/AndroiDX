# Build src/native for both Android ABIs. Output: work\out\<abi>\lib*.so
param([string]$Ndk = "$PSScriptRoot\..\work\android-ndk-r27c")
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$Ndk = Resolve-Path $Ndk
$ninja = "$root\work\android-sdk\cmake\3.22.1\bin\ninja.exe"
foreach ($abi in 'arm64-v8a', 'armeabi-v7a', 'x86') {
    $b = "$root\work\build-$abi"
    $gen = if (Test-Path $ninja) { @('-G', 'Ninja', "-DCMAKE_MAKE_PROGRAM=$ninja") } else { @('-G', 'Ninja') }
    cmake -S "$root\src\native" -B $b @gen "-DCMAKE_TOOLCHAIN_FILE=$Ndk\build\cmake\android.toolchain.cmake" `
        "-DANDROID_ABI=$abi" -DANDROID_PLATFORM=26 -DCMAKE_BUILD_TYPE=Release -Wno-deprecated 2>&1 | Out-Null
    if ($LASTEXITCODE) { throw "cmake configure failed ($abi)" }
    cmake --build $b | Out-Null
    if ($LASTEXITCODE) { throw "cmake build failed ($abi)" }
    $out = "$root\work\out\$abi"; New-Item -ItemType Directory -Force $out | Out-Null
    Copy-Item "$b\*.so" $out -Force
    "$abi : " + ((Get-ChildItem "$out\*.so").Name -join ' ')
}

