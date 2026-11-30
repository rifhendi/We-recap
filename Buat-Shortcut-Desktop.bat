@echo off
title Buat Shortcut Desktop We-Recap
color 0A

echo ========================================================
echo     MEMBUAT SHORTCUT DESKTOP WE-RECAP (SITE REMBANG)
echo ========================================================
echo.

powershell -ExecutionPolicy Bypass -Command "$ws = New-Object -ComObject WScript.Shell; $desktop = [Environment]::GetFolderPath('Desktop'); $s = $ws.CreateShortcut(\"$desktop\We-Recap Site Rembang.lnk\"); $s.TargetPath = '%~dp0We-Recap.exe'; $s.WorkingDirectory = '%~dp0'; $s.IconLocation = '%~dp0SiteAttendance\wwwroot\favicon.ico'; $s.Description = 'Aplikasi Rekap Absensi Engineer On Site - Manage Service SIG Rembang'; $s.Save()"

if exist "%USERPROFILE%\Desktop\We-Recap Site Rembang.lnk" (
    echo [SUKSES] Shortcut berhasil dibuat di Desktop Anda:
    echo "%USERPROFILE%\Desktop\We-Recap Site Rembang.lnk"
) else (
    echo [INFO] Shortcut dibuat di folder Desktop.
)

echo.
echo Sekarang Anda bisa langsung klik ganda ikon "We-Recap Site Rembang" di Desktop!
timeout /t 3 /nobreak >nul
