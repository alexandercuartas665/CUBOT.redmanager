# API de perfilado de contactos con IA

Base: `https://red.cubot.com.co`
Autenticacion: header `X-Api-Token: <token>` (se genera en /cuenta/tokens-api). Todo queda filtrado
por la agencia (tenant) del token y auditado con el usuario dueno del token.

## Requisitos previos (en Lineas WhatsApp, solo Owner/Admin)

- "Permitir importar contactos del telefono": habilita leer la agenda (endpoint 1).
- "Permitir leer mensajes del telefono (perfilado IA)": habilita leer el historial de chats del
  telefono (source=telefono en los endpoints 4 y 5). Sin esto solo se leen los mensajes que CUBOT
  ya guardo en la bandeja (source=cubot).

## Flujo recomendado para la IA

1. `GET /api/contacts?onlyUnprofiled=true&take=50&skip=0` -> lote de contactos pendientes.
2. Por cada contacto: `GET /api/contacts/{id}/ai-context?messages=150`.
3. Analizar y enviar `POST /api/contacts/{id}/ai-profile`.
4. Repetir con el siguiente lote (el contacto perfilado ya no sale en onlyUnprofiled).

## Endpoints

### 1. Contactos de la agenda del telefono
`GET /api/whatsapp-lines/{lineId}/contacts`
-> `{ ok, contacts:[{ phone, name, profilePicUrl, inDirectory }], error }`
(lineId: `GET /api/whatsapp-lines`)

### 2. Importar contactos al directorio
`POST /api/contacts/import`
```json
{ "tag": "agenda-whatsapp", "items": [ { "phone": "573001234567", "name": "Ana" } ] }
```
-> `{ received, created, updated, unchanged, invalid }`

### 3. Listar contactos del directorio
`GET /api/contacts?q=&tag=&lifecycle=&take=100&skip=0&onlyUnprofiled=false&includeArchived=false`
Cada contacto trae `fieldValues` (perfil), `tags`, metricas de compra y `aiProfiledAt`.
Detalle con compras y productos: `GET /api/contacts/{id}`.

### 4. Mensajes con un contacto
`GET /api/contacts/{id}/messages?take=100&source=all|cubot|telefono`
```json
{ "contactId": "...", "phone": "573...", "name": "Ana", "storedCount": 12, "phoneCount": 40,
  "messages": [ { "source": "telefono", "direction": "in", "sentAt": "...", "type": "conversation",
                  "text": "Hola, el cafe me encanto", "lineName": "NEGOCIO_301..." } ],
  "phoneHistoryNote": null }
```
direction: `in` = lo escribio el contacto, `out` = lo envio la linea. Orden cronologico.

### 5. Contexto completo para perfilar (una sola llamada)
`GET /api/contacts/{id}/ai-context?messages=100&source=all`
-> `{ contact, fields:[{ key, label, section, type, options, description, currentValue }],
      products, recentOrders, conversation, guide }`

### 6. Aplicar el perfilado
`POST /api/contacts/{id}/ai-profile`
```json
{
  "fieldValues": { "meta_principal": "Bajar de peso", "sabores": "[\"Citricos\"]", "satisfaccion": "4" },
  "addTags": ["interes-peso"],
  "notesAppend": "Busca bajar de peso antes de diciembre. Prefiere hablar en la noche.",
  "onlyEmpty": true,
  "name": "Ana Perez",
  "city": "Medellin",
  "source": "Claude"
}
```
-> `{ ok, applied:[...], skippedExisting:[...], rejected:[{ key, value, reason }], contact }`

Reglas de validacion:
- Llaves desconocidas se rechazan (usar las de `fields`).
- Select: exactamente una de `options`. MultiSelect: arreglo JSON de opciones validas.
- Boolean: true|false. Rating: entero 1-5. Number/Currency: numero. Date: yyyy-MM-dd.
- `onlyEmpty=true` (default) no pisa valores existentes; los reporta en `skippedExisting`.
- `addTags` suma etiquetas (no borra). `notesAppend` agrega un bloque fechado a las notas.
- name/email/city/country solo se llenan si estan vacios.
- Marca `aiProfiledAt` en el contacto (se ve como "Perfilado IA" en la ficha).

Edicion manual completa (sin validacion, reemplaza etiquetas): `PUT /api/contacts/{id}/profile` y
`PATCH /api/contacts/{id}`.

## Privacidad (Ley 1581)

- No marcar consentimientos (acepta_whatsapp, acepta_email) salvo que el contacto lo diga explicito.
- Datos de salud son sensibles: registrar solo lo que el contacto conto, sin diagnosticar.
- El audit registra que campos cambiaron, nunca los valores ni el texto de los mensajes.

