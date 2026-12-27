@echo off
cd /d "%~dp0"
if exist "publish\DeadlockFlowchart.exe" (
  start "" "publish\DeadlockFlowchart.exe"
) else (
  start "" "bin\Debug\net8.0-windows\DeadlockFlowchart.exe"
)
