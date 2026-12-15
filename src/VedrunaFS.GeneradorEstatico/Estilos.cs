namespace VedrunaFS.GeneradorEstatico;

/// <summary>
/// Hoja de estilos del sitio estático, incrustada en el generador para que
/// el sitio salga completo sin depender de archivos sueltos. Es el mismo
/// diseño azul responsive de la web Razor
/// (<c>VedrunaFS.Web/wwwroot/css/site.css</c>), adaptado: fuera formularios
/// y selector con envío, dentro el índice de jornadas por anclas.
/// </summary>
public static class Estilos
{
    /// <summary>Contenido completo de <c>site.css</c> del sitio generado.</summary>
    public const string Css = """
/*
  VedrunaFS estático (GitHub Pages) — estilos en azul (equipación del equipo),
  responsive. Adaptado del site.css de VedrunaFS.Web, sin la parte de
  formularios: aquí no hay clave de actualización ni selectores con envío.
*/

:root {
    --azul-oscuro: #0b2a5b;
    --azul: #1450a0;
    --azul-claro: #dbeafe;
    --azul-fondo: #eff5fd;
    --texto: #1a2433;
    --texto-suave: #54657c;
    --borde: #c3d4ec;
    --blanco: #ffffff;
    --verde-ok: #146c2e;
    --fondo-ok: #e3f4e7;
    --rojo-error: #9c1c1c;
    --fondo-error: #fbe7e7;
    --radio: 10px;
}

* {
    box-sizing: border-box;
}

body {
    margin: 0;
    font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
    background: var(--azul-fondo);
    color: var(--texto);
    line-height: 1.5;
    display: flex;
    flex-direction: column;
    min-height: 100vh;
}

.contenedor {
    width: min(1100px, 100% - 2rem);
    margin-inline: auto;
}

a {
    color: var(--azul);
}

h1 {
    color: var(--azul-oscuro);
    margin: 1.2rem 0 0.8rem;
    font-size: clamp(1.5rem, 4vw, 2rem);
}

h2 {
    color: var(--azul-oscuro);
    margin-top: 0;
    font-size: 1.15rem;
}

/* --- Cabecera y navegación ---------------------------------------------- */

.cabecera {
    background: linear-gradient(135deg, var(--azul-oscuro), var(--azul));
    color: var(--blanco);
    position: sticky;
    top: 0;
    z-index: 10;
    box-shadow: 0 2px 8px rgb(11 42 91 / 0.35);
}

.cabecera .contenedor {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.5rem 1.5rem;
    padding-block: 0.6rem;
}

.marca {
    display: inline-flex;
    align-items: center;
    gap: 0.6rem;
    color: var(--blanco);
    text-decoration: none;
    font-size: 1.25rem;
    letter-spacing: 0.02em;
}

.marca-escudo {
    display: inline-grid;
    place-items: center;
    width: 2rem;
    height: 2rem;
    border: 2px solid var(--blanco);
    border-radius: 50% 50% 50% 50% / 60% 60% 40% 40%;
    font-weight: 800;
    background: rgb(255 255 255 / 0.15);
}

.navegacion {
    display: flex;
    flex-wrap: wrap;
    gap: 0.25rem;
    margin-left: auto;
}

.navegacion a {
    color: var(--azul-claro);
    text-decoration: none;
    padding: 0.35rem 0.7rem;
    border-radius: 999px;
    font-size: 0.95rem;
}

.navegacion a:hover {
    background: rgb(255 255 255 / 0.18);
    color: var(--blanco);
}

.navegacion a.activo {
    background: var(--blanco);
    color: var(--azul-oscuro);
    font-weight: 700;
}

/* --- Contenido ----------------------------------------------------------- */

.contenido {
    flex: 1;
    padding-bottom: 2rem;
}

.portada {
    background: linear-gradient(135deg, var(--azul), var(--azul-oscuro));
    color: var(--blanco);
    border-radius: var(--radio);
    padding: 1.6rem;
    margin-top: 1.2rem;
}

.portada h1 {
    color: var(--blanco);
    margin: 0 0 0.4rem;
    font-size: clamp(1.8rem, 6vw, 2.6rem);
}

.portada-subtitulo {
    margin: 0;
    color: var(--azul-claro);
    max-width: 42rem;
}

.tarjeta {
    background: var(--blanco);
    border: 1px solid var(--borde);
    border-radius: var(--radio);
    padding: 1.1rem 1.2rem;
    margin-top: 1rem;
    box-shadow: 0 1px 4px rgb(11 42 91 / 0.08);
}

.tarjeta.aviso {
    border-left: 5px solid var(--azul);
}

/* Resumen de la portada: posición, puntos, balance y racha. */
.resumen {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(140px, 1fr));
    gap: 1rem;
    margin-top: 1rem;
}

.dato {
    margin-top: 0;
    text-align: center;
}

.dato-valor {
    display: block;
    font-size: 1.9rem;
    font-weight: 800;
    color: var(--azul);
    line-height: 1.15;
}

.dato-etiqueta {
    color: var(--texto-suave);
    font-size: 0.85rem;
    text-transform: uppercase;
    letter-spacing: 0.04em;
}

/* Dos columnas en pantallas anchas; una en móvil. */
.columnas {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(320px, 100%), 1fr));
    gap: 0 1rem;
}

.partido {
    font-size: 1.1rem;
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.6rem;
}

.marcador {
    background: var(--azul-oscuro);
    color: var(--blanco);
    border-radius: 6px;
    padding: 0.1rem 0.6rem;
    white-space: nowrap;
}

.equipo-objetivo {
    font-weight: 800;
    color: var(--azul-oscuro);
}

.detalle {
    color: var(--texto-suave);
    font-size: 0.92rem;
}

.lista-simple {
    margin: 0.4rem 0;
    padding-left: 1.1rem;
}

.lista-simple li {
    margin-block: 0.3rem;
}

.etiqueta {
    display: inline-block;
    background: var(--azul-claro);
    color: var(--azul-oscuro);
    border-radius: 999px;
    padding: 0.05rem 0.6rem;
    font-size: 0.8rem;
    font-weight: 700;
    margin-right: 0.4rem;
}

/* --- Tablas -------------------------------------------------------------- */
/* En móvil la tabla se desplaza en horizontal dentro de su envoltura,
   en vez de romper el diseño o encoger el texto hasta hacerlo ilegible. */
.tabla-envoltura {
    overflow-x: auto;
    -webkit-overflow-scrolling: touch;
}

table {
    width: 100%;
    border-collapse: collapse;
    font-size: 0.95rem;
    min-width: 480px;
}

th,
td {
    padding: 0.5rem 0.6rem;
    text-align: left;
    border-bottom: 1px solid var(--borde);
    vertical-align: top;
}

thead th {
    background: var(--azul);
    color: var(--blanco);
    white-space: nowrap;
}

tbody tr:nth-child(even) {
    background: var(--azul-fondo);
}

td.numero,
th.numero {
    text-align: center;
    white-space: nowrap;
}

/* Fila del Vedruna resaltada en azul. */
tr.fila-objetivo {
    background: var(--azul-claro) !important;
    font-weight: 600;
}

tr.fila-pendiente {
    color: var(--texto-suave);
}

/* --- Ficha del equipo y novedades --------------------------------------- */

.ficha {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: 0.3rem 1.2rem;
    margin: 0.6rem 0;
}

.ficha dt {
    font-weight: 700;
    color: var(--azul-oscuro);
}

.ficha dd {
    margin: 0;
}

.lista-novedades {
    list-style: none;
    margin: 0;
    padding: 0;
}

.lista-novedades li {
    padding-block: 0.6rem;
    border-bottom: 1px solid var(--borde);
}

.lista-novedades li:last-child {
    border-bottom: none;
}

.novedad-cabecera {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.4rem;
}

.novedad-cabecera .detalle {
    margin-left: auto;
}

/* --- Pie ----------------------------------------------------------------- */

.pie {
    background: var(--azul-oscuro);
    color: var(--azul-claro);
    padding-block: 1rem;
    margin-top: 2rem;
    font-size: 0.92rem;
}

.pie p {
    margin: 0;
}

.pie a {
    color: var(--blanco);
    font-weight: 700;
}

/* --- Ajustes para pantallas pequeñas ------------------------------------- */

@media (max-width: 640px) {
    .cabecera .contenedor {
        flex-direction: column;
        align-items: flex-start;
    }

    .navegacion {
        margin-left: 0;
    }

    .navegacion a {
        padding: 0.3rem 0.55rem;
        font-size: 0.9rem;
    }

    .tarjeta {
        padding: 0.9rem;
    }

    table {
        font-size: 0.88rem;
    }

    th,
    td {
        padding: 0.4rem 0.45rem;
    }

    .ficha {
        grid-template-columns: 1fr;
        gap: 0.1rem;
    }

    .ficha dd {
        margin-bottom: 0.5rem;
    }
}

/* Índice de jornadas de la página de resultados: enlaces tipo chip. */
.selector-jornada {
    display: flex;
    flex-wrap: wrap;
    gap: 0.35rem;
    margin-top: 0.8rem;
}

.selector-jornada a {
    background: var(--blanco);
    border: 1px solid var(--borde);
    border-radius: 999px;
    padding: 0.2rem 0.65rem;
    text-decoration: none;
    font-size: 0.9rem;
}

.selector-jornada a.activo {
    background: var(--azul);
    color: var(--blanco);
    font-weight: 700;
}
""";
}
