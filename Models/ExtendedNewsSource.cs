namespace NewsAggregator.Models
{
    public class ExtendedNewsSource : NewsSource
    {
        public SourceProvider Provider { get; set; }
        public string? OriginalId { get; set; }
    }

    public enum SourceProvider
    {
        RSS,
        NewsAPI,
        Telegram,
        Custom
    }
}