namespace Inventario.Api.Dominio;

public static class ReglasMovimientos
{
    public const int LimiteStock = 1_000_000_000;
    public const int LongitudCodigo = 32;

    public static string? NormalizarCodigo(string? codigo)
    {
        if (codigo?.Trim() is not { Length: > 0 and <= LongitudCodigo } limpio ||
            !char.IsAsciiLetterOrDigit(limpio[0]) ||
            limpio.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            return null;

        return limpio.ToUpperInvariant();
    }

    public static string TipoEnBase(TipoMovimiento tipo) => tipo switch
    {
        TipoMovimiento.Entrada => "entrada",
        TipoMovimiento.Salida => "salida",
        _ => throw new ArgumentOutOfRangeException(nameof(tipo))
    };

    public static TipoMovimiento? InterpretarTipo(string? tipo) => tipo?.Trim().ToLowerInvariant() switch
    {
        "entrada" => TipoMovimiento.Entrada,
        "salida" => TipoMovimiento.Salida,
        _ => null
    };

    public static ResultadoMovimiento ResolverRepeticion(OperacionInventario operacion, MovimientoInventario previo) =>
        previo.Codigo == operacion.Codigo && previo.Tipo == operacion.Tipo && previo.Cantidad == operacion.Cantidad
            ? new(EstadoMovimiento.Repetido, previo)
            : new(EstadoMovimiento.OperacionEnConflicto, Detalle: "El identificador ya corresponde a otro movimiento.");

    public static ResultadoMovimiento ProductoNoExiste() =>
        new(EstadoMovimiento.ProductoNoExiste, Detalle: "No existe un producto con ese código.");

    public static ResultadoMovimiento Calcular(OperacionInventario operacion, int stock, DateTimeOffset fechaUtc)
    {
        var saldo = operacion.Tipo switch
        {
            TipoMovimiento.Entrada => (long)stock + operacion.Cantidad,
            TipoMovimiento.Salida => (long)stock - operacion.Cantidad,
            _ => throw new ArgumentOutOfRangeException(nameof(operacion))
        };
        if (saldo < 0)
            return new(EstadoMovimiento.StockInsuficiente, Detalle: $"Quedan {stock} unidades del producto.");
        if (saldo > LimiteStock)
            return new(EstadoMovimiento.LimiteStock, Detalle: "La entrada supera el stock máximo de 1.000.000.000.");

        return new(EstadoMovimiento.Aplicado, new MovimientoInventario(
            operacion.OperacionId, operacion.Codigo, operacion.Tipo, operacion.Cantidad, (int)saldo, fechaUtc));
    }
}
