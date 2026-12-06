![RA_MeSiAs's Notch](docs/screenshots/icon-104.png)

# RA_MeSiAs's Notch

Un notch nativo para Windows inspirado en Nusa y Dynamic Island. C# sobre .NET Framework 4.8, sin navegador embebido, un solo `.exe` y muy poca memoria.

![RA_MeSiAs's Notch en movimiento](docs/screenshots/promo.gif)

---

## Índice

- [Qué es](#qué-es)
- [Capturas](#capturas)
- [Las pestañas, una a una](#las-pestañas-una-a-una)
  - [Música](#1-música)
  - [Tiempo](#2-tiempo)
  - [Agenda](#3-agenda)
  - [Estantería](#4-estantería)
  - [Notificaciones](#5-notificaciones)
  - [Portapapeles](#6-portapapeles)
  - [Ranking de la guild](#7-ranking-de-la-guild)
  - [Monitoring](#8-monitoring)
  - [Ajustes](#9-ajustes)
- [El notch](#el-notch)
- [Instalación y compilación](#instalación-y-compilación)
- [Uso diario](#uso-diario)
- [Datos, privacidad y cachés](#datos-privacidad-y-cachés)
- [Créditos y licencia](#créditos-y-licencia)

---

## Qué es

**RA_MeSiAs's Notch** es una isla flotante que vive en el borde superior de Windows. Reúne en un mismo sitio la música que suena, el ranking de tu guild de Path of Exile, los FPS del juego, las notificaciones, el portapapeles, la estantería de archivos y la agenda.

Está escrito en C# nativo sobre **.NET Framework 4.8**. No usa Electron, ni WebView, ni un navegador embebido: dibuja directamente sobre una ventana por capas con alfa por píxel. Eso le permite ocupar muy poca memoria, arrancar al instante y no robar el foco al juego o a la aplicación que tengas delante.

- **Nativo y ligero:** un único `RAMeSiAsNotch.exe`, sin instalador.
- **No roba el foco:** el juego sigue siendo la ventana activa.
- **Temas y formas:** Hitam, Adaptativo, Terang, Aksen Windows, Ramadan y Liquid Glass; formas Flotante, Notch y Minimal.
- **Nueve pestañas:** Música, Tiempo, Agenda, Estantería, Notificaciones, Portapapeles, Ranking PoE, Monitoring y Ajustes.
- **Vista Todo:** en tamaño FullScreen, todas las pestañas activas se colocan a la vez en una pared de tarjetas.
- **Prioridad del notch:** tú decides qué resumen enseña la isla cuando está colapsada.

## Capturas

### El notch compacto

La isla colapsada enseña el resumen de la fuente que gane la prioridad: música, Monitoring, ranking o la hora y el tiempo.

![Notch compacto con 144 FPS](docs/screenshots/notch.png)

### Vista Todo

Con **Ajustes → Tamaño → FullScreen**, el notch ocupa la pantalla y muestra todas las pestañas activas a la vez en una pared de tarjetas. Es la vista ideal para verlo todo de un vistazo.

[![Vista Todo con todas las tarjetas](docs/screenshots/todo.png)](docs/screenshots/todo.png)

> Las capturas usan datos de demostración. La música es genérica; el ranking muestra datos públicos de poe.ninja.

---

## Las pestañas, una a una

Las pestañas se abren desde la tira de iconos del panel desplegado. Puedes pasar de una a otra con clic, y en muchos casos el notch cambia de tamaño para adaptarse al contenido.

| Pestaña | Vista | Para qué sirve |
|---|---|---|
| **Música** | ![Música](docs/screenshots/thumbs/musica.png) | Reproducción, carátula, controles, visualizador y letra sincronizada. |
| **Tiempo** | ![Tiempo](docs/screenshots/thumbs/tiempo.png) | Tiempo actual y previsión por horas con Open-Meteo. |
| **Agenda** | ![Agenda](docs/screenshots/thumbs/agenda.png) | Eventos de Google Calendar en solo lectura, con avisos de reunión. |
| **Estantería** | ![Estantería](docs/screenshots/thumbs/estanteria.png) | Arrastra archivos y recógelos después para llevarlos a otra app. |
| **Notificaciones** | ![Notificaciones](docs/screenshots/thumbs/notificaciones.png) | Avisos de Windows y chats web, con contador de no leídos. |
| **Portapapeles** | ![Portapapeles](docs/screenshots/thumbs/portapapeles.png) | Historial de texto, imágenes y archivos copiados. |
| **Ranking PoE** | ![Ranking](docs/screenshots/thumbs/ranking.png) | Top de la guild de Mediavida en Path of Exile 1 y 2. |
| **Monitoring** | ![Monitoring](docs/screenshots/thumbs/monitoring.png) | FPS, frame time, lows, jitter, CPU, RAM, red y GPU. |
| **Ajustes** | ![Ajustes](docs/screenshots/thumbs/ajustes.png) | Todo lo configurable, organizado en acordeones por pestaña. |

### 1. Música

![Pestaña Música](docs/screenshots/musica.png)

Detecta lo que estés reproduciendo en Spotify, YouTube, Opera, el reproductor de Windows o cualquier app que exponga la sesión multimedia del sistema. Muestra título, artista, carátula, barra de progreso y controles de anterior, reproducir/pausa y siguiente.

- **Carátula y color:** el notch toma el color dominante de la carátula para el fondo y los acentos.
- **Visualizador:** captura el audio del sistema con WASAPI y dibuja un espectro en la isla.
- **Letra sincronizada:** descarga la letra de LRCLIB y la resalta línea a línea. Se puede activar o desactivar en **Ajustes → Música**.
- **Aviso de pista:** si está activo, aparece un aviso al empezar una canción nueva.
- **Controles:** volumen con la rueda del ratón sobre el notch; play/pausa y saltos desde la tarjeta.

La captura usa una pista de demostración para que el README no muestre la biblioteca personal de nadie.

### 2. Tiempo

![Pestaña Tiempo](docs/screenshots/tiempo.png)

Tiempo actual, descripción, humedad y previsión por horas con **Open-Meteo**, sin clave de API. La ciudad y las coordenadas se leen de `settings.ini` y se pueden cambiar desde el menú de la bandeja o editando el archivo:

```ini
city=Madrid
lat=40.4165
lon=-3.7026
```

Después de editar el archivo, usa **Bandeja → Ubicación del tiempo → Recargar ajustes**. La pestaña se puede ocultar desde **Ajustes → Tiempo**.

### 3. Agenda

[![Pestaña Agenda](docs/screenshots/agenda.png)](docs/screenshots/agenda.png)

Lee tus eventos de **Google Calendar** en modo **solo lectura** mediante la dirección iCal secreta del calendario. No crea, modifica ni borra nada y no necesita OAuth.

- **Vista de la semana:** los próximos eventos con hora, título y cuenta atrás.
- **Aviso de reunión:** cuando un evento está a punto de empezar, la isla muestra un aviso. Si el evento trae enlace de Meet, Zoom o Teams, aparece el botón **Entrar**.
- **Conectar:** pulsa **Conectar Google Calendar** en la propia pestaña Agenda. Para activar o desactivar la pestaña, usa **Ajustes → Agenda**. Pega la dirección iCal secreta y guarda. Para desconectar, usa **Quitar**.
- **Vacía:** si no hay eventos o no has conectado el calendario, la pestaña muestra el estado “Sin eventos” y el botón de conexión, como en la captura.

La agenda se puede desactivar por completo en **Ajustes → Agenda**.

### 4. Estantería

[![Pestaña Estantería](docs/screenshots/estanteria.png)](docs/screenshots/estanteria.png)

Una bandeja temporal para archivos y carpetas. Arrastra un archivo sobre el notch y se queda “aparcado”; después puedes arrastrarlo desde la isla a un chat, un correo o una carpeta del explorador.

- **Arrastrar y soltar:** suelta archivos o carpetas sobre la isla para añadirlos.
- **Vista previa:** muestra el icono o la miniatura de cada elemento.
- **Abrir o sacar:** haz clic para abrir el archivo o arrástralo fuera para moverlo.
- **Limpiar:** el botón de la papelera vacía la estantería.
- **Temporal:** la estantería guarda rutas, no copia los archivos. Si el archivo original desaparece, la entrada deja de estar disponible.

La captura muestra el estado vacío con la zona de arrastre. Se activa o desactiva en **Ajustes → Estantería**.

### 5. Notificaciones

![Pestaña Notificaciones](docs/screenshots/notificaciones.png)

Recoge los avisos de Windows: WhatsApp, Telegram, Teams, Outlook, correo y cualquier app que use el sistema de notificaciones.

- **Chats web:** los chats de WhatsApp o Telegram abiertos en Opera, Chrome, Edge, etc. se detectan por el sitio que origina el aviso, no solo por el nombre de la app.
- **No leídos:** un punto verde en la pestaña y un contador en el notch compacto.
- **Ver todas:** si hay avisos ocultos, la pestaña ofrece el botón **Ver todas**.
- **No molestar:** si Windows está en No molestar, la pestaña lo indica y no se superpone a los avisos.
- **Contenido y apps:** en **Ajustes → Notificaciones** puedes mostrar u ocultar el contenido y elegir si quieres avisos de todas las apps.

Si no llegan avisos, permite las notificaciones del sitio en el navegador: candado de la barra de direcciones → Notificaciones → Permitir.

### 6. Portapapeles

[![Pestaña Portapapeles](docs/screenshots/portapapeles.png)](docs/screenshots/portapapeles.png)

Historial de lo que copias: texto, imágenes y archivos.

- **Texto:** cada copia aparece como una fila; haz clic para volver a copiarla.
- **Imágenes:** se guardan como miniatura y se pueden copiar o guardar de nuevo.
- **Archivos:** muestra el nombre y el icono; se pueden volver a copiar.
- **Borrar:** elimina una entrada o vacía todo el historial.
- **Durante la sesión:** el historial no sobrevive al cierre de la app; las imágenes temporales se limpian al arrancar.

Se activa o desactiva en **Ajustes → Portapapeles**. La captura muestra el estado inicial, “Nada copiado todavía”.

### 7. Ranking de la guild

[![Pestaña Ranking](docs/screenshots/ranking.png)](docs/screenshots/ranking.png)

El top de la guild de **Mediavida** en **Path of Exile 1** y **Path of Exile 2**, ordenado por nivel.

- **Dos juegos:** elige **PoE 1** o **PoE 2** en **Ajustes → Ranking PoE**.
- **Varias ligas:** Softcore, Hardcore, SSF y SSF HC con selección múltiple. El ranking combina todas las seleccionadas.
- **Datos de poe.ninja:** refresca el top cada 5 minutos y rota unas cuantas cuentas para no saturar. Cada personaje lleva el color de su liga (azul SC, verde SSF, amarillo HC, naranja SSF HC).
- **Abrir el perfil:** haz clic en un jugador para abrir su personaje en poe.ninja.
- **Roster de la guild:** con un **POESESSID** válido, la app lee `/my-guild` (PoE 1) o `/my-guild/poe2` (PoE 2) al arrancar y cada 6 horas, y guarda el roster en `guild-poe1.txt` o `guild.txt`.
- **Sin POESESSID:** se usa el roster embebido de `src/GuildRoster.cs` o el último roster guardado.
- **Cachés:** `%APPDATA%\RAMeSiAsNotch\poe2guild.json` y `poe1guild.json`.
- **429:** si poe.ninja responde con límite de peticiones, se respeta el `Retry-After`.

**POESESSID:** se pega en **Ajustes → Ranking PoE → Guild PoE 1/PoE 2 → Configurar**. Se guarda solo en `settings.ini` y solo se envía a pathofexile.com, nunca a poe.ninja. Si caduca, se vuelve a pegar; no hace falta ningún `.env`.

### 8. Monitoring

[![Pestaña Monitoring](docs/screenshots/monitoring.png)](docs/screenshots/monitoring.png)

El rendimiento real del juego o de la app que tengas en primer plano.

- **FPS reales:** medidos con ETW (`DxgKrnl`), sin administrador.
- **Frame time, media, 1% low y 0,1% low:** las pausas de más de 500 ms se ignoran para no falsear los mínimos.
- **Jitter:** con una carita que lo interpreta (feliz ≤1 ms, normal hasta 2,5 ms, triste hasta 5 ms, llorando por encima de 5 ms).
- **Gráfica de FPS:** los últimos 10, 30 o 60 segundos, seleccionable en la pestaña.
- **CPU, RAM, red y GPU:** uso, VRAM y mini-gráficas con los contadores de Windows.
- **Hasta 3 datos en el notch:** en la pestaña eliges qué métricas quieres; la isla colapsada las muestra juntas cuando Monitoring gana la prioridad. En Minimal se muestra la primera.
- **Sin robar el foco:** puedes tener el juego en primer plano y abrir Monitoring; el juego sigue activo.

Monitoring no tiene un interruptor propio: siempre está disponible. La selección de métricas que quieres ver en el notch se hace dentro de la propia pestaña.

### 9. Ajustes

[![Pestaña Ajustes](docs/screenshots/ajustes.png)](docs/screenshots/ajustes.png)

Todo lo configurable está organizado en **acordeones por pestaña**: General, Música, Tiempo, Agenda, Estantería, Notificaciones, Portapapeles, Ranking PoE, Monitoring y Prioridad del notch.

- **General:** apariencia (siempre visible u ocultar solo), retardo al mostrar, abrir panel al pasar o con clic, tema, forma, posición, tamaño, tipografía, modo del notch, autoinicio y línea guía.
- **Música:** visualizador, letra y aviso de pista.
- **Tiempo / Agenda / Estantería / Portapapeles / Notificaciones:** activar o desactivar cada pestaña y sus opciones.
- **Ranking PoE:** juego, ligas, roster de la guild y activación.
- **Monitoring:** recuerda que la selección de métricas se hace dentro de la propia pestaña Monitoring.
- **Prioridad del notch:** arrastra las filas para decidir qué enseña la isla colapsada.

El panel de Ajustes crece y se encoge según el acordeón abierto, y recuerda la última sección.

---

## El notch

### Formas

- **Flotante:** una isla redondeada separada del borde superior.
- **Notch:** pegada al borde, con esquinas superiores invertidas, como un notch físico.
- **Minimal:** una forma compacta que ocupa lo mínimo.

Se eligen en **Ajustes → General → Forma**.

### Modos del notch

- **Navegador:** notch normal en todas partes; línea fina *click-through* solo sobre navegadores.
- **Naveg. + juego:** igual, y también línea fina sobre juegos o apps a pantalla completa.
- **Siempre:** notch completo siempre, incluso sobre juegos.
- **Reducido:** línea fina siempre hasta apoyar el ratón en el borde superior.

### Fijar el panel

El icono de pin mantiene el panel desplegado en la pestaña actual, como si hubieras hecho clic en el notch. Queda anclado a la forma del notch, no flota, y se recuerda al reiniciar. Un segundo clic lo suelta.

### Prioridad del notch

En **Ajustes → Prioridad del notch** arrastras las filas para decidir qué enseña la isla colapsada. Gana la primera fuente que tenga algo que contar:

- **Multimedia:** si hay música, título y artista.
- **Monitoring:** hasta tres métricas elegidas (FPS, CPU, RAM, red, GPU, lows, jitter o gráfica).
- **Ranking PoE2:** los FPS del juego y el acceso al ranking.
- **Hora y tiempo:** siempre disponible, hace de reserva.

Cada fila muestra su estado actual (Sonando / 144 FPS · CPU 39% / Sin juego / Siempre).

---

## Instalación y compilación

### Requisitos

- Windows 10 u 11.
- **.NET Framework 4.8** (incluido en Windows 10/11).
- No hace falta SDK, Visual Studio ni Node.

### Compilar

El proyecto usa el compilador `csc.exe` que viene con Windows:

```bat
build.cmd
```

El resultado es `RAMeSiAsNotch.exe` en la raíz del proyecto.

### Ejecutar

Doble clic en `RAMeSiAsNotch.exe`. La app arranca sin instalador y se queda en la bandeja del sistema. El icono está en `assets/notch.ico`; se puede regenerar con `tools/make-notch-icon.ps1`.

### Autoarranque

Se activa en **Ajustes → General → Autoinicio**. La entrada se guarda en `settings.ini` y se vuelve a crear si una limpieza externa la borra.

### Datos

- Ajustes: `%APPDATA%\RAMeSiAsNotch\settings.ini`.
- Imágenes temporales del portapapeles: `%LOCALAPPDATA%\RAMeSiAsNotch\clips`.
- Rosters y cachés del ranking: `%APPDATA%\RAMeSiAsNotch\`.

---

## Uso diario

- **Abrir el panel:** pasa el ratón por el notch o haz clic, según **Ajustes → Abrir panel**.
- **Moverlo:** arrastra el notch colapsado a otro monitor; al soltar se coloca en la posición permitida más cercana (izquierda, centro o derecha) y se guarda.
- **Cambiar de pestaña:** clic en los iconos de la tira superior o en las tarjetas de la vista **Todo**.
- **Volumen:** rueda del ratón sobre el notch.
- **Scroll:** en las pestañas con listas (notificaciones, portapapeles, agenda) la rueda desplaza el contenido.
- **Fijar:** el pin mantiene el panel abierto; vuelve a pulsarlo para soltarlo.
- **Bandeja:** ajustes rápidos, autoinicio, visualizador, ubicación del tiempo y salida.
- **Vista Todo:** **Ajustes → General → Tamaño → FullScreen** para ver todas las pestañas a la vez.

---

## Datos, privacidad y cachés

- **Ranking:** los datos de personajes son públicos y salen de poe.ninja. El **POESESSID** es opcional, se guarda en `settings.ini` y solo se envía a pathofexile.com para leer tu guild.
- **Tiempo:** Open-Meteo, sin clave.
- **Letras:** LRCLIB.
- **Sin telemetría:** la app no envía datos de uso.
- **Cachés:** el ranking guarda JSON en `%APPDATA%\RAMeSiAsNotch\`; puedes borrarlos sin miedo y se regenerarán.

---

## Créditos y licencia

- Proyecto original: **Gili**, © 2026 Maulana — licencia MIT (ver [LICENSE](LICENSE) y [github.com/maulanarizky16/gili](https://github.com/maulanarizky16/gili)).
- Datos del ranking: [poe.ninja](https://poe.ninja).
- Tiempo: [Open-Meteo](https://open-meteo.com/) (CC BY 4.0).
- Letras: [LRCLIB](https://lrclib.net).
- Este fork añade la interfaz en español, el ranking de la guild, Monitoring en el notch y las mejoras de notch, ajustes y notificaciones.

**Licencia:** MIT. Consulta [LICENSE](LICENSE) para el texto completo.

---

Hecho con cariño para Windows, Path of Exile y la gente que vive con el notch puesto.
