using System.Linq.Expressions;
using CubotRedManager.Application.Abstractions;
// IApplicationDbContext vive en Application.Abstractions (incluido arriba).
using CubotRedManager.Domain.Common;
using CubotRedManager.Domain.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Infrastructure.Persistence;

/// <summary>
/// DbContext principal. Aplica:
/// - snake_case (via UseSnakeCaseNamingConvention en el registro de DI).
/// - filtro global por tenant en toda entidad ITenantScoped.
/// - auditoria automatica de CreatedAt/UpdatedAt.
/// </summary>
public class CubotRedManagerDbContext : DbContext, IApplicationDbContext, IDataProtectionKeyContext
{
    private readonly ITenantProvider _tenantProvider;

    public CubotRedManagerDbContext(
        DbContextOptions<CubotRedManagerDbContext> options,
        ITenantProvider tenantProvider)
        : base(options)
    {
        _tenantProvider = tenantProvider;
    }

    // Llaves de DataProtection (tabla data_protection_keys via snake_case). Compartidas por
    // Web y SuperAdmin (mismo ApplicationName) para que la cookie sea valida en ambos hosts.
    // NO se expone en IApplicationDbContext: es plomeria de infraestructura, no dominio.
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    // Globales
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<PlatformUser> PlatformUsers => Set<PlatformUser>();
    public DbSet<AiProviderConfig> AiProviderConfigs => Set<AiProviderConfig>();
    public DbSet<EvolutionMasterConfig> EvolutionMasterConfigs => Set<EvolutionMasterConfig>();
    public DbSet<SaasPlan> SaasPlans => Set<SaasPlan>();
    public DbSet<SaasPlanLimit> SaasPlanLimits => Set<SaasPlanLimit>();
    public DbSet<WompiMasterConfig> WompiMasterConfigs => Set<WompiMasterConfig>();
    public DbSet<WompiWebhookEvent> WompiWebhookEvents => Set<WompiWebhookEvent>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();
    public DbSet<TenantPayment> TenantPayments => Set<TenantPayment>();
    public DbSet<SuperAdminAuditLog> SuperAdminAuditLogs => Set<SuperAdminAuditLog>();
    public DbSet<SocialNetwork> SocialNetworks => Set<SocialNetwork>();

    // Tenant-scoped
    public DbSet<TenantUser> TenantUsers => Set<TenantUser>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<UserClientLink> UserClientLinks => Set<UserClientLink>();
    public DbSet<SocialAccount> SocialAccounts => Set<SocialAccount>();
    public DbSet<TikTokAppConfig> TikTokAppConfigs => Set<TikTokAppConfig>();
    public DbSet<TikTokVideo> TikTokVideos => Set<TikTokVideo>();
    public DbSet<TokenRefreshLog> TokenRefreshLogs => Set<TokenRefreshLog>();
    public DbSet<AutoReplyConfig> AutoReplyConfigs => Set<AutoReplyConfig>();
    public DbSet<AutoReplyTemplate> AutoReplyTemplates => Set<AutoReplyTemplate>();
    public DbSet<AutoReplyJobLog> AutoReplyJobLogs => Set<AutoReplyJobLog>();
    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
    public DbSet<TaskBoard> TaskBoards => Set<TaskBoard>();
    public DbSet<TaskBoardColumn> TaskBoardColumns => Set<TaskBoardColumn>();
    public DbSet<TaskCard> TaskCards => Set<TaskCard>();
    public DbSet<TaskCardAssignment> TaskCardAssignments => Set<TaskCardAssignment>();
    public DbSet<TaskCardTag> TaskCardTags => Set<TaskCardTag>();
    public DbSet<TaskCardTagAssignment> TaskCardTagAssignments => Set<TaskCardTagAssignment>();
    public DbSet<TaskCardChecklistItem> TaskCardChecklistItems => Set<TaskCardChecklistItem>();
    public DbSet<TaskCardActivity> TaskCardActivities => Set<TaskCardActivity>();
    public DbSet<TaskCardAttachment> TaskCardAttachments => Set<TaskCardAttachment>();
    public DbSet<Publication> Publications => Set<Publication>();
    public DbSet<MarketingCampaign> MarketingCampaigns => Set<MarketingCampaign>();
    public DbSet<MarketingMediaFile> MarketingMediaFiles => Set<MarketingMediaFile>();
    public DbSet<MarketingAsset> MarketingAssets => Set<MarketingAsset>();
    public DbSet<MarketingPost> MarketingPosts => Set<MarketingPost>();
    public DbSet<MarketingPostAsset> MarketingPostAssets => Set<MarketingPostAsset>();
    public DbSet<MarketingPublication> MarketingPublications => Set<MarketingPublication>();
    public DbSet<MarketingPublicationView> MarketingPublicationViews => Set<MarketingPublicationView>();
    public DbSet<MarketingPublicationStats> MarketingPublicationStats => Set<MarketingPublicationStats>();
    public DbSet<MarketingPostEvent> MarketingPostEvents => Set<MarketingPostEvent>();
    public DbSet<PublicationTarget> PublicationTargets => Set<PublicationTarget>();
    public DbSet<PublicationMedia> PublicationMedias => Set<PublicationMedia>();
    public DbSet<Pipeline> Pipelines => Set<Pipeline>();
    public DbSet<PipelineStage> PipelineStages => Set<PipelineStage>();
    public DbSet<PipelineFieldDefinition> PipelineFieldDefinitions => Set<PipelineFieldDefinition>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadActivity> LeadActivities => Set<LeadActivity>();
    public DbSet<LeadNote> LeadNotes => Set<LeadNote>();
    public DbSet<LeadFile> LeadFiles => Set<LeadFile>();
    public DbSet<FollowUpTask> FollowUpTasks => Set<FollowUpTask>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<InboxReply> InboxReplies => Set<InboxReply>();
    public DbSet<MessageTemplate> MessageTemplates => Set<MessageTemplate>();

