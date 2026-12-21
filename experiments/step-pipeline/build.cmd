@echo off
setlocal
pushd "%~dp0..\.." || exit /b 1
if not defined VCVARS64 set "VCVARS64=%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat"
if not defined CUDA_ARCH set "CUDA_ARCH=sm_89"
set "CLI=src\Plato.CLI\bin\Release\net8.0\Plato.CLI.dll"
if not defined DOTNET_HOST_PATH set "DOTNET_HOST_PATH=%ProgramFiles%\dotnet\dotnet.exe"
set "OUT=%CD%\.temp\step-pipeline"
if not defined PYTHON_EXE set "PYTHON_EXE=python"
"%PYTHON_EXE%" -B experiments/step-pipeline/prepare.py "%OUT%\in" || exit /b 1
for %%D in (cpp cuda) do (
    if not exist "%OUT%\%%D" mkdir "%OUT%\%%D" || exit /b 1
    "%DOTNET_HOST_PATH%" "%CLI%" "%OUT%\in" "--out=%OUT%\%%D" --%%D --segments=StepByte,StepCompose,StepEnd,StepDecode,StepScale,StepResolve,StepTransform,StepPlan,StepAssemble,StepRebase || exit /b 1
)
set "PATH=%CUDA_PATH%\bin;%SystemRoot%\System32;%SystemRoot%"
call "%VCVARS64%" || exit /b 1
pushd "%OUT%" || exit /b 1
set "TEMP=%CD%"
set "TMP=%CD%"
cl /nologo /std:c++17 /LD /O2 /fp:precise /EHsc cpp\plato_pipeline.cpp /Fe:cpu.dll || exit /b 1
"%CUDA_PATH%\bin\nvcc.exe" -std=c++17 -arch=%CUDA_ARCH% -Xcompiler=/Zc:preprocessor --fmad=false -O3 --shared cuda\plato_pipeline.cu -o gpu.dll
set "RC=%ERRORLEVEL%"
popd
popd
exit /b %RC%
