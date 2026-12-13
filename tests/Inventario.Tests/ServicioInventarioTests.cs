using Inventario.Api.Dominio;
using Inventario.Api.Servicios;
using Moq;
using Xunit;

namespace Inventario.Tests;

public sealed class ServicioInventarioTests
{
    private static readonly DateTimeOffset FechaUtc = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(" entrada ", TipoMovimiento.Entrada)]
    [InlineData(" SALIDA ", TipoMovimiento.Salida)]
    public async Task RegistraLaOperacionNormalizada(string tipoSolicitado, TipoMovimiento tipo)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        var operacion = new OperacionInventario(id, "BOD-101", tipo, 3);
        var saldo = tipo == TipoMovimiento.Entrada ? 7 : 1;
        var movimiento = new MovimientoInventario(id, operacion.Codigo, tipo, 3, saldo, FechaUtc);
        var repositorio = new Mock<IRepositorioInventario>(MockBehavior.Strict);
        repositorio.Setup(x => x.RegistrarAsync(operacion, FechaUtc, cancelacion))
            .ReturnsAsync(new ResultadoMovimiento(EstadoMovimiento.Aplicado, movimiento));
        var servicio = new ServicioInventario(repositorio.Object, new RelojFijo(FechaUtc.AddTicks(9)));

        var resultado = await servicio.RegistrarAsync(new(id, " bod-101 ", tipoSolicitado, 3), cancelacion);

        Assert.Equal(EstadoMovimiento.Aplicado, resultado.Estado);
        Assert.Equal(movimiento, resultado.Movimiento);
        repositorio.Verify(x => x.RegistrarAsync(operacion, FechaUtc, cancelacion), Times.Once);
        repositorio.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, "entrada", 1)]
    [InlineData(" ", "entrada", 1)]
    [InlineData(".BOD-101", "entrada", 1)]
    [InlineData("BOD/101", "entrada", 1)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "entrada", 1)]
    [InlineData("BOD-101", null, 1)]
    [InlineData("BOD-101", "devolución", 1)]
    [InlineData("BOD-101", "entrada", 0)]
    [InlineData("BOD-101", "salida", -1)]
    [InlineData("BOD-101", "entrada", ReglasMovimientos.LimiteStock + 1)]
    public async Task RechazaUnaSolicitudInvalidaAntesDeAccederAlRepositorio(string? codigo, string? tipo, int cantidad)
    {
        var repositorio = new Mock<IRepositorioInventario>(MockBehavior.Strict);
        var servicio = new ServicioInventario(repositorio.Object, new RelojFijo(FechaUtc));

        var resultado = await servicio.RegistrarAsync(new(Guid.NewGuid(), codigo, tipo, cantidad),
            TestContext.Current.CancellationToken);

        Assert.Equal(EstadoMovimiento.Invalido, resultado.Estado);
        Assert.Null(resultado.Movimiento);
        repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RechazaUnIdentificadorDeOperacionVacio()
    {
        var repositorio = new Mock<IRepositorioInventario>(MockBehavior.Strict);
        var servicio = new ServicioInventario(repositorio.Object, new RelojFijo(FechaUtc));

        var resultado = await servicio.RegistrarAsync(new(Guid.Empty, "BOD-101", "entrada", 1),
            TestContext.Current.CancellationToken);

        Assert.Equal(EstadoMovimiento.Invalido, resultado.Estado);
        Assert.Null(resultado.Movimiento);
        repositorio.VerifyNoOtherCalls();
    }

    private sealed class RelojFijo(DateTimeOffset fecha) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fecha;
    }
}
