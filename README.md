# RA_MeSiAs's Notch

Un notch para Windows inspirado en Nusa y Dynamic Island, basado en **Gili** de
[maulanarizky16](https://github.com/maulanarizky16/gili) (MIT). C# nativo sobre
.NET Framework 4.8: sin navegador embebido, ~12–20 MB de RAM y un solo `.exe`.

## Qué incluye este fork

- **Música**: título, artista, carátula, controles y visualizador (WASAPI).
  Colores del notch según la carátula; letra sincronizada desde LRCLIB.
- **Agentes de Herdr**: lista en vivo de los agentes de
  [Herdr](https://github.com/rama2555) con su estado (`trabajando`, `te espera`,
  `listo`, `inactivo`), tiempo transcurrido y clic para enfocar el terminal en
  Herdr. Aviso flotante cuando un agente termina o se bloquea.
- **Monitoring**: FPS real del juego o app que tengas en primer plano, con
  gráfica de los últimos 60 s, tiempo de fotograma, media, **1% low**, **0,1%
  low** y **jitter**, más tarjetas con mini-gráficas de CPU, RAM, red y GPU
  (uso y VRAM). La ventana de análisis se puede cambiar entre **10 s, 30 s y
  60 s**; las pausas de más de 500 ms se ignoran para no falsear los lows. El
  FPS se mide con ETW (`DxgKrnl`) y la GPU con los contadores de Windows, sin
  administrador; solo mientras la pestaña está abierta o fijada. Si la fijas,
  la isla colapsada muestra solo el dato elegido, sin icono ni nombre de la app:
  clic sobre FPS, CPU, RAM, red, GPU, 1% low, 0,1% low o jitter en la pestaña
  desplegada para elegirlo (en Minimal lleva una etiqueta pequeña).
  El jitter lleva una carita para interpretarlo: feliz ≤1 ms, normal hasta
  2,5 ms, triste hasta 5 ms y llorando por encima de 5 ms.
- **Asistente IA**: chat breve con **DeepSeek 4.1 Flash** a través de
  **OpenCode**. Usa la sesión local de OpenCode, así que no guarda claves
  propias; requiere tener OpenCode instalado y abierto. El botón **Preguntar**
  abre el campo de texto dentro del propio notch (Enter envía, Shift+Enter
  salta de línea, Esc cancela) y la respuesta aparece ahí mismo, sin scroll:
  el asistente responde en dos frases cortas o tres puntos breves, y si aún así
  no cupiera, reduce un poco el tamaño y recorta con “…” en vez de pedir scroll. El interruptor **Pantalla** adjunta una captura del monitor a la
  pregunta (el notch queda fuera de la captura); se apaga y se enciende con un
  clic y se recuerda entre reinicios. Con Pantalla activo también se envía el
  título y el proceso de la ventana que estabas usando y una búsqueda web
  relacionada, para que el modelo identifique el juego o la app y responda con
  información específica de ese título. El icono de **micrófono** activa el modo
  manos libres: escucha en español (reconocedor de voz de Windows), envía la
  pregunta sola y lee la respuesta con la voz SAPI instalada. Mientras la voz
  está activa el panel se mantiene abierto; en el campo de texto, el micrófono
  dicta en vez de enviar. Todo el audio se procesa en el equipo. No ejecuta
  herramientas ni modifica archivos.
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
  visualizador, letra, **aviso de pista**, autoinicio, agentes, notificaciones
  y más. Al desactivar
  Tiempo, Agenda, Estantería, Portapapeles, Agentes o Avisos desaparecen
  también su pestaña y su tarjeta de **Todo**. El autoinicio se guarda en `settings.ini` y
  se vuelve a crear si una limpieza externa borra la entrada de Windows.
- **Pinear pestañas**: el icono de pin del panel fija la pestaña actual; con una
  pestaña fijada, la isla colapsada muestra su resumen (tiempo, agenda,
  estantería, notificaciones, portapapeles o el Asistente). **Música, Monitoring
  y Agentes** quedan fuera del pin: siguen la **Prioridad del notch** (abajo), de
  modo que se turnan solos. Clic en el resumen para abrir la pestaña. Un **segundo
  clic** en el pin activa el **doble pin**: el panel se queda abierto y flotante
  (sin pegarse al borde ni encogerse al apartar el ratón) y se recuerda al
  reiniciar. Un tercer clic lo desactiva. El doble pin se marca con dos puntos
  junto al icono.
- **Modos del notch** (Ajustes → Modo del notch):
  - **Navegador**: notch normal en todas partes; línea fina *click-through* solo
    sobre navegadores.
  - **Naveg. + juego**: igual, y también línea fina sobre juegos/apps a pantalla
    completa.
  - **Siempre**: notch completo siempre, incluso sobre juegos.
  - **Reducido**: línea fina siempre hasta apoyar el ratón en el borde superior.
  La línea entera toma el color del estado de los agentes (ámbar/azul/verde/gris).
- **Prioridad del notch** (Ajustes → Prioridad del notch): arrastra las filas para
  decidir qué enseña la isla colapsada. Gana la primera fuente que tenga algo que
  contar: **Multimedia**, **FPS del juego**, **Agentes Herdr** u **Hora y tiempo**
  (siempre disponible, hace de reserva). Si suena música se ve la música; si
  paras y un juego está presentando, saltan los FPS; si no hay juego pero un
  agente trabaja, se ven los agentes; si no, la hora y el tiempo. Cada fila
  muestra su estado actual (Sonando / Sin juego / 2 activos / Siempre).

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
- Clic en un agente de la pestaña **Agentes** para saltar a su terminal en Herdr.
- Para ver FPS, abre **Monitoring** con un juego en primer plano (o a pantalla
  completa). La isla no roba el foco, así que el juego sigue siendo la app activa.
- **Agenda**: en Google Calendar abre *Ajustes › Integrar el calendario* y copia
  la **dirección iCal secreta**; después pulsa el pie de la pestaña Agenda. La
  conexión es solo de lectura y se puede quitar con **Quitar**.
- Ajustes y datos: `%APPDATA%\RAMeSiAsNotch\settings.ini`.
- Herdr se detecta en `%LOCALAPPDATA%\Programs\herdr-core\hc.exe`; si no está,
  el resto del notch sigue funcionando.

## Créditos y licencia

- Proyecto original: **Gili**, © 2026 Maulana — licencia MIT (ver `LICENSE`).
- Integración de agentes: lee la CLI pública de **Herdr** (`hc ls --json`).
- Tiempo: datos de [Open-Meteo](https://open-meteo.com/) (CC BY 4.0).
- Letras: [LRCLIB](https://lrclib.net).
