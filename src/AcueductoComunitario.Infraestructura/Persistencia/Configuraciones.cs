using AcueductoComunitario.Dominio.Acueductos;
using AcueductoComunitario.Dominio.Auditoria;
using AcueductoComunitario.Dominio.ProteccionDatos;
using AcueductoComunitario.Dominio.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AcueductoComunitario.Infraestructura.Persistencia;

public sealed class AcueductoConfig : IEntityTypeConfiguration<Acueducto>
{
    public void Configure(EntityTypeBuilder<Acueducto> b)
    {
        b.ToTable("Acueducto");
        b.Property(a => a.Nombre).HasMaxLength(150).IsRequired();
        b.Property(a => a.Codigo).HasMaxLength(40).IsRequired();
        b.HasIndex(a => a.Codigo).IsUnique();
        b.Property(a => a.Nit).HasMaxLength(20);
        b.Property(a => a.Municipio).HasMaxLength(100);
        b.Property(a => a.Departamento).HasMaxLength(100);
        b.Property(a => a.ZonaHoraria).HasMaxLength(60);
        b.Property(a => a.CuentaBancariaQr).HasMaxLength(200);
    }
}

public sealed class LicenciaConfig : IEntityTypeConfiguration<Licencia>
{
    public void Configure(EntityTypeBuilder<Licencia> b)
    {
        b.ToTable("Licencia");
        b.HasIndex(l => l.AcueductoId);
        b.HasOne<Acueducto>().WithMany().HasForeignKey(l => l.AcueductoId);
        b.Property(l => l.Firma).HasMaxLength(1024);
    }
}

public sealed class UsuarioAcueductoConfig : IEntityTypeConfiguration<UsuarioAcueducto>
{
    public void Configure(EntityTypeBuilder<UsuarioAcueducto> b)
    {
        b.ToTable("UsuarioAcueducto");
        b.Property(u => u.UsuarioId).HasMaxLength(450).IsRequired();
        b.Property(u => u.Rol).HasMaxLength(30).IsRequired();
        b.HasIndex(u => new { u.UsuarioId, u.AcueductoId }).IsUnique();
        b.HasOne<Acueducto>().WithMany().HasForeignKey(u => u.AcueductoId);
    }
}

public sealed class PermisoConfig : IEntityTypeConfiguration<Permiso>
{
    public void Configure(EntityTypeBuilder<Permiso> b)
    {
        b.ToTable("Permiso");
        b.Property(p => p.Rol).HasMaxLength(30).IsRequired();
        b.Property(p => p.Recurso).HasMaxLength(50).IsRequired();
        b.Property(p => p.Accion).HasMaxLength(20).IsRequired();
        b.HasIndex(p => new { p.AcueductoId, p.Rol, p.Recurso, p.Accion }).IsUnique();
    }
}

public sealed class AutorizacionDatosConfig : IEntityTypeConfiguration<AutorizacionDatos>
{
    public void Configure(EntityTypeBuilder<AutorizacionDatos> b)
    {
        b.ToTable("AutorizacionDatos");
        b.Property(a => a.DocumentoTitular).HasMaxLength(30).IsRequired();
        b.Property(a => a.NombreTitular).HasMaxLength(150).IsRequired();
        b.Property(a => a.VersionPolitica).HasMaxLength(20).IsRequired();
        b.Property(a => a.RutaEvidencia).HasMaxLength(500);
        b.HasIndex(a => new { a.AcueductoId, a.DocumentoTitular });
        b.HasIndex(a => a.PredioId);
        b.HasOne<AcueductoComunitario.Dominio.Suscriptores.Predio>().WithMany().HasForeignKey(a => a.PredioId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class PoliticaTratamientoConfig : IEntityTypeConfiguration<PoliticaTratamiento>
{
    public void Configure(EntityTypeBuilder<PoliticaTratamiento> b)
    {
        b.ToTable("PoliticaTratamiento");
        b.Property(p => p.VersionPolitica).HasMaxLength(20).IsRequired();
        b.HasIndex(p => new { p.AcueductoId, p.VersionPolitica }).IsUnique();
    }
}

public sealed class RegistroAuditoriaConfig : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> b)
    {
        b.ToTable("Auditoria");
        b.HasKey(r => r.Id);
        b.Property(r => r.UsuarioId).HasMaxLength(450);
        b.Property(r => r.Entidad).HasMaxLength(100).IsRequired();
        b.Property(r => r.EntidadId).HasMaxLength(100).IsRequired();
        b.Property(r => r.HashAnterior).HasMaxLength(64).IsRequired();
        b.Property(r => r.Hash).HasMaxLength(64).IsRequired();
        b.HasIndex(r => new { r.AcueductoId, r.Id });
        b.HasIndex(r => new { r.Entidad, r.EntidadId });
    }
}

public sealed class RefreshTokenConfig : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshToken");
        b.Property(r => r.UsuarioId).HasMaxLength(450).IsRequired();
        b.Property(r => r.TokenHash).HasMaxLength(64).IsRequired();
        b.Property(r => r.ReemplazadoPorHash).HasMaxLength(64);
        b.HasIndex(r => r.TokenHash).IsUnique();
        b.HasIndex(r => new { r.UsuarioId, r.AcueductoId });
    }
}
