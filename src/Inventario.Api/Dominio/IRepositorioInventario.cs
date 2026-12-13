namespace Inventario.Api.Dominio;

public interface IRepositorioInventario
{
    Task<IReadOnlyList<ProductoInventario>> ListarAsync(CancellationToken cancelacion);
    Task<ProductoInventario?> ObtenerAsync(string codigo, CancellationToken cancelacion);
    Task<IReadOnlyList<MovimientoInventario>> ListarMovimientosAsync(string codigo, int limite, CancellationToken cancelacion);
    Task<MovimientoInventario?> ObtenerMovimientoAsync(Guid operacionId, CancellationToken cancelacion);
    Task<ResultadoMovimiento> RegistrarAsync(OperacionInventario operacion, DateTimeOffset fechaUtc, CancellationToken cancelacion);
    Task ComprobarDisponibilidadAsync(CancellationToken cancelacion);
}
