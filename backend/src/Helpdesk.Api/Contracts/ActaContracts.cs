using Helpdesk.Domain.Enums;

namespace Helpdesk.Api.Contracts;

public record ActaDto(
    Guid Id, string Number, ActaType Type, ActaStatus Status, string City, DateOnly ActaDate,
    string EmitterName, string? EmitterPosition, string ReceiverName, string? ReceiverPosition,
    string? Observations, string DeclarationText, string Title,
    /// <summary>Ubicación por la que se firmó, cuando el acta formaliza una custodia de área.</summary>
    Guid? LocationId, string? LocationName,
    /// <summary>Quiénes son las partes, para poder reemitir el acta con los mismos datos.</summary>
    Guid? EmitterEmployeeId, Guid? ReceiverEmployeeId,
    /// <summary>Acta anulada a la que ésta sustituye.</summary>
    Guid? ReplacesActaId, string? ReplacesActaNumber,
    /// <summary>Acta que sustituyó a ésta, si se corrigió emitiendo otra.</summary>
    Guid? ReplacedByActaId, string? ReplacedByActaNumber,
    DateTimeOffset? IssuedAt, DateTimeOffset? EmitterSignedAt, DateTimeOffset? ReceiverSignedAt,
    bool HasPdf, bool HasSignedScan, bool IsLegacy, string? VoidReason, IReadOnlyList<ActaItemDto> Items);

public record ActaItemDto(
    int LineNumber, Guid? AssetId, string? AssetTag, string EmitterLabel, string ReceiverLabel,
    string AssetType, string? Characteristics, string? Storage, string? SerialNumber, string Condition, int Quantity,
    /// <summary>Tenencia que abrió o cerró esta línea. La necesita la reemisión de una devolución.</summary>
    Guid? AssignmentId);

public record ActaListItem(
    Guid Id, string Number, ActaType Type, ActaStatus Status, DateOnly ActaDate,
    string EmitterName, string ReceiverName, int ItemCount, bool HasSignedScan, bool IsLegacy,
    string? LocationName);

/// <summary>
/// Entrega. Recibe una persona o una ubicación de la oficina —en cuyo caso firma su responsable—,
/// exactamente uno de los dos.
/// </summary>
public record CreateDeliveryActaRequest(
    Guid? EmployeeId,
    IReadOnlyList<Guid> AssetIds,
    DateOnly? ActaDate = null,
    string? City = null,
    string? Observations = null,
    string? EmitterName = null,
    string? EmitterPosition = null,
    DateTimeOffset? ExpectedReturnAt = null,
    /// <summary>Firma guardada de TI a estampar como emisor al emitir.</summary>
    Guid? EmitterSignatureId = null,
    /// <summary>Numeración manual para cargar un acta que ya existía en papel.</summary>
    LegacyActaRequest? Legacy = null,
    /// <summary>Ubicación que recibe, en lugar de una persona.</summary>
    Guid? LocationId = null,
    /// <summary>Acta anulada a la que ésta sustituye.</summary>
    Guid? ReplacesActaId = null);

public record CreateReturnActaRequest(
    Guid? EmployeeId,
    IReadOnlyList<ReturnLineRequest> Lines,
    DateOnly? ActaDate = null,
    string? City = null,
    string? Observations = null,
    string? ReceiverName = null,
    string? ReceiverPosition = null,
    /// <summary>Firma guardada de TI a estampar como receptor al emitir.</summary>
    Guid? ReceiverSignatureId = null,
    /// <summary>Numeración manual para cargar un acta que ya existía en papel.</summary>
    LegacyActaRequest? Legacy = null,
    /// <summary>Ubicación que devuelve, en lugar de una persona.</summary>
    Guid? LocationId = null,
    /// <summary>Acta anulada a la que ésta sustituye.</summary>
    Guid? ReplacesActaId = null);

public record ReturnLineRequest(
    Guid AssignmentId,
    AssetCondition ConditionOnReturn = AssetCondition.Good,
    AssetStatus NewStatus = AssetStatus.Available,
    string? Notes = null);

/// <summary>
/// Firma de un acta. O bien se dibuja en el momento (<paramref name="SignaturePngBase64"/>, data URL
/// PNG desde el canvas del navegador) o bien se elige una firma ya guardada del departamento de TI.
/// </summary>
public record SignActaRequest(bool IsEmitter, string? SignaturePngBase64 = null, Guid? SavedSignatureId = null);

public record VoidActaRequest(string Reason);

/// <summary>
/// Corrección de los campos impresos de un acta. Un campo omitido no se toca; uno enviado vacío
/// se borra. Cambiar el contenido descarta las firmas registradas, porque dejarían de corresponder
/// al texto firmado.
/// </summary>
public record EditActaRequest(
    string? City = null,
    DateOnly? ActaDate = null,
    string? EmitterName = null,
    string? EmitterPosition = null,
    string? ReceiverName = null,
    string? ReceiverPosition = null,
    string? Observations = null);

/// <summary>
/// Numeración de un acta histórica. Basta con el correlativo; el número completo sólo hace falta
/// si el papel usa un formato distinto al que arma el sistema con el prefijo de la empresa.
/// </summary>
public record LegacyActaRequest(int? Sequence = null, string? Number = null);

public record SequenceDto(string Scope, string Label, int LastValue, string NextNumber, int HighestUsed);

public record SetSequenceRequest(int LastValue);

/// <summary>Cifras del listado de actas con los filtros puestos.</summary>
public record ActaListSummary(
    int Total, int Deliveries, int Returns, int Signed, int PendingSignature, int Voided);
