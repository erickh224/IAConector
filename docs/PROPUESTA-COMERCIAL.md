# IAConector — Propuesta comercial

> **Desactualizada desde el recorte de diciembre de 2026.** Esta propuesta vende el producto de agosto de 2026:
> multicanal (WhatsApp, Google Chat), asistente sobre la API de Anthropic con voz, MCP y modo agente. Todo eso salió
> del producto y su código está en el repo `IAConector-referencias`. Hoy IAConector es una herramienta personal para
> manejar sesiones de Claude Code desde Telegram. Antes de usar este documento hay que rehacerlo (backlog `IAC-111`).

> Documento de venta, no técnico. Describe qué vender, a quién, por qué, y cómo armar un precio real (Chile / Argentina) para las distintas formas de monetizar el producto.
> Basado en el estado real del código a agosto 2026 (ver [`PRODUCTO.md`](PRODUCTO.md) para el detalle técnico). Las cifras de costos externos que no vienen de una fuente verificada en esta sesión están marcadas explícitamente como **estimado — verificar antes de cotizar en firme**; no son precios contractuales.

---

## 1. Resumen ejecutivo

**IAConector es un empleado digital que vive en los canales de chat que el cliente ya usa** (WhatsApp, Telegram, Google Chat) y que, además de responder preguntas, puede efectivamente **trabajar**: leer y escribir archivos, ejecutar tareas de código, consultar herramientas externas (Gmail, Linear, bases de datos internas, lo que se conecte), todo con aprobación humana para lo riesgoso y auditoría de cada acción.

No es un chatbot de preguntas y respuestas. Es una capa de orquestación entre el dueño del negocio (o su equipo) y Claude, con memoria, acceso controlado a su propia infraestructura, y sin depender de que el cliente aprenda una app nueva — habla por el mismo WhatsApp de siempre.

---

## 2. Qué vendemos — funcionalidades (lenguaje de cliente, no de ingeniería)

| Funcionalidad | Qué significa para el cliente |
|---|---|
| **Multicanal** (WhatsApp, Telegram, Google Chat) | El cliente sigue usando la app que ya tiene instalada. Cero curva de aprendizaje. |
| **Memoria de conversación** | No hay que repetir contexto en cada mensaje — el asistente recuerda la conversación. |
| **Entiende adjuntos** (imágenes, PDF, texto) | Manda una foto de una factura, un PDF de un contrato, una planilla — el asistente lo lee y responde según el contenido. |
| **Entiende notas de voz** *(nuevo)* | El cliente graba un audio en vez de escribir — se transcribe automáticamente y se procesa como cualquier mensaje. Sirve para gente que maneja, que está en terreno, o que simplemente prefiere hablar. |
| **"Modo agente" — acceso real a la máquina/servidor del cliente** | No solo responde: puede leer archivos, correr comandos, ejecutar tareas de código en el propio equipo o servidor del cliente. Aprobación humana obligatoria para cualquier acción de riesgo (borrar, enviar, publicar) — el cliente decide qué se aprueba automáticamente y qué requiere su OK explícito por botón en el chat. |
| **Conectores externos (MCP)** | Se puede enchufar a Gmail, Linear, calendarios, bases de datos propias, lo que exista un conector — sin reescribir el bot cada vez que se agrega una herramienta nueva. |
| **Control de acceso y roles** | Solo responde a quien está autorizado; hay un "dueño" que aprueba usuarios nuevos y prende/apaga funciones sensibles. |
| **Auditoría completa** | Cada acción (qué se pidió, qué se aprobó, qué se ejecutó, si falló) queda registrada — trazabilidad para auditoría o soporte. |
| **Tareas de código autónomas** | Para equipos técnicos: puede pedirle al asistente que revise, corrija o ejecute tareas sobre un repositorio de código propio, con permisos acotados. |

---

## 3. Alcance — a quién le sirve

- **Pymes y profesionales independientes** que hoy responden WhatsApp a mano y quieren un asistente disponible 24/7 sin contratar a alguien más.
- **Dueños de negocio que quieren "manejar su empresa desde el celular"**: pedirle al bot que revise un archivo, corra un reporte, o incluso ejecute una tarea en su computador de la oficina, todo desde el chat.
- **Equipos técnicos** que quieren un asistente con acceso controlado al código y a herramientas internas (Linear, repos, CI), sin exponerlo todo — solo lo que se apruebe.
- **Empresas con múltiples canales de atención** (WhatsApp + Telegram + Google Chat internamente) que hoy tienen soluciones separadas o ninguna, y quieren un solo cerebro detrás de todos.

## 4. Impacto / por qué pagar por esto

