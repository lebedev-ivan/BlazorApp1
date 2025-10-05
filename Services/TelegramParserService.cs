using System.Text.RegularExpressions;
using NewsAggregator.Models;

namespace NewsAggregator.Services
{
    public class TelegramParserService
    {
        private readonly HttpClient _httpClient;
        private readonly List<string> _rssBridges = new()
        {
            "https://rsshub.app/telegram/channel/{channel}",
            "https://tg.i-c-a.su/rss/{channel}",
            "https://rss.bulktelegram.com/{channel}",
            "https://rss.telegram.work/{channel}"
        };

        public TelegramParserService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<List<NewsItem>> ParseTelegramChannelAsync(string channelUrl)
        {
            // Извлекаем username канала из URL
            var channelName = ExtractChannelName(channelUrl);

            if (string.IsNullOrEmpty(channelName))
            {
                return new List<NewsItem>
                {
                    new NewsItem
                    {
                        Title = "Ошибка",
                        Summary = "Не удалось распознать название Telegram канала",
                        FullContent = $"Проверьте правильность ссылки: {channelUrl}",
                        Source = "Telegram",
                        SourceUrl = channelUrl,
                        PublishedDate = DateTime.Now
                    }
                };
            }

            // Пробуем разные RSS-мосты
            foreach (var bridgeTemplate in _rssBridges)
            {
                try
                {
                    var bridgeUrl = bridgeTemplate.Replace("{channel}", channelName);
                    var news = await ParseRssFromBridge(bridgeUrl, channelName);
                    if (news.Any())
                        return news;
                }
                catch
                {
                    continue; // Пробуем следующий мост
                }
            }

            // Если ни один мост не сработал
            return new List<NewsItem>
            {
                new NewsItem
                {
                    Title = "Не удалось загрузить",
                    Summary = "Не удалось получить сообщения из Telegram канала",
                    FullContent = $"Попробуйте другой канал или проверьте доступность RSS-мостов для: {channelName}",
                    Source = $"Telegram: {channelName}",
                    SourceUrl = channelUrl,
                    PublishedDate = DateTime.Now
                }
            };
        }

        private string ExtractChannelName(string url)
        {
            // Извлекаем username канала из различных форматов URL
            var patterns = new[]
            {
                @"t\.me/([a-zA-Z0-9_]+)",
                @"telegram\.org/([a-zA-Z0-9_]+)",
                @"telegram\.me/([a-zA-Z0-9_]+)"
            };

            foreach (var pattern in patterns)
            {
                var match = Regex.Match(url, pattern);
                if (match.Success && match.Groups.Count > 1)
                {
                    return match.Groups[1].Value;
                }
            }

            // Если URL уже является username (без https://)
            if (Regex.IsMatch(url, @"^[a-zA-Z0-9_]+$"))
            {
                return url;
            }

            return null;
        }

        private async Task<List<NewsItem>> ParseRssFromBridge(string rssUrl, string channelName)
        {
            try
            {
                var response = await _httpClient.GetStringAsync(rssUrl);
                var xmlDoc = System.Xml.Linq.XDocument.Parse(response);

                var newsItems = new List<NewsItem>();
                var items = xmlDoc.Descendants("item");

                foreach (var item in items)
                {
                    var title = item.Element("title")?.Value ?? "Без заголовка";
                    var description = item.Element("description")?.Value ?? "";
                    var link = item.Element("link")?.Value ?? $"https://t.me/{channelName}";
                    var pubDate = item.Element("pubDate")?.Value ?? DateTime.Now.ToString();

                    var newsItem = new NewsItem
                    {
                        Title = CleanText(title),
                        Summary = GetSummary(description),
                        FullContent = CleanText(description),
                        Source = $"Telegram: {channelName}",
                        SourceUrl = link,
                        PublishedDate = ParseDate(pubDate)
                    };

                    newsItems.Add(newsItem);
                }

                return newsItems;
            }
            catch
            {
                return new List<NewsItem>(); // Пустой список - пробуем следующий мост
            }
        }

        private string CleanText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return System.Net.WebUtility.HtmlDecode(
                Regex.Replace(text, "<.*?>", string.Empty))
                .Trim();
        }

        private string GetSummary(string content)
        {
            var cleanContent = CleanText(content);
            return cleanContent.Length > 150 ? cleanContent[..150] + "..." : cleanContent;
        }

        private DateTime ParseDate(string dateString)
        {
            return DateTime.TryParse(dateString, out var result) ? result : DateTime.Now;
        }
    }
}