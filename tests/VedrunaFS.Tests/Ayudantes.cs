using System.Collections;
using System.Globalization;
using System.Reflection;
using Xunit;

namespace VedrunaFS.Tests;

/// <summary>
/// Utilidades comunes de las pruebas: lectura de fixtures locales y
/// representación textual de valores (fechas, códigos, rachas, novedades…)
/// sin depender de su tipo exacto.
/// </summary>
internal static class Ayudantes
{
    public const string EquipoObjetivo = "C.D. Vedruna F.S.";

    /// <summary>Lee un fixture HTML propio copiado junto al ensamblado. Sin red.</summary>
    public static string LeerFixture(string nombre)
    {
        var ruta = Path.Combine(AppContext.BaseDirectory, "Fixtures", nombre);
        Assert.True(File.Exists(ruta), $"No se encontró el fixture {ruta}");
        return File.ReadAllText(ruta);
    }

    /// <summary>Texto de un valor sea cual sea su tipo (número, fecha, texto…).</summary>
    public static string Texto(object? valor) => valor switch
    {
        null => string.Empty,
        string texto => texto,
        IFormattable formateable => formateable.ToString(null, CultureInfo.InvariantCulture),
        _ => valor.ToString() ?? string.Empty,
    };

    /// <summary>
    /// Vuelca los valores de las propiedades públicas de un objeto (y de sus
    /// colecciones) en un solo texto, para poder afirmar sobre el contenido
    /// de una novedad, una tarjeta o una racha sin atarse a un único campo.
    /// </summary>
    public static string Volcado(object? valor, int profundidad = 0)
    {
        if (valor is null)
        {
            return string.Empty;
        }

        var tipo = valor.GetType();
        if (valor is string || tipo.IsPrimitive || tipo.IsEnum
            || valor is decimal || valor is DateTime || valor is DateTimeOffset || valor is DateOnly)
        {
            return Texto(valor);
        }

        if (valor is IEnumerable enumerable)
        {
            return string.Join(" | ", enumerable.Cast<object?>().Select(e => Volcado(e, profundidad + 1)));
        }

        if (profundidad >= 3)
        {
            return Texto(valor);
        }

        var partes = new List<string>();
        foreach (var propiedad in tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (propiedad.GetIndexParameters().Length > 0)
            {
                continue;
            }

            object? contenido;
            try
            {
                contenido = propiedad.GetValue(valor);
            }
            catch
            {
                continue;
            }

            partes.Add($"{propiedad.Name}={Volcado(contenido, profundidad + 1)}");
        }

        return string.Join(" | ", partes);
    }

    public static void Contiene(string texto, string fragmento) =>
        Assert.Contains(fragmento, texto, StringComparison.OrdinalIgnoreCase);
}