## Lectura paginada del historial del telefono (v0.8.3)

Solo lectura (no escribe nada ni marca `aiProfiledAt`). Tenant = el del token. Requiere linea
Evolution conectada con "Permitir leer mensajes del telefono". La fuente es el store de la
instancia Evolution (lo que WhatsApp sincronizo al vincular + lo recibido despues), no el telefono
en vivo.

### 7. Chats de la linea (para cruzar contra el directorio)
`GET /api/whatsapp-lines/{lineId}/chats?page=1&pageSize=500&kind=all|user|lid&onlyUnmatched=false`
```json
{ "ok": true, "lineId": "...", "total": 812, "page": 1, "pageSize": 500, "hasMore": true,
  "items": [ { "remoteJid": "573001234567@s.whatsapp.net", "kind": "user", "phone": "573001234567",
               "name": "Ana", "lastMessageAt": "...", "contactId": "..." },
             { "remoteJid": "12345678901234@lid", "kind": "lid", "phone": null, "name": "Pedro",
               "lastMessageAt": "...", "contactId": null } ],
  "error": null }
```
- Excluye grupos (@g.us), estados y canales. `kind=lid` = chats sin numero visible (privacidad
  de WhatsApp): no se pueden ligar a un contacto por telefono, pero se leen por `jid`.
- `contactId`: cruce por telefono exacto o por ultimos 10 digitos si son unicos.
- pageSize maximo 1000.

### 8. Historial paginado de un chat de la linea
`GET /api/whatsapp-lines/{lineId}/messages?jid=<remoteJid>&page=1&pageSize=200`
(o `phone=<digitos>` en lugar de `jid`)

### 9. Historial paginado de un contacto del directorio
`GET /api/contacts/{id}/phone-messages?line=<lineId>&page=1&pageSize=200`
(`line` es opcional si solo hay una linea con lectura habilitada; si hay varias responde 400 con
la lista `lines`).

Respuesta de 8 y 9:
```json
{ "ok": true, "contactId": "...", "lineId": "...", "lineName": "ALBERTO_3188678522",
  "remoteJid": "573001234567@s.whatsapp.net", "page": 1, "pageSize": 200,
  "totalCount": 734, "pages": 4, "hasMore": true,
  "window": { "from": "2026-11-02T...", "to": "2026-12-07T..." },
  "items": [ { "id": "3EB0...", "sentAt": "...", "direction": "in", "type": "conversation",
               "text": "Hola", "remoteJid": "573001234567@s.whatsapp.net" } ],
  "error": null }
```
- `page=1` = lo mas reciente; subir `page` va hacia atras. Dentro de cada pagina el orden es
  cronologico. Seguir mientras `hasMore=true`.
- `pageSize` maximo 500. `totalCount`/`pages` vienen del store de Evolution (null si no los informa).
- `id` = id del mensaje en WhatsApp: estable, sirve para deduplicar. Tambien viene en
  `GET /api/contacts/{id}/messages` y en `ai-context` (campo `id`).
- Chat sin mensajes: `items=[]`, `hasMore=false`, `ok=true` (no es error).
- Codigos: 401 token invalido; 404 linea/contacto inexistente; 400 parametros invalidos (jid de
  grupo, falta jid/phone, varias lineas sin `line`). Errores de negocio (lectura desactivada,
  linea desconectada, Evolution caido) responden 200 con `ok=false` y `error`.
- Sin rate limit en CUBOT; recomendado 1-2 requests concurrentes y pausa de ~1 s.

### Limites del historial
- Lo que no este en el store de Evolution no existe para la API. Al vincular el telefono por QR,
  WhatsApp solo entrega el historial reciente (en la practica ~3 meses) salvo que la instancia
  tenga `syncFullHistory` activo ANTES de escanear el QR.

### Chats @lid (v0.8.5)
WhatsApp mueve muchas conversaciones a un identificador de privacidad `...@lid`. Evolution guarda el
numero real en `key.remoteJidAlt` de los mensajes; CUBOT lo usa para:
- `/chats`: los chats `kind=lid` traen `phone` y `altJid` cuando se conoce, y por eso `contactId`.
- `/messages`, `ai-context`, `phone-messages` y `/whatsapp-lines/{id}/messages?phone=` leen el chat
  por numero Y sus chats @lid. La respuesta paginada trae `remoteJids` (chats leidos); las paginas
  van primero por el @lid (lo mas reciente) y luego por el numero.
- Un chat @lid sin `phone` (WhatsApp no informo el numero en su ultimo mensaje) se puede leer igual
  con `/whatsapp-lines/{id}/messages?jid=<lid>`, pero no se puede ligar a un contacto.
