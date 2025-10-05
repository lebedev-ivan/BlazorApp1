namespace NewsAggregator.Models
{
    public class NewsSource
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public bool IsEnabled { get; set; } = true;
        public DateTime AddedDate { get; set; } = DateTime.Now;
    }
}