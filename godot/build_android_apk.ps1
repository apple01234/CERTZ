param(
    [string]$GodotExe = "godot",
    [string]$OutApk = "build/android/SERTZ-Godot4.8-arm64.apk"
)

$ErrorActionPreference = "Stop"
Write-Host "=== 1/2. Building C# (.NET 10) assembly ===" -ForegroundColor Cyan
dotnet build Sertz.Godot.csproj -c Release

New-Item -ItemType Directory -Force -Path (Split-Path $OutApk) | Out-Null
Write-Host "=== 2/2. Exporting Android arm64 APK via Godot 4.8 .NET ===" -ForegroundColor Cyan
& $GodotExe --headless --export-debug "Android" $OutApk

if (Test-Path $OutApk) {
    Write-Host "APK build succeeded: $OutApk" -ForegroundColor Green
} else {
    Write-Error "APK export failed. Check Godot Android SDK / JDK / Export Templates in Editor Settings."
}
