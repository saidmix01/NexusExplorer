@echo off
setlocal
cd /d "%~dp0"
title Compilar Nexus Explorer

echo.
echo === 1 de 5: comprobaciones ===
where dotnet >nul 2>nul || (echo No encuentro dotnet. Instala el SDK de .NET 10. & goto :error)
where git >nul 2>nul || (echo No encuentro git. & goto :error)
tasklist /fi "imagename eq NexusExplorer.App.exe" 2>nul | find /i "NexusExplorer.App.exe" >nul
if not errorlevel 1 (
  echo Nexus esta abierto. Haz clic derecho en su icono, junto al reloj, y elige Salir.
  echo Despues vuelve a abrir este archivo.
  goto :error
)

echo.
echo === 2 de 5: aplicar el parche ===
if not exist sesion_y_menu.patch (
  echo No hay parche pendiente.
  goto :revisar
)
git apply --ignore-whitespace --check sesion_y_menu.patch
if errorlevel 1 (echo El parche no encaja con los archivos actuales. No se cambio nada. & goto :error)
git apply --ignore-whitespace sesion_y_menu.patch
if errorlevel 1 goto :error
del sesion_y_menu.patch
echo Parche aplicado.

:revisar
rem Sin este arreglo, las pruebas sobrescriben la configuracion real de Nexus.
findstr /c:"stateDir" tests\NexusExplorer.Tests\LocalizationTests.cs >nul
if errorlevel 1 (echo Falta el arreglo que protege tu configuracion. No ejecuto las pruebas. & goto :error)

echo.
echo === 3 de 5: compilar ===
dotnet build NexusExplorer.slnx -c Release
if errorlevel 1 goto :error

echo.
echo === 4 de 5: pruebas ===
dotnet test NexusExplorer.slnx -c Release --no-build
if errorlevel 1 goto :error

echo.
echo === 5 de 5: generar el .exe ===
dotnet publish src\NexusExplorer.App\NexusExplorer.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish\win-x64
if errorlevel 1 goto :error

echo.
echo LISTO: publish\win-x64\NexusExplorer.App.exe
explorer /select,"%~dp0publish\win-x64\NexusExplorer.App.exe"
pause
exit /b 0

:error
echo.
echo SE DETUVO. Copia el texto de esta ventana y enviaselo a Claude.
pause
exit /b 1
