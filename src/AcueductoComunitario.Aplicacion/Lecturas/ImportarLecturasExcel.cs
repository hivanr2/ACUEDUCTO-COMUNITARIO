using System.Globalization;
using System.Text;
using AcueductoComunitario.Aplicacion.Comun;
using AcueductoComunitario.Compartido.Contratos;
using AcueductoComunitario.Dominio.Ciclo;
using AcueductoComunitario.Dominio.Comun;
using AcueductoComunitario.Dominio.Suscriptores;
using Microsoft.EntityFrameworkCore;

namespace AcueductoComunitario.Aplicacion.Lecturas;

/// <summary>
/// Importa las lecturas de un periodo desde un libro de Excel. La primera fila son encabezados:
/// «Codigo» (del predio) o «Serial» (del medidor), «Lectura», y opcionales «Fecha» y «Observacion».
/// Cada fila es independiente: la que falla se rechaza con su motivo y las demás quedan.
/// </summary>
public sealed record ImportarLecturasExcel(int PeriodoId, byte[] Archivo) : IComando<InformeImportacionDto>;

public sealed class ImportarLecturasExcelManejador(
    IUnidadDeTrabajo udt, IAcueductoActual actual, IUsuarioActual usuario, IReloj reloj, ILectorDeHojas lector)
    : IManejadorComando<ImportarLecturasExcel, InformeImportacionDto>
{
    public async Task<InformeImportacionDto> ManejarAsync(ImportarLecturasExcel comando, CancellationToken ct)
    {
        var rechazadas = new List<FilaRechazadaDto>();
        IReadOnlyList<IReadOnlyList<string>> filas;
        try
        {
            filas = lector.LeerPrimeraHoja(comando.Archivo);
        }
        catch (Exception ex)
        {
            rechazadas.Add(new FilaRechazadaDto(0, null, "No se pudo leer el archivo: " + ex.Message));
            return new InformeImportacionDto(0, 0, 0, 0, rechazadas);
        }

        if (filas.Count == 0)
        {
            rechazadas.Add(new FilaRechazadaDto(0, null, "El archivo está vacío."));
            return new InformeImportacionDto(0, 0, 0, 0, rechazadas);
        }

        var columnas = Columnas.Desde(filas[0]);
        if (columnas.Lectura < 0 || (columnas.Codigo < 0 && columnas.Serial < 0))
        {
            rechazadas.Add(new FilaRechazadaDto(1, null, "Faltan columnas: se necesita «Lectura» y «Codigo» o «Serial» en la primera fila."));
            return new InformeImportacionDto(0, 0, 0, 0, rechazadas);
        }

        var servicio = new ServicioLecturas(udt, actual, usuario, reloj);
        int registradas = 0, corregidas = 0, dudosas = 0, leidas = 0;

        for (var i = 1; i < filas.Count; i++)
        {
            var fila = filas[i];
            var numeroFila = i + 1;
            var codigo = Celda(fila, columnas.Codigo);
            var serial = Celda(fila, columnas.Serial);
            var textoLectura = Celda(fila, columnas.Lectura);
            if (string.IsNullOrWhiteSpace(codigo) && string.IsNullOrWhiteSpace(serial) && string.IsNullOrWhiteSpace(textoLectura))
                continue; // fila en blanco
            leidas++;

            var identificador = string.IsNullOrWhiteSpace(codigo) ? serial : codigo;
            if (string.IsNullOrWhiteSpace(textoLectura))
            {
                rechazadas.Add(new FilaRechazadaDto(numeroFila, identificador, "Sin lectura."));
                continue;
            }
            if (!TryNumero(textoLectura, out var valor))
            {
                rechazadas.Add(new FilaRechazadaDto(numeroFila, identificador, $"La lectura «{textoLectura}» no es un número."));
                continue;
            }

            var tramoId = await TramoActivoAsync(codigo, serial, ct);
            if (tramoId is null)
            {
                rechazadas.Add(new FilaRechazadaDto(numeroFila, identificador, string.IsNullOrWhiteSpace(codigo)
                    ? "No hay un medidor con ese serial instalado en un predio."
                    : await udt.Predios.AnyAsync(p => p.Codigo == codigo!.Trim().ToUpper(), ct)
                        ? "El predio no tiene medidor activo."
                        : "El predio no existe."));
                continue;
            }

            DateTime? fecha = null;
            var textoFecha = Celda(fila, columnas.Fecha);
            if (!string.IsNullOrWhiteSpace(textoFecha))
            {
                if (TryFecha(textoFecha, out var f)) fecha = DateTime.SpecifyKind(f, DateTimeKind.Utc);
                else
                {
                    rechazadas.Add(new FilaRechazadaDto(numeroFila, identificador, $"La fecha «{textoFecha}» no se entiende (use AAAA-MM-DD)."));
                    continue;
                }
            }

            ResultadoLecturaDto resultado;
            try
            {
                resultado = await servicio.RegistrarAsync(comando.PeriodoId, tramoId.Value, valor, fecha, OrigenLectura.Excel,
                    Guid.NewGuid(), Celda(fila, columnas.Observacion), ct);
            }
            catch (ExcepcionDominio ex)
            {
                resultado = ResultadoLecturaDto.Error(ex.Message);
            }

            if (!resultado.Exito)
            {
                rechazadas.Add(new FilaRechazadaDto(numeroFila, identificador, resultado.Mensaje ?? "Rechazada."));
                continue;
            }
            if (resultado.Corregida) corregidas++; else registradas++;
            if (resultado.Dudosa) dudosas++;
        }

        return new InformeImportacionDto(leidas, registradas, corregidas, dudosas, rechazadas);
    }

    private async Task<int?> TramoActivoAsync(string? codigo, string? serial, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(codigo))
        {
            var cod = codigo.Trim().ToUpperInvariant();
            return await (
                from p in udt.Predios
                join pm in udt.PrediosMedidores on p.Id equals pm.PredioId
                where p.Codigo == cod && pm.Hasta == null
                select (int?)pm.Id).FirstOrDefaultAsync(ct);
        }

        var ser = serial!.Trim().ToUpperInvariant();
        return await (
            from m in udt.Medidores
            join pm in udt.PrediosMedidores on m.Id equals pm.MedidorId
            where m.Serial == ser && pm.Hasta == null
            select (int?)pm.Id).FirstOrDefaultAsync(ct);
    }

    private static string? Celda(IReadOnlyList<string> fila, int indice) =>
        indice >= 0 && indice < fila.Count && !string.IsNullOrWhiteSpace(fila[indice]) ? fila[indice].Trim() : null;

    /// <summary>Acepta «123.5», «123,5» y «1.234,5»: lo que la planta digita en Colombia y lo que exporta Excel.</summary>
    public static bool TryNumero(string texto, out decimal valor)
    {
        var t = texto.Trim().Replace(" ", "");
        if (t.Contains(',') && t.Contains('.'))
            t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else if (t.Contains(','))
            t = t.Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out valor);
    }

    private static bool TryFecha(string texto, out DateTime fecha)
    {
        string[] formatos = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy"];
        return DateTime.TryParseExact(texto.Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out fecha);
    }

    /// <summary>Índices de las columnas conocidas, por encabezado sin tildes ni mayúsculas.</summary>
    private sealed record Columnas(int Codigo, int Serial, int Lectura, int Fecha, int Observacion)
    {
        public static Columnas Desde(IReadOnlyList<string> encabezados)
        {
            int Buscar(params string[] nombres)
            {
                for (var i = 0; i < encabezados.Count; i++)
                    if (nombres.Contains(Normalizar(encabezados[i]))) return i;
                return -1;
            }
            return new Columnas(
                Buscar("codigo", "predio", "codigopredio"),
                Buscar("serial", "medidor", "serialmedidor"),
                Buscar("lectura", "lecturaactual", "actual"),
                Buscar("fecha", "fechalectura"),
                Buscar("observacion", "observaciones", "nota"));
        }

        private static string Normalizar(string s)
        {
            var sinTildes = s.Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
            return new string(sinTildes.ToArray()).ToLowerInvariant().Replace(" ", "").Replace("_", "");
        }
    }
}

