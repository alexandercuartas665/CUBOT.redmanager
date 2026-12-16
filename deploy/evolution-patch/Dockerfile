# Evolution API oficial 2.3.7 + aviso de vistas de estados (status-views.patch). Ver README.md.
# Solo reemplaza dist/: dependencias, migraciones y arranque son los de la imagen oficial.
FROM evoapicloud/evolution-api:v2.3.7 AS build
RUN apk add --no-cache git
COPY status-views.patch /tmp/status-views.patch
RUN git clone --depth 1 --branch 2.3.7 https://github.com/EvolutionAPI/evolution-api.git /tmp/evo \
 && cd /tmp/evo \
 && git apply --check /tmp/status-views.patch \
 && git apply /tmp/status-views.patch \
 && cp -r src tsconfig.json /evolution/
WORKDIR /evolution
RUN rm -rf dist && npm run build && grep -q "Vista de estado" dist/main.js

FROM evoapicloud/evolution-api:v2.3.7
COPY --from=build /evolution/dist /evolution/dist
