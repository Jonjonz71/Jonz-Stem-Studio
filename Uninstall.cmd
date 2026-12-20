@echo off
setlocal
cd /d "%~dp0" || exit /b 1
echo This removes only the desktop shortcut for this copy of Jonz Stem Studio.
echo Your audio, models, Python environment and system tools will stay in place.
choice /c YN /m "Remove shortcut"
if errorlevel 2 exit /b 0
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Jonz Stem Studio.lnk'; if(Test-Path -LiteralPath $link){$s=(New-Object -ComObject WScript.Shell).CreateShortcut($link); if($s.TargetPath -eq (Join-Path (Get-Location).Path 'app\JonzStemStudio.exe')) {Remove-Item -LiteralPath $link;Write-Host 'Shortcut removed.'}else{Write-Host 'Shortcut belongs to another installation. Left unchanged.'}}"
echo To finish, close the app, move any personal files out of this folder and delete the extracted folder manually.
pause