/// <summary>
/// La plantilla para que la planta llene las lecturas: los predios con medidor activo en orden de ruta,
/// con su lectura anterior, y las columnas «Lectura», «Fecha» y «Observacion» en blanco.
/// </summary>
public sealed record GenerarPlantillaLecturas(int PeriodoId, int? RutaId = null) : IConsulta<byte[]>;

public sealed class GenerarPlantillaLecturasManejador(IMediador mediador, IEscritorDeHojas escritor)
    : IManejadorConsulta<GenerarPlantillaLecturas, byte[]>
{
    public static readonly string[] Encabezados = ["Codigo", "Direccion", "Suscriptor", "Serial", "LecturaAnterior", "Lectura", "Fecha", "Observacion"];

    public async Task<byte[]> ManejarAsync(GenerarPlantillaLecturas consulta, CancellationToken ct)
    {
        var filas = await mediador.ConsultarAsync(new LecturasDelPeriodo(consulta.PeriodoId, consulta.RutaId), ct);
        var datos = filas
            .Where(f => f.PredioMedidorId is not null)
            .Select(f => (IReadOnlyList<object?>)
            [
                f.PredioCodigo, f.Direccion, f.SuscriptorNombre, f.MedidorSerial, f.LecturaAnterior,
                f.Valor, null, f.Observacion
            ])
            .ToList();
        return escritor.Escribir("Lecturas", Encabezados, datos);
    }
}
