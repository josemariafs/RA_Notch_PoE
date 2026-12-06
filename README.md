# RA_MeSiAs's Notch

Un notch para Windows inspirado en Nusa y Dynamic Island, basado en **Gili** de
[maulanarizky16](https://github.com/maulanarizky16/gili) (MIT). C# nativo sobre
.NET Framework 4.8: sin navegador embebido, ~12–20 MB de RAM y un solo `.exe`.

## Qué incluye este fork

- **Música**: título, artista, carátula, controles y visualizador (WASAPI).
  Colores del notch según la carátula; letra sincronizada desde LRCLIB.
- **Ranking de la guild (Path of Exile 1 y 2)**: top 20 de los jugadores de
  **Mediavida** ordenados por nivel en las ligas elegidas (**Softcore**,
  **Hardcore**, **SSF** y/o **SSF HC**, selección múltiple). El juego se elige en
  Ajustes (**PoE 1** o **PoE 2**). Los datos salen de
  [poe.ninja](https://poe.ninja) cada 5 minutos: refresca la lista visible y rota
  unas pocas cuentas más para no saturar. Cada personaje lleva el color de su
  liga (azul SC, verde SSF, amarillo HC, naranja SSF HC). Clic en una fila para
  abrir el personaje en poe.ninja.
- **Monitoring**: FPS real del juego o app que tengas en primer plano, con
  gráfica de los últimos 60 s, tiempo de fotograma, media, **1% low**, **0,1%
  low** y **jitter**, más tarjetas con mini-gráficas de CPU, RAM, red y GPU
  (uso y VRAM). La ventana de análisis se puede cambiar entre **10 s, 30 s y
  60 s**; las pausas de más de 500 ms se ignoran para no falsear los lows. El
  FPS se mide con ETW (`DxgKrnl`) y la GPU con los contadores de Windows, sin
  administrador; solo mientras Monitoring está visible o la prioridad del notch
  lo necesita. En la pestaña se eligen hasta **3 datos** (FPS, CPU, RAM, red,
  GPU, 1% low, 0,1% low, jitter o el **gráfico de FPS**) y la isla colapsada los
  muestra juntos cuando Monitoring gana la prioridad; el resumen de Ranking, que
  enseña los FPS, añade también esos datos. En Minimal se muestra el primero. Si
  **FPS** está entre los elegidos, aparece primero y con más tamaño que el resto;
  **Jitter** se representa solo con la carita; el gráfico se dibuja como una
  minigráfica en el notch.
  El jitter lleva una carita para interpretarlo: feliz ≤1 ms, normal hasta
  2,5 ms, triste hasta 5 ms y llorando por encima de 5 ms.
- **Tiempo**: Open-Meteo (global, sin clave), con hora a hora.
- **Agenda**: tus eventos de **Google Calendar** en modo **solo lectura**, con
  vista de la semana, cuenta atrás en la isla y aviso antes de empezar (con
  botón **Entrar** si el evento trae enlace de Meet, Zoom o Teams). Se conecta
  pegando la dirección iCal secreta del calendario; no crea ni modifica nada.
- **Estantería**: arrastra archivos y recógelos luego.
- **Notificaciones**: mensajes de WhatsApp, Telegram, Teams, correo, etc.
  Los chats web del navegador (WhatsApp/Telegram en Opera, Chrome…) se detectan
  por el sitio que origina el aviso, no solo por el nombre de la app. Si algo
  queda oculto, la pestaña ofrece **Ver todas**.
- **Portapapeles**: historial de texto, imágenes y archivos.
- **Ajustes** en español: tema, forma, **posición del notch (izquierda, centro o
  derecha)**, tamaño, **tipografía (Segoe UI Variable, Inter o Titillium Web)**,
  visualizador, letra, **aviso de pista**, autoinicio, ranking, notificaciones
  y más. Está organizado en **acordeones por pestaña** (General, Música, Tiempo,
  Agenda, Estantería, Notificaciones, Portapapeles, Ranking PoE, Monitoring y
  Prioridad del notch), con las opciones de cada pestaña dentro de su bloque.
  Al desactivar
  Tiempo, Agenda, Estantería, Portapapeles, Ranking o Avisos desaparecen
  también su pestaña y su tarjeta de **Todo**. El autoinicio se guarda en `settings.ini` y
  se vuelve a crear si una limpieza externa borra la entrada de Windows.
- **Fijar el panel**: el icono de pin mantiene el panel desplegado en la
  pestaña actual, como si hubieras hecho clic en el notch. Queda anclado a la
  forma del notch (no flota) y se recuerda al reiniciar. Un segundo clic lo
  suelta. La isla colapsada sigue mostrando la **Prioridad del notch**; el pin
  ya no fija el resumen de una pestaña.
- **Modos del notch** (Ajustes → Modo del notch):
  - **Navegador**: notch normal en todas partes; línea fina *click-through* solo
    sobre navegadores.
  - **Naveg. + juego**: igual, y también línea fina sobre juegos/apps a pantalla
    completa.
  - **Siempre**: notch completo siempre, incluso sobre juegos.
  - **Reducido**: línea fina siempre hasta apoyar el ratón en el borde superior.
- **Prioridad del notch** (Ajustes → Prioridad del notch): arrastra las filas para
  decidir qué enseña la isla colapsada. Gana la primera fuente que tenga algo que
  contar: **Multimedia**, **Monitoring**, **Ranking PoE2** u **Hora y tiempo**
  (siempre disponible, hace de reserva). Si suena música se ve la música; si
  paras, se ven hasta **3 datos de Monitoring** elegidos en su pestaña; si el
  ranking tiene la prioridad, la isla muestra los FPS del juego y al hacer clic
  abre el ranking; si no, la hora y el tiempo. Cada fila muestra su estado actual
  (Sonando / 144 FPS · CPU 39% / Sin juego / Siempre).

Lo específico de la versión original (horarios de rezo, Ramadán y pomodoro)
queda fuera de la interfaz.

## Compilar

Requiere Windows 10/11 x64. No hace falta SDK: usa el compilador de .NET
Framework que ya viene con Windows.

```bat
build.cmd
```

Genera `RAMeSiAsNotch.exe`.

El icono de la app está en `assets/notch.ico`; se puede regenerar con
`powershell -File tools/make-notch-icon.ps1`.

## Uso

- Arranca `RAMeSiAsNotch.exe`. El icono vive en la bandeja del sistema.
- Pasa el ratón por el notch (o haz clic, según Ajustes) para abrir el panel.
- Con el notch colapsado, **arrástralo** para moverlo a otro monitor: al soltarlo
  se coloca en la posición permitida más cercana (izquierda, centro o derecha)
  del monitor donde esté el cursor, y se guarda para el próximo inicio.
- Clic en un jugador de la pestaña **Ranking** para abrir su personaje en poe.ninja.
- Para ver FPS, abre **Monitoring** con un juego en primer plano (o a pantalla
  completa). La isla no roba el foco, así que el juego sigue siendo la app activa.
- **Agenda**: en Google Calendar abre *Ajustes › Integrar el calendario* y copia
  la **dirección iCal secreta**; después pulsa el pie de la pestaña Agenda. La
  conexión es solo de lectura y se puede quitar con **Quitar**.
- Ajustes y datos: `%APPDATA%\RAMeSiAsNotch\settings.ini`.
- **POESESSID** en **Ajustes → Guild PoE 1/PoE 2 → Configurar**: cada usuario pega
  el suyo para que la app lea **su** guild desde pathofexile.com. Se guarda en
  `settings.ini` y solo se envía a pathofexile.com (nunca a poe.ninja). Si caduca,
  se vuelve a pegar. No hace falta ningún `.env`.
- Sin POESESSID se usa el roster embebido de `src/GuildRoster.cs` o el roster
  guardado por la última sesión (`guild.txt` para PoE 2, `guild-poe1.txt` para
  PoE 1).
- Las cachés viven en `%APPDATA%\RAMeSiAsNotch\poe2guild.json` (PoE 2) y
  `%APPDATA%\RAMeSiAsNotch\poe1guild.json` (PoE 1).

## Ranking de la guild (PoE 1 y PoE 2)

- El juego se elige en **Ajustes → Juego**. Las ligas se eligen en **Liga
  PoE 1/PoE 2** con selección múltiple: Softcore, Hardcore, SSF y SSF HC. El
  ranking combina todas las seleccionadas, ordena por nivel y colorea cada
  personaje (azul SC, verde SSF, amarillo HC, naranja SSF HC). El selector se
  adapta a la temporada actual resolviendo el slug de la liga desde poe.ninja.
- La primera ejecución recorre el roster y guarda todos los personajes públicos
  de cada cuenta. Después, cada **5 minutos** refresca el top 20 de las ligas
  seleccionadas y rota **6 cuentas** más; cada cuenta es **una sola petición** a
  poe.ninja.
- Con POESESSID válido se lee `/my-guild` (PoE 1) o `/my-guild/poe2` (PoE 2) al
  arrancar y cada **6 horas**, y se guarda el roster (con el nombre de la guild)
  en `guild-poe1.txt` o `guild.txt`. Si la sesión caduca, se conserva el último
  roster y Ajustes muestra el aviso.
- Si el ranking es la prioridad del notch, la isla colapsada muestra los FPS y
  al hacer clic abre la pestaña del ranking.
- Si poe.ninja responde `429`, el cliente espera el `Retry-After` indicado.
- Solo aparecen los personajes que poe.ninja tiene indexados (perfiles públicos
  con actividad). Las cuentas privadas o sin datos quedan fuera del top.

## Créditos y licencia

- Proyecto original: **Gili**, © 2026 Maulana — licencia MIT (ver `LICENSE`).
- Datos del ranking: [poe.ninja](https://poe.ninja) (API de perfiles pública).
- Tiempo: datos de [Open-Meteo](https://open-meteo.com/) (CC BY 4.0).
- Letras: [LRCLIB](https://lrclib.net).
