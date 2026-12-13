using CubotRedManager.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Application.Abstractions;

/// <summary>
/// Abstraccion del DbContext para los casos de uso de Application, sin acoplar a Infrastructure.
/// Expone solo los conjuntos que la capa necesita (se amplia segun se portan modulos).
/// </summary>
public interface IApplicationDbContext
{
    // Identidad y agencia
    DbSet<PlatformUser> PlatformUsers { get; }
    DbSet<TenantUser> TenantUsers { get; }
    DbSet<Tenant> Tenants { get; }
    DbSet<Client> Clients { get; }
    DbSet<UserClientLink> UserClientLinks { get; }
    DbSet<SocialNetwork> SocialNetworks { get; }
    DbSet<SocialAccount> SocialAccounts { get; }
    DbSet<TikTokAppConfig> TikTokAppConfigs { get; }
    DbSet<TikTokVideo> TikTokVideos { get; }
    DbSet<TokenRefreshLog> TokenRefreshLogs { get; }
    DbSet<AutoReplyConfig> AutoReplyConfigs { get; }
    DbSet<AutoReplyTemplate> AutoReplyTemplates { get; }
    DbSet<AutoReplyJobLog> AutoReplyJobLogs { get; }
    DbSet<AutomationRule> AutomationRules { get; }
    DbSet<TaskBoard> TaskBoards { get; }
    DbSet<TaskBoardColumn> TaskBoardColumns { get; }
    DbSet<TaskCard> TaskCards { get; }
    DbSet<TaskCardAssignment> TaskCardAssignments { get; }
    DbSet<TaskCardTag> TaskCardTags { get; }
    DbSet<TaskCardTagAssignment> TaskCardTagAssignments { get; }
    DbSet<TaskCardChecklistItem> TaskCardChecklistItems { get; }
    DbSet<TaskCardActivity> TaskCardActivities { get; }
    DbSet<TaskCardAttachment> TaskCardAttachments { get; }
    DbSet<Publication> Publications { get; }
    DbSet<MarketingCampaign> MarketingCampaigns { get; }
    DbSet<MarketingMediaFile> MarketingMediaFiles { get; }
    DbSet<MarketingAsset> MarketingAssets { get; }
    DbSet<MarketingPost> MarketingPosts { get; }
    DbSet<MarketingPostAsset> MarketingPostAssets { get; }
    DbSet<MarketingPublication> MarketingPublications { get; }
    DbSet<MarketingPublicationView> MarketingPublicationViews { get; }
    DbSet<MarketingPublicationStats> MarketingPublicationStats { get; }
    DbSet<MarketingPostEvent> MarketingPostEvents { get; }
    DbSet<PublicationTarget> PublicationTargets { get; }
    DbSet<PublicationMedia> PublicationMedias { get; }
    // Pipelines (modulo comercial — PR1 pipelines). Un tenant puede tener varios Pipeline (ej.
    // "Productos", "Negocios"); cada uno agrupa Stages + Fields; los Lead viven dentro de un
    // pipeline (via Stage) con sus Notes/Files/Activities/FollowUps.
    DbSet<Pipeline> Pipelines { get; }
    DbSet<PipelineStage> PipelineStages { get; }
    DbSet<PipelineFieldDefinition> PipelineFieldDefinitions { get; }
    DbSet<Lead> Leads { get; }
    DbSet<LeadActivity> LeadActivities { get; }
    DbSet<LeadNote> LeadNotes { get; }
    DbSet<LeadFile> LeadFiles { get; }
    DbSet<FollowUpTask> FollowUpTasks { get; }
    DbSet<InboxMessage> InboxMessages { get; }
    DbSet<InboxReply> InboxReplies { get; }
    DbSet<MessageTemplate> MessageTemplates { get; }

    // Contenedor de Datos (modelos dinamicos EAV)
    DbSet<DataContainer> DataContainers { get; }
    DbSet<DataContainerColumn> DataContainerColumns { get; }
    DbSet<DataContainerRow> DataContainerRows { get; }
    DbSet<DataContainerCell> DataContainerCells { get; }

    // Planes SaaS
    DbSet<SaasPlan> SaasPlans { get; }
    DbSet<SaasPlanLimit> SaasPlanLimits { get; }

    // Wompi / suscripciones / pagos
    DbSet<WompiMasterConfig> WompiMasterConfigs { get; }
    DbSet<WompiWebhookEvent> WompiWebhookEvents { get; }
    DbSet<TenantSubscription> TenantSubscriptions { get; }
    DbSet<TenantPayment> TenantPayments { get; }
    DbSet<SuperAdminAuditLog> SuperAdminAuditLogs { get; }

    // IA
    DbSet<AiProviderConfig> AiProviderConfigs { get; }
    DbSet<AiAgent> AiAgents { get; }
    DbSet<AiAgentResource> AiAgentResources { get; }
    DbSet<AiAgentPrompt> AiAgentPrompts { get; }
    DbSet<AiAgentCacheField> AiAgentCacheFields { get; }
    DbSet<AiAgentCacheValue> AiAgentCacheValues { get; }
    DbSet<AiAgentLineBinding> AiAgentLineBindings { get; }
    DbSet<AiAgentRunLog> AiAgentRunLogs { get; }
    DbSet<AiAgentCacheLeadMapping> AiAgentCacheLeadMappings { get; }
    DbSet<AiAgentNotificationTarget> AiAgentNotificationTargets { get; }
    DbSet<AiUsageLog> AiUsageLogs { get; }

    // WhatsApp / Evolution
    DbSet<WhatsAppLine> WhatsAppLines { get; }
    DbSet<WhatsAppTemplate> WhatsAppTemplates { get; }
    DbSet<TenantEvolutionConfig> TenantEvolutionConfigs { get; }
    DbSet<EvolutionMasterConfig> EvolutionMasterConfigs { get; }

    // Alertas operativas por WhatsApp (tenant-scoped, una por tenant).
    DbSet<TenantAlertConfig> TenantAlertConfigs { get; }

    // Lista negra GLOBAL del tenant: numeros a los que ningun agente de IA responde.
    DbSet<TenantBlockedNumber> TenantBlockedNumbers { get; }

    // Conversaciones de WhatsApp + mensajes (una fila por mensaje entrante/saliente).
    DbSet<Conversation> Conversations { get; }
    DbSet<Message> Messages { get; }

    // Tokens opacos de API (X-Api-Token header) emitidos por usuarios del tenant para uso programatico.
    DbSet<ApiToken> ApiTokens { get; }

    // Directorio de contactos consumidores + su historial de ordenes (Fase 1 del modulo Contactos).
    DbSet<Contact> Contacts { get; }
    DbSet<ContactOrder> ContactOrders { get; }
    DbSet<ContactFieldDefinition> ContactFieldDefinitions { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Suelta las entidades rastreadas. En Blazor Server el DbContext vive todo el circuito: sin esto una
    /// edicion leeria la copia vieja ya rastreada (y su Version) en lugar de la fila actual.
    /// </summary>
    void ClearTracking();
}
