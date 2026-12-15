using System.Text;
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

        // Un partido a las 12:00 con «vs» no es un marcador 12-0, y su
        // fecha ISO «2026-12-20» no se lee como «26-12-20» (2020), que
        // lo ordenaba antes que el Vedruna-Roldán de su jornada.
        var mediodia = partidos[3];
        Contiene(mediodia.Local, "Ejemplo");
        Assert.Null(mediodia.GolesLocal);
        Assert.Null(mediodia.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 20, 12, 0, 0), mediodia.FechaHora);
    }

    [Fact]
    public void ParsearCalendario_EquipoConPalabraEquipoYFechaPabellonMarcados()
    {
        // «Equipo Juvenil F.S.» no es una cabecera repetida aunque
        // contenga la palabra «equipo» (igual que «Equipo 01 F.S.» en
        // el calendario de 16 equipos). Sin columnas de fecha ni
        // pabellón, se leen de los elementos marcados como tales.
        const string html = """
            <html><body>
            <h2>Jornada 14</h2>
            <table>
              <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr>
                <td>Equipo Juvenil F.S.</td><td>-</td><td>C.D. Vedruna F.S.</td>
                <td class="fecha">2026-12-20</td>
                <td><span class="hora-partido">12:00</span></td>
                <td><span class="pabellon">Pabellón Ejemplo</span></td>
              </tr>
            </table>
            </body></html>
            """;

        var partido = Assert.Single(
            ParsersSoloFutSal.ParsearCalendario(html, UrlCalendario));

        Assert.Equal(14, partido.Jornada);
        Contiene(partido.Local, "Equipo Juvenil");
        Assert.Equal<DateTime?>(
            new DateTime(2026, 12, 20, 12, 0, 0), partido.FechaHora);
        Contiene(partido.Pabellon ?? string.Empty, "Ejemplo");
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
    public void ParsearClub_TreintaPartidosSinEtiquetas_JornadasPorOrdenYActual13()
    {
        // Regresión de la web publicada: el calendario del club salió
        // entero como «Jornada 8», el último resultado era el 12-3 de
        // la jornada 1 y la cabecera decía jornada 8 con 13 PJ. Sin
        // etiquetas fiables, cada partido del club es su jornada en el
        // orden publicado: 13 jugados y el resto pendientes.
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

        var club = ParsersSoloFutSal.ParsearClub(html.ToString(), UrlClub);

        Assert.Equal(30, club.Calendario.Count);
        Assert.Equal(
            Enumerable.Range(1, 30).ToArray(),
            club.Calendario.Select(partido => partido.Jornada).ToArray());
        Assert.Equal(
            13, ServicioExtraccion.DeterminarJornadaActual(club.Calendario));

        // Último y próximo como los elige la portada: por jornada.
        var ultimo = club.Calendario
            .Where(partido => partido.Jugado)
            .OrderByDescending(partido => partido.Jornada)
            .First();
        Assert.Equal(13, ultimo.Jornada);
        Contiene(ultimo.Local, "Abanilla");
        Assert.Equal<int?>(7, ultimo.GolesLocal);
        Assert.Equal<int?>(6, ultimo.GolesVisitante);

        var proximo = club.Calendario
            .Where(partido => !partido.Jugado)
            .OrderBy(partido => partido.Jornada)
            .First();
        Assert.Equal(14, proximo.Jornada);
        Contiene(proximo.Visitante, "Roldán");
    }

    [Fact]
    public void ParsearCalendario_DieciseisEquiposSinEtiquetas_BloquesDeOchoYActual13()
    {
        // Calendario general sin etiquetas: 16 equipos, 30 jornadas de
        // 8 partidos en el orden publicado. Con un partido aplazado de
        // la jornada 5 hay 103 jugados, como en la competición real, y
        // la jornada actual sigue siendo la 13. El 8 es el tamaño de
        // bloque, nunca la jornada de todos.
        var equipos = Enumerable.Range(0, 16)
            .Select(i => i == 0 ? "C.D. Vedruna F.S." : $"Equipo {i:00} F.S.")
            .ToList();
        var rondas = new List<List<(string Local, string Visitante)>>();
        var orden = equipos.ToList();
        for (var ronda = 0; ronda < 15; ronda++)
        {
            rondas.Add(Enumerable.Range(0, 8)
                .Select(i => (orden[i], orden[15 - i]))
                .ToList());
            orden = new List<string> { orden[0], orden[15] }
                .Concat(orden.Skip(1).Take(14))
                .ToList();
        }

        // Segunda vuelta con local y visitante intercambiados.
        rondas.AddRange(rondas.Take(15)
            .Select(ronda => ronda.Select(p => (p.Visitante, p.Local)).ToList()));

        var html = new StringBuilder(
            "<html><body><table>" +
            "<tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>");
        for (var jornada = 1; jornada <= 30; jornada++)
        {
            for (var i = 0; i < 8; i++)
            {
                var (local, visitante) = rondas[jornada - 1][i];
                var jugado = jornada <= 13 && !(jornada == 5 && i == 0);
                html.Append(
                    $"<tr><td>{local}</td><td>{(jugado ? "3 - 2" : "-")}</td>" +
                    $"<td>{visitante}</td></tr>");
            }
        }

        html.Append("</table></body></html>");

        var partidos = ParsersSoloFutSal.ParsearCalendario(
            html.ToString(), UrlCalendario);

        Assert.Equal(240, partidos.Count);
        Assert.Equal(103, partidos.Count(partido => partido.Jugado));
        var grupos = partidos.GroupBy(partido => partido.Jornada).ToList();
        Assert.Equal(30, grupos.Count);
        Assert.All(grupos, grupo => Assert.Equal(8, grupo.Count()));
        Assert.Equal(
            Enumerable.Range(1, 30).ToArray(),
            grupos.Select(grupo => grupo.Key).OrderBy(j => j).ToArray());
        Assert.Equal(13, ServicioExtraccion.DeterminarJornadaActual(partidos));
    }

    [Fact]
    public void ParsearCalendario_NumeroEspurioEnAncestroSelectorYFilas_NoContamina()
    {
        // El fallo publicado: un «jornada-8» en un ancestro común, el
        // selector de jornadas antes de la tabla y la clase de cada
        // fila etiquetaban todo como jornada 8. Ninguna de esas fuentes
        // puede fijar la jornada: sin etiquetas de sección, se asigna
        // por bloques en el orden publicado.
        const string html = """
            <html><body>
            <nav class="selector">
              <button>Jornada 1</button><button>Jornada 2</button>
              <button>Jornada 8</button><button>Jornada 13</button>
            </nav>
            <div id="jornada-8" class="calendario jornada-8">
            <table>
              <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr class="jornada-8"><td>A F.S.</td><td>1 - 0</td><td>B F.S.</td></tr>
              <tr class="jornada-8"><td>C F.S.</td><td>2 - 2</td><td>D F.S.</td></tr>
              <tr class="jornada-8"><td>B F.S.</td><td>0 - 3</td><td>C F.S.</td></tr>
              <tr class="jornada-8"><td>D F.S.</td><td>1 - 1</td><td>A F.S.</td></tr>
              <tr class="jornada-8"><td>A F.S.</td><td>-</td><td>C F.S.</td></tr>
              <tr class="jornada-8"><td>B F.S.</td><td>-</td><td>D F.S.</td></tr>
            </table>
            </div>
            </body></html>
            """;

        var partidos = ParsersSoloFutSal.ParsearCalendario(html, UrlCalendario);

        Assert.Equal(new[] { 1, 1, 2, 2, 3, 3 },
            partidos.Select(partido => partido.Jornada).ToArray());
        Assert.Equal(2, ServicioExtraccion.DeterminarJornadaActual(partidos));
    }

    [Fact]
    public void ParsearCalendario_EncabezadosRealesGananAlAncestroEspurio()
    {
        // Con encabezado de sección propio en cada tabla, el ancestro
        // común con «jornada-8» no debe pisarlo: mandan la 13 y la 14.
        const string html = """
            <html><body>
            <div id="jornada-8">
              <div class="tarjeta">
                <div class="card-header">Jornada 13</div>
                <table>
                  <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
                  <tr><td>E.D. Abanilla</td><td>7 - 6</td>
                      <td>C.D. Vedruna F.S.</td></tr>
                </table>
              </div>
              <div class="tarjeta">
                <div class="card-header">Jornada 14</div>
                <table>
                  <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
                  <tr><td>C.D. Vedruna F.S.</td><td>-</td>
                      <td>F21 U.D. Roldán</td></tr>
                </table>
              </div>
            </div>
            </body></html>
            """;

        var partidos = ParsersSoloFutSal.ParsearCalendario(html, UrlCalendario);

        Assert.Equal(new[] { 13, 14 },
            partidos.Select(partido => partido.Jornada).ToArray());
    }

    [Fact]
    public void ParsearCalendario_SoloAlgunasEtiquetas_RellenaDesdeElAncla()
    {
        // Si solo una sección trae encabezado, las demás se rellenan
        // por bloques desde esa ancla (13, 14…), sin reiniciar en 1.
        const string html = """
            <html><body>
            <div class="tarjeta">
              <div class="card-header">Jornada 13</div>
              <table>
                <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
                <tr><td>A F.S.</td><td>1 - 0</td><td>B F.S.</td></tr>
                <tr><td>C F.S.</td><td>2 - 2</td><td>D F.S.</td></tr>
              </table>
            </div>
            <table>
              <tr><th>Local</th><th>Resultado</th><th>Visitante</th></tr>
              <tr><td>B F.S.</td><td>-</td><td>C F.S.</td></tr>
              <tr><td>D F.S.</td><td>-</td><td>A F.S.</td></tr>
            </table>
            </body></html>
            """;

        var partidos = ParsersSoloFutSal.ParsearCalendario(html, UrlCalendario);

        Assert.Equal(new[] { 13, 13, 14, 14 },
            partidos.Select(partido => partido.Jornada).ToArray());
        Assert.Equal(13, ServicioExtraccion.DeterminarJornadaActual(partidos));
    }

    [Fact]
    public void CorregirJornadasNoFiables_ListaGuardadaConJornada8Constante()
    {
        // Copia anterior de datos.json con todo a jornada 8, en orden
        // publicado: el generador la sanea antes de republicar.
        var partidos = Enumerable.Range(1, 30)
            .Select(jornada => new Partido
            {
                Jornada = 8,
                Local = "C.D. Vedruna F.S.",
                Visitante = $"Rival {jornada:00} F.S.",
                GolesLocal = jornada <= 13 ? 2 : null,
                GolesVisitante = jornada <= 13 ? 1 : null,
            })
            .ToList();

        Assert.True(ParsersSoloFutSal.CorregirJornadasNoFiables(partidos));
        Assert.Equal(
            Enumerable.Range(1, 30).ToArray(),
            partidos.Select(partido => partido.Jornada).ToArray());
        Assert.Equal(13, ServicioExtraccion.DeterminarJornadaActual(partidos));
        // Ya corregida, una segunda pasada no toca nada.
        Assert.False(ParsersSoloFutSal.CorregirJornadasNoFiables(partidos));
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
