# Evolution con vistas de estados

El Estudio publica estados con cualquier Evolution 2.3.7. Para CONTAR quien los vio hacen falta dos cosas:

1. Confirmaciones de lectura activas en el WhatsApp del telefono de la linea
   (Ajustes > Privacidad > Confirmaciones de lectura). Si estan apagadas, WhatsApp no informa vistas.
   Tampoco se cuenta a quien las tenga apagadas en su propio telefono.
2. Esta version de Evolution. La 2.3.7 oficial recibe el aviso de vista pero no lo envia por webhook.
   `status-views.patch` agrega ese envio (evento MESSAGES_UPDATE con `statusView: true`).

## Contenido

- `status-views.patch`: cambio sobre el tag 2.3.7 de EvolutionAPI/evolution-api (un solo archivo).
- `Dockerfile`: parte de la imagen oficial `evoapicloud/evolution-api:v2.3.7` y solo reemplaza `dist/`.
  Dependencias, migraciones y arranque son los oficiales.

## Antes de cambiar el servicio en Railway

- Confirmar la version actual: `GET https://<evolution>/` responde `version`. Este parche es para 2.3.7.
  Si corre otra version, NO desplegar sin revisar: cambiaria de version y podria migrar la base.
- Sacar copia de la base de datos de Evolution.
- Anotar la imagen actual, para poder volver.
- Si las sesiones se guardan en disco y no en la base, confirmar que el volumen esta en
  `/evolution/instances`.

## Despliegue

1. En el servicio Evolution de Railway, cambiar el origen a este repositorio, con
   Root Directory `deploy/evolution-patch`. Railway construye el `Dockerfile`.
2. Conservar las mismas variables, el dominio, el puerto y el volumen.
3. Al arrancar, revisar que `GET /` responda 2.3.7 y que las lineas sigan conectadas.
4. Publicar un estado desde el Estudio. Al publicar, CUBOT suscribe la linea a MESSAGES_UPDATE.
5. Abrir ese estado desde otro telefono con confirmaciones de lectura activas y ver la columna Vistas.

Para volver atras: poner de nuevo la imagen anterior. No hay cambios de base de datos.

## Prueba local

    docker build -t cubot-evolution:2.3.7-vistas deploy/evolution-patch
