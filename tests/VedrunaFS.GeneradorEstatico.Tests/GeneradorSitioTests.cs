using System.Text;
using VedrunaFS.Core;
using VedrunaFS.Extractor;
using VedrunaFS.GeneradorEstatico;
using Xunit;

namespace VedrunaFS.GeneradorEstatico.Tests;

/// <summary>
/// Pruebas del generador del sitio estático para GitHub Pages. Todo sin
/// red: los datos se construyen en código o se parsean desde los fixtures
/// HTML locales de SoloFutSal, igual que hace el modo <c>--fixtures</c>
/// del generador.
/// </summary>
public class GeneradorSitioTests
{
    /// <summary>Instante fijo de generación para que las fechas sean deterministas.</summary>
    private static readonly DateTimeOffset GeneradoEl =
        new(2026, 12, 15, 19, 30, 0, TimeSpan.Zero);

    /// <summary>Opciones de sitio de las pruebas (equipo y fuente reales).</summary>
    private static OpcionesSitio Opciones => new(
        NombreEquipoObjetivo: "C.D. Vedruna F.S.",
        UrlFuente: "https://salacanario.es/murcia-primera-preferente-autonomica",
        GeneradoEl: GeneradoEl);

    /// <summary>
    /// Datos de ejemplo coherentes con los fixtures: Vedruna líder tras la
    /// jornada 13, derrota 7-6 en Abanilla y próximo partido en casa.
    /// </summary>
    private static DatosCompeticion DatosEjemplo() => new()
    {
        ActualizadoEl = GeneradoEl,
        JornadaActual = 13,
        Partidos = new List<Partido>
        {
            new()
            {
                Jornada = 13, Local = "E.D. Abanilla", Visitante = "C.D. Vedruna F.S.",
                GolesLocal = 7, GolesVisitante = 6,
                FechaHora = new DateTime(2026, 12, 11, 21, 30, 0),
                Pabellon = "Pabellón Municipal de Abanilla",
            },
            new()
            {
                Jornada = 14, Local = "C.D. Vedruna F.S.", Visitante = "F21 U.D. Roldán",
                FechaHora = new DateTime(2026, 12, 17, 21, 20, 0),
                Pabellon = "Pabellón Ramón Solano Lozano",
            },
        },
        Clasificacion = new List<ClasificacionEquipo>
        {
            new()
            {
                Posicion = 1, Equipo = "C.D. Vedruna F.S.", Puntos = 34,
                Jugados = 13, Ganados = 11, Empatados = 1, Perdidos = 1,
                GolesFavor = 106, GolesContra = 38, Racha = "GGGEP",
            },
            new()
            {
                Posicion = 2, Equipo = "C.D. Rival F.S.", Puntos = 30,
                Jugados = 13, Ganados = 9, Empatados = 3, Perdidos = 1,
                GolesFavor = 70, GolesContra = 40, Racha = "GEGPG",
            },
        },
        CalendarioEquipo = new List<Partido>(),
        Novedades = new List<Novedad>
        {
            new()
            {
                Tipo = "ResultadoNuevo",
                Titulo = "E.D. Abanilla 7 - 6 C.D. Vedruna F.S.",
                Detalle = "Resultado de la jornada 13.",
                DetectadaEl = GeneradoEl,
            },
        },
    };

    /// <summary>Completa el calendario del equipo filtrando los partidos de ejemplo.</summary>
    private static DatosCompeticion DatosCompletos()
    {
        var datos = DatosEjemplo();
        datos.CalendarioEquipo = datos.Partidos.ToList();
        return datos;
    }

