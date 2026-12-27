@echo off
cd /d "%~dp0"
if not exist PipeLab.exe exit /b 1
start /wait "" PipeLab.exe --self-test
set "RC=%ERRORLEVEL%"
if exist SELFTEST.txt type SELFTEST.txt
exit /b %RC%
