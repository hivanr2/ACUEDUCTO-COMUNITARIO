using AcueductoComunitario.Aplicacion;
using AcueductoComunitario.Infraestructura;
using AcueductoComunitario.Trabajos;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog(cfg => cfg.ReadFrom.Configuration(builder.Configuration).WriteTo.Console());
builder.Services.AddWindowsService(o => o.ServiceName = "AcueductoComunitario.Trabajos");

builder.Services.AgregarAplicacion();
builder.Services.AgregarInfraestructura(builder.Configuration, esProcesoSinHttp: true);

builder.Services.AddHostedService<TrabajoVerificarAuditoria>();

var host = builder.Build();
await AcueductoComunitario.Infraestructura.Persistencia.Migrador.MigrarAsync(host.Services);
host.Run();
