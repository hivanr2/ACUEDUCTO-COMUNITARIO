using AcueductoComunitario.Aplicacion;
using AcueductoComunitario.Aplicacion.Acueductos;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Aplicacion.ProteccionDatos;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Compartido;
using AcueductoComunitario.Infraestructura;
using AcueductoComunitario.Infraestructura.Identidad;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration).WriteTo.Console());

builder.Services.AgregarAplicacion();
builder.Services.AgregarInfraestructura(builder.Configuration);

// JWT de corta vida para la PWA de campo, el portal y terceros (OpcionesJwt, sección "Jwt").
var jwt = builder.Configuration.GetSection(OpcionesJwt.Seccion).Get<OpcionesJwt>() ?? new OpcionesJwt();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Emisor,
            ValidateAudience = true,
            ValidAudience = jwt.Audiencia,
            ValidateLifetime = true,
            IssuerSigningKey = jwt.ClaveSimetrica(),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();

var app = builder.Build();

// Instalador (fase 0): crea el esquema desde el modelo y aplica Row-Level Security. En la fase 6
// esto pasa a migraciones EF Core aplicadas automáticamente.
if (args.Contains("--crear-esquema"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AcueductoComunitario.Infraestructura.Persistencia.AcueductoDbContext>();
    await db.Database.EnsureCreatedAsync();
    await using var stream = typeof(AcueductoComunitario.Infraestructura.Persistencia.AcueductoDbContext).Assembly.GetManifestResourceStream("rls.sql")!;
    using var lector = new StreamReader(stream);
    foreach (var lote in (await lector.ReadToEndAsync()).Split("\nGO", StringSplitOptions.RemoveEmptyEntries))
        if (!string.IsNullOrWhiteSpace(lote)) await db.Database.ExecuteSqlRawAsync(lote);
    Console.WriteLine("Esquema creado y Row-Level Security aplicada.");
    return;
}

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseAuthentication();
app.UsarAcueductoActual();
app.UseAuthorization();

var api = app.MapGroup("/api/v1");

api.MapGet("/salud", () => Results.Ok(new { estado = "ok", version = typeof(Program).Assembly.GetName().Version?.ToString() }))
   .AllowAnonymous();

// Sesión: correo + contraseña → JWT de acceso (15 min) + refresh (30 días, rotación en cada uso).
api.MapPost("/sesion", async (
        [FromBody] IniciarSesionDto dto, UserManager<Usuario> usuarios, SignInManager<Usuario> ingreso, EmisorJwt emisor,
        AcueductoComunitario.Infraestructura.Persistencia.AcueductoDbContext db, IOptions<OpcionesSistema> sistema, CancellationToken ct) =>
    {
        var usuario = await usuarios.FindByEmailAsync(dto.Correo);
        if (usuario is null || !usuario.Activo) return Results.Unauthorized();

        // lockoutOnFailure: bloquea tras 5 intentos fallidos (Lockout.MaxFailedAccessAttempts).
        var resultado = await ingreso.CheckPasswordSignInAsync(usuario, dto.Contrasena, lockoutOnFailure: true);
        if (resultado.IsLockedOut) return Results.Problem("Cuenta bloqueada temporalmente por intentos fallidos.", statusCode: StatusCodes.Status423Locked);
        if (!resultado.Succeeded) return Results.Unauthorized();

        int acueductoId;
        if (sistema.Value.Modo == ModoOperacion.Local)
        {
            acueductoId = sistema.Value.AcueductoLocalId
                ?? throw new InvalidOperationException("Modo Local requiere AcueductoComunitario:AcueductoLocalId.");
        }
        else
        {
            var pertenencias = await db.UsuariosAcueductoSet.IgnoreQueryFilters()
                .Where(u => u.UsuarioId == usuario.Id && u.Activo)
                .Select(u => u.AcueductoId)
                .ToListAsync(ct);
            if (dto.AcueductoId is int pedido)
            {
                if (!pertenencias.Contains(pedido) && !usuario.EsProveedor) return Results.Forbid();
                acueductoId = pedido;
            }
            else if (pertenencias.Count == 1)
            {
                acueductoId = pertenencias[0];
            }
            else
            {
                return Results.BadRequest(ResultadoDto.Error(pertenencias.Count == 0
                    ? "El usuario no pertenece a ningún acueducto."
                    : "El usuario pertenece a varios acueductos: indique acueductoId."));
            }
        }

        var par = await emisor.EmitirParAsync(usuario, acueductoId, ct);
        return Results.Ok(new SesionDto(par.Acceso, par.Refresh, par.ExpiraUtc, par.AcueductoId, par.Rol));
    })
   .AllowAnonymous();

api.MapPost("/sesion/refrescar", async ([FromBody] RefrescarSesionDto dto, EmisorJwt emisor, CancellationToken ct) =>
    {
        var par = await emisor.RotarAsync(dto.Refresh, ct);
        return par is null
            ? Results.Unauthorized()
            : Results.Ok(new SesionDto(par.Acceso, par.Refresh, par.ExpiraUtc, par.AcueductoId, par.Rol));
    })
   .AllowAnonymous();

api.MapPost("/sesion/cerrar", async ([FromBody] RefrescarSesionDto dto, EmisorJwt emisor, CancellationToken ct) =>
        await emisor.RevocarAsync(dto.Refresh, ct) ? Results.NoContent() : Results.NotFound())
   .RequireAuthorization();

api.MapGet("/acueductos", async (IMediador mediador, CancellationToken ct) =>
        Results.Ok(await mediador.ConsultarAsync(new ListarAcueductos(), ct)))
   .RequireAuthorization();

api.MapPost("/acueductos", async ([FromBody] CrearAcueductoDto dto, IMediador mediador, IAcueductoActual actual, CancellationToken ct) =>
    {
        if (!actual.EsProveedor) return Results.Forbid();
        var periodicidad = Enum.TryParse<Periodicidad>(dto.Periodicidad, true, out var p) ? p : Periodicidad.Bimestral;
        var resultado = await mediador.EnviarAsync(new CrearAcueducto(dto.Nombre, dto.Codigo, periodicidad), ct);
        return resultado.Exito ? Results.Created($"/api/v1/acueductos/{resultado.Id}", resultado) : Results.BadRequest(resultado);
    })
   .RequireAuthorization();

api.MapPost("/proteccion-datos/autorizaciones", async ([FromBody] RegistrarAutorizacionDatosDto dto, IMediador mediador, IUsuarioActual usuario, CancellationToken ct) =>
    {
        if (!usuario.TienePermiso("suscriptores", "crear")) return Results.Forbid();
        var tipo = Enum.TryParse<TipoAutorizacion>(dto.Tipo, true, out var t) ? t : TipoAutorizacion.Firmada;
        var resultado = await mediador.EnviarAsync(
            new RegistrarAutorizacionDatos(dto.DocumentoTitular, dto.NombreTitular, tipo, dto.Fecha, dto.RutaEvidencia), ct);
        return resultado.Exito ? Results.Created($"/api/v1/proteccion-datos/autorizaciones/{resultado.Id}", resultado) : Results.BadRequest(resultado);
    })
   .RequireAuthorization();

app.Run();

public partial class Program;
