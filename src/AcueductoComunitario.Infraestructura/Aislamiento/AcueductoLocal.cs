using AcueductoComunitario.Compartido;
using AcueductoComunitario.Infraestructura.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AcueductoComunitario.Infraestructura.Aislamiento;

/// <summary>
/// En modo Local hay UN acueducto por instalación, y es el que está en la base: no hace falta
/// declararlo en appsettings. <see cref="OpcionesSistema.AcueductoLocalId"/> queda como respaldo
/// opcional (el instalador lo escribe) para cuando la base tuviera más de uno.
///
/// Nació el 30/12/2026: la configuración inicial, arrancada desde Visual Studio con la base recién
/// creada, fallaba con «No existe el acueducto 1» porque esperaba que el instalador ya lo hubiera
/// creado, y la pantalla ni siquiera pedía sus datos.
///
/// Singleton con el Id en caché: en Local el acueducto no cambia nunca, y resolverlo contra la base en
/// cada petición sería una consulta de más en todas.
/// </summary>
public sealed class AcueductoLocal(IOptions<OpcionesSistema> opciones)
{
    private int? _id;

    /// <summary>El Id del acueducto de esta instalación, o null si la base todavía no tiene ninguno.</summary>
    public async Task<int?> IdAsync(AcueductoDbContext db, CancellationToken ct = default)
    {
        if (_id is int ya) return ya;

        var configurado = opciones.Value.AcueductoLocalId;
        var id = configurado is int c && await db.Acueductos.AnyAsync(a => a.Id == c && a.Activo, ct)
            ? c
            : await db.Acueductos.Where(a => a.Activo).OrderBy(a => a.Id).Select(a => (int?)a.Id).FirstOrDefaultAsync(ct);

        if (id is int encontrado) _id = encontrado;
        return id;
    }

    /// <summary>Lo llama la configuración inicial justo después de crear el acueducto.</summary>
    public void Fijar(int id) => _id = id;
}
