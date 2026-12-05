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
