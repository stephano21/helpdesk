using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record LocationDto(
    Guid Id, string Name, LocationKind Kind, string? Description,
    Guid? ResponsibleEmployeeId, string? ResponsibleName, string? ResponsiblePosition,
    bool IsActive,
    /// <summary>Equipos en servicio aquí ahora mismo.</summary>
    int AssetsInService,
    /// <summary>Equipos cuya ficha apunta aquí, estén o no bajo custodia del área.</summary>
    int AssetsOnSite);

public record UpsertLocationRequest(
    string Name,
    LocationKind Kind = LocationKind.Office,
    string? Description = null,
    Guid? ResponsibleEmployeeId = null,
    bool IsActive = true);

/// <summary>
/// Pone equipos en servicio en la ubicación. Con <paramref name="IssueActa"/> se emite además el
/// acta de entrega que firma el responsable del área; sin ella queda sólo el registro en la
/// bitácora, que es lo que basta para un televisor atornillado a la pared.
/// </summary>
public record PlaceInServiceApiRequest(
    IReadOnlyList<Guid> AssetIds,
    bool IssueActa = false,
    DateOnly? Date = null,
    string? Notes = null,
    /// <summary>Firma guardada de TI a estampar como emisor. Sólo aplica con acta.</summary>
    Guid? EmitterSignatureId = null);

/// <summary>Retira equipos del servicio en la ubicación, con acta de devolución opcional.</summary>
public record RemoveFromServiceApiRequest(
    IReadOnlyList<RemoveFromServiceLineRequest> Lines,
    bool IssueActa = false,
    DateOnly? Date = null,
    string? Notes = null,
    /// <summary>Firma guardada de TI a estampar como receptor. Sólo aplica con acta.</summary>
    Guid? ReceiverSignatureId = null);

public record RemoveFromServiceLineRequest(
    Guid AssignmentId,
    AssetCondition ConditionOnReturn = AssetCondition.Good,
    AssetStatus NewStatus = AssetStatus.Available);
