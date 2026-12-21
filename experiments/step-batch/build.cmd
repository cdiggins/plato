@echo off
setlocal
pushd "%~dp0..\.." || exit /b 1
if not defined VCVARS64 set "VCVARS64=%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat"
if not defined CUDA_ARCH set "CUDA_ARCH=sm_89"
set "CLI=src\Plato.CLI\bin\Release\net8.0\Plato.CLI.dll"
if not defined DOTNET_HOST_PATH set "DOTNET_HOST_PATH=%ProgramFiles%\dotnet\dotnet.exe"
set "OUT=%CD%\.temp\step-batch"
for %%D in (cpp cuda) do (
    if not exist "%OUT%\%%D" mkdir "%OUT%\%%D" || exit /b 1
    "%DOTNET_HOST_PATH%" "%CLI%" demos/plato-src experiments/step-batch "--out=%OUT%\%%D" --%%D --batch-roots=StepByte:StepCompose:StepEnd,StepTurn || exit /b 1
)
set "PATH=%CUDA_PATH%\bin;%SystemRoot%\System32;%SystemRoot%"
call "%VCVARS64%" || exit /b 1
pushd "%OUT%" || exit /b 1
set "TEMP=%CD%"
set "TMP=%CD%"
cl /nologo /std:c++17 /LD /O2 /EHsc cpp\plato_batch.cpp /Fe:cpu.dll || exit /b 1
"%CUDA_PATH%\bin\nvcc.exe" -std=c++17 -arch=%CUDA_ARCH% -Xcompiler=/Zc:preprocessor -O3 --shared cuda\plato_batch.cu -o gpu.dll
set "RC=%ERRORLEVEL%"
popd
popd
exit /b %RC%
