# Cliente legado

Consola de referencia en C# para .NET Framework 4.8. Consulta el catálogo y el libro de movimientos de Oracle mediante ODP.NET. El procedimiento PL/SQL aplica los movimientos y la consola confirma la transacción.

Desde la raíz del proyecto, en Windows con el SDK de .NET y el runtime de .NET Framework 4.8:

    dotnet build legacy/Inventario.Legado.csproj -c Release
    $env:LEGACY_ORACLE_CONNECTION_STRING = 'User Id=inventario;Password=CLAVE;Data Source=localhost:1521/FREEPDB1'
    $legado = '.\legacy\bin\Release\net48\Inventario.Legado.exe'
    & $legado listar
    & $legado movimientos BOD-101
    & $legado registrar 22222222-2222-4222-8222-222222222201 BOD-101 entrada 7
    & $legado registrar 22222222-2222-4222-8222-222222222201 BOD-101 entrada 7

Sustituye CLAVE por la del esquema local y ajusta el puerto si corresponde. El segundo registro devuelve el mismo saldo y fecha del primero. Si cambias el código, tipo o cantidad manteniendo ese UUID, se informa un conflicto. Usa un UUID nuevo para cada movimiento distinto.
