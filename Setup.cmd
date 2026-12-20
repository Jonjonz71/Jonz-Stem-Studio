@echo off
setlocal
cd /d "%~dp0" || exit /b 1
title Jonz Stem Studio Setup
set "RUN=python"
python -c "import sys;sys.exit(sys.version_info[:2] != (3,12) or sys.maxsize <= 2**32)" >nul 2>&1
if errorlevel 1 set "RUN=py -3.12"
%RUN% -c "import sys;sys.exit(sys.version_info[:2] != (3,12) or sys.maxsize <= 2**32)" >nul 2>&1
if errorlevel 1 (
 echo Install 64-bit Python 3.12 with the Windows Python launcher or PATH, then try again.
 pause
 exit /b 1
)
%RUN% -B install.py
if errorlevel 1 (
 echo Setup did not finish. Review the message above and run Setup.cmd again.
 pause
 exit /b 1
)
pause
