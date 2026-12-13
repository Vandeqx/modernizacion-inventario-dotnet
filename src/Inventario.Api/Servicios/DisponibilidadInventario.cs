using Inventario.Api.Dominio;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Oracle.ManagedDataAccess.Client;

namespace Inventario.Api.Servicios;

public sealed class DisponibilidadInventario(IRepositorioInventario repositorio) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await repositorio.ComprobarDisponibilidadAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (OracleException error)
        {
            return HealthCheckResult.Unhealthy("Oracle o las tablas de inventario no están disponibles.", error);
        }
    }
}
