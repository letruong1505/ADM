namespace AssetManager.Domain.Security;

/// <summary>
/// Khóa tạm thời khi nhập sai mật khẩu hoặc mã khôi phục.
/// Từ lần sai thứ 5 khóa 15 phút; các mốc sau nhân đôi thời gian khóa, tối đa 24 giờ.
/// </summary>
public static class LockoutPolicy
{
    public const int Threshold = 5;
    private const int BaseMinutes = 15;
    private const int MaxStage = 20;
    private static readonly TimeSpan Max = TimeSpan.FromHours(24);

    /// <summary>Thời gian khóa sau số lần sai liên tiếp; null nếu chưa bị khóa.</summary>
    public static TimeSpan? LockoutFor(int consecutiveFailures)
    {
        if (consecutiveFailures < Threshold)
            return null;

        var stage = Math.Min(consecutiveFailures / Threshold, MaxStage);
        var duration = TimeSpan.FromMinutes(BaseMinutes * Math.Pow(2, stage - 1));
        return duration > Max ? Max : duration;
    }
}
