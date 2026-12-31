# Run after build.ps1 on a Windows desktop with WebView2.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot
$name = "PrismationTests-" + [Guid]::NewGuid().ToString("N")
$folder = Join-Path $PSScriptRoot $name
New-Item -ItemType Directory -Path $folder | Out-Null
Push-Location $folder
try {
    Copy-Item "$root\Prismation.exe", "$root\Prismation.ico", "$root\lib\*.dll" .
    # Select portable mode before any static settings field is initialized.
    New-Item -ItemType File settings.txt, test-only.marker | Out-Null
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $compiler /nologo /out:SelectionTests.exe "$PSScriptRoot\SelectionTests.cs" "$root\src\Overlay\WordSelection.cs" (Get-ChildItem "$root\src" -Recurse -Include Word.cs, Boxes.cs).FullName
    if ($LASTEXITCODE) { throw "Selection test compilation failed" }
    & .\SelectionTests.exe
    if ($LASTEXITCODE) { throw "Selection tests failed" }
    $ink = "InkWords", "InkSheet", "TextLine", "LinePlace", "Range", "TextRow", "Vocabulary", "SpellChecker", "PixelFilters", "Word", "Boxes" | ForEach-Object { "$_.cs" }
    & $compiler /nologo /unsafe /optimize+ /out:InkTests.exe "$PSScriptRoot\InkTests.cs" (Get-ChildItem "$root\src" -Recurse -Include $ink).FullName
    if ($LASTEXITCODE) { throw "Ink test compilation failed" }
    & .\InkTests.exe
    if ($LASTEXITCODE) { throw "Ink tests failed" }
    & $compiler /nologo /platform:x64 /optimize+ /out:RecognitionTests.exe "$PSScriptRoot\RecognitionTests.cs"
    if ($LASTEXITCODE) { throw "OCR test compilation failed" }
    & .\RecognitionTests.exe
    if ($LASTEXITCODE) { throw "OCR tests failed" }
    & $compiler /nologo /platform:x64 /r:Microsoft.Web.WebView2.Core.dll /out:OverlayTests.exe "$PSScriptRoot\OverlayTests.cs"
    if ($LASTEXITCODE) { throw "Test compilation failed" }
    & .\OverlayTests.exe
    Get-Content log.txt | Select-String -Pattern "drag frames=|grow to "
    if ($LASTEXITCODE) { throw "Overlay tests failed" }
}
finally {
    Pop-Location
    $target = (Resolve-Path -LiteralPath $folder).Path
    if ($target -eq (Join-Path (Resolve-Path -LiteralPath $PSScriptRoot).Path $name)) {
        Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction Continue
    }
}
