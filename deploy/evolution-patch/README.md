# Evolution con vistas de estados

El Estudio publica estados con cualquier Evolution 2.3.7. Para CONTAR quien los vio hacen falta dos cosas:

1. Confirmaciones de lectura activas en el WhatsApp del telefono de la linea
   (Ajustes > Privacidad > Confirmaciones de lectura). Si estan apagadas, WhatsApp no informa vistas.
   Tampoco se cuenta a quien las tenga apagadas en su propio telefono.
2. Esta version de Evolution. La 2.3.7 oficial recibe el aviso de vista pero no lo envia por webhook.
   `status-views.patch` agrega ese envio (evento MESSAGES_UPDATE con `statusView: true`).

   El aviso se lee del nodo crudo (`CB:receipt`): con `readStatus` apagado, Evolution descarta los acuses de
   estados antes de sus propios eventos. Asi no hay que encender `readStatus`, que traeria a Evolution los
   estados de todos los contactos.

El parche tambien corrige la difusion de videos e imagenes. Evolution manda el estado en lotes de 10 contactos y
la 2.3.7 oficial descargaba y subia el medio en CADA lote: un video de 3 MB a mas de 4.300 contactos fueron 437 descargas
(1,3 GB). Ahora el primer lote lo sube y los demas reutilizan esa subida (`mediaCache` de Baileys).

## Contenido

- `status-views.patch`: cambio sobre el tag 2.3.7 de EvolutionAPI/evolution-api (un solo archivo).
- `Dockerfile`: parte de la imagen oficial `evoapicloud/evolution-api:v2.3.7` y solo reemplaza `dist/`.
  Dependencias, migraciones y arranque son los oficiales.

## Antes de cambiar el servicio en Railway

- Confirmar la version actual: `GET https://<evolution>/` responde `version`. Este parche es para 2.3.7.
  Si corre otra version, NO desplegar sin revisar: cambiaria de version y podria migrar la base.
- Sacar copia de la base de datos de Evolution.
- Anotar la imagen actual, para poder volver.
- Hacerlo en una hora tranquila: el servidor `evolution-api` vive en el proyecto Railway CUBOT.crm y lo
  que este conectado a el (CUBOT.crm incluido) se corta mientras reinicia.
- Claves de sesion: las credenciales de cada linea se guardan en la base, pero las claves de cifrado van a
  Redis solo si `CACHE_REDIS_ENABLED=true`. Si no, quedan en `/evolution/instances`, dentro del contenedor,
  y CUALQUIER redespliegue las borra. El 2026-12-16 el servicio no tenia volumen. Sin Redis, montar un
  volumen en `/evolution/instances`, y contar con que alguna linea pida escanear el QR de nuevo.

## Despliegue

1. En el servicio Evolution de Railway, cambiar el origen a este repositorio, con
   Root Directory `deploy/evolution-patch`. Railway construye el `Dockerfile`.
   En Watch Paths poner `/deploy/evolution-patch/**`: sin eso, cada deploy de CUBOT reinicia Evolution.
2. Conservar las mismas variables, el dominio, el puerto y el volumen.
3. Al arrancar, revisar que `GET /` responda 2.3.7 y que las lineas sigan conectadas.
4. Publicar un estado desde el Estudio. Al publicar, CUBOT suscribe la linea a MESSAGES_UPDATE.
5. Abrir ese estado desde otro telefono con confirmaciones de lectura activas y ver la columna Vistas.

Para volver atras: poner de nuevo la imagen anterior. No hay cambios de base de datos.

## Estado en produccion (2026-12-16)

- Desplegado con `railway up` sobre `evolution-api` (despliegue 1bd7caa1, parche con `CB:receipt`), sin cambiar el origen del servicio,
  que sigue apuntando a la imagen oficial. Por eso NO usar "Upgrade" ni redesplegar desde el origen: volveria
  la imagen sin parche. Redesplegar el despliegue actual si lo conserva.
- Volumen `evolution-api-volume` montado en `/evolution/instances`.
- La 2.3.8 tampoco envia las vistas de estados (revisado en el codigo).

Para repetir el despliegue, desde una carpeta con solo `Dockerfile` y `status-views.patch`:

    railway up --detach -p <proyecto CUBOT.crm> -e production -s evolution-api

## Prueba local

    docker build -t cubot-evolution:2.3.7-vistas deploy/evolution-patch
