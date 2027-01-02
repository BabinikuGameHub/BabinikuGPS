param(
    [string]$UnityVersion = "6000.5.2f1",
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$jdkBin = "C:\Program Files\Unity\Hub\Editor\$UnityVersion\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin"
$javac = Join-Path $jdkBin "javac.exe"
$jar = Join-Path $jdkBin "jar.exe"
$javap = Join-Path $jdkBin "javap.exe"
$androidJar = "C:\Program Files\Unity\Hub\Editor\$UnityVersion\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platforms\android-36\android.jar"

$source = Join-Path $RepoRoot "Tools\AndroidGps\src\main\java\com\mapbox\android\unity\AndroidGps.java"
$aarPath = Join-Path $RepoRoot "Assets\Mapbox\Unity\Location\Plugins\Android\com.mapbox.android.unity-debug.aar"

foreach ($required in @($javac, $jar, $javap, $androidJar, $source, $aarPath)) {
    if (-not (Test-Path $required)) {
        throw "Required path not found: $required"
    }
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("androidgps-repack-" + [Guid]::NewGuid().ToString("N"))
$classesDir = Join-Path $work "classes"
$aarExtractDir = Join-Path $work "aar"
$jarExtractDir = Join-Path $work "jar"

New-Item -ItemType Directory -Path $classesDir, $aarExtractDir, $jarExtractDir -Force | Out-Null

try {
    Write-Host "Compiling AndroidGps.java with OpenJDK + SDK 36 android.jar..."
    & $javac -source 8 -target 8 -classpath $androidJar -d $classesDir $source
    if ($LASTEXITCODE -ne 0) {
        throw "javac failed with exit code $LASTEXITCODE"
    }

    $compiledFamily = Get-ChildItem (Join-Path $classesDir "com\mapbox\android\unity") -Filter "AndroidGps*.class"
    if ($compiledFamily.Count -eq 0) {
        throw "No AndroidGps*.class files produced."
    }

    Write-Host "Extracting existing AAR..."
    Push-Location $aarExtractDir
    try {
        & $jar xf $aarPath
        if ($LASTEXITCODE -ne 0) { throw "Failed to extract AAR" }
    } finally {
        Pop-Location
    }

    $classesJar = Join-Path $aarExtractDir "classes.jar"
    if (-not (Test-Path $classesJar)) {
        throw "classes.jar not found inside AAR"
    }

    Write-Host "Extracting classes.jar..."
    Push-Location $jarExtractDir
    try {
        & $jar xf $classesJar
        if ($LASTEXITCODE -ne 0) { throw "Failed to extract classes.jar" }
    } finally {
        Pop-Location
    }

    $pkgDir = Join-Path $jarExtractDir "com\mapbox\android\unity"
    Get-ChildItem $pkgDir -Filter "AndroidGps*.class" | Remove-Item -Force
    foreach ($cls in $compiledFamily) {
        Copy-Item $cls.FullName -Destination (Join-Path $pkgDir $cls.Name) -Force
    }

    $newClassesJar = Join-Path $work "classes.jar"
    Push-Location $jarExtractDir
    try {
        & $jar cf $newClassesJar .
        if ($LASTEXITCODE -ne 0) { throw "Failed to repack classes.jar" }
    } finally {
        Pop-Location
    }
    Copy-Item $newClassesJar -Destination $classesJar -Force

    $newAar = Join-Path $work "com.mapbox.android.unity-debug.aar"
    Push-Location $aarExtractDir
    try {
        & $jar cf $newAar .
        if ($LASTEXITCODE -ne 0) { throw "Failed to repack AAR" }
    } finally {
        Pop-Location
    }

    Copy-Item $newAar -Destination $aarPath -Force
    Write-Host "Repacked AAR successfully: $aarPath"

    $jarEntries = & $jar tf $newClassesJar
    $androidGpsDef = @($jarEntries | Where-Object { $_ -eq "com/mapbox/android/unity/AndroidGps.class" })
    if ($androidGpsDef.Count -ne 1) {
        throw "Expected single AndroidGps.class definition, found $($androidGpsDef.Count)"
    }
    $sensorsDef = @($jarEntries | Where-Object { $_ -eq "com/mapbox/android/unity/AndroidSensors.class" })
    if ($sensorsDef.Count -ne 1) {
        throw "AndroidSensors.class missing from repacked classes.jar"
    }

    $bytecode = & $javap -cp $newClassesJar -c -p -s ($jarEntries | Where-Object { $_ -match '^com/mapbox/android/unity/AndroidGps(\$.+)?\.class$' } | ForEach-Object { $_ -replace '\.class$','' -replace '/','.' })
    if ($LASTEXITCODE -ne 0) { throw "javap verification failed" }

    $joined = $bytecode -join "`n"
    if ($joined -match 'last known (network|GPS) location') {
        throw "Forbidden cache-log prefix found in AndroidGps bytecode!"
    }
    if ($joined -match 'Location\.toString:') {
        throw "Forbidden Location.toString() call found in AndroidGps bytecode!"
    }
    if ($joined -notmatch 'reconcileLocationListeners\(float, long\)[\s\S]{0,80}descriptor:\s*\(FJ\)I') {
        throw "Missing reconcileLocationListeners(FJ)I signature!"
    }
    if ($joined -notmatch 'getBindingEpochNanos\(\)[\s\S]{0,80}descriptor:\s*\(\)J') {
        throw "Missing getBindingEpochNanos()J signature!"
    }
    if ($joined -notmatch 'isGnssStatusRegistered\(\)[\s\S]{0,80}descriptor:\s*\(\)Z') {
        throw "Missing isGnssStatusRegistered()Z signature!"
    }

    Write-Host "Bytecode verification passed! Classes in classes.jar:"
    $jarEntries | Sort-Object | ForEach-Object { Write-Host "  $_" }
}
finally {
    if (Test-Path $work) {
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}
