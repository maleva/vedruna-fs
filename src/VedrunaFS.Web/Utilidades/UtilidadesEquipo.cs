using System.Globalization;
using System.Text;
using VedrunaFS.Core;

namespace VedrunaFS.Web.Utilidades;

/// <summary>
/// Utilidades para identificar al equipo objetivo (Vedruna) dentro de los
/// datos extraídos y para formatear fechas y resultados en español.
/// </summary>
public static class UtilidadesEquipo
{
    /// <summary>
    /// Indica si un nombre de equipo corresponde al Vedruna: basta con que
    /// contenga «Vedruna» sin importar mayúsculas ni acentos, porque en
    /// SoloFutSal puede venir con prefijos/sufijos
    /// (p. ej. «C.D. Vedruna» o «VEDRUNA FS»).
    /// </summary>
    public static bool EsEquipoObjetivo(string? nombreEquipo) =>
        nombreEquipo is not null &&
        SinAcentos(nombreEquipo).Contains("vedruna", StringComparison.OrdinalIgnoreCase);

    /// <summary>Indica si en el partido juega el Vedruna (local o visitante).</summary>
    public static bool JuegaElObjetivo(Partido partido) =>
        EsEquipoObjetivo(partido.Local) || EsEquipoObjetivo(partido.Visitante);

    /// <summary>
    /// Quita los acentos de un texto descomponiéndolo (forma D) y descartando
    /// las marcas diacríticas.
    /// </summary>
    private static string SinAcentos(string texto)
    {
        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var constructor = new StringBuilder(descompuesto.Length);
        foreach (var caracter in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caracter) != UnicodeCategory.NonSpacingMark)
            {
                constructor.Append(caracter);
            }
        }

        return constructor.ToString().Normalize(NormalizationForm.FormC);
    }
}

/// <summary>Formatos de presentación en español (fechas, resultados).</summary>
public static class Formato
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>
    /// Fecha y hora de un partido, o «—» discreto si no consta (la
    /// columna entera se omite cuando ningún partido de la vista trae
    /// fecha; una columna de «Por confirmar» queda fea). Las horas
    /// 00:00 son partidos lejanos sin hora confirmada: solo la fecha.
    /// </summary>
    public static string FechaHora(DateTime? fechaHora) =>
        fechaHora is not { } fecha
            ? "—"
            : fecha.TimeOfDay == TimeSpan.Zero
                ? fecha.ToString("ddd dd/MM/yyyy", Cultura)
                : fecha.ToString("ddd dd/MM/yyyy HH:mm", Cultura);

    /// <summary>Fecha y hora de la última extracción, o «aún sin extraer».</summary>
    public static string FechaHora(DateTimeOffset? fechaHora) =>
        fechaHora?.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Cultura) ?? "aún sin extraer";

    /// <summary>
    /// Marcador de un partido («3 - 2») o «vs» si aún no se ha jugado o no
    /// constan los goles.
    /// </summary>
    public static string Resultado(Partido partido) =>
        partido.GolesLocal is { } golesLocal && partido.GolesVisitante is { } golesVisitante
            ? $"{golesLocal} - {golesVisitante}"
            : "vs";

    /// <summary>Texto o guión si viene vacío/nulo, para celdas de tabla.</summary>
    public static string OGuion(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? "—" : texto;

    /// <summary>Número o guión si es nulo, para celdas de tabla.</summary>
    public static string OGuion(int? numero) =>
        numero?.ToString(Cultura) ?? "—";
}
