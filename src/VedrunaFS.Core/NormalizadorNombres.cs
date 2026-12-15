using System.Globalization;
using System.Text;

namespace VedrunaFS.Core;

/// <summary>
/// Normalización de nombres de equipos y jugadores para poder emparejarlos
/// entre páginas distintas de la federación, donde pueden aparecer con
/// distinta capitalización, acentos o puntuación («C.D. Vedruna F.S.» frente
/// a «CD VEDRUNA FS»).
/// </summary>
internal static class NormalizadorNombres
{
    /// <summary>
    /// Devuelve el nombre en minúsculas, sin acentos, sin puntuación y con
    /// los espacios colapsados. Cadena vacía si el nombre es nulo o blanco.
    /// </summary>
    public static string Normalizar(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return string.Empty;
        }

        // Descomponer los caracteres acentuados y descartar las marcas
        // diacríticas para quedarnos con la letra base.
        var descompuesto = nombre.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (char.IsWhiteSpace(c))
            {
                sb.Append(' ');
            }
            // El resto de puntuación (puntos de «C.D.», guiones…) se descarta.
        }

        // Colapsar espacios repetidos y recortar extremos.
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Indica si dos nombres se refieren al mismo equipo o jugador: iguales
    /// tras normalizar, iguales ignorando los espacios, o uno contenido en
    /// el otro (p. ej. «Vedruna» dentro de «cd vedruna fs»).
    /// </summary>
    public static bool Coinciden(string? a, string? b)
    {
        var na = Normalizar(a);
        var nb = Normalizar(b);
        if (na.Length == 0 || nb.Length == 0)
        {
            return false;
        }

        if (na == nb)
        {
            return true;
        }

        var sinEspaciosA = na.Replace(" ", string.Empty);
        var sinEspaciosB = nb.Replace(" ", string.Empty);
        if (sinEspaciosA == sinEspaciosB)
        {
            return true;
        }

        // Contención solo si el nombre corto tiene sustancia suficiente,
        // para no emparejar siglas sueltas con cualquier equipo.
        var (corto, largo) = sinEspaciosA.Length <= sinEspaciosB.Length
            ? (sinEspaciosA, sinEspaciosB)
            : (sinEspaciosB, sinEspaciosA);
        return corto.Length >= 4 && largo.Contains(corto);
    }
}
