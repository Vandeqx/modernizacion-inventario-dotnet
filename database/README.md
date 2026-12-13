# Base Oracle

Los scripts se ejecutan en un esquema de pruebas vacío. Crea primero el usuario que compartirá el cliente legado con la API y concede permiso para crear tablas y procedimientos. Con SQL*Plus, conecta al PDB con ese usuario y ejecuta en orden:

    WHENEVER SQLERROR EXIT FAILURE ROLLBACK
    SET DEFINE OFF
    @database/01-esquema.sql
    @database/02-procedimiento.sql
    @database/03-datos.sql

Con el entorno de contenedores, el arranque inicial hace este paso en el PDB FREEPDB1 usando el esquema INVENTARIO. Los datos incluyen dos productos y un movimiento de apertura para cada uno. La fila histórica de BOD-101 tiene el identificador 11111111-1111-4111-8111-111111111101, con 4 unidades y fecha del 15 de enero de 2024.

Para comparar la base antes y después del cambio de cliente, ejecuta @database/reconciliar.sql en una sesión nueva de SQL*Plus. El script usa una transacción de solo lectura, consulta los movimientos de apertura y muestra las diferencias entre el stock actual y el libro. La lista de diferencias debe quedar vacía si la base conserva el historial completo desde la apertura.
