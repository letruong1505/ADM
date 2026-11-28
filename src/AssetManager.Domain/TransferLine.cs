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
    }

    public Asset Asset { get; }
    public LineResult Result { get; internal set; } = LineResult.Pending;
    public string? Note { get; internal set; }
}
