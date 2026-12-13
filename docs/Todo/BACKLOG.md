# Backlog — IAConector

> Tablero de mejoras del producto recortado (Telegram ↔ sesiones de Claude Code en herdr). El backlog anterior, con la
> historia de los IDs `IAC-01` a `IAC-101`, está en `IAConector-referencias/docs/planes/BACKLOG-AGOSTO-2026.md`.

**Prioridades:** `P0` bloqueante · `P1` necesario · `P2` mejora clara · `P3` deseable.

Última actualización: 2026-12-13 (recorte del producto).

| ID | Mejora | Prio | Estado | Notas / Resultado |
|----|--------|------|--------|-------------------|
| IAC-04 | Revocar las llaves de servicios retirados (Anthropic, WhatsApp, PostgreSQL) | P1 | ⬜ | Fuera del código: en cada proveedor. Ver [RIESGOS-SEGURIDAD.md](RIESGOS-SEGURIDAD.md#5-secretos) |
| IAC-110 | Instalador de la app de escritorio y actualización automática | P1 | ⬜ | Hoy hay paquetes por sistema con `install.ps1` / `install.sh` ([INSTALACION.md](../INSTALACION.md)); falta un instalador con actualización. Toda dependencia nueva, revisada en su versión exacta (MIT, Apache o BSD) |
| IAC-07 | Rate limit de mensajes entrantes por persona | P2 | ⬜ | Aplica también a personas autorizadas |
| IAC-111 | Rehacer la propuesta comercial para el producto recortado | P2 | ⬜ | [PROPUESTA-COMERCIAL.md](../PROPUESTA-COMERCIAL.md) describe el producto de agosto de 2026 |
| IAC-112 | Quitar la delegación no directa (`DelegateAsync`) | P3 | ⬜ | Sin uso en producción desde el recorte: solo la usaban las herramientas del asistente. Varias pruebas del ciclo de vida de una delegación la usan para armar el escenario; pasarlas a `DelegateDirectAsync` antes de borrarla |
| IAC-09h | Salir solo (`leaveChat`) de grupos no autorizados y avisar al owner | P3 | ⬜ | Hoy los ignora |
