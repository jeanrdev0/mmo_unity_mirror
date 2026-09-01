@echo off
setlocal

set "SERVER_DIR=%~dp0Builds\Windows\Server"
set "SERVER_EXE=%SERVER_DIR%\MultiplayerProjectServer.exe"

if not exist "%SERVER_EXE%" (
    echo [World] Server build not found:
    echo %SERVER_EXE%
    echo.
    echo Create it in Unity using Build ^> Server Windows.
    exit /b 1
)

if not defined MMO_MASTER_HOST set "MMO_MASTER_HOST=127.0.0.1"
if not defined MMO_MASTER_PORT set "MMO_MASTER_PORT=7000"
if not defined MMO_WORLD_INSTANCE_ID set "MMO_WORLD_INSTANCE_ID=world-1"
if not defined MMO_WORLD_ADVERTISED_HOST set "MMO_WORLD_ADVERTISED_HOST=127.0.0.1"
if not defined MMO_WORLD_PORT set "MMO_WORLD_PORT=7777"

echo [World] Starting %MMO_WORLD_INSTANCE_ID%...
echo [World] Master: %MMO_MASTER_HOST%:%MMO_MASTER_PORT%
echo [World] Endpoint: %MMO_WORLD_ADVERTISED_HOST%:%MMO_WORLD_PORT%
echo.

pushd "%SERVER_DIR%"
"%SERVER_EXE%" ^
    -batchmode ^
    -nographics ^
    -logFile - ^
    -mode world ^
    -masterHost "%MMO_MASTER_HOST%" ^
    -masterPort "%MMO_MASTER_PORT%" ^
    -instanceId "%MMO_WORLD_INSTANCE_ID%" ^
    -advertisedHost "%MMO_WORLD_ADVERTISED_HOST%" ^
    -mirrorPort "%MMO_WORLD_PORT%"
set "SERVER_EXIT_CODE=%ERRORLEVEL%"
popd

echo.
echo [World] Server stopped with exit code %SERVER_EXIT_CODE%.
exit /b %SERVER_EXIT_CODE%
