# Builds Prismation.exe with the compiler that ships with Windows.
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$windows = "$env:WINDIR\System32\WinMetadata"
$source = "$PSScriptRoot\src"

$references = @(
    "$framework\System.Runtime.dll"
    "$framework\System.Runtime.WindowsRuntime.dll"
    "$framework\System.Runtime.InteropServices.WindowsRuntime.dll"
    "$framework\WPF\UIAutomationClient.dll"
    "$framework\WPF\UIAutomationTypes.dll"
    "$framework\WPF\WindowsBase.dll"
    "$windows\Windows.Foundation.winmd"
    "$windows\Windows.Globalization.winmd"
    "$windows\Windows.Graphics.winmd"
    "$windows\Windows.Media.winmd"
    "$windows\Windows.Storage.winmd"
) | ForEach-Object { "/reference:$_" }

# Styles and pictures of the card live inside the program.
$resources = Get-ChildItem $source -Recurse -Include *.css, *.svg | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$code = Get-ChildItem $source -Recurse -Filter *.cs | ForEach-Object { $_.FullName }

& "$framework\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    "/win32icon:$PSScriptRoot\Prismation.ico" "/out:$PSScriptRoot\Prismation.exe" $references $resources $code
