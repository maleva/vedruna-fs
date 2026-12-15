using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Parsers del HTML de ffrm.es. Son funciones puras (HTML entra, modelos
/// salen, sin red) y robustas frente a cambios de maquetación: localizan
/// las tablas por sus cabeceras, aceptando sinónimos en español y
/// abreviaturas habituales (Pts, PJ, GF…), y solo recurren a heurísticas
/// de posición cuando no hay cabeceras reconocibles.
/// </summary>
public static partial class ParsersFfrm
{
    // ------------------------------------------------------------------
    // API pública
    // ------------------------------------------------------------------

    /// <summary>Parsea la página de partidos/resultados de una jornada.</summary>
    /// <param name="html">HTML de la página.</param>
    /// <param name="jornada">Número de jornada de la página.</param>
    /// <param name="urlFuente">URL de la página, para enlazar el acta y la fuente.</param>
    public static List<Partido> ParsearJornada(string html, int jornada, string? urlFuente = null) =>
        ParsearPartidos(html, jornada, urlFuente);

    /// <summary>Parsea la tabla de clasificación.</summary>
    /// <param name="html">HTML de la página.</param>
    public static List<ClasificacionEquipo> ParsearClasificacion(string html)
    {
        var doc = Cargar(html);
        var resultado = new List<ClasificacionEquipo>();

        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "equipo", "puntos" },
            camposDeseables: new[] { "posicion", "jugados", "ganados", "empatados", "perdidos" });
        if (tabla is null)
        {
            return resultado;
        }

        var (columnas, filas) = LeerTabla(tabla);
        foreach (var fila in filas)
        {
            var equipo = TextoCelda(fila, columnas, "equipo");
            if (string.IsNullOrWhiteSpace(equipo) || EsCabeceraRepetida(equipo))
            {
                continue;
            }

            resultado.Add(new ClasificacionEquipo
            {
                // Si la tabla no numera las posiciones, vale el orden de las filas.
                Posicion = EnteroCelda(fila, columnas, "posicion") ?? resultado.Count + 1,
                Equipo = equipo,
                Puntos = EnteroCelda(fila, columnas, "puntos") ?? 0,
                Jugados = EnteroCelda(fila, columnas, "jugados") ?? 0,
                Ganados = EnteroCelda(fila, columnas, "ganados") ?? 0,
                Empatados = EnteroCelda(fila, columnas, "empatados") ?? 0,
                Perdidos = EnteroCelda(fila, columnas, "perdidos") ?? 0,
                GolesFavor = EnteroCelda(fila, columnas, "golesFavor"),
                GolesContra = EnteroCelda(fila, columnas, "golesContra"),
                PuntosSancion = EnteroCelda(fila, columnas, "puntosSancion") ?? 0,
                Racha = TextoCeldaNulo(fila, columnas, "racha"),
            });
        }

        return resultado;
    }

    /// <summary>Parsea la tabla de goleadores.</summary>
    /// <param name="html">HTML de la página.</param>
    public static List<Goleador> ParsearGoleadores(string html)
    {
        var doc = Cargar(html);
        var resultado = new List<Goleador>();

        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "jugador", "goles" },
            camposDeseables: new[] { "posicion", "equipo" });
        if (tabla is null)
        {
            return resultado;
        }

        var (columnas, filas) = LeerTabla(tabla);
        foreach (var fila in filas)
        {
            var nombre = TextoCelda(fila, columnas, "jugador");
            var goles = EnteroCelda(fila, columnas, "goles");
            if (string.IsNullOrWhiteSpace(nombre) || goles is null || EsCabeceraRepetida(nombre))
            {
                continue;
            }

            resultado.Add(new Goleador
            {
                Posicion = EnteroCelda(fila, columnas, "posicion"),
                Nombre = nombre,
                Equipo = TextoCelda(fila, columnas, "equipo") ?? string.Empty,
                Goles = goles.Value,
            });
        }

        return resultado;
    }

    /// <summary>Parsea la tabla de sanciones del comité.</summary>
    /// <param name="html">HTML de la página de respuesta del formulario.</param>
    public static List<Sancion> ParsearSanciones(string html)
    {
        var doc = Cargar(html);
        var resultado = new List<Sancion>();

        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "jugador" },
            camposDeseables: new[] { "equipo", "articulo", "descripcion", "fecha", "jornada" });
        if (tabla is null)
        {
            return resultado;
        }

        var (columnas, filas) = LeerTabla(tabla);
        foreach (var fila in filas)
        {
            var jugador = TextoCelda(fila, columnas, "jugador");
            if (string.IsNullOrWhiteSpace(jugador) || EsCabeceraRepetida(jugador))
            {
                continue;
            }

            // La descripción puede venir en su columna o repartida: si falta,
            // se junta el texto de las celdas no identificadas.
            var descripcion = TextoCelda(fila, columnas, "descripcion");
            if (string.IsNullOrWhiteSpace(descripcion))
            {
                var conocidas = columnas.Values.ToHashSet();
                descripcion = string.Join(" · ", fila
                    .Select((celda, i) => (celda, i))
                    .Where(x => !conocidas.Contains(x.i) && !string.IsNullOrWhiteSpace(x.celda.Texto))
                    .Select(x => x.celda.Texto));
            }

            resultado.Add(new Sancion
            {
                FechaComite = TextoCeldaNulo(fila, columnas, "fecha"),
                Jugador = jugador,
                Equipo = TextoCelda(fila, columnas, "equipo") ?? string.Empty,
                Articulo = TextoCeldaNulo(fila, columnas, "articulo"),
                Descripcion = descripcion ?? string.Empty,
                Jornada = EnteroCelda(fila, columnas, "jornada"),
            });
        }

        return resultado;
    }

    /// <summary>Parsea la ficha de un equipo: datos generales y plantilla.</summary>
    /// <param name="html">HTML de la ficha.</param>
    /// <param name="urlFuente">URL de la ficha.</param>
    public static EquipoDetalle ParsearEquipo(string html, string? urlFuente = null)
    {
        var doc = Cargar(html);
        var equipo = new EquipoDetalle { UrlFuente = urlFuente };

        // Nombre: primer encabezado con texto; si no, el título de la página.
        equipo.Nombre =
            doc.DocumentNode.SelectNodes("//h1|//h2|//h3")
                ?.Select(n => Limpiar(n.InnerText))
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
            ?? Limpiar(doc.DocumentNode.SelectSingleNode("//title")?.InnerText)
            ?? string.Empty;

        // Datos «etiqueta: valor» en filas de tabla, listas de definición o
        // párrafos. Se recorren todos y se clasifica por la etiqueta.
        foreach (var (etiqueta, valor) in LeerEtiquetasValor(doc))
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                continue;
            }

            switch (ClasificarEtiqueta(etiqueta))
            {
                case "nombre" when string.IsNullOrWhiteSpace(equipo.Nombre):
                    equipo.Nombre = valor;
                    break;
                case "pabellon":
                    equipo.Pabellon ??= valor;
                    break;
                case "equipacion":
                    equipo.Equipacion ??= valor;
                    break;
                case "tecnico":
                    equipo.Tecnico ??= valor;
                    break;
                case "delegados":
                    equipo.Delegados.AddRange(PartirNombres(valor));
                    break;
            }
        }

        equipo.Delegados = equipo.Delegados
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Plantilla: tabla con jugador y, a ser posible, dorsal/posición.
        var tablaPlantilla = BuscarTabla(doc,
            camposObligatorios: new[] { "jugador" },
            camposDeseables: new[] { "dorsal", "posicionJugador" });
        if (tablaPlantilla is not null)
        {
            var (columnas, filas) = LeerTabla(tablaPlantilla);
            foreach (var fila in filas)
            {
                var nombre = TextoCelda(fila, columnas, "jugador");
                if (string.IsNullOrWhiteSpace(nombre) || EsCabeceraRepetida(nombre))
                {
                    continue;
                }

                equipo.Plantilla.Add(new Jugador
                {
                    Nombre = nombre,
                    Dorsal = EnteroCelda(fila, columnas, "dorsal"),
                    Posicion = TextoCeldaNulo(fila, columnas, "posicionJugador"),
                });
            }
        }

        return equipo;
    }

    /// <summary>Parsea el calendario completo del equipo objetivo (con su jornada en cada fila).</summary>
    /// <param name="html">HTML de la página.</param>
    /// <param name="urlFuente">URL de la página.</param>
    public static List<Partido> ParsearCalendarioEquipo(string html, string? urlFuente = null) =>
        ParsearPartidos(html, jornadaPorDefecto: 0, urlFuente);

    /// <summary>Parsea el acta de un partido: marcador, goles, tarjetas y alineaciones.</summary>
    /// <param name="html">HTML del acta.</param>
    /// <param name="codActa">Código del acta, si se conoce.</param>
    /// <param name="urlFuente">URL del acta.</param>
    public static ActaPartido ParsearActa(string html, int? codActa = null, string? urlFuente = null)
    {
        var doc = Cargar(html);
        var acta = new ActaPartido
        {
            CodActa = codActa ?? BuscarCodActaEnlaces(doc.DocumentNode),
            UrlFuente = urlFuente,
        };

        ParsearCabeceraActa(doc, acta);
        ParsearGolesActa(doc, acta);
        ParsearTarjetasActa(doc, acta);
        ParsearAlineacionesActa(doc, acta);
        return acta;
    }

    // ------------------------------------------------------------------
    // Partidos (jornada y calendario del equipo)
    // ------------------------------------------------------------------

    private static List<Partido> ParsearPartidos(string html, int jornadaPorDefecto, string? urlFuente)
    {
        var doc = Cargar(html);
        var resultado = new List<Partido>();

        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "local", "visitante" },
            camposDeseables: new[] { "resultado", "fecha", "jornada", "pabellon", "arbitro" });
        if (tabla is null)
        {
            return resultado;
        }

        var (columnas, filas) = LeerTabla(tabla);
        foreach (var fila in filas)
        {
            var local = TextoCelda(fila, columnas, "local");
            var visitante = TextoCelda(fila, columnas, "visitante");

            // Algunas páginas juntan ambos equipos en una celda «A - B».
            if (!string.IsNullOrWhiteSpace(local) && string.IsNullOrWhiteSpace(visitante))
            {
                var partes = Regex.Split(local, @"\s+[-–—]\s+");
                if (partes.Length == 2)
                {
                    local = partes[0].Trim();
                    visitante = partes[1].Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(visitante)
                || EsCabeceraRepetida(local))
            {
                continue;
            }

            // Marcador: en su columna. Si la tabla tiene columna de
            // resultado y viene vacía o con «-», el partido no se ha
            // jugado: no hay que buscar el marcador en otras celdas,
            // porque la hora («12:00») o la fecha se leerían como un
            // falso 12-0. Solo sin columna de resultado se busca un
            // «n-n» en el resto de celdas, saltando fecha, hora y
            // jornada, que nunca son el marcador.
            var (golesLocal, golesVisitante) = ParsearMarcador(TextoCelda(fila, columnas, "resultado"));
            if (golesLocal is null && !columnas.ContainsKey("resultado"))
            {
                var columnasNoMarcador = new[] { "fecha", "hora", "jornada", "local", "visitante" }
                    .Where(columnas.ContainsKey)
                    .Select(campo => columnas[campo])
                    .ToHashSet();
                for (var i = 0; i < fila.Count; i++)
                {
                    if (columnasNoMarcador.Contains(i) || EsHueco(fila[i]))
                    {
                        continue;
                    }

                    (golesLocal, golesVisitante) = ParsearMarcador(fila[i].Texto);
                    if (golesLocal is not null)
                    {
                        break;
                    }
                }
            }

            // Nodo de la fila (la primera celda puede ser un hueco de
            // alineación cuyo nodo ya es la fila): el acta se busca solo
            // en esta fila, nunca en la anterior.
            var nodoFila = fila[0].Nodo.Name == "tr" ? fila[0].Nodo : fila[0].Nodo.ParentNode;
            var codActa = BuscarCodActaEnlaces(nodoFila);
            var fecha = ParsearFecha(
                TextoCelda(fila, columnas, "fecha"),
                TextoCelda(fila, columnas, "hora"));
            if (fecha is null)
            {
                // Fecha escondida en alguna otra celda de la fila.
                foreach (var celda in fila)
                {
                    fecha = ParsearFecha(celda.Texto, null);
                    if (fecha is not null)
                    {
                        break;
                    }
                }
            }

            resultado.Add(new Partido
            {
                Jornada = EnteroCelda(fila, columnas, "jornada") ?? jornadaPorDefecto,
                CodActa = codActa,
                Local = local,
                Visitante = visitante,
                GolesLocal = golesLocal,
                GolesVisitante = golesVisitante,
                FechaHora = fecha,
                Pabellon = TextoCeldaNulo(fila, columnas, "pabellon"),
                Arbitro = TextoCeldaNulo(fila, columnas, "arbitro"),
                UrlActa = codActa.HasValue ? ConstruirUrlActa(urlFuente, codActa.Value) : null,
                UrlFuente = urlFuente,
            });
        }

        return resultado;
    }

    /// <summary>Compone la URL del acta a partir de la URL fuente, conservando su origen.</summary>
    private static string? ConstruirUrlActa(string? urlFuente, int codActa)
    {
        if (string.IsNullOrWhiteSpace(urlFuente)
            || !Uri.TryCreate(urlFuente, UriKind.Absolute, out var uri))
        {
            return null;
        }

        return $"{uri.Scheme}://{uri.Authority}/pnfg/NPcd/NFG_CmpPartido?cod_primaria=1000110&CodActa={codActa}";
    }

    // ------------------------------------------------------------------
    // Acta: cabecera, goles, tarjetas y alineaciones
    // ------------------------------------------------------------------

    private static void ParsearCabeceraActa(HtmlDocument doc, ActaPartido acta)
    {
        // Tabla con local/visitante/resultado, como en la página de jornada.
        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "local", "visitante" },
            camposDeseables: new[] { "resultado" });
        if (tabla is not null)
        {
            var (columnas, filas) = LeerTabla(tabla);
            var fila = filas.FirstOrDefault(f =>
                !string.IsNullOrWhiteSpace(TextoCelda(f, columnas, "local")));
            if (fila is not null)
            {
                acta.Local = TextoCeldaNulo(fila, columnas, "local");
                acta.Visitante = TextoCeldaNulo(fila, columnas, "visitante");
                (acta.GolesLocal, acta.GolesVisitante) =
                    ParsearMarcador(TextoCelda(fila, columnas, "resultado"));
                if (acta.GolesLocal is not null)
                {
                    return;
                }
            }
        }

        // Encabezado tipo «EQUIPO A 3 - 2 EQUIPO B» o «A - B» en el título.
        var textos = doc.DocumentNode.SelectNodes("//h1|//h2|//h3|//title")
            ?.Select(n => Limpiar(n.InnerText))
            .Where(t => !string.IsNullOrWhiteSpace(t))
            ?? Enumerable.Empty<string>();
        foreach (var texto in textos)
        {
            var m = Regex.Match(texto!, @"^(?<local>.+?)\s+(?<gl>\d+)\s*[-–]\s*(?<gv>\d+)\s+(?<visitante>.+)$");
            if (m.Success)
            {
                acta.Local ??= m.Groups["local"].Value.Trim();
                acta.Visitante ??= m.Groups["visitante"].Value.Trim();
                acta.GolesLocal ??= int.Parse(m.Groups["gl"].Value);
                acta.GolesVisitante ??= int.Parse(m.Groups["gv"].Value);
                return;
            }
        }
    }

    private static void ParsearGolesActa(HtmlDocument doc, ActaPartido acta)
    {
        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "jugador" },
            camposDeseables: new[] { "minuto", "equipo", "tipoGol" },
            exigirDeseable: true);
        if (tabla is null)
        {
            return;
        }

        var (columnas, filas) = LeerTabla(tabla);
        // Si la tabla tiene columna de tarjetas, es la de tarjetas, no la de goles.
        if (columnas.ContainsKey("tarjeta"))
        {
            return;
        }

        foreach (var fila in filas)
        {
            var jugador = TextoCelda(fila, columnas, "jugador");
            if (string.IsNullOrWhiteSpace(jugador) || EsCabeceraRepetida(jugador))
            {
                continue;
            }

            acta.Goles.Add(new GolActa
            {
                Minuto = TextoCeldaNulo(fila, columnas, "minuto"),
                Jugador = jugador,
                Equipo = TextoCeldaNulo(fila, columnas, "equipo"),
                Tipo = TextoCeldaNulo(fila, columnas, "tipoGol"),
            });
        }
    }

    private static void ParsearTarjetasActa(HtmlDocument doc, ActaPartido acta)
    {
        // 1) Tabla de tarjetas/amonestaciones con su columna de tipo.
        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "jugador", "tarjeta" },
            camposDeseables: new[] { "equipo", "minuto" });
        if (tabla is not null)
        {
            var (columnas, filas) = LeerTabla(tabla);
            foreach (var fila in filas)
            {
                var jugador = TextoCelda(fila, columnas, "jugador");
                var tipo = TipoTarjeta(TextoCelda(fila, columnas, "tarjeta"))
                           ?? TipoTarjetaEnFila(fila);
                if (string.IsNullOrWhiteSpace(jugador) || tipo is null || EsCabeceraRepetida(jugador))
                {
                    continue;
                }

                acta.Tarjetas.Add(new TarjetaActa
                {
                    Jugador = jugador,
                    Equipo = TextoCeldaNulo(fila, columnas, "equipo"),
                    Tipo = tipo,
                });
            }

            if (acta.Tarjetas.Count > 0)
            {
                return;
            }
        }

        // 2) Sin tabla de tarjetas: buscar imágenes de tarjeta amarilla/roja
        //    (por alt, src, class o title) y tomar el jugador de su fila.
        var imagenes = doc.DocumentNode.SelectNodes("//img");
        if (imagenes is null)
        {
            return;
        }

        foreach (var img in imagenes)
        {
            var tipo = TipoTarjeta(string.Join(' ',
                img.GetAttributeValue("alt", string.Empty),
                img.GetAttributeValue("src", string.Empty),
                img.GetAttributeValue("class", string.Empty),
                img.GetAttributeValue("title", string.Empty)));
            if (tipo is null)
            {
                continue;
            }

            var fila = img.Ancestors("tr").FirstOrDefault() ?? img.ParentNode;
            if (fila is null)
            {
                continue;
            }

            // El jugador suele ser la celda de texto más larga de la fila
            // que no sea un minuto ni el propio tipo de tarjeta.
            var jugador = fila.SelectNodes(".//td|.//th")
                ?.Select(c => Limpiar(c.InnerText))
                .Where(t => !string.IsNullOrWhiteSpace(t)
                            && !Regex.IsMatch(t!, @"^\d{1,3}['′]?$")
                            && TipoTarjeta(t) is null)
                .OrderByDescending(t => t!.Length)
                .FirstOrDefault();
            if (string.IsNullOrWhiteSpace(jugador))
            {
                continue;
            }

            acta.Tarjetas.Add(new TarjetaActa { Jugador = jugador, Tipo = tipo });
        }
    }

    private static void ParsearAlineacionesActa(HtmlDocument doc, ActaPartido acta)
    {
        // Tabla con columnas «Alineación local» / «Alineación visitante»
        // (o simplemente local/visitante si no se encontró cabecera antes).
        var tabla = BuscarTabla(doc,
            camposObligatorios: new[] { "alineacionLocal", "alineacionVisitante" },
            camposDeseables: Array.Empty<string>());
        if (tabla is not null)
        {
            var (columnas, filas) = LeerTabla(tabla);
            foreach (var fila in filas)
            {
                var local = TextoCelda(fila, columnas, "alineacionLocal");
                var visitante = TextoCelda(fila, columnas, "alineacionVisitante");
                if (!string.IsNullOrWhiteSpace(local) && !EsCabeceraRepetida(local))
                {
                    acta.AlineacionLocal.Add(local);
                }

                if (!string.IsNullOrWhiteSpace(visitante) && !EsCabeceraRepetida(visitante))
                {
                    acta.AlineacionVisitante.Add(visitante);
                }
            }

            if (acta.AlineacionLocal.Count > 0 || acta.AlineacionVisitante.Count > 0)
            {
                return;
            }
        }

        // Secciones con encabezado «Alineación local/visitante» o
        // «Titulares …» seguidas de una lista o tabla de nombres.
        var encabezados = doc.DocumentNode.SelectNodes("//h1|//h2|//h3|//h4|//caption|//th");
        if (encabezados is null)
        {
            return;
        }

        foreach (var encabezado in encabezados)
        {
            var texto = NormalizarCabecera(encabezado.InnerText);
            var esLocal = texto.Contains("alineacion") && texto.Contains("local")
                          || texto.Contains("titulares") && texto.Contains("local");
            var esVisitante = texto.Contains("alineacion") && texto.Contains("visitante")
                              || texto.Contains("titulares") && texto.Contains("visitante");
            if (!esLocal && !esVisitante)
            {
                continue;
            }

            var destino = esLocal ? acta.AlineacionLocal : acta.AlineacionVisitante;
            if (destino.Count > 0)
            {
                continue;
            }

            // Nombres en los elementos siguientes hasta el próximo encabezado.
            var nodo = encabezado.NextSibling;
            while (nodo is not null && nodo.Name is not ("h1" or "h2" or "h3" or "h4"))
            {
                var items = nodo.SelectNodes(".//li|.//td");
                if (items is not null)
                {
                    foreach (var item in items)
                    {
                        var nombre = Limpiar(item.InnerText);
                        if (!string.IsNullOrWhiteSpace(nombre)
                            && !Regex.IsMatch(nombre, @"^\d+$")
                            && !destino.Contains(nombre))
                        {
                            destino.Add(nombre);
                        }
                    }
                }

                nodo = nodo.NextSibling;
            }
        }
    }

    /// <summary>Clasifica un texto o atributo como tarjeta «Amarilla»/«Roja», o <c>null</c>.</summary>
    private static string? TipoTarjeta(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var t = NormalizarCabecera(texto);
        if (t.Contains("amarilla") || t.Contains("yellow") || t == "a")
        {
            return "Amarilla";
        }

        if (t.Contains("roja") || t.Contains("red") || t.Contains("expulsion") || t == "r")
        {
            return "Roja";
        }

        return null;
    }

    /// <summary>Busca una imagen de tarjeta dentro de una fila ya leída.</summary>
    private static string? TipoTarjetaEnFila(List<Celda> fila)
    {
        foreach (var celda in fila)
        {
            // Los huecos de alineación apuntan a la fila entera: saltarlos
            // para no contar dos veces la imagen de otra celda.
            if (EsHueco(celda))
            {
                continue;
            }

            var imagenes = celda.Nodo.SelectNodes(".//img");
            if (imagenes is null)
            {
                continue;
            }

            foreach (var img in imagenes)
            {
                var tipo = TipoTarjeta(string.Join(' ',
                    img.GetAttributeValue("alt", string.Empty),
                    img.GetAttributeValue("src", string.Empty),
                    img.GetAttributeValue("class", string.Empty),
                    img.GetAttributeValue("title", string.Empty)));
                if (tipo is not null)
                {
                    return tipo;
                }
            }
        }

        return null;
    }

    // ------------------------------------------------------------------
    // Infraestructura de tablas por cabeceras
    // ------------------------------------------------------------------

    /// <summary>Una celda leída: su texto limpio y el nodo original (enlaces, imágenes…).</summary>
    private sealed record Celda(string? Texto, HtmlNode Nodo);

    /// <summary>
    /// Sinónimos de cabecera por campo lógico. Las claves se comparan ya
    /// normalizadas (minúsculas, sin acentos ni puntuación). El orden de
    /// comprobación importa: los campos más específicos van primero para
    /// que «puntos sanción» no se confunda con «puntos».
    /// </summary>
    private static readonly (string Campo, string[] Sinonimos)[] SinonimosCabecera =
    {
        ("alineacionLocal", new[] { "alineacion local", "titulares local", "jugadores local" }),
        ("alineacionVisitante", new[] { "alineacion visitante", "titulares visitante", "jugadores visitante" }),
        ("puntosSancion", new[] { "puntos sancion", "ptos sancion", "pts sancion", "sancion puntos", "ps" }),
        ("golesFavor", new[] { "goles favor", "goles a favor", "gf", "favor" }),
        ("golesContra", new[] { "goles contra", "goles en contra", "gc", "contra" }),
        ("posicionJugador", new[] { "demarcacion" }),
        ("posicion", new[] { "posicion", "pos", "puesto", "clasificacion", "#" }),
        ("local", new[] { "local", "equipo local", "casa" }),
        ("visitante", new[] { "visitante", "equipo visitante", "fuera" }),
        ("resultado", new[] { "resultado", "marcador", "res", "tanteo" }),
        ("fecha", new[] { "fecha", "fecha hora", "dia", "fecha y hora" }),
        ("hora", new[] { "hora" }),
        ("jornada", new[] { "jornada", "jor", "j" }),
        ("pabellon", new[] { "pabellon", "campo", "instalacion", "polideportivo", "terreno", "sede" }),
        ("arbitro", new[] { "arbitro", "arbitros", "colegiado" }),
        ("equipo", new[] { "equipo", "club", "nombre equipo" }),
        ("puntos", new[] { "puntos", "pts", "ptos", "pt", "p" }),
        ("jugados", new[] { "jugados", "pj", "partidos jugados", "jug" }),
        ("ganados", new[] { "ganados", "pg", "partidos ganados", "gan" }),
        ("empatados", new[] { "empatados", "pe", "partidos empatados", "emp" }),
        ("perdidos", new[] { "perdidos", "pp", "partidos perdidos", "per" }),
        ("racha", new[] { "racha", "ultimos", "ultimos partidos", "forma" }),
        ("jugador", new[] { "jugador", "nombre", "goleador", "sancionado", "futbolista" }),
        ("goles", new[] { "goles", "gol", "tantos", "g" }),
        ("dorsal", new[] { "dorsal", "dors", "numero", "num", "n" }),
        ("minuto", new[] { "minuto", "min", "momento" }),
        ("tipoGol", new[] { "tipo", "tipo gol", "clase" }),
        ("tarjeta", new[] { "tarjeta", "amonestacion", "sancion tarjeta", "color" }),
        ("articulo", new[] { "articulo", "art", "reglamento" }),
        ("descripcion", new[] { "descripcion", "sancion", "motivo", "resolucion", "detalle", "castigo" }),
    };

    /// <summary>Clasifica un texto de cabecera en un campo lógico, o <c>null</c> si no se reconoce.</summary>
    private static string? ClasificarCabecera(string? texto)
    {
        var cabecera = NormalizarCabecera(texto);
        if (cabecera.Length == 0)
        {
            return null;
        }

        // Coincidencia exacta con un sinónimo.
        foreach (var (campo, sinonimos) in SinonimosCabecera)
        {
            if (sinonimos.Contains(cabecera))
            {
                return campo;
            }
        }

        // Cabecera compuesta («Equipo local (casa)»): contiene un sinónimo
        // largo como palabra completa. Los sinónimos cortos (siglas) no
        // valen aquí para evitar falsos positivos.
        foreach (var (campo, sinonimos) in SinonimosCabecera)
        {
            foreach (var sinonimo in sinonimos)
            {
                if (sinonimo.Length >= 4
                    && Regex.IsMatch(cabecera, $@"(^|\s){Regex.Escape(sinonimo)}(\s|$)"))
                {
                    return campo;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Busca la tabla cuyas cabeceras cubren los campos obligatorios (y,
    /// entre varias, la que más campos deseables cubra y más filas tenga).
    /// </summary>
    private static HtmlNode? BuscarTabla(
        HtmlDocument doc,
        string[] camposObligatorios,
        string[] camposDeseables,
        bool exigirDeseable = false)
    {
        var tablas = doc.DocumentNode.SelectNodes("//table");
        if (tablas is null)
        {
            return null;
        }

        HtmlNode? mejor = null;
        var mejorPuntuacion = -1;
        foreach (var tabla in tablas)
        {
            var columnas = MapaColumnas(tabla);
            if (!camposObligatorios.All(columnas.ContainsKey))
            {
                continue;
            }

            var deseables = camposDeseables.Count(columnas.ContainsKey);
            if (exigirDeseable && deseables == 0)
            {
                continue;
            }

            var filas = tabla.SelectNodes(".//tr")?.Count ?? 0;
            var puntuacion = deseables * 1000 + filas;
            if (puntuacion > mejorPuntuacion)
            {
                mejorPuntuacion = puntuacion;
                mejor = tabla;
            }
        }

        return mejor;
    }

    /// <summary>Mapa campo lógico → índice de columna según la fila de cabecera de la tabla.</summary>
    private static Dictionary<string, int> MapaColumnas(HtmlNode tabla)
    {
        var mapa = new Dictionary<string, int>();
        var filaCabecera = FilaCabecera(tabla);
        if (filaCabecera is null)
        {
            return mapa;
        }

        // Índices sobre la rejilla expandida (colspan/rowspan), igual que
        // las filas de datos, para que cada columna caiga en su sitio.
        var celdas = ExpandirTabla(tabla)
            .FirstOrDefault(f => f.NodoFila == filaCabecera).Celdas
            ?? CeldasDe(filaCabecera);
        for (var i = 0; i < celdas.Count; i++)
        {
            var campo = ClasificarCabecera(celdas[i].Texto);
            // «posicion» sirve tanto para la tabla como para el jugador:
            // se registra también como posicionJugador y cada parser usa
            // la suya según el contexto.
            if (campo == "posicion")
            {
                mapa.TryAdd("posicionJugador", i);
            }
            else if (campo == "posicionJugador")
            {
                mapa.TryAdd("posicion", i);
            }

            if (campo is not null)
            {
                mapa.TryAdd(campo, i);
            }
        }

        return mapa;
    }

    /// <summary>
    /// Primera fila con al menos dos cabeceras reconocibles; si ninguna
    /// fila llega a dos, la primera fila con alguna.
    /// </summary>
    private static HtmlNode? FilaCabecera(HtmlNode tabla)
    {
        var filas = tabla.SelectNodes(".//tr");
        if (filas is null)
        {
            return null;
        }

        HtmlNode? primeraConAlguna = null;
        foreach (var fila in filas)
        {
            var reconocidas = CeldasDe(fila).Count(c => ClasificarCabecera(c.Texto) is not null);
            if (reconocidas >= 2)
            {
                return fila;
            }

            if (reconocidas == 1)
            {
                primeraConAlguna ??= fila;
            }
        }

        return primeraConAlguna;
    }

    /// <summary>Lee una tabla: mapa de columnas y filas de datos (sin la cabecera) como listas de celdas.</summary>
    private static (Dictionary<string, int> Columnas, List<List<Celda>> Filas) LeerTabla(HtmlNode tabla)
    {
        var columnas = MapaColumnas(tabla);
        var cabecera = FilaCabecera(tabla);
        var filas = new List<List<Celda>>();

        var nodosFila = tabla.SelectNodes(".//tr");
        if (nodosFila is null)
        {
            return (columnas, filas);
        }

        var pasadaCabecera = cabecera is null;
        foreach (var (nodoFila, celdas) in ExpandirTabla(tabla))
        {
            if (!pasadaCabecera)
            {
                if (nodoFila == cabecera)
                {
                    pasadaCabecera = true;
                }

                continue;
            }

            if (celdas.Count > 0 && celdas.Any(c => !string.IsNullOrWhiteSpace(c.Texto)))
            {
                filas.Add(celdas);
            }
        }

        return (columnas, filas);
    }

    /// <summary>Celdas (th/td) directas de una fila, con el texto limpio.</summary>
    private static List<Celda> CeldasDe(HtmlNode fila)
    {
        var celdas = fila.SelectNodes("./th|./td");
        if (celdas is null)
        {
            return new List<Celda>();
        }

        return celdas.Select(c => new Celda(Limpiar(c.InnerText), c)).ToList();
    }

    /// <summary>
    /// Expande una tabla a rejilla teniendo en cuenta <c>colspan</c> y
    /// <c>rowspan</c>: cada celda cae en su columna real aunque la fila
    /// traiga celdas fusionadas o le falte la celda que ocupa una de la
    /// fila anterior. Las columnas cubiertas por una celda fusionada o
    /// heredada quedan como hueco sin texto (nodo = la propia fila), de
    /// modo que una fila sin número —un jugador sin dorsal, un equipo
    /// que descansa— deja ese campo a <c>null</c> en vez de arrastrar el
    /// valor de la fila anterior o leer el de la columna siguiente.
    /// </summary>
    private static List<(HtmlNode NodoFila, List<Celda> Celdas)> ExpandirTabla(HtmlNode tabla)
    {
        var resultado = new List<(HtmlNode, List<Celda>)>();
        var nodosFila = tabla.SelectNodes(".//tr");
        if (nodosFila is null)
        {
            return resultado;
        }

        // Columna → filas que aún quedan ocupadas por un rowspan anterior.
        var ocupadas = new Dictionary<int, int>();
        foreach (var nodoFila in nodosFila)
        {
            var crudas = CeldasDe(nodoFila);
            var fila = new List<Celda>();
            var columna = 0;
            var indice = 0;
            var registradasEnEstaFila = new HashSet<int>();
            while (indice < crudas.Count)
            {
                if (ocupadas.TryGetValue(columna, out var restantes) && restantes > 0)
                {
                    // Hueco heredado: alinea la fila, pero no aporta valor.
                    fila.Add(new Celda(null, nodoFila));
                    if (restantes == 1)
                    {
                        ocupadas.Remove(columna);
                    }
                    else
                    {
                        ocupadas[columna] = restantes - 1;
                    }

                    columna++;
                    continue;
                }

                var celda = crudas[indice++];
                var colspan = ExtensionCelda(celda.Nodo, "colspan");
                var rowspan = ExtensionCelda(celda.Nodo, "rowspan");
                fila.Add(celda);
                for (var k = 1; k < colspan; k++)
                {
                    // Columnas tapadas por la fusión: hueco sin valor.
                    fila.Add(new Celda(null, nodoFila));
                }

                if (rowspan > 1)
                {
                    for (var k = 0; k < colspan; k++)
                    {
                        ocupadas[columna + k] = rowspan - 1;
                        registradasEnEstaFila.Add(columna + k);
                    }
                }

                columna += colspan;
            }

            // Rowspans pisados por un colspan de esta fila (HTML irregular):
            // se descartan para que no reaparezcan en la siguiente.
            foreach (var columnaPisada in ocupadas.Keys
                         .Where(c => c < columna && !registradasEnEstaFila.Contains(c)).ToList())
            {
                ocupadas.Remove(columnaPisada);
            }

            // Rowspans en columnas más allá del final de esta fila: cuentan
            // igualmente como fila transcurrida.
            foreach (var columnaOcupada in ocupadas.Keys.Where(c => c >= columna).ToList())
            {
                if (ocupadas[columnaOcupada] == 1)
                {
                    ocupadas.Remove(columnaOcupada);
                }
                else
                {
                    ocupadas[columnaOcupada]--;
                }
            }

            resultado.Add((nodoFila, fila));
        }

        return resultado;
    }

    /// <summary>Valor de <c>colspan</c>/<c>rowspan</c> de una celda, entre 1 y 50.</summary>
    private static int ExtensionCelda(HtmlNode celda, string atributo) =>
        int.TryParse(celda.GetAttributeValue(atributo, "1"), out var valor)
            ? Math.Clamp(valor, 1, 50)
            : 1;

    /// <summary>Indica si una celda de la rejilla es un hueco de alineación sin valor propio.</summary>
    private static bool EsHueco(Celda celda) => celda.Nodo.Name == "tr";

    /// <summary>Texto de la celda de un campo en una fila, o <c>null</c> si no hay columna o está vacía.</summary>
    private static string? TextoCelda(List<Celda> fila, Dictionary<string, int> columnas, string campo)
    {
        if (!columnas.TryGetValue(campo, out var indice) || indice >= fila.Count)
        {
            return null;
        }

        var texto = fila[indice].Texto;
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }

    /// <summary>Como <see cref="TextoCelda"/>, pensado para campos anulables (mismo comportamiento).</summary>
    private static string? TextoCeldaNulo(List<Celda> fila, Dictionary<string, int> columnas, string campo) =>
        TextoCelda(fila, columnas, campo);

    /// <summary>Entero de la celda de un campo (primer número que aparezca), o <c>null</c>.</summary>
    private static int? EnteroCelda(List<Celda> fila, Dictionary<string, int> columnas, string campo) =>
        ParsearEntero(TextoCelda(fila, columnas, campo));

    /// <summary>Indica si un texto es en realidad una cabecera repetida dentro de los datos.</summary>
    private static bool EsCabeceraRepetida(string texto) =>
        ClasificarCabecera(texto) is not null && texto.Length <= 20;

    // ------------------------------------------------------------------
    // Etiquetas «clave: valor» de la ficha de equipo
    // ------------------------------------------------------------------

    /// <summary>Clasifica la etiqueta de un dato de ficha (pabellón, técnico…).</summary>
    private static string? ClasificarEtiqueta(string etiqueta)
    {
        var e = NormalizarCabecera(etiqueta);
        if (e.Contains("pabellon") || e.Contains("campo") || e.Contains("instalacion")
            || e.Contains("polideportivo"))
        {
            return "pabellon";
        }

        if (e.Contains("equipacion") || e.Contains("colores") || e.Contains("uniforme"))
        {
            return "equipacion";
        }

        if (e.Contains("tecnico") || e.Contains("entrenador") || e.Contains("preparador"))
        {
            return "tecnico";
        }

        if (e.Contains("delegado"))
        {
            return "delegados";
        }

        if (e is "equipo" or "nombre" or "club")
        {
            return "nombre";
        }

        return null;
    }

    /// <summary>
    /// Recoge pares etiqueta/valor de filas de tabla de dos celdas, listas
    /// de definición (dt/dd) y textos «Etiqueta: valor».
    /// </summary>
    private static IEnumerable<(string Etiqueta, string Valor)> LeerEtiquetasValor(HtmlDocument doc)
    {
        // Sobre la rejilla expandida: una etiqueta heredada por rowspan
        // queda como hueco y no se empareja con el valor de otra fila.
        var tablas = doc.DocumentNode.SelectNodes("//table");
        if (tablas is not null)
        {
            foreach (var tabla in tablas)
            {
                foreach (var (_, celdas) in ExpandirTabla(tabla))
                {
                    if (celdas.Count >= 2
                        && !string.IsNullOrWhiteSpace(celdas[0].Texto)
                        && !string.IsNullOrWhiteSpace(celdas[1].Texto))
                    {
                        yield return (celdas[0].Texto!, celdas[1].Texto!);
                    }
                }
            }
        }

        var terminos = doc.DocumentNode.SelectNodes("//dt");
        if (terminos is not null)
        {
            foreach (var dt in terminos)
            {
                var dd = dt.NextSibling;
                while (dd is not null && dd.Name != "dd")
                {
                    dd = dd.NextSibling;
                }

                var etiqueta = Limpiar(dt.InnerText);
                var valor = Limpiar(dd?.InnerText);
                if (!string.IsNullOrWhiteSpace(etiqueta) && !string.IsNullOrWhiteSpace(valor))
                {
                    yield return (etiqueta, valor);
                }
            }
        }

        var parrafos = doc.DocumentNode.SelectNodes("//p|//li|//div");
        if (parrafos is not null)
        {
            foreach (var nodo in parrafos)
            {
                // Solo nodos hoja de texto para no duplicar contenedores.
                if (nodo.ChildNodes.Any(h => h.NodeType == HtmlNodeType.Element
                                             && h.Name is "p" or "li" or "div" or "table"))
                {
                    continue;
                }

                var texto = Limpiar(nodo.InnerText);
                if (texto is null)
                {
                    continue;
                }

                var m = Regex.Match(texto, @"^(?<etiqueta>[^:]{2,40}):\s*(?<valor>.+)$");
                if (m.Success)
                {
                    yield return (m.Groups["etiqueta"].Value, m.Groups["valor"].Value);
                }
            }
        }
    }

    /// <summary>Parte una lista de nombres separada por comas, punto y coma o barras.</summary>
    private static IEnumerable<string> PartirNombres(string valor) =>
        Regex.Split(valor, @"\s*[,;/]\s*")
            .Select(n => n.Trim())
            .Where(n => n.Length > 0);

    // ------------------------------------------------------------------
    // Utilidades de texto y valores
    // ------------------------------------------------------------------

    /// <summary>Carga el HTML en un documento de HtmlAgilityPack.</summary>
    private static HtmlDocument Cargar(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html ?? string.Empty);
        return doc;
    }

    /// <summary>
    /// Limpia un texto HTML: decodifica entidades, convierte los espacios
    /// duros en normales y colapsa el blanco. <c>null</c> si queda vacío.
    /// </summary>
    private static string? Limpiar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpio = HtmlEntity.DeEntitize(texto)
            .Replace('\u00A0', ' ')
            .Replace('\u200B', ' ');
        limpio = Regex.Replace(limpio, @"\s+", " ").Trim();
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>
    /// Normaliza una cabecera para compararla: minúsculas, sin acentos,
    /// sin puntuación y con espacios colapsados («P.J.» → «pj»).
    /// </summary>
    private static string NormalizarCabecera(string? texto)
    {
        var limpio = Limpiar(texto);
        if (limpio is null)
        {
            return string.Empty;
        }

        var descompuesto = limpio.Normalize(NormalizationForm.FormD);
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
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Primer entero (con signo opcional) que aparezca en el texto, o <c>null</c>.</summary>
    private static int? ParsearEntero(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var m = Regex.Match(texto, @"-?\d+");
        return m.Success && int.TryParse(m.Value, out var valor) ? valor : null;
    }

    /// <summary>
    /// Marcador «n-n» (también «n – n» o «n:n») dentro de un texto.
    /// Devuelve (null, null) si no hay marcador, p. ej. «-» o «aplazado».
    /// Antes de buscar se retiran fechas («20/12/2026», «20-12-2026») y
    /// horas («12:00»), que con el mismo patrón se leerían como un
    /// marcador falso (un partido a las 12:00 no va 12-0).
    /// </summary>
    private static (int? Local, int? Visitante) ParsearMarcador(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return (null, null);
        }

        var sinFechaNiHora = Regex.Replace(texto, @"(?<!\d)\d{1,2}[/-]\d{1,2}[/-]\d{2,4}(?!\d)", " ");
        sinFechaNiHora = Regex.Replace(sinFechaNiHora, @"(?<!\d)\d{1,2}:\d{2}(?::\d{2})?(?!\d)", " ");

        var m = Regex.Match(sinFechaNiHora, @"(?<!\d)(\d{1,2})\s*[-–—:]\s*(\d{1,2})(?!\d)");
        if (!m.Success)
        {
            return (null, null);
        }

        return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
    }

    /// <summary>
    /// Fecha «dd/MM/yyyy» con hora «HH:mm» opcional, en la misma celda o en
    /// una celda de hora aparte. También acepta «dd-MM-yyyy».
    /// </summary>
    private static DateTime? ParsearFecha(string? textoFecha, string? textoHora)
    {
        if (string.IsNullOrWhiteSpace(textoFecha))
        {
            return null;
        }

        var m = Regex.Match(textoFecha,
            @"(?<dia>\d{1,2})[/-](?<mes>\d{1,2})[/-](?<ano>\d{4})" +
            @"(?:\s+(?<hora>\d{1,2}):(?<min>\d{2}))?");
        if (!m.Success)
        {
            return null;
        }

        var hora = 0;
        var minuto = 0;
        if (m.Groups["hora"].Success)
        {
            hora = int.Parse(m.Groups["hora"].Value);
            minuto = int.Parse(m.Groups["min"].Value);
        }
        else if (!string.IsNullOrWhiteSpace(textoHora))
        {
            var mh = Regex.Match(textoHora, @"(?<hora>\d{1,2}):(?<min>\d{2})");
            if (mh.Success)
            {
                hora = int.Parse(mh.Groups["hora"].Value);
                minuto = int.Parse(mh.Groups["min"].Value);
            }
        }

        try
        {
            return new DateTime(
                int.Parse(m.Groups["ano"].Value),
                int.Parse(m.Groups["mes"].Value),
                int.Parse(m.Groups["dia"].Value),
                hora, minuto, 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    /// Busca en los enlaces de un nodo el código de acta
    /// (…CodActa=12345… o …cod_acta=12345…).
    /// </summary>
    private static int? BuscarCodActaEnlaces(HtmlNode? nodo)
    {
        if (nodo is null)
        {
            return null;
        }

        IEnumerable<HtmlNode>? enlaces = nodo.Name == "a"
            ? new[] { nodo }
            : nodo.SelectNodes(".//a");
        if (enlaces is null)
        {
            return null;
        }

        foreach (var enlace in enlaces)
        {
            var href = enlace.GetAttributeValue("href", string.Empty);
            var m = Regex.Match(href, @"cod[_]?acta=(\d+)", RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var codActa))
            {
                return codActa;
            }
        }

        return null;
    }
}
