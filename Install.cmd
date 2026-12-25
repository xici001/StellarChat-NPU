@echo off
setlocal
pushd "%~dp0"
echo StellarChat - Windows x64
echo 1. AMD Ryzen AI NPU (FastFlowLM)
echo 2. Vulkan GPU (llama.cpp)
echo 3. CPU (llama.cpp)
choice /C 123 /N /M "Device [1,2,3]? "
if errorlevel 4 goto done
if errorlevel 3 (set "device=CPU") else if errorlevel 2 (set "device=GPU") else (set "device=NPU")
echo 1. Qwen3.5-4B   2. Qwen3.5-2B   3. Qwen3.5-0.8B   4. Qwen3.5-9B
choice /C 1234 /N /M "Model [1,2,3,4]? "
if errorlevel 5 goto done
if errorlevel 4 (set "size=9B") else if errorlevel 3 (set "size=0.8B") else if errorlevel 2 (set "size=2B") else (set "size=4B")
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Install.ps1" -Device %device% -Model %size%
if errorlevel 1 (echo Setup failed. Please see README.md.) else (echo Setup complete.)
:done
popd
pause
