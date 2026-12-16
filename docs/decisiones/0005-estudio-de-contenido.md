# ADR 0005 - Estudio de contenido (reemplaza el modulo 2.5 Calendario)

Fecha: 2026-12-13. Estado: aceptado.

## Contexto

CUBOT tenia un modulo 2.5 sencillo (`/calendario`): `Publication` + `PublicationTarget` +
`PublicationMedia` (binario en la BD), por Cliente, publicando solo en TikTok.

En ECOREX (repo ECOREX.tareas, `origin/main` v0.16.487, ADR-0217/0219/0227/0229 de ese repo) se construyo
un "Estudio de contenido" completo: biblioteca de medios, piezas en Kanban, campanas, calendario, cola de
publicacion con worker, canales (estado de WhatsApp, Facebook, Instagram, TikTok), ritmo humano, politica
de errores con pausa, revision de promesas de salud, vistas de estados y cifras de Meta. El dueno del
producto pidio traerlo a CUBOT.

## Decisiones (del dueno del producto, 2026-12-13)

1. **Reemplaza** el modulo 2.5 actual. Las publicaciones existentes se migran al nuevo modelo y el
   `/calendario` viejo se retira cuando el Estudio este probado.
2. **Todo pertenece a un Cliente (marca)**: campanas, biblioteca, piezas y conexiones llevan `ClientId`.
   El Operator solo ve los clientes asignados (UserClientLink), igual que el resto de CUBOT.
3. **Canales de la primera entrega**: estados de WhatsApp (lineas Evolution), TikTok y Facebook/Instagram.

## Adaptaciones respecto a ECOREX

- Nombres de tablas `marketing_*` (snake_case) y enums como texto, como el resto de CUBOT.
- CUBOT no tenia `ISoftDeletable`/`IVersioned`: se agregan en `Domain/Common`. El DbContext suma
  `DeletedAt == null` al filtro global del tenant y sube `Version` (`IsConcurrencyToken`) en cada update.
- En Blazor Server el DbContext vive todo el circuito: las operaciones de escritura del Estudio llaman
  `IApplicationDbContext.ClearTracking()` antes de leer, para no editar una copia rastreada vieja.
- CUBOT no tiene gestor de archivos: los binarios van a una tabla propia `marketing_media_files` (bytea),
  separada de los metadatos para que listar no cargue binarios, detras de un servicio para poder moverlos
  a un volumen u objeto (S3/R2) despues sin tocar el resto. Tope por archivo: 100 MB.
- TikTok reutiliza las cuentas ya conectadas en Cuentas sociales (`SocialAccount`, red `tiktok`) en vez de
  la tabla `MarketingTikTokConnection` de ECOREX. Los controles de ritmo/pausa por cuenta se agregan aparte.
  `MarketingPublication.SocialAccountId` apunta a la cuenta del canal (TikTok y, en la ola 4, las paginas
  de Facebook/Instagram, que tambien se registraran como `SocialAccount` del Cliente).
- Meta (Facebook/Instagram) es nuevo en CUBOT: app de la plataforma (`/admin`, PlatformOperator) y
  conexion de paginas por Cliente, con tokens cifrados (ISecretProtector), nunca en logs.
- La consola es la app Web (Blazor Server); no hay app SuperAdmin aparte (ADR 0003).

## Olas de construccion

1. Dominio + migracion, biblioteca (subida, URL privada y URL publica `/mk/`), campanas, piezas y Kanban.
2. Cola + worker + canal estado de WhatsApp (+ vistas), calendario, pestana Publicaciones; migracion de
   las publicaciones viejas y retiro de `/calendario`.
3. Canal TikTok sobre `SocialAccount`.
4. App de Meta, conexion de paginas, Facebook e Instagram, ritmo, politica de errores, revision de salud.
5. Cifras de Facebook/Instagram y API para agentes de IA.

## Rutas (ola 1)

- `/estudio`: pestanas Piezas (Kanban), Biblioteca y Campanas, con selector de Cliente.
- `/estudio/medio/{fileId}`: binario con sesion (tenant), con rangos para video.
- `/mk/{token}{ext}`: binario publico para que los canales lo descarguen. `token` es aleatorio
  (`MarketingMediaFile.PublicToken`), distinto del Id, y no revela tenant ni cliente.

## Estados de WhatsApp y vistas (ola 2, parte 1)

- `MarketingPublishWorker` barre la cola cada minuto, por tenant. Cada parte publicada se guarda al salir:
  un reintento sigue donde quedo. Una publicacion colgada 45 min pasa a Fallida y no se reintenta sola,
  porque pudo haber salido.
- La misma pieza no se publica dos veces por el mismo canal y linea a menos de 45 min de otra que siga en cola
  o enviandose (tambien al reintentar). Otra linea, otro dia o repetirla ya publicada si se permite.
- Solo lineas Evolution. El medio viaja por URL publica https (`/mk/`).
- Audiencia: si la linea permite importar contactos (`AllowContactImport`) se arma la lista con ellos; si
  no, se pide a Evolution `allContacts` y CUBOT no lee la agenda.
- Vistas: llegan por el webhook `messages.update`, una por persona y publicacion. Requieren confirmaciones
  de lectura activas en el telefono de la linea Y la imagen de `deploy/evolution-patch`, porque Evolution
  2.3.7 de serie descarta ese aviso.
- Pendiente de la ola 2: vista calendario, migrar las publicaciones viejas y retirar `/calendario`.

## Consecuencias

- Un solo lugar para publicar; el modelo viejo queda solo hasta migrar.
- Guardar videos en la BD es aceptable para el piloto; si el volumen crece se mueve a almacenamiento de
  objetos (el servicio de medios lo aisla).
- Facebook/Instagram con cuentas de clientes externos requiere App Review y verificacion del negocio en
  Meta (semanas); mientras tanto solo funciona con cuentas con rol en la app.
