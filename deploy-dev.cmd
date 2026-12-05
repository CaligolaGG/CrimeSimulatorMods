@echo off
rem Builds the dev version of every mod in mods\ (or the ones named) and copies it straight into the
rem mod manager profile: BepInEx\plugins\<Team>-<Mod>-dev\ (see DeployToProfile in Directory.Build.targets).
rem Then just "Start modded" in Thunderstore Mod Manager.
rem Usage: deploy-dev.cmd            (every mod)
rem        deploy-dev.cmd CaliMods   (only the mods named)
rem Undo with remove-dev.cmd.

setlocal EnableDelayedExpansion
cd /d "%~dp0"

set "MODS=%*"
if "%MODS%"=="" (
    for /d %%D in (mods\*) do if exist "mods\%%~nxD\%%~nxD.csproj" set "MODS=!MODS! %%~nxD"
)

set FAILED=
for %%M in (%MODS%) do (
    echo.
    echo ===== %%M =====
    if not exist "mods\%%M\%%M.csproj" (
        echo No project mods\%%M\%%M.csproj
        set "FAILED=!FAILED! %%M"
    ) else (
        for /f "usebackq delims=" %%P in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:CsProfileDir`) do set "PROFILE=%%P"
        if not exist "!PROFILE!\BepInEx" (
            echo BepInEx not found in the profile "!PROFILE!".
            echo Install BepInExPack in that profile and start the game modded once.
            set "FAILED=!FAILED! %%M"
        ) else (
            dotnet build "mods\%%M\%%M.csproj" -c Release -p:DeployToProfile=true -nologo -v:minimal
            if errorlevel 1 set "FAILED=!FAILED! %%M"
        )
    )
)

echo.
if defined FAILED (
    echo FAILED:%FAILED%
    exit /b 1
)
echo Dev versions deployed. Start the game modded from Thunderstore Mod Manager.
exit /b 0