    [Fact]
    public void Generar_ProduceTodasLasPaginasDelSitio()
    {
        var archivos = GeneradorSitio.Generar(DatosCompletos(), Opciones);

        Assert.Equal(
            new[]
            {
                ".nojekyll", "404.html", "calendario.html", "clasificacion.html",
                "index.html", "novedades.html", "resultados.html", "site.css",
                "sobre.html",
            },
            archivos.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.All(
            archivos.Where(a => a.Key.EndsWith(".html", StringComparison.Ordinal)),
            a => Assert.StartsWith("<!DOCTYPE html>", a.Value));
    }

    [Fact]
    public void Generar_CadaPaginaCitaLaFuenteYLaFecha()
    {
        var archivos = GeneradorSitio.Generar(DatosCompletos(), Opciones);

        foreach (var (ruta, html) in archivos.Where(
                     a => a.Key.EndsWith(".html", StringComparison.Ordinal)))
        {
            Assert.Contains("Datos de <a href=\"https://salacanario.es/", html);
            Assert.Contains("SoloFutSal (salacanario.es)</a>", html);
            // 19:30 UTC en diciembre son las 20:30 en Madrid.
            Assert.Contains("Actualizado el 15/12/2026 20:30", html);
            Assert.DoesNotContain("ffrm.es\" target=\"_blank\" rel=\"noopener\">Datos", html);
            _ = ruta;
        }
    }

    [Fact]
    public void Generar_EnlacesInternosRelativosParaSubrutaDePages()
    {
        var archivos = GeneradorSitio.Generar(DatosCompletos(), Opciones);

        foreach (var html in archivos.Values)
        {
            // Nada de rutas absolutas del propio sitio: bajo /vedruna-fs/
            // se romperían. Los únicos href absolutos son los externos.
            Assert.DoesNotContain("href=\"/", html);
            Assert.DoesNotContain("src=\"/", html);
        }

        Assert.Contains("href=\"site.css\"", archivos["index.html"]);
        Assert.Contains("href=\"clasificacion.html\"", archivos["index.html"]);
        Assert.Contains("href=\"#jornada-13\"", archivos["resultados.html"]);
    }

    [Fact]
    public void Portada_MuestraResumenUltimoResultadoYProximoPartido()
    {
        var portada = GeneradorSitio.Generar(DatosCompletos(), Opciones)["index.html"];

        Assert.Contains("1.º", portada);
        Assert.Contains("34", portada);
        Assert.Contains("11G · 1E · 1P", portada);
        Assert.Contains("7 - 6", portada);
        Assert.Contains("F21 U.D. Roldán", portada);
        Assert.Contains("equipo-objetivo", portada);
    }

    [Fact]
    public void Clasificacion_ResaltaAlVedrunaYCalculaLaDiferencia()
    {
        var pagina = GeneradorSitio.Generar(DatosCompletos(), Opciones)["clasificacion.html"];

        Assert.Contains("fila-objetivo", pagina);
        Assert.Contains("+68", pagina);
        Assert.Contains("GGGEP", pagina);
    }

    [Fact]
    public void Resultados_AgrupaPorJornadaConAnclas()
    {
        var pagina = GeneradorSitio.Generar(DatosCompletos(), Opciones)["resultados.html"];

        Assert.Contains("id=\"jornada-13\"", pagina);
        Assert.Contains("id=\"jornada-14\"", pagina);
        Assert.Contains("vs", pagina); // el partido sin jugar
    }

    [Fact]
    public void Sobre_ExplicaLaFuenteYLoQueNoHay()
    {
        var pagina = GeneradorSitio.Generar(DatosCompletos(), Opciones)["sobre.html"];

        Assert.Contains("goleadores", pagina, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sanciones", pagina, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://www.ffrm.es", pagina);
        Assert.Contains("no extrae datos de la federación", pagina);
    }

    [Fact]
    public void Generar_EscapaElTextoProcedenteDeLaFuente()
    {
        var datos = DatosCompletos();
        datos.Clasificacion[1].Equipo = "<script>alert(1)</script> Roldán";

        var pagina = GeneradorSitio.Generar(datos, Opciones)["clasificacion.html"];

        Assert.DoesNotContain("<script>", pagina);
        Assert.Contains("&lt;script&gt;", pagina);
        // El español se conserva en UTF-8 tal cual, sin entidades
        // numéricas: «Roldán» y no «Rold&#225;n» (igual que el «1.º» y
        // el «11G · 1E · 1P» de la portada).
        Assert.Contains("Roldán", pagina);
        Assert.DoesNotContain("&#225;", pagina);
    }

    [Fact]
    public void Generar_SinDatos_NoRompeYAvisa()
    {
        var archivos = GeneradorSitio.Generar(new DatosCompeticion(), Opciones);

        Assert.Contains("Todavía no hay datos", archivos["clasificacion.html"]);
        Assert.Contains("Todavía no hay datos", archivos["resultados.html"]);
        Assert.Contains("Todavía no se han detectado novedades", archivos["novedades.html"]);
    }

    [Fact]
    public void DesdeFixtures_GeneraUnSitioCoherenteSinRed()
    {
        // Mismo camino que el modo --fixtures del generador: parsers
        // reales sobre los HTML de ejemplo locales.
        var carpeta = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var datos = new DatosCompeticion
        {
            ActualizadoEl = GeneradoEl,
            Partidos = ParsersSoloFutSal.ParsearCalendario(
                File.ReadAllText(Path.Combine(carpeta, "solofutsal-calendario.html"))),
            Clasificacion = ParsersSoloFutSal.ParsearClasificacion(
                File.ReadAllText(Path.Combine(carpeta, "solofutsal-clasificacion.html"))),
        };
        datos.CalendarioEquipo = ParsersSoloFutSal.ParsearClub(
            File.ReadAllText(Path.Combine(carpeta, "solofutsal-club.html"))).Calendario;
        datos.JornadaActual = datos.Partidos
            .Where(p => p.Jugado)
            .Select(p => p.Jornada)
            .DefaultIfEmpty(1)
            .Max();

        var archivos = GeneradorSitio.Generar(datos, Opciones);

        Assert.Contains("C.D. Vedruna F.S.", archivos["index.html"]);
        Assert.Contains("34", archivos["clasificacion.html"]);
        Assert.Contains("jornada-13", archivos["resultados.html"]);
        Assert.NotEmpty(datos.CalendarioEquipo);
    }

    [Fact]
    public void Portada_UltimoYProximoPorJornadaAunqueLaListaVengaDesordenada()
    {
        // Regresión de la primera publicación: con las jornadas a 0 la
        // portada enseñaba el primer partido de la lista (jornada 1,
        // 12-3) como «último resultado» y «Jornada 0 / Por confirmar».
        var datos = DatosCompletos();
        datos.CalendarioEquipo = new List<Partido>
        {
            new()
            {
                Jornada = 1, Local = "C.D. Vedruna F.S.",
                Visitante = "Nawter Blanca F.S. B",
                GolesLocal = 12, GolesVisitante = 3,
                FechaHora = new DateTime(2026, 9, 18, 21, 30, 0),
            },
            new()
            {
                Jornada = 14, Local = "C.D. Vedruna F.S.",
                Visitante = "F21 U.D. Roldán",
                FechaHora = new DateTime(2026, 12, 17, 21, 20, 0),
            },
            new()
            {
                Jornada = 13, Local = "E.D. Abanilla",
                Visitante = "C.D. Vedruna F.S.",
                GolesLocal = 7, GolesVisitante = 6,
                FechaHora = new DateTime(2026, 12, 11, 21, 30, 0),
            },
        };

        var portada = GeneradorSitio.Generar(datos, Opciones)["index.html"];

        Assert.Contains("Jornada 13", portada);
        Assert.Contains("7 - 6", portada);
        Assert.Contains("Jornada 14", portada);
        Assert.DoesNotContain("Jornada 0", portada);
        Assert.DoesNotContain("12 - 3", portada);
    }

    [Fact]
    public void Portada_CalendarioClubSinEtiquetas_UltimoJornada13YProximo14()
    {
        // Regresión de la web publicada («Jornada 8» en todo, último
        // resultado el 12-3 de la jornada 1): el calendario del club
        // sin etiquetas fiables se asigna por orden publicado y la
        // portada elige último/próximo por esa jornada.
        var html = new StringBuilder(
            "<html><body><h1>C.D. Vedruna F.S.</h1><table>" +
            "<tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>");
        for (var jornada = 1; jornada <= 30; jornada++)
        {
            var (local, visitante, resultado) = jornada switch
            {
                1 => ("C.D. Vedruna F.S.", "Nawter Blanca F.S. B", "12 - 3"),
                13 => ("E.D. Abanilla", "C.D. Vedruna F.S.", "7 - 6"),
                14 => ("C.D. Vedruna F.S.", "F21 U.D. Roldán", "-"),
                _ when jornada < 13 => (
                    "C.D. Vedruna F.S.", $"Rival {jornada:00} F.S.", "2 - 1"),
                _ => ("C.D. Vedruna F.S.", $"Rival {jornada:00} F.S.", "-"),
            };
            html.Append(
                $"<tr><td>{local}</td><td>{resultado}</td><td>{visitante}</td></tr>");
        }

        html.Append("</table></body></html>");

        var datos = DatosCompletos();
        datos.CalendarioEquipo =
            ParsersSoloFutSal.ParsearClub(html.ToString()).Calendario;
        datos.JornadaActual = ServicioExtraccion.DeterminarJornadaActual(
            datos.CalendarioEquipo);

        var archivos = GeneradorSitio.Generar(datos, Opciones);
        var portada = archivos["index.html"];

        Assert.Equal(13, datos.JornadaActual);
        Assert.Contains("jornada 13", portada);
        Assert.Contains("Jornada 13", portada);
        Assert.Contains("7 - 6", portada);
        Assert.Contains("Jornada 14", portada);
        Assert.Contains("F21 U.D. Roldán", portada);
        Assert.DoesNotContain("Jornada 8", portada);
        Assert.DoesNotContain("12 - 3", portada);
    }

    [Fact]
    public void SinFechasNiPabellones_NoHayColumnasNiPorConfirmar()
    {
        // La fuente real no trae fechas (y apenas pabellones): una
        // columna entera de «Por confirmar»/«—» queda fea, así que
        // las columnas Fecha y Pabellón desaparecen de las tablas y
        // la portada no pinta el detalle vacío.
        var datos = DatosCompletos();
        foreach (var partido in datos.Partidos)
        {
            partido.FechaHora = null;
            partido.Pabellon = null;
        }

        var archivos = GeneradorSitio.Generar(datos, Opciones);

        foreach (var pagina in new[]
                 {
                     archivos["index.html"],
                     archivos["resultados.html"],
                     archivos["calendario.html"],
                 })
        {
            Assert.DoesNotContain("<th>Fecha</th>", pagina);
            Assert.DoesNotContain("<th>Pabellón</th>", pagina);
            Assert.DoesNotContain("Por confirmar", pagina);
        }

        // Los partidos se siguen viendo: jornada, equipos y marcador.
        Assert.Contains("Jornada 13", archivos["index.html"]);
        Assert.Contains("7 - 6", archivos["resultados.html"]);
        Assert.Contains("F21 U.D. Roldán", archivos["calendario.html"]);
    }

    /// <summary>Opciones generadas un día concreto a las 08:00 UTC (09:00 en Madrid).</summary>
    private static OpcionesSitio OpcionesEl(int dia) => Opciones with
    {
        GeneradoEl = new DateTimeOffset(2026, 12, dia, 8, 0, 0, TimeSpan.Zero),
    };

    /// <summary>Datos como los reales: SoloFutSal no da la fecha del próximo partido.</summary>
    private static DatosCompeticion DatosSinFechaProximo()
    {
        var datos = DatosCompletos();
        datos.Partidos[1].FechaHora = null;
        return datos;
    }

    [Fact]
    public void AvisoManual_ElDiaDelPartido_SeVeHoy2120JuntoAlProximo()
    {
        // Jueves 17-12-2026, jornada 14 contra el Roldán a las 21:20,
        // confirmado a mano porque SoloFutSal no publica la hora.
        var portada = GeneradorSitio.Generar(DatosSinFechaProximo(), OpcionesEl(17))["index.html"];

        Assert.Contains("Hoy 21:20", portada);
        Assert.Contains("F21 U.D. Roldán", portada);
        Assert.Contains("Pabellón Ramón Solano Lozano", portada);
    }

    [Fact]
    public void AvisoManual_AlDiaSiguiente_CaducaSolo()
    {
        // La regeneración del 18 ya no pinta el aviso: no queda como
        // dato falso y no hay que acordarse de quitarlo a mano.
        var portada = GeneradorSitio.Generar(DatosSinFechaProximo(), OpcionesEl(18))["index.html"];

        Assert.DoesNotContain("Hoy 21:20", portada);
        Assert.Contains("F21 U.D. Roldán", portada);
    }

    [Fact]
    public void AvisoManual_ConElResultadoYaEnLaFuente_DesapareceEsaMismaNoche()
    {
        var datos = DatosSinFechaProximo();
        datos.Partidos[1].GolesLocal = 5;
        datos.Partidos[1].GolesVisitante = 3;

        var portada = GeneradorSitio.Generar(datos, OpcionesEl(17))["index.html"];

        Assert.DoesNotContain("Hoy 21:20", portada);
        Assert.Contains("5 - 3", portada);
    }

    [Fact]
    public void ConAlgunaFechaYPabellon_LasColumnasAparecenConGuionDiscreto()
    {
        // Si solo faltan algunos datos, las columnas se mantienen y
        // la celda sin dato lleva «—», no «Por confirmar» repetido.
        var datos = DatosCompletos();
        datos.Partidos[0].FechaHora = null; // último resultado sin fecha
        datos.Partidos[1].Pabellon = null;  // próximo sin pabellón

        var archivos = GeneradorSitio.Generar(datos, Opciones);

        foreach (var pagina in new[]
                 {
                     archivos["resultados.html"],
                     archivos["calendario.html"],
                 })
        {
            Assert.Contains("<th>Fecha</th>", pagina);
            Assert.Contains("<th>Pabellón</th>", pagina);
            Assert.Contains("<td>—</td>", pagina);
            Assert.DoesNotContain("Por confirmar", pagina);
        }

        // Portada: el último resultado muestra su pabellón sin fecha
        // inventada, y el próximo su fecha sin pabellón.
        var portada = archivos["index.html"];
        Assert.Contains("Pabellón Municipal de Abanilla", portada);
        Assert.Contains("17/12/2026", portada);
        Assert.DoesNotContain("Por confirmar", portada);
    }
}
