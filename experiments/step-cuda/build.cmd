@echo off
setlocal
if not defined CUDA_PATH exit /b 1
if not defined VCVARS64 set "VCVARS64=%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat"
if not defined CUDA_ARCH set "CUDA_ARCH=sm_89"
set "PATH=%CUDA_PATH%\bin;%SystemRoot%\System32;%SystemRoot%"
call "%VCVARS64%" || exit /b 1
set "OUT=%~dp0..\..\.temp\step-cuda"
if not exist "%OUT%" mkdir "%OUT%" || exit /b 1
pushd "%OUT%" || exit /b 1
set "TEMP=%CD%"
set "TMP=%CD%"
"%CUDA_PATH%\bin\nvcc.exe" -std=c++17 -arch=%CUDA_ARCH% -Xcompiler=/Zc:preprocessor -O3 -lineinfo "%~dp0main.cu" -o step-cuda.exe
set "RC=%ERRORLEVEL%"
popd
exit /b %RC%
