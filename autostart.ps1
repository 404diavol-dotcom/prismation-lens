# Adds Prismation to Windows startup for the current user and starts it through that shortcut.
# To undo: delete "Prismation.lnk" from the folder that opens with Win+R -> shell:startup
$exe = Join-Path $PSScriptRoot 'Prismation.exe'
if (-not (Test-Path -LiteralPath $exe)) { "MISSING $exe"; exit 1 }
$dir = [Environment]::GetFolderPath('Startup')
$sh = New-Object -ComObject WScript.Shell
# the shortcut of the old name, only if it is ours
$was = Join-Path $dir 'Translate Prism.lnk'
if ((Test-Path -LiteralPath $was) -and $sh.CreateShortcut($was).TargetPath -like '*\TranslatePrism.exe') { Remove-Item -LiteralPath $was; 'old shortcut removed' }
$lnk = Join-Path $dir 'Prismation.lnk'
$s = $sh.CreateShortcut($lnk); $s.TargetPath = $exe; $s.WorkingDirectory = $PSScriptRoot; $s.IconLocation = "$exe,0"; $s.Save()
"target ok: $($sh.CreateShortcut($lnk).TargetPath -eq $exe)"
if (-not (Get-Process Prismation -ErrorAction SilentlyContinue)) { Start-Process -FilePath $lnk; Start-Sleep 2 }
"running: $([bool](Get-Process Prismation -ErrorAction SilentlyContinue))"
"DONE"
