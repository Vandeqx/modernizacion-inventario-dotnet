using System.Text.Json;
using System.Text.Json.Serialization;
using Inventario.Api.Datos;
using Inventario.Api.Dominio;
using Inventario.Api.Servicios;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://localhost:5180");

switch (builder.Configuration["Inventario:Proveedor"]?.Trim().ToUpperInvariant())
{
    case "ORACLE":
        var conexion = builder.Configuration.GetConnectionString("Oracle");
        if (string.IsNullOrWhiteSpace(conexion))
            throw new InvalidOperationException("Configurá ConnectionStrings__Oracle para usar el proveedor Oracle.");
        builder.Services.AddSingleton<IRepositorioInventario>(new RepositorioOracle(conexion));
        break;
    case null or "MEMORIA":
        builder.Services.AddSingleton<IRepositorioInventario, RepositorioEnMemoria>();
        break;
    default:
        throw new InvalidOperationException("Inventario__Proveedor debe ser Memoria u Oracle.");
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ServicioInventario>();
builder.Services.AddProblemDetails();
builder.Services.Configure<RouteHandlerOptions>(opciones => opciones.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(opciones => opciones.SerializerOptions.Converters.Add(
    new JsonStringEnumConverter<TipoMovimiento>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
builder.Services.AddHealthChecks().AddCheck<DisponibilidadInventario>("inventario", tags: ["ready"]);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(opciones => opciones.SwaggerDoc("v1", new OpenApiInfo
{
    Title = "API de inventario",
    Version = "v1",
    Description = "Consulta de stock y registro de movimientos con identificadores de operación reutilizables."
}));

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Configuration.GetValue("Inventario:Swagger", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(opciones =>
    {
        opciones.SwaggerEndpoint("./v1/swagger.json", "Inventario v1");
        opciones.DocumentTitle = "API de inventario";
    });
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}
else
{
    app.MapGet("/", () => Results.Redirect("/api/productos")).ExcludeFromDescription();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = registro => registro.Tags.Contains("ready") });

var api = app.MapGroup("/api").WithTags("Inventario");
api.MapGet("/productos", async (IRepositorioInventario repositorio, CancellationToken cancelacion) =>
        TypedResults.Ok(await repositorio.ListarAsync(cancelacion)))
    .WithSummary("Listar productos y stock actual");

api.MapGet("/productos/{codigo}", ObtenerProductoAsync)
    .WithSummary("Consultar el stock de un producto")
    .Produces<ProductoInventario>()
    .ProducesProblem(StatusCodes.Status400BadRequest)
    .ProducesProblem(StatusCodes.Status404NotFound);

api.MapGet("/productos/{codigo}/movimientos", ObtenerMovimientosAsync)
    .WithSummary("Consultar los últimos movimientos de un producto")
    .WithDescription("El parámetro opcional limite acepta valores entre 1 y 200. El valor predeterminado es 100.")
    .Produces<IReadOnlyList<MovimientoInventario>>()
    .ProducesProblem(StatusCodes.Status400BadRequest)
    .ProducesProblem(StatusCodes.Status404NotFound);

api.MapGet("/movimientos/{operacionId:guid}", ObtenerMovimientoAsync)
    .WithName("ObtenerMovimiento")
    .WithSummary("Consultar un movimiento por identificador")
    .Produces<MovimientoInventario>()
    .ProducesProblem(StatusCodes.Status404NotFound);

api.MapPost("/movimientos", RegistrarMovimientoAsync)
    .WithSummary("Registrar una entrada o salida de stock")
    .WithDescription("El tipo debe ser entrada o salida y la cantidad debe ser un entero positivo. Usá un UUID por movimiento. Un reintento con los mismos datos devuelve el movimiento original.")
    .Produces<MovimientoInventario>(StatusCodes.Status201Created)
    .Produces<MovimientoInventario>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status400BadRequest)
    .ProducesProblem(StatusCodes.Status404NotFound)
    .ProducesProblem(StatusCodes.Status409Conflict);

app.Run();

static async Task<IResult> ObtenerProductoAsync(string codigo, IRepositorioInventario repositorio, CancellationToken cancelacion)
{
    var normalizado = ReglasMovimientos.NormalizarCodigo(codigo);
    if (normalizado is null)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Código de producto inválido.");

    var producto = await repositorio.ObtenerAsync(normalizado, cancelacion);
    return producto is null ? FaltaProducto() : Results.Ok(producto);
}

static async Task<IResult> ObtenerMovimientosAsync(string codigo, int? limite, IRepositorioInventario repositorio,
    CancellationToken cancelacion)
{
    var normalizado = ReglasMovimientos.NormalizarCodigo(codigo);
    if (normalizado is null)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Código de producto inválido.");

    var maximo = limite ?? 100;
    if (maximo is < 1 or > 200)
        return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "El límite debe estar entre 1 y 200.");

    if (await repositorio.ObtenerAsync(normalizado, cancelacion) is null)
        return FaltaProducto();
    return Results.Ok(await repositorio.ListarMovimientosAsync(normalizado, maximo, cancelacion));
}

static async Task<IResult> ObtenerMovimientoAsync(Guid operacionId, IRepositorioInventario repositorio,
    CancellationToken cancelacion)
{
    var movimiento = await repositorio.ObtenerMovimientoAsync(operacionId, cancelacion);
    return movimiento is null
        ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Movimiento no encontrado.")
        : Results.Ok(movimiento);
}

static async Task<IResult> RegistrarMovimientoAsync(SolicitudMovimiento solicitud, ServicioInventario inventario,
    CancellationToken cancelacion)
{
    var resultado = await inventario.RegistrarAsync(solicitud, cancelacion);
    return resultado.Estado switch
    {
        EstadoMovimiento.Aplicado when resultado.Movimiento is { } movimiento => Results.CreatedAtRoute(
            "ObtenerMovimiento", routeValues: new { operacionId = movimiento.OperacionId }, value: movimiento),
        EstadoMovimiento.Repetido when resultado.Movimiento is { } movimiento => Results.Ok(movimiento),
        EstadoMovimiento.Invalido => Results.Problem(statusCode: StatusCodes.Status400BadRequest,
            title: "Movimiento inválido.", detail: resultado.Detalle),
        EstadoMovimiento.ProductoNoExiste => FaltaProducto(),
        EstadoMovimiento.StockInsuficiente => Conflicto("Stock insuficiente.", resultado.Detalle),
        EstadoMovimiento.LimiteStock => Conflicto("Límite de stock superado.", resultado.Detalle),
        EstadoMovimiento.OperacionEnConflicto => Conflicto("Identificador de operación ya utilizado.", resultado.Detalle),
        _ => throw new InvalidOperationException("El repositorio devolvió un resultado de movimiento incompleto.")
    };
}

static IResult FaltaProducto() =>
    Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Producto no encontrado.");

static IResult Conflicto(string titulo, string? detalle) =>
    Results.Problem(statusCode: StatusCodes.Status409Conflict, title: titulo, detail: detalle);

public partial class Program;
