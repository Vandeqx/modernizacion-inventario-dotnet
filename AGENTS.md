# Instrucciones del proyecto

- Trabaja en español para la documentación, mensajes públicos y ejemplos del dominio. Conserva los nombres de las tecnologías y las convenciones de C#.
- Mantén el contrato de Oracle compatible entre el cliente .NET Framework y la API. Consulta el esquema y el procedimiento legado antes de cambiar una columna o una regla.
- Las operaciones de inventario conservan saldo no negativo y hacen atómica la escritura de saldo e historial. Un identificador de operación repetido devuelve el movimiento original si coincide la solicitud. Si cambia el contenido, devuelve un conflicto.
- Mantén los ejemplos con datos ficticios y las contraseñas en variables locales. Usa parámetros al enviar valores a Oracle.
- Ejecuta `dotnet build Inventario.Modernizacion.slnx` y `dotnet test tests/Inventario.Tests/Inventario.Tests.csproj`. Si modificas SQL, persistencia o el contenedor, comprueba también `python scripts/verificar_oracle.py` con una base de demo recién inicializada.
- Si cambia el contrato HTTP, actualiza su documentación y las pruebas. Distingue entre las verificaciones ejecutadas y las configuradas para CI.
