@echo off
rem Builds bin\LangBlink.exe; the arguments below combine, the targets are in build\Build.proj.
setlocal
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set TESTINGPLATFORM_TELEMETRY_OPTOUT=1
set targets=Publish
set version=
:next
if "%~1"=="" goto run
if "%~1"=="test" (set targets=%targets%,Test& goto shift)
if "%~1"=="setup" (set targets=%targets%,Setup& goto shift)
if "%~1"=="smoke" (set targets=%targets%,Smoke& goto shift)
if "%~1"=="demo" (set targets=%targets%,Demo& goto shift)
if "%~1"=="--version" if not "%~2"=="" (set version=-p:ExeVersion=%~2& shift & goto shift)
echo unknown argument "%~1": use build [test] [setup] [smoke] [demo] [--version ^<major.minor.patch^>]
exit /b 1
:shift
shift
goto next
:run
rem the terminal logger would hide the tools' output and the size line
dotnet msbuild "%~dp0build\Build.proj" -restore -nologo -tl:off -t:%targets%,Size %version%
