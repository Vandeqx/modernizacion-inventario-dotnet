# Modernización de inventario a .NET 10

Una migración reproducible de las operaciones de stock. El sistema legado de referencia es un cliente de consola .NET Framework 4.8 que ejecuta un procedimiento PL/SQL. La API REST lleva la regla de stock a C# en .NET 10 y conserva las tablas, los identificadores y el historial en Oracle.

## Probar la API en Windows

Con el SDK de .NET 10 instalado, abre `Iniciar.cmd`. La primera ejecución restaura las dependencias de NuGet. Cuando la consola indique que el servicio está escuchando, abre `127.0.0.1:5180/swagger` en el navegador.

La demo en memoria empieza con un catálogo ficticio. Los cambios duran hasta que se detiene la API. En una terminal, puedes ejecutar el siguiente comando.

    dotnet run --project src/Inventario.Api --no-launch-profile -- --urls http://127.0.0.1:5180 --Inventario:Proveedor Memoria --Inventario:Swagger true

### Recorrido en Swagger

1. Consulta `GET /api/productos/BOD-101`. La caja de cartón empieza con 4 unidades.
2. En `POST /api/movimientos`, envía el ejemplo de abajo. La API responde 409 y conserva 4 unidades.
3. Cambia el tipo a `entrada` y la cantidad a 10. La respuesta 201 devuelve un saldo de 14.
4. Reenvía exactamente la última solicitud. La API devuelve 200 y el movimiento original. Cambia la cantidad conservando el identificador para comprobar el conflicto 409.
5. Consulta `GET /api/productos/BOD-101/movimientos` para ver el historial.

```json
{
  "operacionId": "f7b124b3-2e4f-495c-9da8-498f939c68c7",
  "codigo": "BOD-101",
  "tipo": "salida",
  "cantidad": 6
}
```

## Ejecutar con Oracle y Docker

Con Docker Compose, copia `.env.example` a `.env` y completa `ORACLE_ADMIN_PASSWORD` y `ORACLE_APP_PASSWORD` con dos valores propios. Para la demo, usa contraseñas largas que combinen mayúsculas, minúsculas y números. Arranca los contenedores con el siguiente comando.

    docker compose up --build --wait --wait-timeout 480

La primera ejecución descarga Oracle Database Free y crea el esquema `INVENTARIO` en `FREEPDB1` con datos ficticios. Swagger usa el puerto 5180, configurable con `API_PORT`. El servicio guarda los movimientos en el volumen `datos-oracle`. Puedes detener los contenedores con `docker compose down` y conservar los datos.

Para ejecutar solo la API desde el SDK contra una base Oracle existente, configura `Inventario__Proveedor=Oracle` y `ConnectionStrings__Oracle` en el entorno. El esquema debe contener las tablas definidas en `database/`.

### Probar el cliente de .NET Framework

Con Oracle activo, ejecuta estos comandos en PowerShell en Windows. Sustituye `TU_CLAVE` por `ORACLE_APP_PASSWORD` y ajusta el puerto si lo cambiaste.

```powershell
dotnet build legacy/Inventario.Legado.csproj -c Release
$env:LEGACY_ORACLE_CONNECTION_STRING = 'User Id=inventario;Password=TU_CLAVE;Data Source=127.0.0.1:1521/FREEPDB1'
$legado = '.\legacy\bin\Release\net48\Inventario.Legado.exe'
& $legado listar
$id = [Guid]::NewGuid().ToString()
& $legado registrar $id BOD-101 entrada 10
& $legado movimientos BOD-101
```

Consulta el producto y su historial en Swagger. Deberías ver la entrada registrada por el legado y su identificador. Puedes usar `database/reconciliar.sql` en SQL*Plus para consultar saldos y movimientos en el corte.

## Antes, después y corte

| Etapa | Ruta de escritura | Datos |
| --- | --- | --- |
| Legado | Cliente .NET Framework 4.8 → procedimiento PL/SQL | Productos y movimientos en Oracle |
| Moderno | HTTP → servicio C# → transacción Oracle | Las mismas tablas y claves |

El procedimiento legado y la API bloquean la fila del producto al actualizarla, registran saldo y movimiento dentro de la misma transacción y comparten una clave única por operación. La API usa SQL parametrizado.

1. Antes del corte, pausa los escritores del legado y guarda un respaldo. Registra un inventario de control con los saldos, el recuento de movimientos y sus identificadores.
2. Conecta la API al esquema existente y comprueba que devuelve esos mismos datos. Ejecuta la prueba de continuidad sobre una base de demostración aparte.
3. Redirige los clientes a la API y verifica las escrituras. Si necesitas volver al legado, pausa la API y reactiva el cliente anterior apuntando al mismo esquema. El procedimiento seguirá leyendo los movimientos que guardó la API.

Los scripts de inicialización reproducen un esquema vacío para la demo. El corte de una base existente reutiliza su esquema sin volver a cargar los datos ficticios.

## Pruebas y automatización

    dotnet build Inventario.Modernizacion.slnx
    dotnet test tests/Inventario.Tests/Inventario.Tests.csproj

Las pruebas xUnit y Moq ejercitan las reglas de C#, la validación y el comportamiento ante reintentos y concurrencia. La prueba de Oracle ejecuta el procedimiento PL/SQL y la API en la misma base. Comprueba continuidad de datos, salidas simultáneas y colisiones de identificadores.

    python scripts/verificar_oracle.py

La prueba de Oracle escribe en la base ficticia y espera los saldos iniciales. Ejecútala contra un volumen de demostración recién creado. Si cambiaste el puerto, pasa `--api` con la dirección local de la API.

GitHub Actions compila ambos clientes, ejecuta las pruebas unitarias y levanta la demo con Docker para verificar Oracle. `AGENTS.md` registra las reglas y los comandos para el trabajo asistido en el repositorio.
