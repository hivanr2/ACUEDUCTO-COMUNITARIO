using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Facturacion;
using AcueductoComunitario.Dominio.Recaudo;
using AcueductoComunitario.Dominio.Suscriptores;
using AcueductoComunitario.Dominio.Tarifas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AcueductoComunitario.Infraestructura.Persistencia;

// Convenciones del diseño: dinero decimal(18,2), volúmenes decimal(12,3), coordenadas decimal(9,6).
// Los índices únicos son por acueducto: la misma cédula o el mismo código de predio pueden existir en
// dos acueductos distintos, y la unicidad va siempre con el AcueductoId.

internal static class Columnas
{
    public const string Dinero = "decimal(18,2)";
    public const string Volumen = "decimal(12,3)";
    public const string Coordenada = "decimal(9,6)";
    public const string Porcentaje = "decimal(7,4)";
}

// ─── Suscriptores ──────────────────────────────────────────────────────────────

public sealed class SuscriptorConfig : IEntityTypeConfiguration<Suscriptor>
{
    public void Configure(EntityTypeBuilder<Suscriptor> b)
    {
        b.ToTable("Suscriptor");
        b.Property(s => s.NumeroDocumento).HasMaxLength(30).IsRequired();
        b.Property(s => s.Nombre).HasMaxLength(150).IsRequired();
        b.Property(s => s.Telefono).HasMaxLength(30);
        b.Property(s => s.Correo).HasMaxLength(150);
        b.Property(s => s.Direccion).HasMaxLength(200);
        b.HasIndex(s => new { s.AcueductoId, s.NumeroDocumento }).IsUnique();
    }
}

public sealed class RutaConfig : IEntityTypeConfiguration<Ruta>
{
    public void Configure(EntityTypeBuilder<Ruta> b)
    {
        b.ToTable("Ruta");
        b.Property(r => r.Nombre).HasMaxLength(100).IsRequired();
        b.Property(r => r.LectorUsuarioId).HasMaxLength(450);
        b.HasIndex(r => new { r.AcueductoId, r.Nombre }).IsUnique();
    }
}

