namespace Inventario.Api.Dominio;

public enum TipoMovimiento { Entrada, Salida }

public enum EstadoMovimiento
{
    Aplicado, Repetido, Invalido, ProductoNoExiste, StockInsuficiente, LimiteStock, OperacionEnConflicto
}

public sealed record ProductoInventario(string Codigo, string Nombre, int Stock, int Minimo);
public sealed record SolicitudMovimiento(Guid OperacionId, string? Codigo, string? Tipo, int Cantidad);
public sealed record OperacionInventario(Guid OperacionId, string Codigo, TipoMovimiento Tipo, int Cantidad);
public sealed record MovimientoInventario(Guid OperacionId, string Codigo, TipoMovimiento Tipo, int Cantidad,
    int Saldo, DateTimeOffset FechaUtc);

public sealed record ResultadoMovimiento(EstadoMovimiento Estado, MovimientoInventario? Movimiento = null,
    string? Detalle = null);
