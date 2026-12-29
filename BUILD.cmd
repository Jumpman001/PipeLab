@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework\v3.5\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo .NET Framework C# compiler not found.
 exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:x86 /optimize+ /codepage:65001 /out:PipeLab.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /reference:System.Web.Extensions.dll /reference:System.Data.dll Program.cs MdbArchive.cs Replay.cs TxtArchive.cs SpreadsheetExport.cs SavedImports.cs SavedImportsUi.cs SavedImportsTest.cs WizardPanel.cs ProtocolArchive.cs OfflineR4.cs OfflineR4Tests.cs
exit /b %ERRORLEVEL%
