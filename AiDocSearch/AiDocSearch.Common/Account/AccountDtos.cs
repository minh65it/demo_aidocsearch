namespace AiDocSearch.Common.Account;

/// <summary>Body for POST /account/register (ASP.NET Core Identity API).</summary>
public sealed record RegisterRequest(string Email, string Password);

/// <summary>Body for POST /account/login.</summary>
public sealed record LoginRequest(string Email, string Password);

/// <summary>Identity bearer-token response from /account/login; shape mirrors the Identity API.</summary>
public sealed record LoginResponse(string TokenType, string AccessToken, int ExpiresIn, string RefreshToken);

/// <summary>Response of GET /account/manage/info.</summary>
public sealed record UserInfoResponse(string Email, bool IsEmailConfirmed);

/// <summary>Body for POST /account/manage/info; null members are left unchanged.</summary>
public sealed record UpdateUserInfoRequest(string? NewEmail, string? NewPassword, string? OldPassword);
