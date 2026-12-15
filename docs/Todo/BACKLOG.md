# Backlog — IAConector

> Tablero de mejoras del producto recortado (Telegram ↔ sesiones de Claude Code en herdr). El backlog anterior, con la
> historia de los IDs `IAC-01` a `IAC-101`, está en `IAConector-referencias/docs/planes/BACKLOG-AGOSTO-2026.md`.

**Prioridades:** `P0` bloqueante · `P1` necesario · `P2` mejora clara · `P3` deseable.

Última actualización: 2026-12-14 (IAC-112 e IAC-114 cerrados).

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-04 | Revocar las llaves de servicios retirados (Anthropic, OpenAI, WhatsApp, PostgreSQL) | P1 | ⬜ | Fuera del código: en cada proveedor. La llave de OpenAI ya está dada de baja: basta borrarla de los archivos locales. Ver [RIESGOS-SEGURIDAD.md](RIESGOS-SEGURIDAD.md#5-secretos) |
| IAC-110 | Instalador de la app de escritorio y actualización en Windows | P1 | ✅ | Windows: `scripts/package/package-windows.ps1` arma `IAConectorApp-win-Setup.exe` con Velopack (MIT, 1.2.161), que instala la app y el bot y se actualiza desde una carpeta local con «Buscar actualizaciones» ([INSTALACION.md](../INSTALACION.md#windows-con-instalador-app-de-escritorio-y-actualizaciones)). Lo que falta va en IAC-113 |
| IAC-113 | Instalador en macOS y Linux, publicación en Releases, firma y actualización automática | P1 | ⬜ | En macOS y Linux la app se corre desde el código. No hay ningún tag `v*` publicado, así que Releases está vacío; `release.yml` tampoco arma el instalador de Windows. El instalador no está firmado (SmartScreen) y la app solo busca versiones cuando se lo pides. Toda dependencia nueva, revisada en su versión exacta (MIT, Apache o BSD) |
| IAC-07 | Rate limit de mensajes entrantes por persona | P2 | ⬜ | Aplica también a personas autorizadas |
| IAC-111 | Rehacer la propuesta comercial para el producto recortado | P2 | ⬜ | [PROPUESTA-COMERCIAL.md](../PROPUESTA-COMERCIAL.md) describe el producto de agosto de 2026 |
| IAC-114 | Transcribir en el PC las notas de voz y entregar el texto a la sesión | P2 | ✅ | Una nota de voz en el tema de una sesión se guarda como antes y se transcribe en la CPU con Whisper.net 1.9.1 + whisper.cpp (`ggml-small`, español), sin API de pago: el bot responde «🎙️ Entendí: …» y la sesión recibe el texto como un mensaje escrito, sin confirmación. Si está apagada, el modelo baja o algo falla, la sesión recibe la ruta del audio como antes. El modelo (~466 MB) se baja solo al primer arranque, verificado por SHA-256. Paquetes: Whisper.net y Whisper.net.Runtime (MIT), Concentus (BSD-3-Clause) y Concentus.OggFile (MIT); modelo MIT (OpenAI). Ver `Voice` en [APP-SETTINGS.md](../APP-SETTINGS.md) y [INSTALACION.md](../INSTALACION.md#notas-de-voz-el-primer-arranque) |
| IAC-112 | Quitar la delegación no directa (`DelegateAsync`) | P3 | ✅ | Toda delegación es directa: el texto llega a la sesión tal cual y la respuesta del transcript sale sin encabezado. Salió la opción `Herdr:DelegationReplyHint` (si queda en tu configuración, se ignora). La columna `direct` de `herdr_delegations` queda, sin migración: el bot ya no la lee y la guarda siempre en `true`, así una versión anterior lee bien las filas nuevas |
| IAC-09h | Salir solo (`leaveChat`) de grupos no autorizados y avisar al owner | P3 | ⬜ | Hoy los ignora |
