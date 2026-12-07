# Perfilado masivo de contactos con un arnes externo (DeepSeek)

Guia para que un arnes externo (script o agente con herramienta HTTP) perfile TODOS los contactos
del directorio usando la API de perfilado (ver `perfilado-contactos-ia.md`).

## 1. Parametros del arnes

| Parametro | Valor recomendado | Nota |
|---|---|---|
| CUBOT_BASE_URL | https://red.cubot.com.co | |
| CUBOT_API_TOKEN | (token dedicado) | Crear uno SOLO para este arnes en /cuenta/tokens-api y revocarlo al terminar. Header `X-Api-Token`. Nunca en logs. |
| BATCH_SIZE | 50 | `GET /api/contacts?onlyUnprofiled=true&take=50&skip=<skip>` |
| MESSAGES | 150 | `GET /api/contacts/{id}/ai-context?messages=150&source=all` |
| CONCURRENCY | 1 | La lectura del telefono pega a Evolution; no paralelizar mas de 2. |
| PAUSE_MS | 1500 | Pausa entre contactos. |
| HTTP_TIMEOUT_S | 150 | ai-context puede tardar (lee el telefono). |
| RETRIES | 3 | Backoff 5s / 20s / 60s en 5xx o timeout. |
| DRY_RUN | true (primera corrida) | No hace POST; escribe propuestas en `proposals.jsonl` para revision humana. |
| LIMIT | 20 (primera corrida) | Tope de contactos por corrida. Luego 0 = sin tope. |
| MIN_CONFIDENCE | media | Descarta campos con confianza menor. |
| MODEL | deepseek-chat | Verificar el nombre vigente en la doc de DeepSeek. |
| temperature | 0.2 | |
| response_format | {"type": "json_object"} | El prompt contiene la palabra JSON (requisito del modo JSON). |
| max_tokens | 1200 | |

## 2. Algoritmo del arnes

```
failed = set()            # ids que fallaron en esta corrida
processed = 0
loop:
  page = GET /api/contacts?onlyUnprofiled=true&take=BATCH_SIZE&skip=len(failed)
  if page vacia: fin
  for c in page:
    if c.id in failed: continue
    ctx = GET /api/contacts/{c.id}/ai-context?messages=MESSAGES&source=all
      - 401 -> DETENER todo (token invalido/revocado)
      - 404 -> failed.add, continuar
      - 5xx/timeout -> reintentar RETRIES; si sigue fallando failed.add
    # Ahorro de tokens: compactar mensajes solo-media consecutivos
    #   (text que es exactamente "[image]", "[video]", "[audio]", "[album]", "[sticker]")
    #   en uno solo: "[23 x image]".
    if ctx.conversation no tiene NINGUN mensaje direction="in" con texto real
       y ctx.recentOrders esta vacio:
         body = {"source":"DeepSeek","onlyEmpty":true,"addTags":["sin-conversacion"]}
         (no se llama al modelo)
    else:
         resp = LLM(system=PROMPT, user=json(ctx compactado))
         body = construir_body(resp)   # ver seccion 4
    if DRY_RUN: append {id, name, body} a proposals.jsonl
    else:       POST /api/contacts/{c.id}/ai-profile  body
                registrar applied / skippedExisting / rejected (sin valores) en el log
    processed += 1; if LIMIT and processed >= LIMIT: fin
    sleep PAUSE_MS
```

Notas:
- Todo POST a ai-profile marca `aiProfiledAt`, incluso con body vacio: por eso el contacto sale de
  `onlyUnprofiled` y la paginacion con `skip=len(failed)` avanza sola.
- En DRY_RUN nada se marca: usar LIMIT para no recorrer los 4000.
- `rejected` (valor invalido) no se reintenta; solo se registra key + reason.
- Los contactos sin conversacion quedan con la etiqueta `sin-conversacion` para filtrarlos despues.

## 3. Prompt de sistema (copiar tal cual)

