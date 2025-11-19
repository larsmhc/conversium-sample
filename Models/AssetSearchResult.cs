namespace Conversium.Models
{
    
    public class AssetSearchResult
    {
        public string AssetText { get; set; }
        public string PointId { get; set; }
        public string AssetRoute { get; set; }
        public float Score { get; set; }

        public AssetSearchResult(string assetText, string pointId, string assetRoute, float score)
        {
            AssetText = assetText;
            PointId = pointId;
            AssetRoute = assetRoute;
            Score = score;
        }
    }
}