public sealed class PredioConfig : IEntityTypeConfiguration<Predio>
{
    public void Configure(EntityTypeBuilder<Predio> b)
    {
        b.ToTable("Predio");
        b.Property(p => p.Codigo).HasMaxLength(30).IsRequired();
        b.Property(p => p.Direccion).HasMaxLength(200).IsRequired();
        b.Property(p => p.Sector).HasMaxLength(100);
        b.Property(p => p.Latitud).HasColumnType(Columnas.Coordenada);
        b.Property(p => p.Longitud).HasColumnType(Columnas.Coordenada);
        b.HasIndex(p => new { p.AcueductoId, p.Codigo }).IsUnique();
        b.HasIndex(p => new { p.AcueductoId, p.RutaId, p.OrdenEnRuta });
        b.HasOne<Suscriptor>().WithMany().HasForeignKey(p => p.SuscriptorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Ruta>().WithMany().HasForeignKey(p => p.RutaId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class MedidorConfig : IEntityTypeConfiguration<Medidor>
{
    public void Configure(EntityTypeBuilder<Medidor> b)
    {
        b.ToTable("Medidor");
        b.Property(m => m.Serial).HasMaxLength(50).IsRequired();
        b.Property(m => m.Marca).HasMaxLength(60);
        b.Property(m => m.Diametro).HasMaxLength(20);
        b.Property(m => m.LecturaInicial).HasColumnType(Columnas.Volumen);
        b.HasIndex(m => new { m.AcueductoId, m.Serial }).IsUnique();
    }
}

public sealed class PredioMedidorConfig : IEntityTypeConfiguration<PredioMedidor>
{
    public void Configure(EntityTypeBuilder<PredioMedidor> b)
    {
        b.ToTable("PredioMedidor");
        b.Property(x => x.LecturaFinal).HasColumnType(Columnas.Volumen);
        b.Property(x => x.Acta).HasMaxLength(200);
        b.HasOne<Predio>().WithMany().HasForeignKey(x => x.PredioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Medidor>().WithMany().HasForeignKey(x => x.MedidorId).OnDelete(DeleteBehavior.Restrict);
        // Un predio tiene a lo sumo un medidor activo (Hasta null): índice único filtrado.
        b.HasIndex(x => x.PredioId).IsUnique().HasFilter("[Hasta] IS NULL").HasDatabaseName("IX_PredioMedidor_Activo");
    }
}

// ─── Tarifas ───────────────────────────────────────────────────────────────────

public sealed class TarifaConfig : IEntityTypeConfiguration<Tarifa>
{
    public void Configure(EntityTypeBuilder<Tarifa> b)
    {
        b.ToTable("Tarifa");
        b.Property(t => t.Nombre).HasMaxLength(100).IsRequired();
        b.Property(t => t.TasaInteresMoraMensual).HasColumnType(Columnas.Porcentaje);
        b.HasIndex(t => new { t.AcueductoId, t.VigenteDesde });
        b.HasMany(t => t.CargosFijos).WithOne().HasForeignKey(c => c.TarifaId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(t => t.Rangos).WithOne().HasForeignKey(r => r.TarifaId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(t => t.Subsidios).WithOne().HasForeignKey(s => s.TarifaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TarifaCargoFijoConfig : IEntityTypeConfiguration<TarifaCargoFijo>
{
    public void Configure(EntityTypeBuilder<TarifaCargoFijo> b)
    {
        b.ToTable("TarifaCargoFijo");
        b.Property(c => c.Valor).HasColumnType(Columnas.Dinero);
        b.HasIndex(c => new { c.TarifaId, c.CategoriaUso, c.Estrato }).IsUnique();
    }
}

public sealed class TarifaRangoConfig : IEntityTypeConfiguration<TarifaRango>
{
    public void Configure(EntityTypeBuilder<TarifaRango> b)
    {
        b.ToTable("TarifaRango");
        b.Property(r => r.M3Desde).HasColumnType(Columnas.Volumen);
        b.Property(r => r.M3Hasta).HasColumnType(Columnas.Volumen);
        b.Property(r => r.ValorM3).HasColumnType(Columnas.Dinero);
        b.HasIndex(r => new { r.TarifaId, r.M3Desde }).IsUnique();
    }
}

public sealed class TarifaSubsidioConfig : IEntityTypeConfiguration<TarifaSubsidio>
{
    public void Configure(EntityTypeBuilder<TarifaSubsidio> b)
    {
        b.ToTable("TarifaSubsidio");
        b.Property(s => s.Porcentaje).HasColumnType(Columnas.Porcentaje);
        b.HasIndex(s => new { s.TarifaId, s.CategoriaUso, s.Estrato }).IsUnique();
    }
}

public sealed class ConceptoConfig : IEntityTypeConfiguration<Concepto>
{
    public void Configure(EntityTypeBuilder<Concepto> b)
    {
        b.ToTable("Concepto");
        b.Property(c => c.Codigo).HasMaxLength(40).IsRequired();
        b.Property(c => c.Nombre).HasMaxLength(100).IsRequired();
        b.Property(c => c.CuentaPuc).HasMaxLength(20);
        b.HasIndex(c => new { c.AcueductoId, c.Codigo }).IsUnique();
    }
}

// ─── Ciclo ─────────────────────────────────────────────────────────────────────

public sealed class PeriodoConfig : IEntityTypeConfiguration<Periodo>
{
    public void Configure(EntityTypeBuilder<Periodo> b)
    {
        b.ToTable("Periodo");
        b.Property(p => p.Nombre).HasMaxLength(40).IsRequired();
        b.HasIndex(p => new { p.AcueductoId, p.Numero }).IsUnique();
        b.Ignore(p => p.Meses);
    }
}

public sealed class LecturaConfig : IEntityTypeConfiguration<Lectura>
{
    public void Configure(EntityTypeBuilder<Lectura> b)
    {
        b.ToTable("Lectura");
        b.Property(l => l.Valor).HasColumnType(Columnas.Volumen);
        b.Property(l => l.ValorOriginal).HasColumnType(Columnas.Volumen);
        b.Property(l => l.ValorOcr).HasColumnType(Columnas.Volumen);
        b.Property(l => l.ConfianzaOcr).HasColumnType(Columnas.Porcentaje);
        b.Property(l => l.Latitud).HasColumnType(Columnas.Coordenada);
        b.Property(l => l.Longitud).HasColumnType(Columnas.Coordenada);
        b.Property(l => l.PrecisionGps).HasColumnType("decimal(9,2)");
        b.Property(l => l.LectorUsuarioId).HasMaxLength(450);
        b.Property(l => l.CorregidaPorUsuarioId).HasMaxLength(450);
        b.Property(l => l.RutaFoto).HasMaxLength(500);
        b.Property(l => l.Observacion).HasMaxLength(500);
        // La idempotencia: la misma clave se acepta una sola vez en todo el sistema.
        b.HasIndex(l => l.ClaveIdempotencia).IsUnique();
        // Una lectura por predio-medidor y periodo.
        b.HasIndex(l => new { l.PeriodoId, l.PredioMedidorId }).IsUnique();
        b.HasOne<Periodo>().WithMany().HasForeignKey(l => l.PeriodoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PredioMedidor>().WithMany().HasForeignKey(l => l.PredioMedidorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ConsumoConfig : IEntityTypeConfiguration<Consumo>
{
    public void Configure(EntityTypeBuilder<Consumo> b)
    {
        b.ToTable("Consumo");
        b.Property(c => c.LecturaAnterior).HasColumnType(Columnas.Volumen);
        b.Property(c => c.LecturaActual).HasColumnType(Columnas.Volumen);
        b.Property(c => c.M3).HasColumnType(Columnas.Volumen);
        b.Property(c => c.PromedioAnterior).HasColumnType(Columnas.Volumen);
        b.HasIndex(c => c.LecturaId).IsUnique();
        b.HasIndex(c => new { c.PeriodoId, c.PredioId }).IsUnique();
        b.HasOne<Lectura>().WithMany().HasForeignKey(c => c.LecturaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Predio>().WithMany().HasForeignKey(c => c.PredioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CategoriaConsumo>().WithMany().HasForeignKey(c => c.CategoriaConsumoId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class CategoriaConsumoConfig : IEntityTypeConfiguration<CategoriaConsumo>
{
    public void Configure(EntityTypeBuilder<CategoriaConsumo> b)
    {
        b.ToTable("CategoriaConsumo");
        b.Property(c => c.Nombre).HasMaxLength(60).IsRequired();
        b.Property(c => c.Color).HasMaxLength(9).IsRequired();
        b.Property(c => c.M3Desde).HasColumnType(Columnas.Volumen);
        b.Property(c => c.M3Hasta).HasColumnType(Columnas.Volumen);
        b.HasIndex(c => new { c.AcueductoId, c.Orden });
    }
}

// ─── Facturación ───────────────────────────────────────────────────────────────

public sealed class FacturaConfig : IEntityTypeConfiguration<Factura>
{
    public void Configure(EntityTypeBuilder<Factura> b)
    {
        b.ToTable("Factura");
        foreach (var p in new[] { "Subtotal", "Subsidio", "SaldoAnterior", "Interes", "Otros", "Total", "Saldo" })
            b.Property(p).HasColumnType(Columnas.Dinero);
        b.Property(f => f.LecturaAnterior).HasColumnType(Columnas.Volumen);
        b.Property(f => f.LecturaActual).HasColumnType(Columnas.Volumen);
        b.Property(f => f.ConsumoM3).HasColumnType(Columnas.Volumen);
        b.Property(f => f.HashPdf).HasMaxLength(64);
        b.Property(f => f.RutaPdf).HasMaxLength(500);
        b.Property(f => f.PredioCodigo).HasMaxLength(30).IsRequired();
        b.Property(f => f.SuscriptorNombre).HasMaxLength(150).IsRequired();
        b.Property(f => f.Direccion).HasMaxLength(200).IsRequired();
        b.HasIndex(f => new { f.AcueductoId, f.Numero }).IsUnique();
        b.HasIndex(f => new { f.PeriodoId, f.PredioId }).IsUnique();
        b.HasIndex(f => new { f.PredioId, f.Estado });
        b.HasOne<Periodo>().WithMany().HasForeignKey(f => f.PeriodoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Predio>().WithMany().HasForeignKey(f => f.PredioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Suscriptor>().WithMany().HasForeignKey(f => f.SuscriptorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Tarifa>().WithMany().HasForeignKey(f => f.TarifaId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(f => f.Detalles).WithOne().HasForeignKey(d => d.FacturaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class FacturaDetalleConfig : IEntityTypeConfiguration<FacturaDetalle>
{
    public void Configure(EntityTypeBuilder<FacturaDetalle> b)
    {
        b.ToTable("FacturaDetalle");
        b.Property(d => d.ConceptoCodigo).HasMaxLength(40).IsRequired();
        b.Property(d => d.ConceptoNombre).HasMaxLength(100).IsRequired();
        b.Property(d => d.Cantidad).HasColumnType(Columnas.Volumen);
        b.Property(d => d.ValorUnitario).HasColumnType("decimal(18,4)");
        b.Property(d => d.Valor).HasColumnType(Columnas.Dinero);
        b.HasIndex(d => d.FacturaId);
    }
}

public sealed class NotaAjusteConfig : IEntityTypeConfiguration<NotaAjuste>
{
    public void Configure(EntityTypeBuilder<NotaAjuste> b)
    {
        b.ToTable("NotaAjuste");
        b.Property(n => n.Motivo).HasMaxLength(300).IsRequired();
        b.Property(n => n.Valor).HasColumnType(Columnas.Dinero);
        b.Property(n => n.UsuarioId).HasMaxLength(450).IsRequired();
        b.HasIndex(n => n.FacturaId);
        b.HasOne<Factura>().WithMany().HasForeignKey(n => n.FacturaId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class EnvioFacturaConfig : IEntityTypeConfiguration<EnvioFactura>
{
    public void Configure(EntityTypeBuilder<EnvioFactura> b)
    {
        b.ToTable("EnvioFactura");
        b.Property(e => e.Destinatario).HasMaxLength(150).IsRequired();
        b.Property(e => e.Error).HasMaxLength(500);
        b.HasIndex(e => new { e.FacturaId, e.Canal });
        b.HasOne<Factura>().WithMany().HasForeignKey(e => e.FacturaId).OnDelete(DeleteBehavior.Cascade);
    }
}

// ─── Recaudo ───────────────────────────────────────────────────────────────────

public sealed class MedioPagoConfig : IEntityTypeConfiguration<MedioPago>
{
    public void Configure(EntityTypeBuilder<MedioPago> b)
    {
        b.ToTable("MedioPago");
        b.Property(m => m.Nombre).HasMaxLength(60).IsRequired();
        b.Property(m => m.CuentaPuc).HasMaxLength(20);
        b.HasIndex(m => new { m.AcueductoId, m.Nombre }).IsUnique();
    }
}

public sealed class CajaSesionConfig : IEntityTypeConfiguration<CajaSesion>
{
    public void Configure(EntityTypeBuilder<CajaSesion> b)
    {
        b.ToTable("CajaSesion");
        b.Property(c => c.CajeroUsuarioId).HasMaxLength(450).IsRequired();
        b.Property(c => c.Observacion).HasMaxLength(500);
        foreach (var p in new[] { "Base", "Esperado", "Contado", "Diferencia" })
            b.Property(p).HasColumnType(Columnas.Dinero);
        // Un cajero tiene a lo sumo una caja abierta.
        b.HasIndex(c => new { c.AcueductoId, c.CajeroUsuarioId }).IsUnique().HasFilter("[Estado] = 1").HasDatabaseName("IX_CajaSesion_Abierta");
    }
}

public sealed class PagoConfig : IEntityTypeConfiguration<Pago>
{
    public void Configure(EntityTypeBuilder<Pago> b)
    {
        b.ToTable("Pago");
        b.Property(p => p.Valor).HasColumnType(Columnas.Dinero);
        b.Property(p => p.SaldoAFavor).HasColumnType(Columnas.Dinero);
        b.Property(p => p.Comprobante).HasMaxLength(60);
        b.Property(p => p.UsuarioId).HasMaxLength(450).IsRequired();
        b.Property(p => p.Observacion).HasMaxLength(500);
        // El mismo comprobante no se registra dos veces en el mismo medio (QR, transferencia).
        b.HasIndex(p => new { p.AcueductoId, p.MedioPagoId, p.Comprobante }).IsUnique().HasFilter("[Comprobante] IS NOT NULL");
        b.HasIndex(p => new { p.PredioId, p.FechaUtc });
        b.HasOne<Predio>().WithMany().HasForeignKey(p => p.PredioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MedioPago>().WithMany().HasForeignKey(p => p.MedioPagoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CajaSesion>().WithMany().HasForeignKey(p => p.CajaSesionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Pago>().WithMany().HasForeignKey(p => p.ReversaDeId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(p => p.Aplicaciones).WithOne().HasForeignKey(a => a.PagoId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PagoAplicacionConfig : IEntityTypeConfiguration<PagoAplicacion>
{
    public void Configure(EntityTypeBuilder<PagoAplicacion> b)
    {
        b.ToTable("PagoAplicacion");
        b.Property(a => a.Valor).HasColumnType(Columnas.Dinero);
        b.HasIndex(a => a.FacturaId);
        b.HasOne<Factura>().WithMany().HasForeignKey(a => a.FacturaId).OnDelete(DeleteBehavior.Restrict);
    }
}
