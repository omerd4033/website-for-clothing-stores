using Microsoft.AspNetCore.Identity;

namespace Magaza.Infrastructure.Identity;

public class AppUser : IdentityUser<Guid>
{
    public AppUser() { Id = Guid.CreateVersion7(); SecurityStamp = Guid.NewGuid().ToString(); }
    public string FullName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsActive { get; set; } = true;
}

public class AppRole : IdentityRole<Guid>
{
    public AppRole() { Id = Guid.CreateVersion7(); }
    public AppRole(string name) : this() { Name = name; NormalizedName = name.ToUpperInvariant(); }
}

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    /// <summary>Token'ın SHA-256 özeti. Ham token veritabanında tutulmaz.</summary>
    public required string TokenHash { get; set; }
    /// <summary>Aynı girişten türeyen token zinciri. Çalınmış token tekrar kullanılırsa tüm zincir iptal edilir.</summary>
    public Guid FamilyId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByHash { get; set; }
    public string? UserAgent { get; set; }
}
