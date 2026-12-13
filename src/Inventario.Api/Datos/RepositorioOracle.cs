using System.Data;
using System.Data.Common;
using Inventario.Api.Dominio;
using Oracle.ManagedDataAccess.Client;

namespace Inventario.Api.Datos;

public sealed class RepositorioOracle(string cadenaConexion) : IRepositorioInventario
{
    private const string SeleccionarProductos = "SELECT CODIGO, NOMBRE, STOCK, MINIMO FROM INV_PRODUCTOS";
    private const string SeleccionarMovimientos =
        "SELECT OPERACION_ID, CODIGO, TIPO, CANTIDAD, SALDO, FECHA_UTC FROM INV_MOVIMIENTOS";

    public async Task<IReadOnlyList<ProductoInventario>> ListarAsync(CancellationToken cancelacion)
    {
        await using var conexion = new OracleConnection(cadenaConexion);
        await conexion.OpenAsync(cancelacion);
        await using var comando = Preparar(conexion, SeleccionarProductos + " ORDER BY CODIGO");
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);

        var productos = new List<ProductoInventario>();
        while (await lector.ReadAsync(cancelacion))
            productos.Add(LeerProducto(lector));
        return productos;
    }

    public async Task<ProductoInventario?> ObtenerAsync(string codigo, CancellationToken cancelacion)
    {
        await using var conexion = new OracleConnection(cadenaConexion);
        await conexion.OpenAsync(cancelacion);
        return await ConsultarProductoAsync(conexion, codigo, cancelacion);
    }

    public async Task<IReadOnlyList<MovimientoInventario>> ListarMovimientosAsync(string codigo, int limite,
        CancellationToken cancelacion)
    {
        await using var conexion = new OracleConnection(cadenaConexion);
        await conexion.OpenAsync(cancelacion);
        await using var comando = Preparar(conexion, SeleccionarMovimientos + """

             WHERE CODIGO = :codigo
             ORDER BY FECHA_UTC DESC, OPERACION_ID DESC
             FETCH FIRST :limite ROWS ONLY
            """);
        Parametro(comando, "codigo", OracleDbType.Varchar2, codigo);
        Parametro(comando, "limite", OracleDbType.Int32, limite);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);

        var movimientos = new List<MovimientoInventario>();
        while (await lector.ReadAsync(cancelacion))
            movimientos.Add(LeerMovimiento(lector));
        return movimientos;
    }

    public async Task<MovimientoInventario?> ObtenerMovimientoAsync(Guid operacionId, CancellationToken cancelacion)
    {
        await using var conexion = new OracleConnection(cadenaConexion);
        await conexion.OpenAsync(cancelacion);
        return await ConsultarMovimientoAsync(conexion, operacionId, cancelacion);
    }

    public async Task<ResultadoMovimiento> RegistrarAsync(OperacionInventario operacion, DateTimeOffset fechaUtc,
        CancellationToken cancelacion)
    {
        await using var conexion = new OracleConnection(cadenaConexion);
        await conexion.OpenAsync(cancelacion);

        var previo = await ConsultarMovimientoAsync(conexion, operacion.OperacionId, cancelacion);
        if (previo is not null)
            return ReglasMovimientos.ResolverRepeticion(operacion, previo);

        await using var transaccion = (OracleTransaction)await conexion.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancelacion);
        var existe = await BloquearProductoAsync(conexion, operacion.Codigo, cancelacion);

        // Tras adquirir el bloqueo, se relee el UUID y el stock en sentencias nuevas.
        previo = await ConsultarMovimientoAsync(conexion, operacion.OperacionId, cancelacion);
        if (previo is not null)
            return ReglasMovimientos.ResolverRepeticion(operacion, previo);
        if (!existe)
            return ReglasMovimientos.ProductoNoExiste();

        var producto = await ConsultarProductoAsync(conexion, operacion.Codigo, cancelacion)
            ?? throw new DBConcurrencyException("El producto bloqueado desapareció.");
        var resultado = ReglasMovimientos.Calcular(operacion, producto.Stock, fechaUtc);
        if (resultado.Movimiento is not { } movimiento)
            return resultado;

        try
        {
            await InsertarMovimientoAsync(conexion, movimiento, cancelacion);
        }
        catch (OracleException ex) when (ex.Number == 1)
        {
            // Dos productos distintos pueden competir por el mismo UUID.
            await transaccion.RollbackAsync(CancellationToken.None);
            previo = await ConsultarMovimientoAsync(conexion, operacion.OperacionId, cancelacion);
            if (previo is null)
                throw;
            return ReglasMovimientos.ResolverRepeticion(operacion, previo);
        }

        await using var actualizar = Preparar(conexion,
            "UPDATE INV_PRODUCTOS SET STOCK = :saldo WHERE CODIGO = :codigo");
        Parametro(actualizar, "saldo", OracleDbType.Int32, movimiento.Saldo);
        Parametro(actualizar, "codigo", OracleDbType.Varchar2, movimiento.Codigo);
        if (await actualizar.ExecuteNonQueryAsync(cancelacion) != 1)
            throw new DBConcurrencyException("La actualización de stock no afectó al producto esperado.");

        await transaccion.CommitAsync(cancelacion);
        return resultado;
    }

    public async Task ComprobarDisponibilidadAsync(CancellationToken cancelacion)
    {
        await using var conexion = new OracleConnection(cadenaConexion);
        await conexion.OpenAsync(cancelacion);
        await using var comando = Preparar(conexion, """
            SELECT 1 FROM INV_PRODUCTOS WHERE 1 = 0
            UNION ALL
            SELECT 1 FROM INV_MOVIMIENTOS WHERE 1 = 0
            """);
        await comando.ExecuteScalarAsync(cancelacion);
    }

    private static async Task<ProductoInventario?> ConsultarProductoAsync(OracleConnection conexion, string codigo,
        CancellationToken cancelacion)
    {
        await using var comando = Preparar(conexion, SeleccionarProductos + " WHERE CODIGO = :codigo");
        Parametro(comando, "codigo", OracleDbType.Varchar2, codigo);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        return await lector.ReadAsync(cancelacion) ? LeerProducto(lector) : null;
    }

    private static async Task<bool> BloquearProductoAsync(OracleConnection conexion, string codigo, CancellationToken cancelacion)
    {
        await using var comando = Preparar(conexion,
            "SELECT CODIGO FROM INV_PRODUCTOS WHERE CODIGO = :codigo FOR UPDATE");
        Parametro(comando, "codigo", OracleDbType.Varchar2, codigo);
        return await comando.ExecuteScalarAsync(cancelacion) is not (null or DBNull);
    }

    private static async Task<MovimientoInventario?> ConsultarMovimientoAsync(OracleConnection conexion, Guid operacionId,
        CancellationToken cancelacion)
    {
        await using var comando = Preparar(conexion, SeleccionarMovimientos + " WHERE OPERACION_ID = :id");
        Parametro(comando, "id", OracleDbType.Varchar2, operacionId.ToString("D"));
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        return await lector.ReadAsync(cancelacion) ? LeerMovimiento(lector) : null;
    }

    private static async Task InsertarMovimientoAsync(OracleConnection conexion, MovimientoInventario movimiento,
        CancellationToken cancelacion)
    {
        await using var comando = Preparar(conexion, """
            INSERT INTO INV_MOVIMIENTOS (OPERACION_ID, CODIGO, TIPO, CANTIDAD, SALDO, FECHA_UTC)
            VALUES (:id, :codigo, :tipo, :cantidad, :saldo, :fecha)
            """);
        Parametro(comando, "id", OracleDbType.Varchar2, movimiento.OperacionId.ToString("D"));
        Parametro(comando, "codigo", OracleDbType.Varchar2, movimiento.Codigo);
        Parametro(comando, "tipo", OracleDbType.Varchar2, ReglasMovimientos.TipoEnBase(movimiento.Tipo));
        Parametro(comando, "cantidad", OracleDbType.Int32, movimiento.Cantidad);
        Parametro(comando, "saldo", OracleDbType.Int32, movimiento.Saldo);
        Parametro(comando, "fecha", OracleDbType.TimeStamp, movimiento.FechaUtc.UtcDateTime);
        await comando.ExecuteNonQueryAsync(cancelacion);
    }

    private static OracleCommand Preparar(OracleConnection conexion, string sql)
    {
        var comando = conexion.CreateCommand();
        comando.CommandText = sql;
        comando.BindByName = true;
        comando.CommandTimeout = 20;
        return comando;
    }

    private static void Parametro(OracleCommand comando, string nombre, OracleDbType tipo, object valor) =>
        comando.Parameters.Add(nombre, tipo).Value = valor;

    private static ProductoInventario LeerProducto(DbDataReader lector) =>
        new(lector.GetString(0), lector.GetString(1), lector.GetInt32(2), lector.GetInt32(3));

    private static MovimientoInventario LeerMovimiento(DbDataReader lector)
    {
        var tipo = ReglasMovimientos.InterpretarTipo(lector.GetString(2))
            ?? throw new DataException("La base contiene un tipo de movimiento desconocido.");
        var fechaUtc = DateTime.SpecifyKind(lector.GetDateTime(5), DateTimeKind.Utc);
        return new(Guid.ParseExact(lector.GetString(0), "D"), lector.GetString(1), tipo,
            lector.GetInt32(3), lector.GetInt32(4), fechaUtc);
    }
}
