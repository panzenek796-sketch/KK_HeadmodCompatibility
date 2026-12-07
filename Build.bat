@echo off
setlocal
set /p "GAME=Enter full Koikatsu game folder path (without quotes): "
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo C# compiler not found & pause & exit /b 1)
set "MANAGED=%GAME%\CharaStudio_Data\Managed"
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /reference:"%MANAGED%\mscorlib.dll" /reference:"%MANAGED%\System.dll" /reference:"%MANAGED%\System.Xml.dll" /out:"%~dp0HeadmodCompatibility.dll" /reference:"%GAME%\BepInEx\core\BepInEx.dll" /reference:"%GAME%\BepInEx\core\0Harmony.dll" /reference:"%MANAGED%\UnityEngine.dll" "%~dp0EvaanCompatibility.cs" "%~dp0StudioFaceAnimator.cs" "%~dp0NativeFaceBridge.cs" "%~dp0BoneFaceBridge.cs" "%~dp0SkinningDiagnostics.cs" "%~dp0DefaultFiles.cs" "%~dp0RuntimeMouthWeights.cs" "%~dp0GeometryDiagnostics.cs" "%~dp0CharacterProfiles.cs" "%~dp0IrisCorrection.cs" /resource:"%~dp0config\EvaanCompatibility.mouth_limits.txt",EvaanCompatibility.mouth_limits.txt /resource:"%~dp0config\EvaanCompatibility.tongue_limits.txt",EvaanCompatibility.tongue_limits.txt /resource:"%~dp0config\EvaanCompatibility.mapping.txt",EvaanCompatibility.mapping.txt /resource:"%~dp0config\EvaanCompatibility.native_patterns.txt",EvaanCompatibility.native_patterns.txt /resource:"%~dp0StudioFaceAnimator\mapping.txt",manual.mapping.txt /resource:"%~dp0StudioFaceAnimator\cues.txt",manual.cues.txt
if errorlevel 1 (echo Build failed. Send the error text. & pause & exit /b 1)
echo Build complete. Copy HeadmodCompatibility.dll to BepInEx\plugins manually.
pause
