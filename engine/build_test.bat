@echo off
cd /d "%~dp0\.."
echo [SERTZ Engine] Running C++20 engine unit tests...
node engine_sdk\build.mjs --test
if errorlevel 1 (
  echo [ERROR] Tests failed.
  pause
  exit /b 1
)
echo [OK] All C++ engine tests passed!
pause
