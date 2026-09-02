@echo off
setlocal EnableDelayedExpansion

set "REPOSITORY_DIR=%~dp0"
set "UNITY_PROJECT=%REPOSITORY_DIR%MultiplayerProject"

if not defined UNITY_EDITOR_PATH (
    for /f "tokens=2 delims=: " %%V in ('findstr /b "m_EditorVersion:" "%UNITY_PROJECT%\ProjectSettings\ProjectVersion.txt"') do (
        set "UNITY_VERSION=%%V"
    )
    set "UNITY_EDITOR_PATH=!ProgramFiles!\Unity\Hub\Editor\!UNITY_VERSION!\Editor\Unity.exe"
)

if not exist "%UNITY_EDITOR_PATH%" (
    echo [Unity] Unity Editor was not found:
    echo %UNITY_EDITOR_PATH%
    echo.
    echo Install Linux Dedicated Server Build Support or set UNITY_EDITOR_PATH.
    exit /b 1
)

echo [Unity] Building Linux Dedicated Server...
"%UNITY_EDITOR_PATH%" ^
    -batchmode ^
    -quit ^
    -projectPath "%UNITY_PROJECT%" ^
    -executeMethod BuildMenu.BuildServerLinux ^
    -logFile -

if errorlevel 1 (
    echo [Unity] Server build failed.
    exit /b 1
)

echo [Unity] Linux Dedicated Server build completed.
exit /b 0
