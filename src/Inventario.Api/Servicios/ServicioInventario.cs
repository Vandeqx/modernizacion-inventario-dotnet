using Inventario.Api.Dominio;

namespace Inventario.Api.Servicios;

public sealed class ServicioInventario(IRepositorioInventario repositorio, TimeProvider reloj)
{
    public Task<ResultadoMovimiento> RegistrarAsync(SolicitudMovimiento solicitud, CancellationToken cancelacion = default)
    {
        if (solicitud.OperacionId == Guid.Empty)
            return Invalido("Ingresá un identificador de operación UUID distinto de cero.");

        var codigo = ReglasMovimientos.NormalizarCodigo(solicitud.Codigo);
        if (codigo is null)
            return Invalido("El código admite de 1 a 32 caracteres alfanuméricos, con punto, guion o guion bajo después del primero.");

        var tipo = ReglasMovimientos.InterpretarTipo(solicitud.Tipo);
        if (tipo is null)
            return Invalido("El tipo de movimiento debe ser entrada o salida.");

        if (solicitud.Cantidad is < 1 or > ReglasMovimientos.LimiteStock)
            return Invalido("La cantidad debe estar entre 1 y 1.000.000.000.");

        var operacion = new OperacionInventario(solicitud.OperacionId, codigo, tipo.Value, solicitud.Cantidad);
        var ticks = reloj.GetUtcNow().UtcTicks;
        var fechaUtc = new DateTimeOffset(ticks - ticks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
        return repositorio.RegistrarAsync(operacion, fechaUtc, cancelacion);
    }

    private static Task<ResultadoMovimiento> Invalido(string detalle) =>
        Task.FromResult(new ResultadoMovimiento(EstadoMovimiento.Invalido, Detalle: detalle));
}
