@echo off
cd /d "%~dp0\.."
echo [SERTZ Engine] Rebuilding SERTZ-Oath.exe (MinGW-w64)...
x86_64-w64-mingw32-g++ -std=c++20 -O2 -Wall -Wextra -Werror -static -static-libgcc -static-libstdc++ -mwindows -municode -s engine_sdk\win32_launcher.cpp -o SERTZ-Oath.exe -lws2_32 -lshell32
if errorlevel 1 (
  echo [ERROR] MinGW-w64 build failed.
  pause
  exit /b 1
)
echo [OK] Rebuilt SERTZ-Oath.exe
pause
