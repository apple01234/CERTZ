@echo off
cd /d "%~dp0\.."
echo [SERTZ Engine] Compiling C++20 engine to WASM...
node engine_sdk\build.mjs
if errorlevel 1 (
  echo [ERROR] Build failed. Ensure Node.js and Clang+LLD (wasm-ld) are installed.
  pause
  exit /b 1
)
echo [OK] Updated app\oath\engine.wasm
pause
