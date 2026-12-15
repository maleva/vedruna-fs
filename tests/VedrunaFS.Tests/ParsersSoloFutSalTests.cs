using VedrunaFS.Core;
using VedrunaFS.Extractor;
using Xunit;
using static VedrunaFS.Tests.Ayudantes;

namespace VedrunaFS.Tests;

/// <summary>
/// Pruebas de los parsers de SoloFutSal sobre fixtures HTML mínimos
/// propios. No se hace ninguna petición real a salacanario.es.
/// </summary>
public class ParsersSoloFutSalTests
{
    private const string UrlCalendario =
        "https://salacanario.es/murcia-primera-preferente-autonomica/calendario";
    private const string UrlClub =
        "https://salacanario.es/murcia-primera-preferente-autonomica/clubs/4673-cd-vedruna-fs";

    [Fact]
    public void ParsearClasificacion_LeeAbreviaturasGolesYRacha()
    {
        var clasificacion = ParsersSoloFutSal.ParsearClasificacion(
            LeerFixture("solofutsal-clasificacion.html"));

        Assert.Equal(3, clasificacion.Count);

        var vedruna = clasificacion[0];
        Assert.Equal(1, vedruna.Posicion);
        Contiene(vedruna.Equipo, "Vedruna");
        Assert.Equal(34, vedruna.Puntos);
        Assert.Equal(13, vedruna.Jugados);
        Assert.Equal(11, vedruna.Ganados);
        Assert.Equal(1, vedruna.Empatados);
        Assert.Equal(1, vedruna.Perdidos);
        Assert.Equal<int?>(106, vedruna.GolesFavor);
        Assert.Equal<int?>(38, vedruna.GolesContra);
        // La racha V/E/D de SoloFutSal se normaliza a G/E/P, el formato
        // que ya usan el modelo y las vistas (V→G, E→E, D→P).
        Assert.Equal("GGGEP", vedruna.Racha);
        Assert.Equal("GEGPG", clasificacion[1].Racha);
        // Si la fuente ya trae G/E/P, esas letras se conservan.
        Assert.Equal("PEGPE", clasificacion[2].Racha);
    }

    [Fact]
    public void ParsearCalendario_LeeJornadasResultadosYPendientes()
    {
        var partidos = ParsersSoloFutSal.ParsearCalendario(
            LeerFixture("solofutsal-calendario.html"), UrlCalendario);

        Assert.Equal(4, partidos.Count);

        var vedruna = partidos[0];
        // La jornada sale del encabezado «Jornada 13», no del id interno.
        Assert.Equal(13, vedruna.Jornada);
        Contiene(vedruna.Local, "Abanilla");
        Contiene(vedruna.Visitante, "Vedruna");
        Assert.Equal<int?>(7, vedruna.GolesLocal);
        Assert.Equal<int?>(6, vedruna.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 11, 21, 30, 0), vedruna.FechaHora);
        Contiene(vedruna.Pabellon ?? string.Empty, "Abanilla");
        Assert.Equal(UrlCalendario, vedruna.UrlFuente);

