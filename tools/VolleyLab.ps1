param(
    [ValidateSet('Build', 'Editor', 'Simulate', 'Test', 'Export')]
    [string]$Task = 'Build',
    [switch]$Release
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$local = Join-Path $root '.toolchain'
$app = Join-Path $root 'app'
$godot = Get-ChildItem "$local/godot" -Recurse -File -Filter '*console.exe' | Select-Object -First 1
$dotnet = Join-Path $local 'dotnet/dotnet.exe'
if (-not $godot -or -not (Test-Path -LiteralPath $dotnet)) {
    throw 'See docs/environment.md to install Godot .NET and .NET SDK in .toolchain.'
}

$env:DOTNET_ROOT = Split-Path -Parent $dotnet
$env:DOTNET_CLI_HOME = $local
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:NUGET_PACKAGES = Join-Path $local 'nuget'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"

function Assert-Exit([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed with exit code $LASTEXITCODE" }
}

Push-Location $root
try {
    if ($Task -eq 'Editor') {
        & $godot.FullName --editor --path $app
        Assert-Exit 'Godot editor'
        return
    }

    & $dotnet build "$app/VolleyLab.csproj" --nologo
    Assert-Exit 'C# build'
    switch ($Task) {
        'Simulate' {
            & $godot.FullName --path $app --xr-mode off -- --simulate
            Assert-Exit 'Godot simulation'
        }
        'Test' {
            & $dotnet run --project tests/Tracking.Tests.csproj
            Assert-Exit 'Tracking logic tests'
            $env:VOLLEYLAB_TEST_DATA = Join-Path $local "test-data/$([guid]::NewGuid())"
            New-Item -ItemType Directory -Force $env:VOLLEYLAB_TEST_DATA | Out-Null
            & $godot.FullName --headless --path $app --xr-mode off --log-file "$env:VOLLEYLAB_TEST_DATA/godot.log" --script res://Tests/tracking_smoke.gd -- --simulate
            Assert-Exit 'Godot scene tests'
        }
        'Export' {
            $jdk = Get-ChildItem "$local/jdk" -Directory | Select-Object -First 1
            $env:JAVA_HOME = $jdk.FullName
            $env:ANDROID_HOME = Join-Path $local 'android'
            $env:ANDROID_USER_HOME = Join-Path $local 'android-user'
            New-Item -ItemType Directory -Force $env:ANDROID_USER_HOME | Out-Null
            $env:GRADLE_USER_HOME = Join-Path $local 'gradle'
            $env:PATH = "$env:JAVA_HOME/bin;$env:PATH"
            $env:GODOT_ANDROID_KEYSTORE_DEBUG_PATH = Join-Path $local 'debug.keystore'
            $env:GODOT_ANDROID_KEYSTORE_DEBUG_USER = 'androiddebugkey'
            $env:GODOT_ANDROID_KEYSTORE_DEBUG_PASSWORD = 'android'
            if (-not (Test-Path -LiteralPath $env:GODOT_ANDROID_KEYSTORE_DEBUG_PATH)) {
                & "$env:JAVA_HOME/bin/keytool.exe" -genkeypair -keystore $env:GODOT_ANDROID_KEYSTORE_DEBUG_PATH -alias androiddebugkey -storepass android -keypass android -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=Android Debug,O=Android,C=US'
                Assert-Exit 'Debug signing key generation'
            }
            New-Item -ItemType Directory -Force artifacts | Out-Null
            $version = (Select-String -LiteralPath "$app/project.godot" -Pattern '^config/version="([^"]+)"$').Matches[0].Groups[1].Value
            $buildType = if ($Release) { 'release' } else { 'debug' }
            if ($Release -and (-not $env:GODOT_ANDROID_KEYSTORE_RELEASE_PATH -or
                -not $env:GODOT_ANDROID_KEYSTORE_RELEASE_USER -or -not $env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD)) {
                throw 'Set the existing Android release signing credentials before exporting a release APK.'
            }
            $apk = Join-Path $root "artifacts/VolleyLab-VR-$version-Quest-$buildType-$([guid]::NewGuid().ToString('N').Substring(0,8)).apk"
            $options = @('--headless', '--path', $app, '--xr-mode', 'off')
            if (-not (Test-Path -LiteralPath "$app/android/build/gradlew.bat")) {
                $options += '--install-android-build-template'
            }
            & $godot.FullName @options "--export-$buildType" 'Quest 3S' $apk
            Assert-Exit 'Quest APK export'
            if (-not (Test-Path -LiteralPath $apk) -or (Get-Item -LiteralPath $apk).Length -eq 0) {
                throw 'Godot did not produce a new nonempty APK.'
            }
            $androidTools = Join-Path $env:ANDROID_HOME 'build-tools/35.0.1'
            & "$androidTools/apksigner.bat" verify --verbose $apk
            Assert-Exit 'APK signature'
            $badging = & "$androidTools/aapt.exe" dump badging $apk
            Assert-Exit 'APK manifest'
            if (($badging -join "`n") -notmatch "name='org\.volleylab\.tracking'" -or
                ($badging -join "`n") -notmatch "native-code: 'arm64-v8a'") {
                throw 'Unexpected APK package or ABI.'
            }
            $badging | Select-String '^(package:|native-code:)'
            $permissions = & "$androidTools/aapt.exe" dump permissions $apk
            Assert-Exit 'APK permissions'
            if (($permissions -join "`n") -match 'com\.oculus\.permission\.EYE_TRACKING|android\.permission\.INTERNET') {
                throw 'The Quest APK declares eye tracking or Internet access.'
            }
            $entries = & "$androidTools/aapt.exe" list $apk
            Assert-Exit 'APK entries'
            foreach ($required in @(
                'assets/.godot/mono/publish/arm64/VolleyLab.dll',
                'lib/arm64-v8a/libgodotopenxrvendors.so',
                'lib/arm64-v8a/libopenxr_loader.so'
            )) {
                if ($entries -notcontains $required) { throw "APK missing $required" }
            }
            Get-FileHash -Algorithm SHA256 $apk
        }
    }
}
finally {
    Pop-Location
}
