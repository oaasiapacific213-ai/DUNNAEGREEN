@echo off
setlocal EnableExtensions
chcp 65001 >nul
cd /d "%~dp0"

echo ============================================
echo  둔내 미디어 플레이어 - EXE 빌드
echo ============================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 goto :no_sdk

set "HAS_SDK="
for /f "tokens=1 delims=." %%v in ('dotnet --list-sdks 2^>nul') do (
    if %%v GEQ 8 set "HAS_SDK=1"
)
if not defined HAS_SDK goto :no_sdk

set "OUT=%~dp0publish"
if exist "%OUT%" rmdir /s /q "%OUT%"
if exist "%OUT%" (
    echo [실패] publish 폴더를 비울 수 없습니다. 실행 중인 플레이어를 종료한 뒤 다시 시도하세요.
    goto :fail
)

echo Release 빌드 중입니다. 처음 실행하면 시간이 걸릴 수 있습니다...
dotnet publish "%~dp0MediaPlayer.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "%OUT%"
if errorlevel 1 goto :fail
if not exist "%OUT%\DunnaeMediaPlayer.exe" goto :fail

echo.
echo [성공] 실행 파일이 생성되었습니다:
echo   %OUT%\DunnaeMediaPlayer.exe
echo.
explorer /select,"%OUT%\DunnaeMediaPlayer.exe"
pause
exit /b 0

:no_sdk
echo [실패] .NET 8 SDK를 찾을 수 없습니다.
echo 다음 주소에서 .NET 8 SDK (Windows x64)를 설치한 뒤 다시 실행하세요.
echo   https://dotnet.microsoft.com/download/dotnet/8.0
echo.
pause
exit /b 1

:fail
echo.
echo [실패] EXE 빌드에 실패했습니다. 위의 오류 메시지를 확인하세요.
echo.
pause
exit /b 1
