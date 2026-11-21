@echo off
setlocal
cd /d "%~dp0"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (
  echo Install Visual Studio Build Tools with .NET desktop build tools and the .NET Framework 4.8 targeting pack.
  exit /b 1
)
for /f "tokens=*" %%i in ('"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe') do set "MSBUILD=%%i"
if not defined MSBUILD exit /b 1
"%MSBUILD%" BFSKA-Creator.sln /t:Build /p:Configuration=Release /m /nologo
if errorlevel 1 exit /b 1
echo.
echo Built: "%~dp0bin\Release\BFSKA Creator.exe"
