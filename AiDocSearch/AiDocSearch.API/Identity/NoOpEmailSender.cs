using AiDocSearch.Data.Entities;
using Microsoft.AspNetCore.Identity;

namespace AiDocSearch.API.Identity;

// Placeholder until a real email provider is configured.
internal sealed class NoOpEmailSender(ILogger<NoOpEmailSender> logger) : IEmailSender<ApplicationUser>
{
    /// <summary>Logs the confirmation link instead of emailing it.</summary>
    public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink)
    {
        logger.LogInformation("Confirmation link for {Email}: {Link}", email, confirmationLink);
        return Task.CompletedTask;
    }

    /// <summary>Logs the password reset link instead of emailing it.</summary>
    public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink)
    {
        logger.LogInformation("Password reset link for {Email}: {Link}", email, resetLink);
        return Task.CompletedTask;
    }

    /// <summary>Logs the password reset code instead of emailing it.</summary>
    public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode)
    {
        logger.LogInformation("Password reset code for {Email}: {Code}", email, resetCode);
        return Task.CompletedTask;
    }
}
