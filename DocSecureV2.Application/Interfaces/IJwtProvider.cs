using DocSecureV2.Domain.Entities;

namespace DocSecureV2.Application.Interfaces
{
    public interface IJwtProvider
    {
        string GenerateToken(User user);
    }
}