- **Disponibilidad 24/7** sin turnos ni sueldos adicionales.
- **Un solo asistente, todos los canales** — no hay que mantener tres bots distintos.
- **Cero fricción de adopción** — el cliente final sigue escribiendo por WhatsApp como siempre.
- **Acceso real a herramientas, no solo texto** — la diferencia frente a un chatbot genérico es que este puede *hacer* cosas (leer, ejecutar, conectar sistemas), con control de riesgo incorporado.
- **Trazabilidad** — cada acción queda auditada, algo que un chatbot de plataforma (ManyChat, Chatfuel, etc.) normalmente no ofrece a este nivel.

## 5. Diferenciadores frente a alternativas

| Alternativa | Por qué IAConector es distinto |
|---|---|
| Chatbots de flujo (ManyChat, Chatfuel, Landbot) | Esos siguen árboles de decisión fijos; IAConector usa Claude con razonamiento real y puede ejecutar acciones, no solo mostrar botones. |
| Contratar un asistente humano | Costo mensual fijo mucho más alto, sin disponibilidad 24/7, sin escalar a múltiples conversaciones en paralelo. |
| SaaS de IA genérico (Intercom Fin, etc.) | Esos corren en la nube del proveedor, sin acceso a la infraestructura propia del cliente ni a sus herramientas internas. IAConector se despliega donde el cliente decide y se conecta a lo que el cliente tiene. |
| Armarlo "a mano" con la API de OpenAI/Claude | Falta todo lo operativo: multicanal, aprobación humana, auditoría, control de roles, manejo de adjuntos y voz. Eso es exactamente lo que este producto ya resuelve. |

---

## 6. Modelos comerciales — cómo cobrar

Tres formas de vender, no excluyentes entre sí (se pueden combinar):

### A. Venta completa **con código fuente** (transferencia de propiedad)

El cliente compra el producto entero: código fuente, licencia de uso perpetua, y se queda con la capacidad de modificarlo y alojarlo donde quiera. Precio único, alto, sin recurrencia garantizada salvo que se contrate soporte aparte.

- Apunta a: empresas medianas/grandes o clientes técnicos que quieren dueñez total y no depender de un tercero.
- Incluye normalmente: instalación inicial, configuración de un canal, capacitación básica, N horas de soporte post-entrega.
- No incluye: mantenimiento continuo ni actualizaciones futuras (se cobra aparte si el cliente lo quiere).

### B. Venta **sin código fuente** — solo ensamblaje y configuración

El cliente no recibe el código; recibe una instancia funcionando, configurada para su negocio (canal conectado, prompts ajustados, integraciones activas). El proveedor (vos) sigue siendo dueño del software; el cliente paga por el servicio de puesta en marcha.

- Precio de setup más bajo que la opción A (no se transfiere IP).
- Casi siempre se combina con una **mensualidad de mantenimiento** (opción C) porque alguien tiene que seguir pagando el hosting y las APIs externas, y alguien tiene que responder si algo falla.
- Apunta a: pymes que quieren "que funcione" sin les importe el código.

### C. Suscripción mensual (SaaS) — la de mayor potencial de ingreso recurrente

El cliente paga una mensualidad fija por usar el servicio. Vos alojás la infraestructura, pagás las APIs externas (o se las traspasás según el plan) y das soporte. Es el modelo de mejor **ingreso recurrente** y el que más escala si se automatiza el alta de nuevos clientes.

- Se vende en tramos (Starter / Pro / Enterprise) según: cantidad de mensajes/mes, canales habilitados, si incluye "modo agente" (acceso a máquina propia del cliente) o solo chat, y si incluye soporte prioritario.
- Es el modelo recomendado como **base del negocio**, combinado opcionalmente con setup fee (cobro único inicial) para financiar la puesta en marcha.

### Cuadro comparativo

| | A. Venta con código | B. Venta sin código (solo setup) | C. Suscripción mensual |
|---|---|---|---|
| Ingreso | Único, alto | Único, medio | Recurrente, mensual |
| ¿Quién paga hosting/APIs después? | El cliente | El cliente (u opcional mantenimiento) | El proveedor (incluido en el precio) |
| ¿Cliente es dueño del código? | Sí | No | No |
| Esfuerzo de soporte continuo | Bajo (salvo contrato aparte) | Medio | Alto (es el negocio) |
| Escalabilidad del negocio | Baja (cada venta es un evento) | Media | Alta (ingreso compuesto) |
| Mejor para | Empresas grandes / técnicas | Pymes que quieren "llave en mano" | Base recurrente de la operación |

**Recomendación:** usar C (suscripción) como producto principal, y ofrecer A como "salida premium" para el cliente que específicamente pide dueñez del código (a un precio que compense la pérdida de esa mensualidad recurrente futura — ver §8).