    // Contenedor de Datos (modelos dinamicos EAV).
    public DbSet<DataContainer> DataContainers => Set<DataContainer>();
    public DbSet<DataContainerColumn> DataContainerColumns => Set<DataContainerColumn>();
    public DbSet<DataContainerRow> DataContainerRows => Set<DataContainerRow>();
    public DbSet<DataContainerCell> DataContainerCells => Set<DataContainerCell>();

    // IA (capa 3)
    public DbSet<AiAgent> AiAgents => Set<AiAgent>();
    public DbSet<AiAgentResource> AiAgentResources => Set<AiAgentResource>();
    public DbSet<AiAgentPrompt> AiAgentPrompts => Set<AiAgentPrompt>();
    public DbSet<AiAgentCacheField> AiAgentCacheFields => Set<AiAgentCacheField>();
    public DbSet<AiAgentCacheValue> AiAgentCacheValues => Set<AiAgentCacheValue>();
    public DbSet<AiAgentLineBinding> AiAgentLineBindings => Set<AiAgentLineBinding>();
    public DbSet<AiAgentRunLog> AiAgentRunLogs => Set<AiAgentRunLog>();
    public DbSet<AiAgentCacheLeadMapping> AiAgentCacheLeadMappings => Set<AiAgentCacheLeadMapping>();
    public DbSet<AiAgentNotificationTarget> AiAgentNotificationTargets => Set<AiAgentNotificationTarget>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();

    // WhatsApp / Evolution
    public DbSet<WhatsAppLine> WhatsAppLines => Set<WhatsAppLine>();
    public DbSet<WhatsAppTemplate> WhatsAppTemplates => Set<WhatsAppTemplate>();
    public DbSet<TenantEvolutionConfig> TenantEvolutionConfigs => Set<TenantEvolutionConfig>();
    public DbSet<TenantAlertConfig> TenantAlertConfigs => Set<TenantAlertConfig>();
    public DbSet<TenantBlockedNumber> TenantBlockedNumbers => Set<TenantBlockedNumber>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<ContactOrder> ContactOrders => Set<ContactOrder>();
    public DbSet<ContactFieldDefinition> ContactFieldDefinitions => Set<ContactFieldDefinition>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Enums como texto (no int).
        modelBuilder.Entity<Tenant>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<Tenant>().Property(x => x.Kind).HasConversion<string>();
        modelBuilder.Entity<PlatformUser>().Property(x => x.PlatformRole).HasConversion<string>();
        modelBuilder.Entity<PlatformUser>().Property(x => x.AuthProvider).HasConversion<string>();
        modelBuilder.Entity<TenantUser>().Property(x => x.TenantRole).HasConversion<string>();
        modelBuilder.Entity<TenantUser>().Property(x => x.Status).HasConversion<string>();

        // Enums como texto (IA / WhatsApp / Evolution).
        modelBuilder.Entity<AiProviderConfig>().Property(x => x.Provider).HasConversion<string>();
        modelBuilder.Entity<AiAgent>().Property(x => x.Provider).HasConversion<string>();
        modelBuilder.Entity<AiAgentResource>().Property(x => x.ResourceType).HasConversion<string>();
        modelBuilder.Entity<AiAgentResource>().Property(x => x.FileContent).HasColumnType("bytea");
        modelBuilder.Entity<AiAgentResource>().Property(x => x.FileMimeType).HasMaxLength(120);

        // API tokens: hash unico global (case-sensitive), index para lookup por prefijo/tenant.
        modelBuilder.Entity<ApiToken>().Property(x => x.Label).HasMaxLength(120).IsRequired();
        modelBuilder.Entity<ApiToken>().Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        modelBuilder.Entity<ApiToken>().Property(x => x.TokenPrefix).HasMaxLength(12).IsRequired();
        modelBuilder.Entity<ApiToken>().HasIndex(x => x.TokenHash).IsUnique();
        modelBuilder.Entity<ApiToken>().HasIndex(x => new { x.TenantId, x.UserId });

