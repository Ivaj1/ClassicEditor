@echo off
rem Builds ClassicEditorNative.dll (x64) into ..\Editor\Plugins. Close Unity first: it locks the loaded DLL.
setlocal
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "VSPATHFILE=%TEMP%\ClassicEditorNative-vspath.txt"
"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath > "%VSPATHFILE%"
set /p VSPATH=<"%VSPATHFILE%"
del "%VSPATHFILE%" >nul 2>nul
if not defined VSPATH (
    echo Visual Studio with the C++ tools was not found
    exit /b 1
)
call "%VSPATH%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1

set "OUT=%~dp0..\Editor\Plugins"
set "OBJ=%TEMP%\ClassicEditorNative"
if not exist "%OUT%" mkdir "%OUT%"
if not exist "%OBJ%" mkdir "%OBJ%"

cl /nologo /utf-8 /O2 /MT /EHsc /W3 /LD /DUNICODE /D_UNICODE "%~dp0ClassicEditorNative.cpp" /Fo"%OBJ%\\" /Fe"%OUT%\ClassicEditorNative.dll" /link /NOIMPLIB /NOEXP user32.lib gdi32.lib || exit /b 1
echo Built %OUT%\ClassicEditorNative.dll
