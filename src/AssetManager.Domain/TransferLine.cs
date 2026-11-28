namespace AssetManager.Domain;

public sealed class TransferLine
{
    internal TransferLine(Asset asset)
    {
        Asset = asset;
    }

    public Asset Asset { get; }
    public LineResult Result { get; internal set; } = LineResult.Pending;
    public string? Note { get; internal set; }
}
