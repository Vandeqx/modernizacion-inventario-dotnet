using Inventario.Api.Dominio;

namespace Inventario.Api.Datos;

public sealed class RepositorioEnMemoria : IRepositorioInventario
{
    private readonly object _sincronizacion = new();
    private readonly Dictionary<string, ProductoInventario> _productos = new(StringComparer.Ordinal)
    {
        ["BOD-101"] = new("BOD-101", "Caja de cartón", 4, 10),
        ["BOD-205"] = new("BOD-205", "Bolsa de embalaje", 28, 12)
    };
    private readonly Dictionary<Guid, MovimientoInventario> _movimientos = new[]
    {
        new MovimientoInventario(Guid.Parse("11111111-1111-4111-8111-111111111101"), "BOD-101",
            TipoMovimiento.Entrada, 4, 4, new DateTimeOffset(2024, 1, 15, 12, 0, 0, TimeSpan.Zero)),
        new MovimientoInventario(Guid.Parse("11111111-1111-4111-8111-111111111102"), "BOD-205",
            TipoMovimiento.Entrada, 28, 28, new DateTimeOffset(2024, 1, 15, 12, 0, 1, TimeSpan.Zero))
    }.ToDictionary(m => m.OperacionId);

    public Task<IReadOnlyList<ProductoInventario>> ListarAsync(CancellationToken cancelacion)
    {
        cancelacion.ThrowIfCancellationRequested();
        lock (_sincronizacion)
            return Task.FromResult<IReadOnlyList<ProductoInventario>>(_productos.Values.OrderBy(p => p.Codigo).ToArray());
    }

    public Task<ProductoInventario?> ObtenerAsync(string codigo, CancellationToken cancelacion)
    {
        cancelacion.ThrowIfCancellationRequested();
        lock (_sincronizacion)
            return Task.FromResult(_productos.GetValueOrDefault(codigo));
    }

    public Task<IReadOnlyList<MovimientoInventario>> ListarMovimientosAsync(string codigo, int limite,
        CancellationToken cancelacion)
    {
        cancelacion.ThrowIfCancellationRequested();
        lock (_sincronizacion)
            return Task.FromResult<IReadOnlyList<MovimientoInventario>>(_movimientos.Values
                .Where(m => m.Codigo == codigo).OrderByDescending(m => m.FechaUtc)
                .ThenByDescending(m => m.OperacionId).Take(limite).ToArray());
    }

    public Task<MovimientoInventario?> ObtenerMovimientoAsync(Guid operacionId, CancellationToken cancelacion)
    {
        cancelacion.ThrowIfCancellationRequested();
        lock (_sincronizacion)
            return Task.FromResult(_movimientos.GetValueOrDefault(operacionId));
    }

    public Task<ResultadoMovimiento> RegistrarAsync(OperacionInventario operacion, DateTimeOffset fechaUtc,
        CancellationToken cancelacion)
    {
        lock (_sincronizacion)
        {
            cancelacion.ThrowIfCancellationRequested();
            if (_movimientos.TryGetValue(operacion.OperacionId, out var anterior))
                return Task.FromResult(ReglasMovimientos.ResolverRepeticion(operacion, anterior));
            if (!_productos.TryGetValue(operacion.Codigo, out var producto))
                return Task.FromResult(ReglasMovimientos.ProductoNoExiste());

            var resultado = ReglasMovimientos.Calcular(operacion, producto.Stock, fechaUtc);
            if (resultado.Movimiento is { } movimiento)
            {
                _movimientos.Add(movimiento.OperacionId, movimiento);
                _productos[producto.Codigo] = producto with { Stock = movimiento.Saldo };
            }
            return Task.FromResult(resultado);
        }
    }

    public Task ComprobarDisponibilidadAsync(CancellationToken cancelacion)
    {
        cancelacion.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
