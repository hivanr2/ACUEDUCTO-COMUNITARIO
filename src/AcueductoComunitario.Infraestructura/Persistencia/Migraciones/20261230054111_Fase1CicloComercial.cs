using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AcueductoComunitario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Fase1CicloComercial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PredioId",
                table: "AutorizacionDatos",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CajaSesion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CajeroUsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AperturaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Base = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CierreUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Esperado = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Contado = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Diferencia = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Observacion = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CajaSesion", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CategoriaConsumo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    M3Desde = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    M3Hasta = table.Column<decimal>(type: "decimal(12,3)", nullable: true),
                    Color = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false),
                    Orden = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoriaConsumo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Concepto",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Codigo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CuentaPuc = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    GeneraInteres = table.Column<bool>(type: "bit", nullable: false),
                    EsDelSistema = table.Column<bool>(type: "bit", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Concepto", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Medidor",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Serial = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Marca = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    Diametro = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    FechaInstalacion = table.Column<DateOnly>(type: "date", nullable: true),
                    LecturaInicial = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Medidor", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MedioPago",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    CuentaPuc = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ExigeComprobante = table.Column<bool>(type: "bit", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedioPago", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Periodo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Numero = table.Column<int>(type: "int", nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    Fin = table.Column<DateOnly>(type: "date", nullable: false),
                    PagoOportuno = table.Column<DateOnly>(type: "date", nullable: false),
                    Suspension = table.Column<DateOnly>(type: "date", nullable: false),
                    Mantenimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Periodicidad = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Periodo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Ruta",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LectorUsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Activa = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ruta", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Suscriptor",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TipoDocumento = table.Column<int>(type: "int", nullable: false),
                    NumeroDocumento = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Telefono = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Correo = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Direccion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    AnonimizadoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suscriptor", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tarifa",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VigenteDesde = table.Column<DateOnly>(type: "date", nullable: false),
                    VigenteHasta = table.Column<DateOnly>(type: "date", nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    TasaInteresMoraMensual = table.Column<decimal>(type: "decimal(7,4)", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tarifa", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Predio",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Codigo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SuscriptorId = table.Column<int>(type: "int", nullable: false),
                    Direccion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Sector = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Estrato = table.Column<int>(type: "int", nullable: false),
                    CategoriaUso = table.Column<int>(type: "int", nullable: false),
                    Latitud = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    Longitud = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    RutaId = table.Column<int>(type: "int", nullable: true),
                    OrdenEnRuta = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Predio", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Predio_Ruta_RutaId",
                        column: x => x.RutaId,
                        principalTable: "Ruta",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Predio_Suscriptor_SuscriptorId",
                        column: x => x.SuscriptorId,
                        principalTable: "Suscriptor",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TarifaCargoFijo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TarifaId = table.Column<int>(type: "int", nullable: false),
                    Estrato = table.Column<int>(type: "int", nullable: false),
                    CategoriaUso = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TarifaCargoFijo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TarifaCargoFijo_Tarifa_TarifaId",
                        column: x => x.TarifaId,
                        principalTable: "Tarifa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TarifaRango",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TarifaId = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    M3Desde = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    M3Hasta = table.Column<decimal>(type: "decimal(12,3)", nullable: true),
                    ValorM3 = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TarifaRango", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TarifaRango_Tarifa_TarifaId",
                        column: x => x.TarifaId,
                        principalTable: "Tarifa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TarifaSubsidio",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TarifaId = table.Column<int>(type: "int", nullable: false),
                    Estrato = table.Column<int>(type: "int", nullable: false),
                    CategoriaUso = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Porcentaje = table.Column<decimal>(type: "decimal(7,4)", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TarifaSubsidio", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TarifaSubsidio_Tarifa_TarifaId",
                        column: x => x.TarifaId,
                        principalTable: "Tarifa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Factura",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Numero = table.Column<long>(type: "bigint", nullable: false),
                    PeriodoId = table.Column<int>(type: "int", nullable: false),
                    PredioId = table.Column<int>(type: "int", nullable: false),
                    SuscriptorId = table.Column<int>(type: "int", nullable: false),
                    EmisionUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    Suspension = table.Column<DateOnly>(type: "date", nullable: false),
                    LecturaAnterior = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    LecturaActual = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    ConsumoM3 = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Subsidio = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    SaldoAnterior = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Interes = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Otros = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Saldo = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    TarifaAplicadaJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    TarifaId = table.Column<int>(type: "int", nullable: false),
                    HashPdf = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RutaPdf = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PredioCodigo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SuscriptorNombre = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Direccion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Estrato = table.Column<int>(type: "int", nullable: false),
                    SinAutorizacionDatos = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Factura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Factura_Periodo_PeriodoId",
                        column: x => x.PeriodoId,
                        principalTable: "Periodo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Factura_Predio_PredioId",
                        column: x => x.PredioId,
                        principalTable: "Predio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Factura_Suscriptor_SuscriptorId",
                        column: x => x.SuscriptorId,
                        principalTable: "Suscriptor",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Factura_Tarifa_TarifaId",
                        column: x => x.TarifaId,
                        principalTable: "Tarifa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Pago",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PredioId = table.Column<int>(type: "int", nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MedioPagoId = table.Column<int>(type: "int", nullable: false),
                    Comprobante = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    CajaSesionId = table.Column<int>(type: "int", nullable: true),
                    Origen = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    ReversaDeId = table.Column<int>(type: "int", nullable: true),
                    UsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SaldoAFavor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Observacion = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pago", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pago_CajaSesion_CajaSesionId",
                        column: x => x.CajaSesionId,
                        principalTable: "CajaSesion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Pago_MedioPago_MedioPagoId",
                        column: x => x.MedioPagoId,
                        principalTable: "MedioPago",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Pago_Pago_ReversaDeId",
                        column: x => x.ReversaDeId,
                        principalTable: "Pago",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Pago_Predio_PredioId",
                        column: x => x.PredioId,
                        principalTable: "Predio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PredioMedidor",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PredioId = table.Column<int>(type: "int", nullable: false),
                    MedidorId = table.Column<int>(type: "int", nullable: false),
                    Desde = table.Column<DateOnly>(type: "date", nullable: false),
                    Hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    LecturaFinal = table.Column<decimal>(type: "decimal(12,3)", nullable: true),
                    Acta = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PredioMedidor", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PredioMedidor_Medidor_MedidorId",
                        column: x => x.MedidorId,
                        principalTable: "Medidor",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PredioMedidor_Predio_PredioId",
                        column: x => x.PredioId,
                        principalTable: "Predio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnvioFactura",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    Canal = table.Column<int>(type: "int", nullable: false),
                    Destinatario = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Intentos = table.Column<int>(type: "int", nullable: false),
                    UltimoIntentoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnvioFactura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnvioFactura_Factura_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Factura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FacturaDetalle",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    ConceptoCodigo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ConceptoNombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Rango = table.Column<int>(type: "int", nullable: true),
                    Cantidad = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Orden = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacturaDetalle", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FacturaDetalle_Factura_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Factura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NotaAjuste",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    Motivo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    UsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotaAjuste", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotaAjuste_Factura_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Factura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PagoAplicacion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PagoId = table.Column<int>(type: "int", nullable: false),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagoAplicacion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PagoAplicacion_Factura_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Factura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PagoAplicacion_Pago_PagoId",
                        column: x => x.PagoId,
                        principalTable: "Pago",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Lectura",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PeriodoId = table.Column<int>(type: "int", nullable: false),
                    PredioMedidorId = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    ValorOriginal = table.Column<decimal>(type: "decimal(12,3)", nullable: true),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LectorUsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RutaFoto = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Latitud = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    Longitud = table.Column<decimal>(type: "decimal(9,6)", nullable: true),
                    PrecisionGps = table.Column<decimal>(type: "decimal(9,2)", nullable: true),
                    Origen = table.Column<int>(type: "int", nullable: false),
                    ValorOcr = table.Column<decimal>(type: "decimal(12,3)", nullable: true),
                    ConfianzaOcr = table.Column<decimal>(type: "decimal(7,4)", nullable: true),
                    ClaveIdempotencia = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    Observacion = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CorregidaPorUsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CorregidaUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lectura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Lectura_Periodo_PeriodoId",
                        column: x => x.PeriodoId,
                        principalTable: "Periodo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Lectura_PredioMedidor_PredioMedidorId",
                        column: x => x.PredioMedidorId,
                        principalTable: "PredioMedidor",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Consumo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LecturaId = table.Column<int>(type: "int", nullable: false),
                    PeriodoId = table.Column<int>(type: "int", nullable: false),
                    PredioId = table.Column<int>(type: "int", nullable: false),
                    LecturaAnterior = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    LecturaActual = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    M3 = table.Column<decimal>(type: "decimal(12,3)", nullable: false),
                    CategoriaConsumoId = table.Column<int>(type: "int", nullable: true),
                    Desperdicio = table.Column<bool>(type: "bit", nullable: false),
                    Autoconsumo = table.Column<bool>(type: "bit", nullable: false),
                    PromedioAnterior = table.Column<decimal>(type: "decimal(12,3)", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    AcueductoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Consumo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Consumo_CategoriaConsumo_CategoriaConsumoId",
                        column: x => x.CategoriaConsumoId,
                        principalTable: "CategoriaConsumo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Consumo_Lectura_LecturaId",
                        column: x => x.LecturaId,
                        principalTable: "Lectura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Consumo_Predio_PredioId",
                        column: x => x.PredioId,
                        principalTable: "Predio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AutorizacionDatos_PredioId",
                table: "AutorizacionDatos",
                column: "PredioId");

            migrationBuilder.CreateIndex(
                name: "IX_CajaSesion_Abierta",
                table: "CajaSesion",
                columns: new[] { "AcueductoId", "CajeroUsuarioId" },
                unique: true,
                filter: "[Estado] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_CajaSesion_AcueductoId",
                table: "CajaSesion",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_CategoriaConsumo_AcueductoId",
                table: "CategoriaConsumo",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_CategoriaConsumo_AcueductoId_Orden",
                table: "CategoriaConsumo",
                columns: new[] { "AcueductoId", "Orden" });

            migrationBuilder.CreateIndex(
                name: "IX_Concepto_AcueductoId",
                table: "Concepto",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Concepto_AcueductoId_Codigo",
                table: "Concepto",
                columns: new[] { "AcueductoId", "Codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Consumo_AcueductoId",
                table: "Consumo",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Consumo_CategoriaConsumoId",
                table: "Consumo",
                column: "CategoriaConsumoId");

            migrationBuilder.CreateIndex(
                name: "IX_Consumo_LecturaId",
                table: "Consumo",
                column: "LecturaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Consumo_PeriodoId_PredioId",
                table: "Consumo",
                columns: new[] { "PeriodoId", "PredioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Consumo_PredioId",
                table: "Consumo",
                column: "PredioId");

            migrationBuilder.CreateIndex(
                name: "IX_EnvioFactura_AcueductoId",
                table: "EnvioFactura",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_EnvioFactura_FacturaId_Canal",
                table: "EnvioFactura",
                columns: new[] { "FacturaId", "Canal" });

            migrationBuilder.CreateIndex(
                name: "IX_Factura_AcueductoId",
                table: "Factura",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Factura_AcueductoId_Numero",
                table: "Factura",
                columns: new[] { "AcueductoId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Factura_PeriodoId_PredioId",
                table: "Factura",
                columns: new[] { "PeriodoId", "PredioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Factura_PredioId_Estado",
                table: "Factura",
                columns: new[] { "PredioId", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_Factura_SuscriptorId",
                table: "Factura",
                column: "SuscriptorId");

            migrationBuilder.CreateIndex(
                name: "IX_Factura_TarifaId",
                table: "Factura",
                column: "TarifaId");

            migrationBuilder.CreateIndex(
                name: "IX_FacturaDetalle_AcueductoId",
                table: "FacturaDetalle",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_FacturaDetalle_FacturaId",
                table: "FacturaDetalle",
                column: "FacturaId");

            migrationBuilder.CreateIndex(
                name: "IX_Lectura_AcueductoId",
                table: "Lectura",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Lectura_ClaveIdempotencia",
                table: "Lectura",
                column: "ClaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Lectura_PeriodoId_PredioMedidorId",
                table: "Lectura",
                columns: new[] { "PeriodoId", "PredioMedidorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Lectura_PredioMedidorId",
                table: "Lectura",
                column: "PredioMedidorId");

            migrationBuilder.CreateIndex(
                name: "IX_Medidor_AcueductoId",
                table: "Medidor",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Medidor_AcueductoId_Serial",
                table: "Medidor",
                columns: new[] { "AcueductoId", "Serial" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedioPago_AcueductoId",
                table: "MedioPago",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_MedioPago_AcueductoId_Nombre",
                table: "MedioPago",
                columns: new[] { "AcueductoId", "Nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotaAjuste_AcueductoId",
                table: "NotaAjuste",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_NotaAjuste_FacturaId",
                table: "NotaAjuste",
                column: "FacturaId");

            migrationBuilder.CreateIndex(
                name: "IX_Pago_AcueductoId",
                table: "Pago",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Pago_AcueductoId_MedioPagoId_Comprobante",
                table: "Pago",
                columns: new[] { "AcueductoId", "MedioPagoId", "Comprobante" },
                unique: true,
                filter: "[Comprobante] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Pago_CajaSesionId",
                table: "Pago",
                column: "CajaSesionId");

            migrationBuilder.CreateIndex(
                name: "IX_Pago_MedioPagoId",
                table: "Pago",
                column: "MedioPagoId");

            migrationBuilder.CreateIndex(
                name: "IX_Pago_PredioId_FechaUtc",
                table: "Pago",
                columns: new[] { "PredioId", "FechaUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Pago_ReversaDeId",
                table: "Pago",
                column: "ReversaDeId");

            migrationBuilder.CreateIndex(
                name: "IX_PagoAplicacion_AcueductoId",
                table: "PagoAplicacion",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_PagoAplicacion_FacturaId",
                table: "PagoAplicacion",
                column: "FacturaId");

            migrationBuilder.CreateIndex(
                name: "IX_PagoAplicacion_PagoId",
                table: "PagoAplicacion",
                column: "PagoId");

            migrationBuilder.CreateIndex(
                name: "IX_Periodo_AcueductoId",
                table: "Periodo",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Periodo_AcueductoId_Numero",
                table: "Periodo",
                columns: new[] { "AcueductoId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Predio_AcueductoId",
                table: "Predio",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Predio_AcueductoId_Codigo",
                table: "Predio",
                columns: new[] { "AcueductoId", "Codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Predio_AcueductoId_RutaId_OrdenEnRuta",
                table: "Predio",
                columns: new[] { "AcueductoId", "RutaId", "OrdenEnRuta" });

            migrationBuilder.CreateIndex(
                name: "IX_Predio_RutaId",
                table: "Predio",
                column: "RutaId");

            migrationBuilder.CreateIndex(
                name: "IX_Predio_SuscriptorId",
                table: "Predio",
                column: "SuscriptorId");

            migrationBuilder.CreateIndex(
                name: "IX_PredioMedidor_Activo",
                table: "PredioMedidor",
                column: "PredioId",
                unique: true,
                filter: "[Hasta] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PredioMedidor_AcueductoId",
                table: "PredioMedidor",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_PredioMedidor_MedidorId",
                table: "PredioMedidor",
                column: "MedidorId");

            migrationBuilder.CreateIndex(
                name: "IX_Ruta_AcueductoId",
                table: "Ruta",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Ruta_AcueductoId_Nombre",
                table: "Ruta",
                columns: new[] { "AcueductoId", "Nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Suscriptor_AcueductoId",
                table: "Suscriptor",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Suscriptor_AcueductoId_NumeroDocumento",
                table: "Suscriptor",
                columns: new[] { "AcueductoId", "NumeroDocumento" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tarifa_AcueductoId",
                table: "Tarifa",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_Tarifa_AcueductoId_VigenteDesde",
                table: "Tarifa",
                columns: new[] { "AcueductoId", "VigenteDesde" });

            migrationBuilder.CreateIndex(
                name: "IX_TarifaCargoFijo_AcueductoId",
                table: "TarifaCargoFijo",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_TarifaCargoFijo_TarifaId_CategoriaUso_Estrato",
                table: "TarifaCargoFijo",
                columns: new[] { "TarifaId", "CategoriaUso", "Estrato" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TarifaRango_AcueductoId",
                table: "TarifaRango",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_TarifaRango_TarifaId_M3Desde",
                table: "TarifaRango",
                columns: new[] { "TarifaId", "M3Desde" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TarifaSubsidio_AcueductoId",
                table: "TarifaSubsidio",
                column: "AcueductoId");

            migrationBuilder.CreateIndex(
                name: "IX_TarifaSubsidio_TarifaId_CategoriaUso_Estrato",
                table: "TarifaSubsidio",
                columns: new[] { "TarifaId", "CategoriaUso", "Estrato" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AutorizacionDatos_Predio_PredioId",
                table: "AutorizacionDatos",
                column: "PredioId",
                principalTable: "Predio",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Las 22 tablas nuevas llevan AcueductoId: la política de Row-Level Security se regenera
            // para cubrirlas (el script la arma dinámicamente desde sys.tables).
            foreach (var lote in Migrador.LotesSeguridadFilas())
                migrationBuilder.Sql(lote);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AutorizacionDatos_Predio_PredioId",
                table: "AutorizacionDatos");

            migrationBuilder.DropTable(
                name: "Concepto");

            migrationBuilder.DropTable(
                name: "Consumo");

            migrationBuilder.DropTable(
                name: "EnvioFactura");

            migrationBuilder.DropTable(
                name: "FacturaDetalle");

            migrationBuilder.DropTable(
                name: "NotaAjuste");

            migrationBuilder.DropTable(
                name: "PagoAplicacion");

            migrationBuilder.DropTable(
                name: "TarifaCargoFijo");

            migrationBuilder.DropTable(
                name: "TarifaRango");

            migrationBuilder.DropTable(
                name: "TarifaSubsidio");

            migrationBuilder.DropTable(
                name: "CategoriaConsumo");

            migrationBuilder.DropTable(
                name: "Lectura");

            migrationBuilder.DropTable(
                name: "Factura");

            migrationBuilder.DropTable(
                name: "Pago");

            migrationBuilder.DropTable(
                name: "PredioMedidor");

            migrationBuilder.DropTable(
                name: "Periodo");

            migrationBuilder.DropTable(
                name: "Tarifa");

            migrationBuilder.DropTable(
                name: "CajaSesion");

            migrationBuilder.DropTable(
                name: "MedioPago");

            migrationBuilder.DropTable(
                name: "Medidor");

            migrationBuilder.DropTable(
                name: "Predio");

            migrationBuilder.DropTable(
                name: "Ruta");

            migrationBuilder.DropTable(
                name: "Suscriptor");

            migrationBuilder.DropIndex(
                name: "IX_AutorizacionDatos_PredioId",
                table: "AutorizacionDatos");

            migrationBuilder.DropColumn(
                name: "PredioId",
                table: "AutorizacionDatos");
        }
    }
}
