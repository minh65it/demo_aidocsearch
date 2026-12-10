using Microsoft.AspNetCore.Identity;

namespace AiDocSearch.Data.Entities
{
    /// <summary>Identity user for the /account API; currently adds no profile data beyond IdentityUser.</summary>
    // Add profile data for application users by adding properties to the ApplicationUser class
    public class ApplicationUser : IdentityUser
    {
    }

}
