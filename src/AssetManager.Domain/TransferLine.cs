namespace AssetManager.Domain;

public sealed class TransferLine
{
    private TransferLine()
    {
        Asset = null!;
    }

    internal TransferLine(Asset asset)
    {
        Asset = asset;
        FromDepartmentId = asset.DepartmentId;
    }

    public Asset Asset { get; }

    /// <summary>Tầng/phòng của tài sản lúc đưa vào phiếu, để in phiếu thông báo "từ phòng ... đến phòng ...".</summary>
    public Guid? FromDepartmentId { get; private set; }
    public LineResult Result { get; internal set; } = LineResult.Pending;
    public string? Note { get; internal set; }
}