        // === Contactos (modulo PR L1+L2) ===
        modelBuilder.Entity<Contact>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Phone).HasMaxLength(40).IsRequired();
            b.Property(x => x.Email).HasMaxLength(200);
            b.Property(x => x.Country).HasMaxLength(80);
            b.Property(x => x.City).HasMaxLength(120);
            b.Property(x => x.LifetimeValue).HasColumnType("numeric(18,2)");
            b.Property(x => x.LifetimeValueCurrency).HasMaxLength(8);
            // Unique por (TenantId, Phone): un numero NO puede duplicarse como Contacto dentro
            // del mismo tenant. El hook del LeadMarkerProcessor (PR L4) usa esta llave para la
            // idempotencia: si el Lead nuevo trae un telefono que ya es Contacto, solo vincula.
            b.HasIndex(x => new { x.TenantId, x.Phone }).IsUnique();
            // Index por LeadId para resolver Contact desde la tarjeta del Kanban con un lookup.
            b.HasIndex(x => new { x.TenantId, x.LeadId });
            b.Property(x => x.FieldValuesJson).HasColumnType("jsonb");
            b.Property(x => x.Tags).HasMaxLength(1000);
        });
        modelBuilder.Entity<ContactFieldDefinition>(b =>
        {
            b.Property(x => x.Section).HasMaxLength(120).IsRequired();
            b.Property(x => x.FieldKey).HasMaxLength(80).IsRequired();
            b.Property(x => x.Label).HasMaxLength(200).IsRequired();
            b.Property(x => x.FieldType).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.Options).HasColumnType("text");
            b.Property(x => x.Description).HasColumnType("text");
            b.HasIndex(x => new { x.TenantId, x.FieldKey }).IsUnique();
        });
        modelBuilder.Entity<ContactOrder>(b =>
        {
            b.Property(x => x.TotalAmount).HasColumnType("numeric(18,2)");
            b.Property(x => x.Currency).HasMaxLength(8);
            b.Property(x => x.Channel).HasMaxLength(20).IsRequired();
            b.Property(x => x.ExternalRef).HasMaxLength(120);
            // Index principal para traer el historial de un Contacto ordenado por fecha.
            b.HasIndex(x => new { x.TenantId, x.ContactId, x.OrderedAt });
            // Index opcional por ExternalRef para idempotencia cuando se sincronice con FUXION
            // API (Fase 2): evita re-insertar la misma orden si el worker la re-trae.
            b.HasIndex(x => new { x.TenantId, x.ExternalRef });
        });
        modelBuilder.Entity<AiUsageLog>().Property(x => x.Provider).HasConversion<string>();
        modelBuilder.Entity<WhatsAppLine>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<EvolutionMasterConfig>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<SaasPlanLimit>().Property(x => x.EnforcementMode).HasConversion<string>();
        modelBuilder.Entity<SaasPlan>().HasMany(p => p.Limits).WithOne(l => l.Plan!).HasForeignKey(l => l.PlanId).OnDelete(DeleteBehavior.Cascade);

        // Wompi / suscripciones / pagos.
        modelBuilder.Entity<WompiMasterConfig>().Property(x => x.Environment).HasConversion<string>();
        modelBuilder.Entity<WompiMasterConfig>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<WompiWebhookEvent>().Property(x => x.ProcessingStatus).HasConversion<string>();
        modelBuilder.Entity<WompiWebhookEvent>().HasIndex(x => x.ProviderEventId).IsUnique();
        modelBuilder.Entity<TenantSubscription>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<TenantSubscription>().Property(x => x.BillingFrequency).HasConversion<string>();
        modelBuilder.Entity<TenantPayment>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<TenantPayment>().Property(x => x.Amount).HasColumnType("numeric(14,2)");

        // Redes y cuentas sociales (Modulo 2.2/2.3).
        modelBuilder.Entity<SocialNetwork>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<SocialAccount>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<SocialAccount>().Property(x => x.OAuthFlavor).HasConversion<string>();
        modelBuilder.Entity<SocialAccount>()
            .HasIndex(x => new { x.TenantId, x.ClientId, x.NetworkCode, x.ExternalId }).IsUnique();
        // App de TikTok: singleton de plataforma (una sola fila para todo el SaaS). El servicio
        // garantiza que solo exista una via First-or-create; no aplica indice por tenant.

        // Log de intentos de refresh (diagnostico por cuenta). Indice por (cuenta, fecha DESC)
        // para la vista historica del detalle. Cascade delete al borrar la cuenta.
        modelBuilder.Entity<TokenRefreshLog>().HasIndex(x => new { x.SocialAccountId, x.AttemptedAt });
        modelBuilder.Entity<TokenRefreshLog>()
            .HasOne(x => x.SocialAccount).WithMany().HasForeignKey(x => x.SocialAccountId)
            .OnDelete(DeleteBehavior.Cascade);
        // Videos TikTok: idempotencia por cuenta + external_id (Modulo 2.4 Sync).
        modelBuilder.Entity<TikTokVideo>().HasIndex(x => new { x.TenantId, x.SocialAccountId, x.ExternalId }).IsUnique();
        modelBuilder.Entity<TikTokVideo>().HasIndex(x => new { x.SocialAccountId, x.PublishedAt });

        // Autorespuesta (Modulo 2.11): una config por cuenta social.
        modelBuilder.Entity<AutoReplyConfig>().HasIndex(x => x.SocialAccountId).IsUnique();
        modelBuilder.Entity<AutoReplyConfig>().Property(x => x.Mode).HasConversion<string>();
        modelBuilder.Entity<AutoReplyConfig>().Property(x => x.Frequency).HasConversion<string>();
        modelBuilder.Entity<AutoReplyConfig>().Property(x => x.SummaryTargetType).HasConversion<string>();
        modelBuilder.Entity<AutoReplyConfig>().HasMany(c => c.Templates).WithOne(t => t.Config!).HasForeignKey(t => t.ConfigId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<AutoReplyTemplate>().HasIndex(x => new { x.ConfigId, x.SortOrder });
        modelBuilder.Entity<AutoReplyJobLog>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<AutoReplyJobLog>().HasIndex(x => new { x.SocialAccountId, x.StartedAt });

        // Automatizaciones.
        modelBuilder.Entity<AutomationRule>().Property(x => x.Trigger).HasConversion<string>();
        modelBuilder.Entity<AutomationRule>().Property(x => x.Action).HasConversion<string>();
        modelBuilder.Entity<AutomationRule>().HasIndex(x => new { x.TenantId, x.IsActive });

        // ---- Modulo Tableros (Kanban) - portado verbatim desde travels ----

        modelBuilder.Entity<TaskBoard>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.Description).HasMaxLength(2000);
            b.Property(x => x.Color).HasMaxLength(20);
            b.HasIndex(x => new { x.TenantId, x.SortOrder });
        });

        modelBuilder.Entity<TaskBoardColumn>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(120).IsRequired();
            b.Property(x => x.Color).HasMaxLength(20);
            b.HasOne(x => x.Board).WithMany().HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.BoardId, x.SortOrder });
        });

        modelBuilder.Entity<TaskCard>(b =>
        {
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Description).HasColumnType("text");
            b.HasOne(x => x.Board).WithMany().HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Column).WithMany().HasForeignKey(x => x.ColumnId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.BoardId, x.ColumnId, x.SortOrder });
            b.HasIndex(x => new { x.TenantId, x.IsArchived });
        });

        modelBuilder.Entity<TaskCardAssignment>(b =>
        {
            b.HasOne(x => x.TaskCard).WithMany().HasForeignKey(x => x.TaskCardId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.TenantUser).WithMany().HasForeignKey(x => x.TenantUserId).OnDelete(DeleteBehavior.Cascade);
            // Un usuario no se asigna dos veces a la misma tarjeta.
            b.HasIndex(x => new { x.TaskCardId, x.TenantUserId }).IsUnique();
        });

        modelBuilder.Entity<TaskCardTag>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(80).IsRequired();
            b.Property(x => x.Color).HasMaxLength(20);
            b.HasOne(x => x.Board).WithMany().HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Cascade);
            // El nombre de etiqueta es unico por tablero.
            b.HasIndex(x => new { x.BoardId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<TaskCardTagAssignment>(b =>
        {
            b.HasOne(x => x.TaskCard).WithMany().HasForeignKey(x => x.TaskCardId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TaskCardId, x.TagId }).IsUnique();
        });

        modelBuilder.Entity<TaskCardChecklistItem>(b =>
        {
            b.Property(x => x.Text).HasMaxLength(500).IsRequired();
            b.HasOne(x => x.TaskCard).WithMany().HasForeignKey(x => x.TaskCardId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TaskCardId, x.SortOrder });
        });

        modelBuilder.Entity<TaskCardActivity>(b =>
        {
            b.Property(x => x.ActorName).HasMaxLength(200).IsRequired();
            b.Property(x => x.Text).HasColumnType("text").IsRequired();
            b.HasOne(x => x.TaskCard).WithMany().HasForeignKey(x => x.TaskCardId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TaskCardId, x.CreatedAt });
        });

        modelBuilder.Entity<TaskCardAttachment>(b =>
        {
            b.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            b.Property(x => x.Url).HasMaxLength(500).IsRequired();
            b.Property(x => x.MimeType).HasMaxLength(120);
            b.Property(x => x.UploadedByName).HasMaxLength(200);
            b.HasOne(x => x.TaskCard).WithMany().HasForeignKey(x => x.TaskCardId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TaskCardId, x.CreatedAt });
        });

        // Calendario / publicaciones (Modulo 2.5).
        modelBuilder.Entity<Publication>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<Publication>().HasMany(p => p.Targets).WithOne(t => t.Publication!).HasForeignKey(t => t.PublicationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Publication>().HasMany(p => p.Media).WithOne(m => m.Publication!).HasForeignKey(m => m.PublicationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<PublicationTarget>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<Publication>().HasIndex(x => new { x.TenantId, x.ScheduledAt });
        // PublicationMedia: bytea + limites. El indice por publication_id acelera el executor.
        modelBuilder.Entity<PublicationMedia>(b =>
        {
            b.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            b.Property(x => x.MimeType).HasMaxLength(120).IsRequired();
            b.Property(x => x.Content).IsRequired();
            b.HasIndex(x => new { x.PublicationId, x.SortOrder });
        });

        // Pipelines + Leads + Fields + Notes + Files + Activities + FollowUps.
        // (ADR: multi-pipeline por tenant — Pipeline agrupa Stages, Lead vive en un Pipeline
        //  via Stage; PipelineId se desnormaliza en Lead para evitar joins frecuentes.)
        modelBuilder.Entity<Pipeline>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(120).IsRequired();
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
            b.HasMany(x => x.Stages).WithOne(s => s.Pipeline!).HasForeignKey(s => s.PipelineId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PipelineStage>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(120).IsRequired();
            b.HasIndex(x => new { x.PipelineId, x.SortOrder });
        });
        modelBuilder.Entity<PipelineFieldDefinition>(b =>
        {
            b.Property(x => x.FieldKey).HasMaxLength(80).IsRequired();
            b.Property(x => x.Label).HasMaxLength(200).IsRequired();
            b.Property(x => x.FieldType).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.Options).HasColumnType("text");
            b.Property(x => x.Description).HasColumnType("text");
            b.Property(x => x.TotalSourceKeys).HasMaxLength(500);
            b.Property(x => x.RepeatWithFieldKey).HasMaxLength(80);
            b.HasOne(x => x.Stage).WithMany().HasForeignKey(x => x.StageId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.StageId, x.FieldKey }).IsUnique();
            b.HasIndex(x => new { x.StageId, x.SortOrder });
        });
        modelBuilder.Entity<Lead>(b =>
        {
            b.Property(x => x.ContactName).HasMaxLength(200).IsRequired();
            b.Property(x => x.ContactPhone).HasMaxLength(40);
            b.Property(x => x.Topic).HasMaxLength(500);
            b.Property(x => x.Currency).HasMaxLength(10);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.LossReason).HasMaxLength(500);
            b.Property(x => x.FieldValuesJson).HasColumnType("jsonb");
            b.Property(x => x.ArchiveReason).HasMaxLength(200);
            b.Property(x => x.ArchiveNote).HasColumnType("text");
            b.Property(x => x.ArchivedByName).HasMaxLength(200);
            // FK a Stage SIN cascade: borrar un stage con leads debe fallar (requiere mover primero).
            b.HasOne(x => x.Stage).WithMany().HasForeignKey(x => x.StageId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Pipeline).WithMany().HasForeignKey(x => x.PipelineId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.PipelineId, x.ArchivedAt });
            b.HasIndex(x => x.StageId);
            b.HasIndex(x => x.AssignedToTenantUserId);
        });
        modelBuilder.Entity<LeadActivity>(b =>
        {
            b.Property(x => x.ActivityType).HasMaxLength(60).IsRequired();
            b.Property(x => x.Description).HasColumnType("text");
            b.HasOne(x => x.Lead).WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.LeadId, x.CreatedAt });
        });
        modelBuilder.Entity<LeadNote>(b =>
        {
            b.Property(x => x.Content).HasColumnType("text").IsRequired();
            b.Property(x => x.Color).HasMaxLength(20).IsRequired();
            b.HasOne(x => x.Lead).WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.LeadId, x.CreatedAt });
        });
        modelBuilder.Entity<LeadFile>(b =>
        {
            b.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            b.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
            b.Property(x => x.Content).IsRequired();
            b.HasOne(x => x.Lead).WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.LeadId, x.CreatedAt });
        });
        modelBuilder.Entity<FollowUpTask>(b =>
        {
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Notes).HasColumnType("text");
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.HasOne(x => x.Lead).WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.Status, x.DueAt });
        });

        // Bandeja unificada (Modulo 2.6).
        modelBuilder.Entity<InboxMessage>().Property(x => x.Type).HasConversion<string>();
        modelBuilder.Entity<InboxMessage>().Property(x => x.Status).HasConversion<string>();
        modelBuilder.Entity<InboxMessage>().Property(x => x.PipelineStage).HasConversion<string>();
        modelBuilder.Entity<InboxMessage>().HasIndex(x => new { x.TenantId, x.PipelineStage });
        modelBuilder.Entity<InboxMessage>().HasIndex(x => new { x.NetworkCode, x.ExternalId }).IsUnique();
        modelBuilder.Entity<InboxMessage>().HasMany(m => m.Replies).WithOne(r => r.Message!).HasForeignKey(r => r.InboxMessageId).OnDelete(DeleteBehavior.Cascade);

        // Plantillas de mensajes reutilizables (Configuracion / Plantillas).
        modelBuilder.Entity<MessageTemplate>().HasIndex(x => new { x.TenantId, x.Name });

        // Contenedor de Datos (modelos dinamicos EAV).
        modelBuilder.Entity<DataContainer>().HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        modelBuilder.Entity<DataContainerColumn>().Property(x => x.Type).HasConversion<string>();
        modelBuilder.Entity<DataContainerColumn>().HasIndex(x => new { x.ContainerId, x.Name }).IsUnique();
        modelBuilder.Entity<DataContainerColumn>()
            .HasOne(c => c.Container)
            .WithMany(c => c.Columns)
            .HasForeignKey(c => c.ContainerId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<DataContainerRow>()
            .HasOne(r => r.Container)
            .WithMany(c => c.Rows)
            .HasForeignKey(r => r.ContainerId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<DataContainerRow>().HasIndex(x => new { x.ContainerId, x.CreatedAt });
        modelBuilder.Entity<DataContainerCell>().HasIndex(x => new { x.RowId, x.ColumnId }).IsUnique();
        modelBuilder.Entity<DataContainerCell>()
            .HasOne(c => c.Row)
            .WithMany(r => r.Cells)
            .HasForeignKey(c => c.RowId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<DataContainerCell>()
            .HasOne(c => c.Column)
            .WithMany()
            .HasForeignKey(c => c.ColumnId)
            .OnDelete(DeleteBehavior.Cascade);

        // Auditoria global.
        modelBuilder.Entity<SuperAdminAuditLog>().Property(x => x.ActorType).HasConversion<string>();
        modelBuilder.Entity<SuperAdminAuditLog>().Property(x => x.PreviousValue).HasColumnType("jsonb");
        modelBuilder.Entity<SuperAdminAuditLog>().Property(x => x.NewValue).HasColumnType("jsonb");
        modelBuilder.Entity<SuperAdminAuditLog>().HasIndex(x => x.CreatedAt);

        // IA: indices y unicidad.
        modelBuilder.Entity<AiProviderConfig>().HasIndex(x => x.Provider).IsUnique();
        modelBuilder.Entity<AiAgent>().HasIndex(x => new { x.TenantId, x.SortOrder });
        modelBuilder.Entity<AiAgentCacheField>().HasIndex(x => new { x.AgentId, x.FieldKey }).IsUnique();
        modelBuilder.Entity<AiAgentCacheValue>().HasIndex(x => new { x.AgentId, x.SessionId, x.FieldKey }).IsUnique();

        // AiAgentLineBinding: vincula agentes a lineas WhatsApp. Una linea solo puede tener
        // UN binding activo (IsConnected=true) a la vez -> unique filtered index. Los bindings
        // inactivos se mantienen como historial. Cascade delete si se elimina agente o linea.
        modelBuilder.Entity<AiAgentLineBinding>(b =>
        {
            b.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.WhatsAppLine).WithMany().HasForeignKey(x => x.WhatsAppLineId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.WhatsAppLineId, x.IsConnected })
                .IsUnique()
                .HasFilter("\"is_connected\" = true");
            b.HasIndex(x => new { x.TenantId, x.AgentId });
        });

        // AiAgentRunLog: bitacora de atencion del agente IA. Enum como texto, contenido como
        // text plano, dos indices para las dos consultas: por conversacion (bitacora de un
        // hilo) y por agente (todo lo que ese agente ha hecho).
        modelBuilder.Entity<AiAgentRunLog>(b =>
        {
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Content).HasColumnType("text");
            b.Property(x => x.Response).HasColumnType("text");
            b.HasIndex(x => new { x.TenantId, x.ConversationId, x.OccurredAt });
            b.HasIndex(x => new { x.TenantId, x.AgentId, x.OccurredAt });
        });

        // AiAgentCacheLeadMapping: unique por (agente, cache_field_key).
        modelBuilder.Entity<AiAgentCacheLeadMapping>(b =>
        {
            b.Property(x => x.CacheFieldKey).HasMaxLength(80).IsRequired();
            b.Property(x => x.TargetSelector).HasMaxLength(120).IsRequired();
            b.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.AgentId, x.CacheFieldKey }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.AgentId });
        });

        // AiAgentNotificationTarget: destinos del [[pedido: ...]].
        modelBuilder.Entity<AiAgentNotificationTarget>(b =>
        {
            b.Property(x => x.TargetKind).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.TargetValue).HasMaxLength(120).IsRequired();
            b.Property(x => x.Label).HasMaxLength(100);
            b.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.FromWhatsAppLine).WithMany().HasForeignKey(x => x.FromWhatsAppLineId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.AgentId, x.SortOrder });
        });

        // WhatsApp: una instancia por agencia.
        modelBuilder.Entity<WhatsAppLine>().HasIndex(x => new { x.TenantId, x.InstanceName }).IsUnique();
        modelBuilder.Entity<WhatsAppLine>().Property(x => x.Provider).HasConversion<string>();
        // El sender YCloud identifica al numero contra el webhook; unico global cuando no es null.
        modelBuilder.Entity<WhatsAppLine>()
            .HasIndex(x => x.YCloudPhoneNumberId)
            .IsUnique()
            .HasFilter("y_cloud_phone_number_id IS NOT NULL");
        modelBuilder.Entity<TenantEvolutionConfig>().HasIndex(x => x.TenantId).IsUnique();

        // Alertas: una config por tenant.
        modelBuilder.Entity<TenantAlertConfig>().HasIndex(x => x.TenantId).IsUnique();
        modelBuilder.Entity<TenantAlertConfig>().Property(x => x.TargetType).HasConversion<string>();

        // Lista negra global del tenant. Un mismo numero no se registra dos veces por tenant.
        modelBuilder.Entity<TenantBlockedNumber>(b =>
        {
            b.Property(x => x.Phone).HasMaxLength(32).IsRequired();
            b.Property(x => x.Note).HasMaxLength(500);
            b.HasIndex(x => new { x.TenantId, x.Phone }).IsUnique();
        });

        // Conversacion de WhatsApp con un contacto. Una por (TenantId, ContactPhone).
        modelBuilder.Entity<Conversation>(b =>
        {
            b.Property(x => x.ContactPhone).HasMaxLength(40).IsRequired();
            b.Property(x => x.ContactName).HasMaxLength(200);
            // Unique por (TenantId, ContactPhone, WhatsAppLineId) para que un mismo contacto que
            // escriba a varias lineas del tenant tenga UNA Conversation POR LINEA (cada una con su
            // propio agente, cache y bitacora). Antes el unique era (TenantId, ContactPhone) sin
            // la linea, y al agregar YCloud + binding a FUXION_reclutamiento el ChatIngestService
            // (fix v0.6.2) intentaba crear la segunda conv y Postgres la rechazaba con
            // DbUpdateException por violacion del unique index viejo.
            // En Postgres por default NULLS DISTINCT: multiples conversations con WhatsAppLineId=null
            // para el mismo contacto conviven (compatibilidad con convs historicas sin linea).
            b.HasIndex(x => new { x.TenantId, x.ContactPhone, x.WhatsAppLineId }).IsUnique();
        });

        // Mensaje de una conversacion. ExternalId da idempotencia a la ingesta entrante.
        modelBuilder.Entity<Message>(b =>
        {
            b.Property(x => x.Body).HasMaxLength(4000);
            b.Property(x => x.MessageType).HasMaxLength(40).IsRequired();
            b.Property(x => x.ExternalId).HasMaxLength(200);
            b.Property(x => x.MediaUrl).HasMaxLength(500);
            b.Property(x => x.MediaMimeType).HasMaxLength(120);
            b.Property(x => x.SentByName).HasMaxLength(200);
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.MediaType).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.Reaction).HasMaxLength(20);
            b.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.TenantId, x.ConversationId });
            b.HasIndex(x => new { x.TenantId, x.ExternalId }).IsUnique().HasFilter("external_id IS NOT NULL");
        });

        // WhatsApp Templates (HSM). Nombre + idioma unico por tenant (regla Meta).
        modelBuilder.Entity<WhatsAppTemplate>().Property(x => x.Provider).HasConversion<string>();
        modelBuilder.Entity<WhatsAppTemplate>().Property(x => x.BodyText).HasColumnType("text");
        modelBuilder.Entity<WhatsAppTemplate>().Property(x => x.VariablesJson).HasColumnType("jsonb");
        modelBuilder.Entity<WhatsAppTemplate>().HasIndex(x => new { x.TenantId, x.Name, x.Language }).IsUnique();

        // Unicidad / constraints clave.
        modelBuilder.Entity<PlatformUser>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<TenantUser>()
            .HasIndex(x => new { x.TenantId, x.PlatformUserId }).IsUnique();
        modelBuilder.Entity<UserClientLink>()
            .HasIndex(x => new { x.TenantUserId, x.ClientId }).IsUnique();


        // ===== Estudio de contenido (ADR 0005) =====
        modelBuilder.Entity<MarketingCampaign>(b =>
        {
            b.ToTable("marketing_campaigns");
            b.Property(x => x.Nombre).HasMaxLength(150);
            b.Property(x => x.Objetivo).HasMaxLength(1000);
            b.Property(x => x.Color).HasMaxLength(9);
            b.HasIndex(x => new { x.TenantId, x.ClientId });
        });
        modelBuilder.Entity<MarketingMediaFile>(b =>
        {
            b.ToTable("marketing_media_files");
            b.Property(x => x.FileName).HasMaxLength(255);
            b.Property(x => x.ContentType).HasMaxLength(120);
            b.HasIndex(x => x.PublicToken).IsUnique();
        });
        modelBuilder.Entity<MarketingAsset>(b =>
        {
            b.ToTable("marketing_assets");
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.FileName).HasMaxLength(255);
            b.Property(x => x.MimeType).HasMaxLength(120);
            b.Property(x => x.Descripcion).HasMaxLength(500);
            b.Property(x => x.Etiquetas).HasMaxLength(300);
            b.Property(x => x.CreatedByName).HasMaxLength(150);
            b.HasIndex(x => new { x.TenantId, x.ClientId });
        });
        modelBuilder.Entity<MarketingPost>(b =>
        {
            b.ToTable("marketing_posts");
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Titulo).HasMaxLength(200);
            b.Property(x => x.Texto).HasMaxLength(4000);
            b.Property(x => x.Hashtags).HasMaxLength(500);
            b.Property(x => x.Enlace).HasMaxLength(500);
            b.Property(x => x.ResponsableNombre).HasMaxLength(150);
            b.Property(x => x.ColorFondo).HasMaxLength(9);
            b.Property(x => x.CreatedByName).HasMaxLength(150);
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => new { x.TenantId, x.ClientId, x.Status });
        });
        modelBuilder.Entity<MarketingPostAsset>(b =>
        {
            b.ToTable("marketing_post_assets");
            b.HasIndex(x => new { x.TenantId, x.PostId });
            b.HasIndex(x => x.AssetId);
        });
        modelBuilder.Entity<MarketingPublication>(b =>
        {
            b.ToTable("marketing_publications");
            b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Formato).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.TextoCanal).HasMaxLength(4000);
            b.Property(x => x.Permalink).HasMaxLength(500);
            b.Property(x => x.OpcionesCanal).HasMaxLength(2000);
            b.Property(x => x.ExternalIds).HasMaxLength(1000);
            b.Property(x => x.Error).HasMaxLength(1000);
            b.Property(x => x.CreatedByName).HasMaxLength(150);
            b.Property(x => x.Version).IsConcurrencyToken();
            b.HasIndex(x => new { x.Status, x.ScheduledAtUtc });
            b.HasIndex(x => new { x.TenantId, x.PostId });
        });
        modelBuilder.Entity<MarketingPublicationView>(b =>
        {
            b.ToTable("marketing_publication_views");
            b.Property(x => x.ExternalMessageId).HasMaxLength(200);
            b.Property(x => x.ViewerJid).HasMaxLength(200);
            b.Property(x => x.ViewerPhone).HasMaxLength(30);
            b.HasIndex(x => new { x.PublicationId, x.ViewerJid }).IsUnique();
        });
        modelBuilder.Entity<MarketingPublicationStats>(b =>
        {
            b.ToTable("marketing_publication_stats");
            b.Property(x => x.Error).HasMaxLength(1000);
            b.HasIndex(x => x.PublicationId).IsUnique();
        });
        modelBuilder.Entity<MarketingPostEvent>(b =>
        {
            b.ToTable("marketing_post_events");
            b.Property(x => x.Tipo).HasMaxLength(40);
            b.Property(x => x.Detalle).HasMaxLength(1000);
            b.Property(x => x.ActorNombre).HasMaxLength(150);
            b.HasIndex(x => new { x.TenantId, x.PostId });
        });

        // Filtro global por tenant en toda entidad ITenantScoped.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType))
            {
                ApplyTenantFilter(modelBuilder, entityType.ClrType);
            }
        }
    }

    private void ApplyTenantFilter(ModelBuilder modelBuilder, Type clrType)
    {
        // e => e.TenantId == _tenantProvider.CurrentTenantId
        var parameter = Expression.Parameter(clrType, "e");
        var tenantIdProp = Expression.Property(parameter, nameof(ITenantScoped.TenantId));
        var currentTenant = Expression.Property(
            Expression.Constant(this), nameof(CurrentTenantIdForFilter));
        Expression body = Expression.Equal(
            Expression.Convert(tenantIdProp, typeof(Guid?)), currentTenant);
        // Borrado logico (ADR 0005): las filas con DeletedAt no se ven en consultas normales.
        if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
        {
            var deletedAt = Expression.Property(parameter, nameof(ISoftDeletable.DeletedAt));
            body = Expression.AndAlso(body, Expression.Equal(deletedAt, Expression.Constant(null, typeof(DateTimeOffset?))));
        }
        var lambda = Expression.Lambda(body, parameter);
        modelBuilder.Entity(clrType).HasQueryFilter(lambda);
    }

    /// <summary>Expuesto para el filtro de consulta; se evalua por peticion.</summary>
    public Guid? CurrentTenantIdForFilter => _tenantProvider.CurrentTenantId;

    public void ClearTracking() => ChangeTracker.Clear();

    public override int SaveChanges()
    {
        ApplyAuditInfo();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditInfo();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void ApplyAuditInfo()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default)
                {
                    entry.Entity.CreatedAt = now;
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
                // Concurrencia optimista: la version leida va en el WHERE y se guarda la siguiente.
                if (entry.Entity is IVersioned) { entry.Property(nameof(IVersioned.Version)).CurrentValue = ((IVersioned)entry.Entity).Version + 1; }
            }
        }
    }
}
