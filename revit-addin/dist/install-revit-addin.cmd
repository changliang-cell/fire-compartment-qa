@echo off
setlocal EnableExtensions EnableDelayedExpansion
chcp 65001 >nul

set "SCRIPT_DIR=%~dp0"
if "%SCRIPT_DIR:~-1%"=="\" set "SCRIPT_DIR=%SCRIPT_DIR:~0,-1%"

set "TARGET_APPDATA=%APPDATA%"
set "SILENT=0"
set "FORCE=0"

:parse_args
if "%~1"=="" goto args_done
if /I "%~1"=="/silent" (
  set "SILENT=1"
  shift
  goto parse_args
)
if /I "%~1"=="/force" (
  set "FORCE=1"
  shift
  goto parse_args
)
if /I "%~1"=="/test-appdata" (
  set "TARGET_APPDATA=%~2"
  shift
  shift
  goto parse_args
)
shift
goto parse_args
:args_done

echo ============================================================
echo   FireCompartmentQA - Revit 2024 / 2025 / 2026 / 2027 Installer
echo ============================================================
echo.

if "%FORCE%"=="0" if "%TARGET_APPDATA%"=="%APPDATA%" (
  tasklist /FI "IMAGENAME eq Revit.exe" 2>nul | find /I "Revit.exe" >nul
  if not errorlevel 1 (
    echo [WARN] 偵測到 Revit.exe 正在執行中。建議先關閉 Revit 再安裝外掛，以免 DLL 被鎖定。
    if "%SILENT%"=="0" (
      set /p "CONT=是否仍要繼續複製安裝？(Y/N): "
      if /I not "!CONT!"=="Y" exit /b 1
    )
  )
)

set "INSTALLED_COUNT=0"

for %%V in (2024 2025 2026 2027) do (
  set "DO_INSTALL=0"
  if exist "C:\Program Files\Autodesk\Revit %%V\Revit.exe" set "DO_INSTALL=1"
  if exist "%TARGET_APPDATA%\Autodesk\Revit\Addins\%%V" set "DO_INSTALL=1"
  if exist "C:\Program Files\Autodesk\Revit\Addins\%%V" set "DO_INSTALL=1"

  if "!DO_INSTALL!"=="1" (
    set "ADDIN_BASE=%TARGET_APPDATA%\Autodesk\Revit\Addins\%%V"
    set "DEST_DIR=!ADDIN_BASE!\FireCompartmentQA"
    set "RULES_DIR=!DEST_DIR!\rules"
    set "TMPL_DIR=!DEST_DIR!\templates"

    echo [INSTALL] 偵測到 Revit %%V，正在部署至 "!ADDIN_BASE!" ...
    if not exist "!ADDIN_BASE!" mkdir "!ADDIN_BASE!"
    if not exist "!DEST_DIR!" mkdir "!DEST_DIR!"
    if not exist "!RULES_DIR!" mkdir "!RULES_DIR!"
    if not exist "!TMPL_DIR!" mkdir "!TMPL_DIR!"

    copy /Y "%SCRIPT_DIR%\FireCompartmentQA.addin" "!ADDIN_BASE!\FireCompartmentQA.addin" >nul
    if errorlevel 1 (
      echo [ERR] 複製 FireCompartmentQA.addin 失敗（Revit %%V）
      exit /b 1
    )

    copy /Y "%SCRIPT_DIR%\%%V\*" "!DEST_DIR!\" >nul
    if errorlevel 1 (
      echo [ERR] 複製 %%V 外掛組件失敗（請確認 Revit 未鎖定檔案）
      exit /b 1
    )

    copy /Y "%SCRIPT_DIR%\rules\*.json" "!RULES_DIR!\" >nul
    if errorlevel 1 (
      echo [ERR] 複製規則檔失敗（Revit %%V）
      exit /b 1
    )

    copy /Y "%SCRIPT_DIR%\templates\FireCompartment_SharedParams.txt" "!TMPL_DIR!\FireCompartment_SharedParams.txt" >nul
    if errorlevel 1 (
      echo [ERR] 複製共用參數定義檔失敗（Revit %%V）
      exit /b 1
    )

    echo [OK] Revit %%V 部署完成！
    set /a INSTALLED_COUNT+=1
  )
)

echo.
if "%INSTALLED_COUNT%"=="0" (
  echo [WARN] 本機未偵測到 Revit 2024 / 2025 / 2026 / 2027 安裝目錄或 Addins 資料夾。
  echo 若您的 Revit 安裝於非預設路徑，請手動將對應版本資料夾內檔案與 FireCompartmentQA.addin 複製至：
  echo   %%APPDATA%%\Autodesk\Revit\Addins\^<版本^>\
) else (
  echo 已完成 %INSTALLED_COUNT% 個 Revit 版本之外掛安裝。
  echo 下次啟動 Revit 時，請點選功能區頁籤「防火區劃 QA」-^>「防火區劃 法規檢核」或「防火區劃 底盤建置」。
)

if "%SILENT%"=="0" (
  echo.
  pause
)
exit /b 0
