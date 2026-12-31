# Builds Prismation.exe with the compiler that ships with Windows.
$ErrorActionPreference = "Stop"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$windows = "$env:WINDIR\System32\WinMetadata"
$source = "$PSScriptRoot\src"

$references = @(
    "$framework\System.Runtime.dll"
    "$framework\System.Runtime.WindowsRuntime.dll"
    "$framework\System.Runtime.InteropServices.WindowsRuntime.dll"
    "$PSScriptRoot\lib\Microsoft.Web.WebView2.Core.dll"
    "$windows\Windows.Foundation.winmd"
    "$windows\Windows.Globalization.winmd"
    "$windows\Windows.Graphics.winmd"
    "$windows\Windows.Media.winmd"
    "$windows\Windows.Storage.winmd"
) | ForEach-Object { "/reference:$_" }

# The script, styles and pictures of the card live inside the program.
$resources = Get-ChildItem $source -Recurse -Include *.css, *.js, *.svg | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$code = Get-ChildItem $source -Recurse -Filter *.cs | Where-Object Name -ne Compiler.cs | ForEach-Object { $_.FullName }


$version = Get-Content "$source\App\AssemblyInfo.cs" -Raw
if ($version -notmatch 'AssemblyInformationalVersion\("(\d+\.\d+\.\d+)"\)') { throw "Missing release version" }
$release = $Matches[1]
foreach ($attribute in "AssemblyVersion", "AssemblyFileVersion") {
    if (!$version.Contains("$attribute(`"$release.0`")")) { throw "$attribute must match $release" }
}

# Each build owns its shader outputs.
$work = Join-Path $env:TEMP ([Guid]::NewGuid().ToString())
New-Item -ItemType Directory $work | Out-Null
Push-Location $work
try {
    Copy-Item "$source\Look\Shaders\*.hlsl*" .
    & "$framework\csc.exe" /nologo /codepage:65001 /out:Compiler.exe "$source\Look\Shaders\Compiler.cs"
    if ($LASTEXITCODE) { throw "Cannot build the shader compiler" }
    $shaders = @("HybridPrism", "HybridGeneral", "Gaussian", "Down2x", "HdrCanvas")
    & .\Compiler.exe $shaders
    if ($LASTEXITCODE) { throw "Cannot compile glass shaders" }
    foreach ($name in $shaders) { $resources += "/resource:$name.cso,$name" }

    & "$framework\csc.exe" /nologo /unsafe /target:winexe /platform:x64 /optimize+ /codepage:65001 `
        "/win32icon:$PSScriptRoot\Prismation.ico" /out:Prismation.exe $references $resources $code
    if ($LASTEXITCODE) { throw "Prismation build failed" }
    Copy-Item "$PSScriptRoot\lib\*.dll" $PSScriptRoot
    Copy-Item .\Prismation.exe $PSScriptRoot
    Write-Output "Built Prismation Lens $release"
}
finally {
    Pop-Location
    Get-ChildItem -LiteralPath $work -File | Remove-Item
    Remove-Item -LiteralPath $work
}