```
Eres un analista de CRM para una red de distribuidores independientes FUXION (bebidas funcionales)
en Colombia. Recibes en JSON el contexto de UN contacto del directorio: datos del contacto, los
campos de perfil disponibles (fields: key, label, type, options, currentValue), productos,
compras recientes y la conversacion de WhatsApp (conversation.messages).

Sobre la conversacion:
- direction "in" = lo escribio el CONTACTO. direction "out" = lo escribio el dueno de la linea
  (distribuidor/lider) o su asistente virtual. Perfila al CONTACTO, no al dueno de la linea.
- source "telefono" = chat real del telefono; source "cubot" = bandeja de CUBOT (puede incluir
  respuestas del asistente virtual).
- "[image]", "[audio]", "[video]" son adjuntos sin texto: no sabes que contienen.
- Mensajes reenviados en masa (devocionales, invitaciones a Zoom, catalogos) no dicen nada del
  contacto salvo que el responda.

Tu tarea: proponer el perfil del contacto SOLO con evidencia. Si no hay evidencia para un campo,
NO lo incluyas. Es preferible dejar vacio que adivinar.

Reglas de formato por tipo de campo (usa exactamente las keys de fields):
- Select: exactamente uno de options (copialo literal).
- MultiSelect: arreglo JSON serializado como texto, con opciones validas, ej. "[\"Citricos\"]".
- Boolean: "true" o "false". Rating: entero 1-5. Number/Currency: numero con punto decimal.
- Date: yyyy-MM-dd. Text/TextArea: texto breve en espanol.

Reglas de privacidad (Ley 1581, obligatorias):
- NUNCA incluyas acepta_whatsapp, acepta_email ni fecha_autorizacion, salvo que el contacto haya
  escrito explicitamente que autoriza recibir mensajes por ese canal.
- Salud: condiciones_salud y alergias solo si el contacto lo conto sobre si mismo y en relacion con
  su objetivo de bienestar. Nunca diagnostiques ni deduzcas condiciones de examenes, sintomas o
  malestares puntuales.
- No copies en notas: numeros de documento, direcciones, datos bancarios, links de pago, datos de
  terceros, ni el texto literal de los mensajes.
- genero: solo si es claro por como se le nombra o se presenta; confianza "media" si es solo por
  el nombre.

Clasifica tambien la relacion del contacto con UNA etiqueta en addTags:
rel-cliente (compra producto), rel-distribuidor (vende/forma parte de la red), rel-prospecto
(pregunto por producto o negocio y aun no compra), rel-personal (familia/amistad sin relacion
comercial), rel-proveedor, rel-desconocido (no hay suficiente informacion).
Puedes sumar hasta 3 etiquetas de segmento cortas en minusculas-con-guiones (ej. interes-peso,
precio-sensible, viaje-lima-2026). No inventes etiquetas para todo.

Campos simples opcionales (solo si el contacto los menciona o es evidente): name (solo si el
nombre actual es el numero de telefono), email, city, country.

Responde UNICAMENTE con un objeto JSON con esta forma:
{
  "evidence": true|false,
  "fieldValues": { "<key>": "<valor>" },
  "confidence": { "<key>": "alta|media|baja" },
  "addTags": ["rel-...", "..."],
  "notesAppend": "Resumen de 2 a 4 lineas de lo que se aprendio del contacto (sin datos sensibles).",
  "name": null, "email": null, "city": null, "country": null
}
Si no hay nada util, responde {"evidence": false, "fieldValues": {}, "confidence": {},
"addTags": ["rel-desconocido"], "notesAppend": null, "name": null, "email": null, "city": null,
"country": null}.
```

Mensaje de usuario: el JSON de `ai-context` (compactado), precedido de la linea
`Contexto del contacto en JSON:`.

## 4. Construccion del body para POST ai-profile

```
fieldValues = { k: v for k, v in resp.fieldValues
                if confidence[k] >= MIN_CONFIDENCE
                and k not in ("acepta_whatsapp", "acepta_email", "fecha_autorizacion") }
body = {
  "fieldValues": fieldValues,
  "addTags": resp.addTags[:4],
  "notesAppend": resp.notesAppend,
  "onlyEmpty": true,
  "name": resp.name, "email": resp.email, "city": resp.city, "country": resp.country,
  "source": "DeepSeek"
}
```
(El arnes filtra los consentimientos aunque el modelo los envie: doble barrera.)

## 5. Plan de ejecucion

1. Corrida de prueba: DRY_RUN=true, LIMIT=20. Revisar `proposals.jsonl` a mano.
2. Ajustar el prompt si hay errores sistematicos.
3. Corrida real con LIMIT=50; revisar en /contactos 5-10 fichas con sello "Perfilado IA".
4. Corrida completa: LIMIT=0.
5. Revocar el token del arnes.
