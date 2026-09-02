@echo off
setlocal

set "REPOSITORY_DIR=%~dp0"
set "SERVICE=%~1"

if "%SERVICE%"=="" goto usage
if /i "%SERVICE%"=="all" goto all
if /i "%SERVICE%"=="unity" goto unity
if /i "%SERVICE%"=="master" goto service
if /i "%SERVICE%"=="gateway" goto service
if /i "%SERVICE%"=="instance-manager" goto service
if /i "%SERVICE%"=="world" goto world
if /i "%SERVICE%"=="postgres" goto service
goto usage

:world
if not "%MMO_SKIP_UNITY_BUILD%"=="1" (
    call "%REPOSITORY_DIR%BuildUnityServer.bat"
    if errorlevel 1 exit /b 1
)
goto service

:unity
call "%REPOSITORY_DIR%BuildUnityServer.bat"
if errorlevel 1 exit /b 1
pushd "%REPOSITORY_DIR%"
docker compose build world
if errorlevel 1 goto docker_error
docker compose up -d --no-deps --force-recreate world instance-manager
if errorlevel 1 goto docker_error
docker compose ps world instance-manager
popd
exit /b 0

:service
pushd "%REPOSITORY_DIR%"
echo [Docker] Rebuilding %SERVICE%...
docker compose build %SERVICE%
if errorlevel 1 goto docker_error
docker compose up -d --no-deps --force-recreate %SERVICE%
if errorlevel 1 goto docker_error
docker compose ps %SERVICE%
popd
exit /b 0

:all
if not "%MMO_SKIP_UNITY_BUILD%"=="1" (
    call "%REPOSITORY_DIR%BuildUnityServer.bat"
    if errorlevel 1 exit /b 1
)
pushd "%REPOSITORY_DIR%"
echo [Docker] Rebuilding the complete environment...
docker compose up -d --build --remove-orphans
if errorlevel 1 goto docker_error
docker compose ps
popd
exit /b 0

:docker_error
set "DOCKER_EXIT_CODE=%ERRORLEVEL%"
popd
echo [Docker] Rebuild failed with exit code %DOCKER_EXIT_CODE%.
exit /b %DOCKER_EXIT_CODE%

:usage
echo Usage: RebuildService.bat ^<service^>
echo.
echo Services:
echo   master
echo   gateway
echo   instance-manager
echo   world
echo   postgres
echo   unity             Rebuilds the Unity image, World and InstanceManager
echo   all
echo.
echo Set MMO_SKIP_UNITY_BUILD=1 to reuse the existing Linux server build.
exit /b 1
