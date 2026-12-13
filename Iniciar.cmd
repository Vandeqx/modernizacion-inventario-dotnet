@echo off
setlocal
pushd "%~dp0" || exit /b 1
where dotnet.exe >nul 2>nul
if errorlevel 1 (
    echo Instala el SDK de .NET 10 para iniciar la demo.
    pause
    popd
    exit /b 1
)
echo Cuando la API este lista, abre 127.0.0.1:5180/swagger en el navegador.
echo Presiona Ctrl+C para detenerla.
dotnet run --project "src\Inventario.Api" --no-launch-profile -- --urls http://127.0.0.1:5180 --Inventario:Proveedor Memoria --Inventario:Swagger true
set "resultado=%errorlevel%"
popd
if not "%resultado%"=="0" pause
exit /b %resultado%
