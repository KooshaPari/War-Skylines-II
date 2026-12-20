@echo off
set PY=C:\Python314\python.exe
set CTL=C:\Users\koosh\CodeProjects\War-Skylines-II\tools\cs2ctl.py
set LOG=C:\Users\koosh\CodeProjects\War-Skylines-II\tools\v6-launch.log
echo ===LAUNCH=== > "%LOG%"
"%PY%" "%CTL%" launch >> "%LOG%" 2>&1
echo LAUNCH_EXIT=%ERRORLEVEL% >> "%LOG%"
echo ===PLAY=== >> "%LOG%"
"%PY%" "%CTL%" play --timeout 180 >> "%LOG%" 2>&1
echo PLAY_EXIT=%ERRORLEVEL% >> "%LOG%"
echo ===AWAIT=== >> "%LOG%"
"%PY%" "%CTL%" await-mod --timeout 300 >> "%LOG%" 2>&1
echo AWAIT_EXIT=%ERRORLEVEL% >> "%LOG%"
echo ===DONE=== >> "%LOG%"
