using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CubotRedManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EstudioContenido : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "marketing_assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    mime_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: true),
                    height = table.Column<int>(type: "integer", nullable: true),
                    descripcion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    etiquetas = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_assets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_campaigns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    objetivo = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    color = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: true),
                    fecha_inicio = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_fin = table.Column<DateOnly>(type: "date", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_campaigns", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_media_files",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    public_token = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    content_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_media_files", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_post_assets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_post_assets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_post_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    detalle = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    actor_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_post_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_posts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    texto = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    hashtags = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    enlace = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: true),
                    responsable_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    responsable_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    fecha_objetivo = table.Column<DateOnly>(type: "date", nullable: true),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    color_fondo = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: true),
                    publicado_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_posts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_publication_stats",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    publication_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vistas = table.Column<long>(type: "bigint", nullable: true),
                    alcance = table.Column<long>(type: "bigint", nullable: true),
                    me_gusta = table.Column<long>(type: "bigint", nullable: true),
                    comentarios = table.Column<long>(type: "bigint", nullable: true),
                    compartidos = table.Column<long>(type: "bigint", nullable: true),
                    guardados = table.Column<long>(type: "bigint", nullable: true),
                    actualizado_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    intento_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_publication_stats", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_publication_views",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    publication_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_message_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    viewer_jid = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    viewer_phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    visto_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_publication_views", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marketing_publications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    post_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    whats_app_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    social_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opciones_canal = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    formato = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    permalink = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    scheduled_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    texto_canal = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    ultimo_intento_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    publicada_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    partes_publicadas = table.Column<int>(type: "integer", nullable: false),
                    external_ids = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marketing_publications", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_assets_tenant_id_client_id",
                table: "marketing_assets",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_campaigns_tenant_id_client_id",
                table: "marketing_campaigns",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_media_files_public_token",
                table: "marketing_media_files",
                column: "public_token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_marketing_post_assets_asset_id",
                table: "marketing_post_assets",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_marketing_post_assets_tenant_id_post_id",
                table: "marketing_post_assets",
                columns: new[] { "tenant_id", "post_id" });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_post_events_tenant_id_post_id",
                table: "marketing_post_events",
                columns: new[] { "tenant_id", "post_id" });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_posts_tenant_id_client_id_status",
                table: "marketing_posts",
                columns: new[] { "tenant_id", "client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_publication_stats_publication_id",
                table: "marketing_publication_stats",
                column: "publication_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_marketing_publication_views_publication_id_viewer_jid",
                table: "marketing_publication_views",
                columns: new[] { "publication_id", "viewer_jid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_marketing_publications_status_scheduled_at_utc",
                table: "marketing_publications",
                columns: new[] { "status", "scheduled_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_marketing_publications_tenant_id_post_id",
                table: "marketing_publications",
                columns: new[] { "tenant_id", "post_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "marketing_assets");

            migrationBuilder.DropTable(
                name: "marketing_campaigns");

            migrationBuilder.DropTable(
                name: "marketing_media_files");

            migrationBuilder.DropTable(
                name: "marketing_post_assets");

            migrationBuilder.DropTable(
                name: "marketing_post_events");

            migrationBuilder.DropTable(
                name: "marketing_posts");

            migrationBuilder.DropTable(
                name: "marketing_publication_stats");

            migrationBuilder.DropTable(
                name: "marketing_publication_views");

            migrationBuilder.DropTable(
                name: "marketing_publications");
        }
    }
}
