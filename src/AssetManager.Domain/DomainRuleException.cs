namespace AssetManager.Domain;

/// <summary>
/// Lỗi nghiệp vụ: thao tác vi phạm quy tắc của hệ thống.
/// Thông điệp hiển thị trực tiếp cho người dùng, nên viết bằng tiếng Việt.
/// </summary>
public sealed class DomainRuleException : Exception
{
    public DomainRuleException(string message) : base(message)
    {
    }
}
