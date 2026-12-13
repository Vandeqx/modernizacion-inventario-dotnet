using Inventario.Api.Datos;
using Inventario.Api.Dominio;
using Inventario.Api.Servicios;
using Xunit;

namespace Inventario.Tests;

public sealed class MovimientosTests
{
    private const string Codigo = "BOD-101";
    private const string OtroCodigo = "BOD-205";
    private readonly RepositorioEnMemoria repositorio = new();
    private readonly ServicioInventario servicio;

    public MovimientosTests() => servicio = new ServicioInventario(repositorio, TimeProvider.System);

    [Fact]
    public async Task UnaSalidaSinStockSuficienteConservaElSaldo()
    {
        var id = Guid.NewGuid();
        var resultado = await RegistrarAsync(Codigo, "salida", 6, id);

        Assert.Equal(EstadoMovimiento.StockInsuficiente, resultado.Estado);
        Assert.Null(resultado.Movimiento);
        Assert.Null(await repositorio.ObtenerMovimientoAsync(id, TestContext.Current.CancellationToken));
        Assert.Equal(4, await ObtenerStockAsync(Codigo));
    }

    [Fact]
    public async Task UnaSalidaPuedeDejarElStockEnCero()
    {
        var resultado = await RegistrarAsync(Codigo, "salida", 4);

        Assert.Equal(EstadoMovimiento.Aplicado, resultado.Estado);
        Assert.Equal(0, Assert.IsType<MovimientoInventario>(resultado.Movimiento).Saldo);
        Assert.Equal(0, await ObtenerStockAsync(Codigo));
    }

    [Fact]
    public async Task UnCodigoDesconocidoNoCreaUnProductoNiUnMovimiento()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        var resultado = await RegistrarAsync("NO-EXISTE", "entrada", 2, id);

        Assert.Equal(EstadoMovimiento.ProductoNoExiste, resultado.Estado);
        Assert.Null(resultado.Movimiento);
        Assert.Null(await repositorio.ObtenerAsync("NO-EXISTE", cancelacion));
        Assert.Null(await repositorio.ObtenerMovimientoAsync(id, cancelacion));
        Assert.Equal(4, await ObtenerStockAsync(Codigo));
    }

    [Fact]
    public async Task UnaEntradaPuedeAlcanzarElMaximoPeroNoSuperarlo()
    {
        var alLimite = await RegistrarAsync(Codigo, "entrada", ReglasMovimientos.LimiteStock - 4);
        var exceso = await RegistrarAsync(Codigo, "entrada", 1);

        Assert.Equal(EstadoMovimiento.Aplicado, alLimite.Estado);
        Assert.Equal(ReglasMovimientos.LimiteStock, Assert.IsType<MovimientoInventario>(alLimite.Movimiento).Saldo);
        Assert.Equal(EstadoMovimiento.LimiteStock, exceso.Estado);
        Assert.Null(exceso.Movimiento);
        Assert.Equal(ReglasMovimientos.LimiteStock, await ObtenerStockAsync(Codigo));
    }

    [Fact]
    public async Task LaMismaOperacionDevuelveElMovimientoOriginalSinModificarElSaldoActual()
    {
        var id = Guid.NewGuid();
        var original = await RegistrarAsync(Codigo, "salida", 2, id);
        var siguiente = await RegistrarAsync(Codigo, "entrada", 1);
        var reintento = await RegistrarAsync(" bod-101 ", " SALIDA ", 2, id);

        Assert.Equal(EstadoMovimiento.Aplicado, original.Estado);
        Assert.Equal(EstadoMovimiento.Aplicado, siguiente.Estado);
        Assert.Equal(EstadoMovimiento.Repetido, reintento.Estado);
        Assert.Equal(original.Movimiento, reintento.Movimiento);
        Assert.Equal(2, Assert.IsType<MovimientoInventario>(reintento.Movimiento).Saldo);
        Assert.Equal(3, await ObtenerStockAsync(Codigo));
    }

    [Theory]
    [InlineData(Codigo, "salida", 1)]
    [InlineData(Codigo, "entrada", 2)]
    [InlineData(OtroCodigo, "salida", 2)]
    public async Task CambiarLosDatosDeUnIdentificadorAplicadoProduceConflicto(string codigo, string tipo, int cantidad)
    {
        var id = Guid.NewGuid();
        var original = await RegistrarAsync(Codigo, "salida", 2, id);
        var conflicto = await RegistrarAsync(codigo, tipo, cantidad, id);

        Assert.Equal(EstadoMovimiento.Aplicado, original.Estado);
        Assert.Equal(EstadoMovimiento.OperacionEnConflicto, conflicto.Estado);
        Assert.Null(conflicto.Movimiento);
        Assert.Equal(2, await ObtenerStockAsync(Codigo));
        Assert.Equal(28, await ObtenerStockAsync(OtroCodigo));
    }

    [Fact]
    public async Task VariasSolicitudesConElMismoIdentificadorDescuentanUnaSolaVez()
    {
        var id = Guid.NewGuid();
        var cancelacion = TestContext.Current.CancellationToken;
        var solicitudes = Enumerable.Range(0, 4)
            .Select(_ => Task.Run(() => RegistrarAsync(Codigo, "salida", 2, id), cancelacion));

        var resultados = await Task.WhenAll(solicitudes);

        var aplicado = Assert.Single(resultados, x => x.Estado == EstadoMovimiento.Aplicado);
        Assert.Equal(3, resultados.Count(x => x.Estado == EstadoMovimiento.Repetido));
        Assert.All(resultados, resultado => Assert.Equal(aplicado.Movimiento, resultado.Movimiento));
        Assert.Equal(2, await ObtenerStockAsync(Codigo));
    }

    [Fact]
    public async Task DosSalidasEnParaleloNoPuedenSuperarElStock()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var primera = Task.Run(() => RegistrarAsync(Codigo, "salida", 3), cancelacion);
        var segunda = Task.Run(() => RegistrarAsync(Codigo, "salida", 3), cancelacion);

        var resultados = await Task.WhenAll(primera, segunda);

        Assert.Single(resultados, x => x.Estado == EstadoMovimiento.Aplicado);
        Assert.Single(resultados, x => x.Estado == EstadoMovimiento.StockInsuficiente);
        Assert.Equal(1, await ObtenerStockAsync(Codigo));
    }

    private Task<ResultadoMovimiento> RegistrarAsync(string codigo, string tipo, int cantidad, Guid? id = null) =>
        servicio.RegistrarAsync(new(id ?? Guid.NewGuid(), codigo, tipo, cantidad), TestContext.Current.CancellationToken);

    private async Task<int> ObtenerStockAsync(string codigo)
    {
        var producto = await repositorio.ObtenerAsync(codigo, TestContext.Current.CancellationToken);
        return Assert.IsType<ProductoInventario>(producto).Stock;
    }
}
