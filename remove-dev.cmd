@echo off
rem Removes the dev version of every mod in mods\ (or the ones named) from the mod manager profile:
rem deletes BepInEx\plugins\<Team>-<Mod>-dev\ (what deploy-dev.cmd / a normal build put there).
rem Versions installed through the mod manager and the mods' config files are not touched.
rem Usage: remove-dev.cmd            (every mod)
rem        remove-dev.cmd CaliMods   (only the mods named)

setlocal EnableDelayedExpansion
cd /d "%~dp0"

set "MODS=%*"
if "%MODS%"=="" (
    for /d %%D in (mods\*) do if exist "mods\%%~nxD\%%~nxD.csproj" set "MODS=!MODS! %%~nxD"
)

set REMOVED=0
for %%M in (%MODS%) do (
    if not exist "mods\%%M\%%M.csproj" (
        echo No project mods\%%M\%%M.csproj, skipped.
    ) else (
        for /f "usebackq delims=" %%P in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:CsProfileDir`) do set "PROFILE=%%P"
        for /f "usebackq delims=" %%T in (`dotnet msbuild "mods\%%M\%%M.csproj" -nologo -getProperty:ThunderstoreTeam`) do set "TEAM=%%T"
        set "DEVDIR=!PROFILE!\BepInEx\plugins\!TEAM!-%%M-dev"
        if exist "!DEVDIR!\" (
            rmdir /s /q "!DEVDIR!"
            if exist "!DEVDIR!\" (
                echo Could not remove "!DEVDIR!" ^(is the game running?^)
            ) else (
                echo Removed "!DEVDIR!"
                set /a REMOVED+=1
            )
        ) else (
            echo %%M: no dev version installed.
        )
    )
)

echo.
echo %REMOVED% dev version(s) removed.
exit /b 0
