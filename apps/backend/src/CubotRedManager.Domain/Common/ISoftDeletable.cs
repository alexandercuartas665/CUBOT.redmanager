namespace CubotRedManager.Domain.Common;

/// <summary>
/// Borrado logico: el DbContext agrega <c>DeletedAt == null</c> al filtro global del tenant, asi las
/// consultas normales nunca ven filas borradas. Se usa en el Estudio de contenido (ADR 0005).
/// </summary>
public interface ISoftDeletable
{
    DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// Concurrencia optimista: <see cref="Version"/> es token de concurrencia y el DbContext lo incrementa en
/// cada actualizacion. Quien edita manda la version que leyo; si cambio, SaveChanges falla.
/// </summary>
public interface IVersioned
{
    long Version { get; set; }
}
