# Publicar VedrunaFS gratis en GitHub Pages

GitHub Pages solo sirve archivos estáticos, así que la web se publica así:
un **generador** (.NET 10, consola) extrae los datos de SoloFutSal con el
extractor de siempre y produce el sitio HTML completo, y un **workflow de
GitHub Actions** lo regenera y despliega en Pages **cada hora** (cada media
hora los fines de semana, cuando se juega la jornada) y cuando se lance
a mano. Sin servidor, sin secretos y sin coste.

El sitio generado trae portada del C.D. Vedruna F.S., clasificación,
resultados por jornada, calendario del equipo, novedades y página «Sobre
esta web», con enlaces relativos (funciona bajo la subruta `/vedruna-fs/`
de Pages) y la cita «Datos de SoloFutSal (salacanario.es)» con enlace y
fecha de actualización en cada página.

## Qué hay que subir al repositorio

Estos archivos encajan tal cual en `maleva/vedruna-fs`, respetando rutas:

| Archivo | Para qué |
|---|---|
| `src/VedrunaFS.GeneradorEstatico/` (csproj, `Program.cs`, `Argumentos.cs`, `GeneradorSitio.cs`, `Estilos.cs`) | El generador; referencia `VedrunaFS.Extractor` y reutiliza modelos, parsers, cliente educado y detector de novedades. |
| `tests/VedrunaFS.GeneradorEstatico.Tests/` (+ `Fixtures/`) | Pruebas del generador sin red, con los fixtures de SoloFutSal. |
| `.github/workflows/publicar-pages.yml` | Regenera y despliega en Pages cada hora (media hora el fin de semana) y a mano. |
| `README-PUBLICACION.md` | Este documento. |

Opcional: añadir los dos proyectos nuevos a `VedrunaFS.slnx` para que
compilen también con el workflow de compilación y pruebas habitual.
Conviene añadir `sitio/` y `datos-cache/` al `.gitignore` (son salida del
generador y caché, no código).

## Activar Pages (una sola vez)

1. En GitHub, abre el repositorio → **Settings → Pages**.
2. En **Build and deployment → Source**, elige **GitHub Actions**.
3. Lanza la primera publicación a mano: **Actions → «Publicar VedrunaFS en
   GitHub Pages» → Run workflow**. A partir de ahí se regenera solo cada
   hora (minuto 17, horas UTC; los sábados y domingos también a y 47).
   GitHub puede retrasar o saltarse alguna ejecución programada en horas
   de mucha carga; el refuerzo de fin de semana acorta ese hueco.

La URL resultante, si el repositorio es `maleva/vedruna-fs`, será:

**https://maleva.github.io/vedruna-fs/**

Para forzar una actualización inmediata (p. ej. justo después de un
partido): Actions → el workflow → **Run workflow**, marcando «Ignorar la
caché HTML» solo si hace falta pedir las páginas de nuevo; la pausa de
5 segundos entre peticiones se respeta igualmente.

## La decisión pendiente: repositorio público o privado

En cuentas personales gratuitas, **GitHub Pages no se puede activar en un
repositorio privado**: Pages en privado requiere plan de pago (Pro, Team
o Enterprise). Con el plan gratuito hay dos salidas:

1. **Hacer público `maleva/vedruna-fs`** (recomendado por sencillo): el
   workflow y el código quedan en el mismo sitio, la URL es
   `maleva.github.io/vedruna-fs` y no hay que mantener nada más. El código
   no contiene secretos (la clave de actualización manual va vacía en
   `appsettings.json` y no se usa en el sitio estático), pero conviene
   revisar antes que no haya nada personal en el historial.
2. **Mantenerlo privado y crear un repositorio público solo para el
   sitio**: el generador referencia los proyectos `VedrunaFS.Core` y
   `VedrunaFS.Extractor`, así que ese repositorio público tendría que
   llevar copia de ese código (con lo que deja de ser privado en la
   práctica) o publicar cruzado con un token personal guardado como
   secreto, que es más frágil y no se recomienda para esto.

La decisión es de Manuel; esta preparación no la toma.

## Cómo se comporta la regeneración

- Extrae de SoloFutSal con pausa mínima de 5 s entre peticiones y
  User-Agent propio, igual que la web Razor. Cada ejecución pide las
  3 páginas de nuevo (`HorasCacheHtml = 0` en el generador): la copia
  HTML en disco queda solo como respaldo si la fuente no responde, para
  que la hora de actualización de la web sea la de datos recién pedidos.
- La carpeta `datos-cache` (caché HTML + `datos.json` anterior) se
  conserva entre ejecuciones con `actions/cache`: sirve para detectar
  novedades y como copia de seguridad.
- Si una extracción viene vacía, se regenera desde la copia anterior; si
  no hay copia, el workflow falla y Pages sigue sirviendo la última
  versión buena en vez de un sitio vacío.
- Los workflows programados solo corren en la rama por defecto, y GitHub
  los desactiva en repositorios públicos tras 60 días sin actividad en el
  repositorio: un push cualquiera, o lanzarlo a mano, los reactiva.

## Nota legal

Solo se publican datos de **SoloFutSal (salacanario.es)**, citando la
fuente en cada página, que es lo que sus condiciones permiten a clubes y
jugadores para su página web. No se extrae ni se publica nada de la
federación (ffrm.es): goleadores, sanciones y plantilla no están en
SoloFutSal y quedan fuera; la página «Sobre esta web» lo explica y enlaza
a ffrm.es solo a título informativo.

## Probar en local sin red

```bash
# Sitio de ejemplo desde los fixtures de las pruebas:
dotnet run --project src/VedrunaFS.GeneradorEstatico -- \
    --fixtures tests/VedrunaFS.GeneradorEstatico.Tests/Fixtures \
    --salida sitio-ejemplo

# Pruebas del generador:
dotnet test tests/VedrunaFS.GeneradorEstatico.Tests
```

Y la generación real, la misma que hace el workflow:

```bash
dotnet run --project src/VedrunaFS.GeneradorEstatico -- \
    --salida sitio --cache datos-cache
```