---

## 7. Estructura de costos externos (para armar el precio)

Estos son los costos reales que hay detrás de cada instancia corriendo. Todo lo que no viene de una fuente verificada explícitamente en esta sesión está marcado.

| Costo | Ítem | Estimado mensual (USD) | Fuente / confianza |
|---|---|---|---|
| **Claude (Anthropic)** | Modelo por defecto `claude-sonnet-5`: **$3 / $15 por millón de tokens** (input/output); precio introductorio **$2 / $10** vigente hasta 2026-08-31 | Depende 100% del volumen de mensajes. Un negocio chico (≈500 conversaciones/mes, mensajes cortos) suele quedar en **US$5–25/mes**; uno con uso agentic intenso (modo agente, tareas de código) puede subir a **US$50–200/mes**. | ✅ Verificado (pricing oficial Anthropic vigente en esta sesión) |
| **Transcripción de voz (OpenAI)** | Modelo `gpt-4o-mini-transcribe` | Solo aplica si el cliente usa notas de voz seguido. Volumen bajo (pymes) ronda **US$1–10/mes**. | ⚠️ **Estimado — verificar precio vigente en OpenAI antes de cotizar**, no se confirmó con una fuente en esta sesión |
| **WhatsApp Business API (Meta)** | Costo por conversación iniciada, varía por categoría (marketing/servicio/utilidad) y país | Rango típico pyme: **US$5–40/mes** según volumen | ⚠️ **Estimado — Meta cambia estas tarifas seguido; usar la calculadora oficial de Meta al momento de cotizar** |
| **Telegram** | Bot API | **US$0** — gratis siempre | ✅ Verificado |
| **Google Chat** | Requiere Google Workspace | Si el cliente ya tiene Workspace: **US$0** extra. Si no lo tiene: **US$7–18/usuario/mes** (costo de Workspace, no del bot) | ⚠️ Estimado, varía por plan Google vigente |
| **Servidor / hosting** | VPS 2 vCPU / 4GB RAM (DigitalOcean, Vultr, Linode o similar) suficiente para 1–3 clientes chicos | **US$15–40/mes** | ⚠️ Estimado — rango de mercado típico, no cotización específica |
| **Base de datos** | Un archivo SQLite junto a la app, sin servidor aparte | **US$0** | ✅ Verificado |
| **Dominio + SSL** | Dominio anual + certificado (Let's Encrypt gratis) | **US$1–2/mes** prorrateado | ⚠️ Estimado |
| **Soporte / mantenimiento humano** | Horas de alguien respondiendo incidentes, actualizando, agregando conectores | Variable — **no es un costo de infraestructura, es tiempo del proveedor** | — |

**Piso de costo operativo mensual por cliente (uso liviano, 1 canal, sin modo agente intensivo):** aproximadamente **US$25–50/mes** todo incluido (Claude + hosting + dominio), sin contar el tiempo de soporte humano.

**Piso de costo con uso agentic intenso o WhatsApp con volumen alto:** puede subir a **US$100–250/mes**.

> ⚠️ Todos los valores de este cuadro salvo el pricing de Anthropic y el de Telegram son **estimaciones de mercado**, no cotizaciones verificadas. Antes de firmar cualquier contrato, hay que confirmar: (1) precio vigente de OpenAI para transcripción, (2) tarifas actuales de Meta para WhatsApp Business API en el país del cliente, (3) cotización real del VPS/hosting elegido.

---

## 8. Precios sugeridos — mercado Chile / Argentina

**Advertencia sobre el tipo de cambio:** los valores en CLP están calculados a un tipo de cambio de referencia **≈ CLP 950 / USD** (agosto 2026, referencial). Los valores en ARS son especialmente frágiles por la volatilidad del peso argentino — se sugiere **cotizar en Argentina en USD o indexado a USD**, no en ARS fijo, para no perder margen por variación cambiaria entre la cotización y el cobro. Los valores en ARS de esta tabla usan **≈ ARS 1.200 / USD** solo como referencia ilustrativa y deben recalcularse al momento de cotizar.

### Opción C — Suscripción mensual (producto recomendado)

| Plan | Incluye | Precio USD/mes | Precio CLP/mes (ref.) | Precio ARS/mes (ref., cotizar en USD) |
|---|---|---|---|---|
| **Starter** | 1 canal (WhatsApp o Telegram), sin modo agente, hasta ~1.000 mensajes/mes | US$79–99 | ≈ CLP 75.000–95.000 | ≈ USD 79–99 (cotizar en dólares) |
| **Pro** | 2 canales, memoria + adjuntos + voz, modo agente acotado (solo lectura/tareas simples con aprobación) | US$179–249 | ≈ CLP 170.000–235.000 | ≈ USD 179–249 |
| **Enterprise** | 3 canales, modo agente completo, conectores MCP a medida, soporte prioritario, auditoría exportable | US$399–650+ (a medida) | ≈ CLP 380.000–620.000+ | ≈ USD 399–650+ |

Margen aproximado sobre costo operativo (§7): en el plan Starter, con un costo operativo real de ~US$25–50/mes, el margen bruto ronda **50–70%** antes de contar el tiempo de soporte humano. En Enterprise el margen porcentual sube porque el costo de infraestructura no escala linealmente con el precio.

### Opción B — Venta sin código (solo setup)

| Paquete | Incluye | Precio único USD | Precio único CLP (ref.) |
|---|---|---|---|
| Setup básico | 1 canal, configuración estándar, capacitación 1 hora | US$400–700 | ≈ CLP 380.000–665.000 |
| Setup con modo agente | + integración a servidor/máquina propia del cliente, tool policy a medida | US$900–1.800 | ≈ CLP 855.000–1.710.000 |

Normalmente se combina con un plan mensual de la Opción C para mantenimiento — el setup solo no sostiene el negocio a largo plazo.

### Opción A — Venta completa con código fuente

| Alcance | Precio único USD | Precio único CLP (ref.) |
|---|---|---|
| Licencia de código + instalación básica | US$3.500–6.000 | ≈ CLP 3.300.000–5.700.000 |
| + integración a medida (MCP a sistemas propios, modo agente configurado, capacitación extendida) | +US$1.500–4.000 | +≈ CLP 1.400.000–3.800.000 |

Este precio debe compensar la pérdida de la mensualidad recurrente futura: como referencia, US$4.500 equivale aproximadamente a 23–56 meses de un plan Starter/Pro — es el "valor de rescate" de renunciar al ingreso recurrente, y debería fijarse pensando en eso, no en el costo de desarrollo.

---

## 9. Proyección simple de ingresos (ejemplo ilustrativo)

Ejemplo con solo el modelo de suscripción (Opción C), mezcla de planes:

| Clientes | Mezcla (Starter/Pro/Enterprise) | Ingreso mensual bruto | Costo operativo estimado | Margen bruto aprox. |
|---|---|---|---|---|
| 5 | 3 Starter + 2 Pro | ≈ US$650 | ≈ US$200 | ≈ US$450 (69%) |
| 15 | 8 Starter + 5 Pro + 2 Enterprise | ≈ US$2.800 | ≈ US$700 | ≈ US$2.100 (75%) |
| 40 | 20 Starter + 15 Pro + 5 Enterprise | ≈ US$8.500 | ≈ US$2.000 | ≈ US$6.500 (76%) |

> Esto es una proyección **ilustrativa**, no una promesa de ventas. El costo operativo asume que varios clientes chicos comparten servidor (multi-tenant en la misma VPS hasta cierto volumen) — a partir de cierto tamaño hay que separar infraestructura por cliente o por tramo.

---

## 10. Consideraciones legales / comerciales antes de vender

- **Quién paga las APIs externas** debe quedar explícito en el contrato: en la Opción C normalmente va incluido en la mensualidad; en la Opción A/B normalmente lo paga el cliente directamente (con su propia cuenta de Anthropic/OpenAI/Meta).
- **Propiedad de los datos**: dejar claro en el contrato que las conversaciones y documentos del cliente son del cliente, no del proveedor — importante para pymes que van a mandar información sensible (facturas, contratos) por el bot.
- **SLA de disponibilidad** si se vende como suscripción — definir qué pasa si el servicio cae y por cuánto tiempo.
- **Modo agente = acceso real a la máquina/servidor del cliente**: esto requiere un acuerdo de responsabilidad claro sobre qué puede y no puede hacer el asistente sin aprobación explícita (la política de permisos del producto ya lo soporta técnicamente — falta el marco contractual que lo respalde).
- **Licencia de uso** (Opción A): definir si es exclusiva o no exclusiva, si el cliente puede revender, y si incluye actualizaciones futuras o no.

---

## 11. Cómo mantener este documento vivo

Antes de cotizar en firme a un cliente real:

1. Confirmar el pricing vigente de Anthropic (`shared/models.md` de la skill `claude-api`, o `platform.claude.com/docs/en/pricing`).
2. Confirmar el pricing vigente de transcripción de OpenAI.
3. Confirmar las tarifas vigentes de WhatsApp Business API de Meta para el país del cliente.
4. Actualizar el tipo de cambio CLP/ARS usado en los rangos de precio (especialmente ARS, por su volatilidad).
5. Ajustar los planes según el volumen real de mensajes que el cliente estime, no según los rangos genéricos de este documento.
