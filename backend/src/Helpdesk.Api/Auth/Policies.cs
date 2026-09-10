namespace Helpdesk.Api.Auth;

/// <summary>Nombres de las políticas de autorización usadas en los endpoints.</summary>
public static class Policies
{
    /// <summary>Cualquier usuario autenticado con empresa activa (incluye empleados del portal).</summary>
    public const string Member = "member";
    /// <summary>Técnico de soporte o superior.</summary>
    public const string Technician = "technician";
    /// <summary>Administrador de la empresa o superadmin.</summary>
    public const string CompanyAdmin = "company-admin";
    /// <summary>Sólo superadministrador (gestión de empresas y usuarios globales).</summary>
    public const string SuperAdmin = "super-admin";
    /// <summary>API pública autenticada por clave.</summary>
    public const string ApiKeyWrite = "api-key-write";
    public const string ApiKeyRead = "api-key-read";
}
