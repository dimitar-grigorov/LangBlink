@echo off
rem Builds bin\LangBlink.exe: "build", "build test", "build setup"; the arguments combine. See tools\build.js.
node "%~dp0tools\build.js" %*
