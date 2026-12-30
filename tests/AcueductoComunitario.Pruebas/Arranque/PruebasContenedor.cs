using AcueductoComunitario.Aplicacion;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Infraestructura;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AcueductoComunitario.Pruebas.Arranque;

/// <summary>
/// Arma el contenedor de dependencias EXACTAMENTE como lo arman Api, Web y Trabajos y resuelve lo que
/// cada proceso resuelve al arrancar. Existe por el 29/12/2026: un ciclo DbContext → interceptor de
/// auditoría → IUsuarioActual → IUnidadDeTrabajo → DbContext dejaba la aplicación colgada en el
/// arranque sin imprimir nada, y ninguna prueba lo veía porque todas construían el contexto a mano.
/// Resolver el DbContext no abre la conexión, así que la cadena no necesita un servidor real.
/// </summary>
public sealed class PruebasContenedor
{
    private static IConfiguration Configuracion() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Acueducto"] = "Server=localhost;Database=PruebaContenedor;Trusted_Connection=True;TrustServerCertificate=True",
            ["AcueductoComunitario:Modo"] = "Local",
            ["AcueductoComunitario:AcueductoLocalId"] = "1",
            ["AcueductoComunitario:RutaArchivos"] = Path.Combine(Path.GetTempPath(), "acueducto-prueba-contenedor"),
            ["Jwt:Clave"] = "clave-de-prueba-de-al-menos-treinta-y-dos-caracteres",
        })
        .Build();

    private static ServiceProvider Contenedor(bool esProcesoSinHttp)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        if (!esProcesoSinHttp)
        {
            // Lo que el host web registra por su cuenta. Trabajos (Host genérico) no lo tiene, y la
            // prueba lo imita tal cual: el 29/12/2026 Trabajos se caía en Build() por registrar
            // SignInManager sin autenticación mientras esta prueba, con AddAuthentication para ambos, pasaba.
            servicios.AddAuthentication();
            servicios.AddDataProtection();
        }
        servicios.AgregarAplicacion();
        servicios.AgregarInfraestructura(Configuracion(), esProcesoSinHttp);
        return servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Theory]
    [InlineData(false)] // Api y Web
    [InlineData(true)]  // Trabajos e instalador
    public async Task El_contenedor_resuelve_el_DbContext_sin_ciclos(bool esProcesoSinHttp)
    {
        using var proveedor = Contenedor(esProcesoSinHttp);
        using var ambito = proveedor.CreateScope();

        // Con el ciclo, esta línea no terminaba nunca: la guarda es el tiempo.
        var tarea = Task.Run(() => ambito.ServiceProvider.GetRequiredService<AcueductoDbContext>());
        var terminada = await Task.WhenAny(tarea, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(terminada == tarea, "Resolver el DbContext no terminó: hay un ciclo en el contenedor.");
        Assert.NotNull(await tarea);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void El_contenedor_resuelve_lo_que_usa_el_arranque(bool esProcesoSinHttp)
    {
        using var proveedor = Contenedor(esProcesoSinHttp);
        using var ambito = proveedor.CreateScope();
        var sp = ambito.ServiceProvider;

        Assert.NotNull(sp.GetRequiredService<IUnidadDeTrabajo>());
        Assert.NotNull(sp.GetRequiredService<IAcueductoActual>());
        Assert.NotNull(sp.GetRequiredService<IUsuarioActual>());
        Assert.NotNull(sp.GetRequiredService<IMediador>());
        Assert.NotNull(sp.GetRequiredService<IAlmacenamiento>());
    }
}

