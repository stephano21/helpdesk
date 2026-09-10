namespace Helpdesk.Api.Contracts;

public record LoginRequest(string Email, string Password, Guid? CompanyId = null);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    AuthUser User,
    IReadOnlyList<AuthCompany> Companies,
    Guid? ActiveCompanyId);

public record AuthUser(Guid Id, string Email, string FullName, bool IsSuperAdmin, bool MustChangePassword);

public record AuthCompany(Guid Id, string Code, string Name, string Role, string PrimaryColor);

public record RefreshRequest(string RefreshToken);

public record SwitchCompanyRequest(Guid CompanyId);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
