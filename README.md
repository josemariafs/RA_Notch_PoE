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
- **Tiempo**: Open-Meteo (global, sin clave), con hora a hora.
- **Estantería**: arrastra archivos y recógelos luego.
- **Notificaciones**: mensajes de WhatsApp, Telegram, Teams, correo, etc.
  Los chats web del navegador (WhatsApp/Telegram en Opera, Chrome…) se detectan
  por el sitio que origina el aviso, no solo por el nombre de la app. Si algo
  queda oculto, la pestaña ofrece **Ver todas**.
- **Portapapeles**: historial de texto, imágenes y archivos.
- **Ajustes** en español: tema, forma, tamaño, **tipografía (Segoe UI Variable,
  Inter o Titillium Web)**, visualizador, letra, autoinicio, agentes,
  notificaciones y más.
- **Pinear pestañas**: el icono de pin del panel fija la pestaña actual; con una
  pestaña fijada, la isla colapsada muestra su resumen (música, tiempo,
  estantería, notificaciones, portapapeles o agentes) en lugar de la hora y el
  tiempo. Sin pin, muestra hora y tiempo. Si fijas **Notificaciones** y no hay
  ninguna, el resumen muestra la hora y el tiempo. Clic en el resumen para abrir
  la pestaña.
- **Modos del notch** (Ajustes → Modo del notch):
  - **Navegador**: notch normal en todas partes; línea fina *click-through* solo
    sobre navegadores.
  - **Naveg. + juego**: igual, y también línea fina sobre juegos/apps a pantalla
    completa.
  - **Siempre**: notch completo siempre, incluso sobre juegos.
  - **Reducido**: línea fina siempre hasta apoyar el ratón en el borde superior.
  La línea entera toma el color del estado de los agentes (ámbar/azul/verde/gris).

Lo específico de la versión original (horarios de rezo, Ramadán, agenda de
reuniones, pomodoro y monitor del sistema) queda fuera de la interfaz.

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
- Clic en un agente de la pestaña **Agentes** para saltar a su terminal en Herdr.
- Ajustes y datos: `%APPDATA%\RAMeSiAsNotch\settings.ini`.
- Herdr se detecta en `%LOCALAPPDATA%\Programs\herdr-core\hc.exe`; si no está,
  el resto del notch sigue funcionando.

## Créditos y licencia

- Proyecto original: **Gili**, © 2026 Maulana — licencia MIT (ver `LICENSE`).
- Integración de agentes: lee la CLI pública de **Herdr** (`hc ls --json`).
- Tiempo: datos de [Open-Meteo](https://open-meteo.com/) (CC BY 4.0).
- Letras: [LRCLIB](https://lrclib.net).
