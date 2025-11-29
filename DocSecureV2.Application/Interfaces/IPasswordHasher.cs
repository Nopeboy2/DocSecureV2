// File: IPasswordHasher.cs
using DocSecureV2.Domain.Entities;

namespace DocSecureV2.Application.Interfaces
{
    public interface IPasswordHasher
    {
        string Hash(string password);
        bool Verify(string password, string passwordHash);
    }
}