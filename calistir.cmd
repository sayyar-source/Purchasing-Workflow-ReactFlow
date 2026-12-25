@echo off
cd /d "%~dp0"
dotnet build src\Api\SatinAlma.Api.csproj -v quiet || (pause & exit /b 1)
start "" /min cmd /c "timeout /t 5 >nul & start http://localhost:5080"
dotnet run --no-build --project src\Api\SatinAlma.Api.csproj
pause