        // Fecha escrita con mes abreviado y hora con «h».
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 12, 18, 0, 0), partidos[1].FechaHora);

        var pendiente = partidos[2];
        Assert.Equal(14, pendiente.Jornada);
        Contiene(pendiente.Local, "Vedruna");
        Contiene(pendiente.Visitante, "Roldán");
        Assert.Null(pendiente.GolesLocal);
        Assert.Null(pendiente.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 20, 0, 0, 0), pendiente.FechaHora);

        // Un partido a las 12:00 con «vs» no es un marcador 12-0.
        var mediodia = partidos[3];
        Assert.Null(mediodia.GolesLocal);
        Assert.Null(mediodia.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 20, 12, 0, 0), mediodia.FechaHora);
    }

    [Fact]
    public void ParsearClub_LeeResumenYSoloSusPartidos()
    {
        var club = ParsersSoloFutSal.ParsearClub(
            LeerFixture("solofutsal-club.html"), UrlClub);

        Contiene(club.Nombre, "Vedruna");
        Contiene(club.Localidad ?? string.Empty, "La Unión");
        Assert.Equal<int?>(1, club.Posicion);
        Assert.Equal<int?>(34, club.Puntos);
        Assert.Equal(UrlClub, club.UrlFuente);

        // Solo los partidos del Vedruna, no el Rival-Ejemplo de la misma tabla.
        Assert.Equal(2, club.Calendario.Count);
        Assert.Equal(13, club.Calendario[0].Jornada);
        Assert.Equal<int?>(7, club.Calendario[0].GolesLocal);
        Assert.Equal(14, club.Calendario[1].Jornada);
        Assert.Null(club.Calendario[1].GolesLocal);
    }

    [Fact]
    public void OpcionesSoloFutSal_UrlsYRespetoAlCrawlDelay()
    {
        var opciones = new OpcionesSoloFutSal();

        Assert.Equal(
            "https://salacanario.es/murcia-primera-preferente-autonomica/clasificacion",
            opciones.UrlClasificacion());
        Assert.Equal(
            "https://salacanario.es/murcia-primera-preferente-autonomica/calendario",
            opciones.UrlCalendario());
        Assert.Equal(UrlClub, opciones.UrlClub());
        // Crawl-delay de su robots.txt: nunca menos de 5 segundos.
        Assert.True(opciones.SegundosEntrePeticiones >= 5);
        Assert.DoesNotContain("GPTBot", opciones.UserAgent);
        Assert.DoesNotContain("ClaudeBot", opciones.UserAgent);
    }

    [Fact]
    public void ParsearCalendario_EncabezadoDeTarjetaYFilasDeSeccionConservanLaJornada()
    {
        // Como publica SoloFutSal en vivo: el encabezado de jornada no
        // es un h1-h6 (es la cabecera de una tarjeta), otra tabla la
        // anuncia en el caption como «14ª Jornada» y una tercera agrupa
        // con filas de sección dentro de una tabla única. Antes todo
        // salía con jornada 0 y la jornada actual caía a 1.
        const string html = """
            <html><body>
            <div class="tarjeta">
              <div class="card-header">Jornada 13</div>
              <table>
                <tr><th>Fecha</th><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
                <tr><td>11/12/26</td><td>E.D. Abanilla</td><td>7 - 6</td>
                    <td>C.D. Vedruna F.S.</td></tr>
              </table>
            </div>
            <table>
              <caption>14ª Jornada</caption>
              <tr><th>Fecha</th><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr><td><time datetime="2026-12-17T21:20">17/12</time></td>
                  <td>C.D. Vedruna F.S.</td><td>-</td><td>F21 U.D. Roldán</td></tr>
            </table>
            <table>
              <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr><td colspan="3">Jornada 15</td></tr>
              <tr><td>C.D. Rival F.S.</td><td>-</td><td>C.D. Vedruna F.S.</td></tr>
              <tr data-jornada="16"><td>C.D. Vedruna F.S.</td><td>-</td>
                  <td>C.D. Ejemplo F.S.</td></tr>
            </table>
            </body></html>
            """;

        var partidos = ParsersSoloFutSal.ParsearCalendario(html, UrlCalendario);

        Assert.Equal(4, partidos.Count);
        Assert.Equal(new[] { 13, 14, 15, 16 },
            partidos.Select(p => p.Jornada).ToArray());
        // Año de 2 cifras y <time datetime> también se leen: sin fecha
        // la portada decía «Por confirmar» en último y próximo partido.
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 11), partidos[0].FechaHora);
        Assert.Equal<DateTime?>(
            new DateTime(2026, 12, 17, 21, 20, 0), partidos[1].FechaHora);
        Assert.Equal(13, ServicioExtraccion.DeterminarJornadaActual(partidos));
    }

    [Fact]
    public void ParsearCalendario_SinEtiquetasDeJornadaLasInfierePorBloques()
    {
        // Red de seguridad: si la página no etiqueta ninguna jornada,
        // se deducen por bloques en el orden publicado (4 equipos =
        // 2 partidos por jornada).
        const string html = """
            <html><body><table>
              <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr><td>A F.S.</td><td>1 - 0</td><td>B F.S.</td></tr>
              <tr><td>C F.S.</td><td>2 - 2</td><td>D F.S.</td></tr>
              <tr><td>B F.S.</td><td>0 - 3</td><td>C F.S.</td></tr>
              <tr><td>D F.S.</td><td>1 - 1</td><td>A F.S.</td></tr>
              <tr><td>A F.S.</td><td>-</td><td>C F.S.</td></tr>
              <tr><td>B F.S.</td><td>-</td><td>D F.S.</td></tr>
            </table></body></html>
            """;

        var partidos = ParsersSoloFutSal.ParsearCalendario(html, UrlCalendario);

        Assert.Equal(new[] { 1, 1, 2, 2, 3, 3 },
            partidos.Select(p => p.Jornada).ToArray());
        Assert.Equal(2, ServicioExtraccion.DeterminarJornadaActual(partidos));
    }

    [Fact]
    public void ParsearClub_SinEtiquetasCadaPartidoEsSuJornada()
    {
        // En el calendario de un club hay un equipo en todos los
        // partidos: cada uno es una jornada, en orden publicado.
        const string html = """
            <html><body>
            <h1>C.D. Vedruna F.S.</h1>
            <table>
              <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr><td>C.D. Vedruna F.S.</td><td>12 - 3</td><td>Nawter Blanca F.S. B</td></tr>
              <tr><td>E.D. Abanilla</td><td>7 - 6</td><td>C.D. Vedruna F.S.</td></tr>
              <tr><td>C.D. Vedruna F.S.</td><td>-</td><td>F21 U.D. Roldán</td></tr>
            </table>
            </body></html>
            """;

        var club = ParsersSoloFutSal.ParsearClub(html, UrlClub);

        Assert.Equal(new[] { 1, 2, 3 },
            club.Calendario.Select(p => p.Jornada).ToArray());
    }

    [Fact]
    public void DeterminarJornadaActual_UltimaConResultados()
    {
        var partidos = new List<Partido>
        {
            new() { Jornada = 13, GolesLocal = 7, GolesVisitante = 6 },
            new() { Jornada = 14 },
        };

        Assert.Equal(13, ServicioExtraccion.DeterminarJornadaActual(partidos));
        // Sin resultados aún: la primera pendiente. Sin números: 1.
        Assert.Equal(5, ServicioExtraccion.DeterminarJornadaActual(
            new List<Partido> { new() { Jornada = 5 }, new() { Jornada = 6 } }));
        Assert.Equal(1, ServicioExtraccion.DeterminarJornadaActual(
            new List<Partido> { new() { Jornada = 0, GolesLocal = 1, GolesVisitante = 0 } }));
    }
}
