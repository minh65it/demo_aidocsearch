namespace AiDocSearch.Common.Account;

public sealed record RegisterRequest(string Email, string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record LoginResponse(string TokenType, string AccessToken, int ExpiresIn, string RefreshToken);

public sealed record UserInfoResponse(string Email, bool IsEmailConfirmed);

public sealed record UpdateUserInfoRequest(string? NewEmail, string? NewPassword, string? OldPassword);
