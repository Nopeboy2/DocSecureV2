namespace DocSecureV2.Application.Interfaces
{
    public interface ICurrentUserService
    {
        string? UserId { get; }
        string? DepartmentId { get; }
        string? Role { get; }
    }
}