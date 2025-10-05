using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NewsAggregator.Models;

namespace NewsAggregator.Services
{
    public class RssParserService
    {
        private readonly HttpClient _httpClient;
        private readonly IHttpClientFactory _httpClientFactory;

        public RssParserService(HttpClient httpClient, IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClient;
            _httpClientFactory = httpClientFactory;
            _httpClient.Timeout = TimeSpan.FromSeconds(30);
            _httpClient.DefaultRequestHeaders.Add("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        }

        public async Task<(List<NewsItem> immediateResults, List<string> pendingUrls)> ParseRssFeedsFastAsync(List<string> siteUrls)
        {
            var immediateResults = new List<NewsItem>();
            var pendingUrls = new List<string>();

            foreach (var siteUrl in siteUrls)
            {
                var knownRss = GetKnownRssFeed(siteUrl);
                if (knownRss != null)
                {
                    Console.WriteLine($"⚡ Мгновенная RSS для: {siteUrl}");
                    try
                    {
                        var news = await ParseRssContentAsync(knownRss, GetSourceName(siteUrl));
                        immediateResults.AddRange(news);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"❌ Ошибка парсинга {siteUrl}: {ex.Message}");
                        pendingUrls.Add(siteUrl);
                    }
                }
                else
                {
                    pendingUrls.Add(siteUrl);
                }
            }

            return (immediateResults, pendingUrls);
        }

        private string GetKnownRssFeed(string siteUrl)
        {
            try
            {
                var normalizedUrl = NormalizeUrl(siteUrl);
                var domain = new Uri(normalizedUrl).Host.ToLower();

                // ОБНОВЛЕННЫЕ РАБОЧИЕ RSS ССЫЛКИ:
                var knownFeeds = new Dictionary<string, string>
                {
                    // РОССИЙСКИЕ ИСТОЧНИКИ (ПРОВЕРЕННЫЕ)
                    { "ria.ru", "https://ria.ru/export/rss2/index.xml" },
                    { "tass.ru", "https://tass.ru/rss/v2.xml" },
                    { "rbc.ru", "https://rssexport.rbc.ru/rbcnews/news/30/full.rss" },
                    { "lenta.ru", "https://lenta.ru/rss/news" },
                    { "vedomosti.ru", "https://www.vedomosti.ru/rss/news" },
                    { "interfax.ru", "https://www.interfax.ru/rss.asp" },
                    { "kommersant.ru", "https://www.kommersant.ru/RSS/news.xml" },
                    { "fontanka.ru", "https://www.fontanka.ru/fontanka.rss" },
                    { "rg.ru", "https://rg.ru/xml/index.xml" },
                    { "mk.ru", "https://www.mk.ru/rss/news/index.xml" },
                    { "aif.ru", "https://aif.ru/rss/news.php" },
                    
                    // МЕЖДУНАРОДНЫЕ
                    { "bbc.com", "https://feeds.bbci.co.uk/russian/rss.xml" },
                    { "bbc.co.uk", "https://feeds.bbci.co.uk/russian/rss.xml" },
                    { "dw.com", "https://rss.dw.com/xml/rss-ru" },
                    { "meduza.io", "https://meduza.io/rss/all" },
                    { "reuters.com", "https://ru.reuters.com/rss/ru" },
                    
                    // АГРЕГАТОРЫ
                    { "news.yandex.ru", "https://news.yandex.ru/export/rss2.xml" },
                    { "yandex.ru", "https://news.yandex.ru/export/rss2.xml" },
                    { "news.google.com", "https://news.google.com/rss?hl=ru&gl=RU&ceid=RU:ru" },
                    
                    // РЕГИОНАЛЬНЫЕ
                    { "e1.ru", "https://www.e1.ru/text/rss.php" },
                    { "ngs.ru", "https://news.ngs.ru/rss/" },
                };

                foreach (var knownDomain in knownFeeds.Keys)
                {
                    if (domain.Contains(knownDomain))
                    {
                        Console.WriteLine($"✅ Найден RSS для {domain}: {knownFeeds[knownDomain]}");
                        return knownFeeds[knownDomain];
                    }
                }

                Console.WriteLine($"❌ Не найден RSS для: {domain}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка в GetKnownRssFeed для {siteUrl}: {ex.Message}");
            }

            return null;
        }

        private string NormalizeUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;

            url = url.Trim();

            // Заменяем названия на URL
            var nameMappings = new Dictionary<string, string>
            {
                { "яндекс новости", "news.yandex.ru" },
                { "google новости", "news.google.com" },
                { "настоящее время", "currenttime.tv" },
                { "риа новости", "ria.ru" },
                { "тасс", "tass.ru" },
                { "рбк", "rbc.ru" },
                { "лента", "lenta.ru" },
                { "ведомости", "vedomosti.ru" },
                { "интерфакс", "interfax.ru" },
                { "коммерсант", "kommersant.ru" },
            };

            foreach (var mapping in nameMappings)
            {
                if (url.ToLower().Contains(mapping.Key))
                {
                    url = mapping.Value;
                    break;
                }
            }

            if (!url.StartsWith("http://") && !url.StartsWith("https://"))
            {
                url = "https://" + url;
            }

            return url.TrimEnd('/');
        }

        private async Task<List<NewsItem>> ParseRssContentAsync(string feedUrl, string sourceName)
        {
            var newsItems = new List<NewsItem>();

            try
            {
                Console.WriteLine($"📥 Загрузка RSS: {feedUrl}");

                using var client = _httpClientFactory.CreateClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                client.Timeout = TimeSpan.FromSeconds(30);

                var response = await client.GetAsync(feedUrl);

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"❌ HTTP ошибка: {response.StatusCode} для {feedUrl}");
                    return CreateErrorNewsItem(sourceName, feedUrl, $"HTTP ошибка: {response.StatusCode}");
                }

                var content = await response.Content.ReadAsStringAsync();

                if (string.IsNullOrWhiteSpace(content))
                {
                    Console.WriteLine($"❌ Пустой ответ от {feedUrl}");
                    return CreateErrorNewsItem(sourceName, feedUrl, "Пустой ответ RSS");
                }

                // Очистка BOM и невидимых символов
                content = content.Trim('\uFEFF', '\u200B');

                if (content.Contains("<!DOCTYPE html>") || content.Contains("<html"))
                {
                    Console.WriteLine($"❌ Получен HTML вместо RSS: {feedUrl}");
                    return CreateErrorNewsItem(sourceName, feedUrl, "Получен HTML вместо RSS");
                }

                XDocument xmlDoc;
                try
                {
                    xmlDoc = XDocument.Parse(content);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка парсинга XML: {ex.Message}");
                    // Пробуем очистить XML
                    content = Regex.Replace(content, @"[^\x00-\x7F]", "");
                    xmlDoc = XDocument.Parse(content);
                }

                var items = xmlDoc.Descendants("item").Concat(xmlDoc.Descendants("entry"));

                foreach (var item in items)
                {
                    try
                    {
                        var title = CleanText(item.Element("title")?.Value ?? "Без заголовка");
                        if (string.IsNullOrWhiteSpace(title) || title == "Без заголовка") continue;

                        var description = item.Element("description")?.Value ??
                                        item.Element("summary")?.Value ??
                                        item.Element("content")?.Value ?? "";

                        var link = item.Element("link")?.Value ??
                                  item.Element("link")?.Attribute("href")?.Value ??
                                  item.Element("id")?.Value ??
                                  item.Element("guid")?.Value ?? "#";

                        var pubDate = item.Element("pubDate")?.Value ??
                                     item.Element("published")?.Value ??
                                     item.Element("updated")?.Value ??
                                     DateTime.Now.ToString();

                        var newsItem = new NewsItem
                        {
                            Id = Guid.NewGuid().ToString(),
                            Title = title,
                            Summary = CreateSummary(description),
                            FullContent = CleanHtml(description),
                            Source = sourceName,
                            SourceUrl = link,
                            PublishedDate = ParseDate(pubDate),
                            AIStatus = AIProcessingStatus.NotProcessed
                        };

                        newsItems.Add(newsItem);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"⚠️ Ошибка обработки элемента RSS: {ex.Message}");
                    }
                }

                Console.WriteLine($"✅ {sourceName}: загружено {newsItems.Count} новостей");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Критическая ошибка парсинга {feedUrl}: {ex.Message}");
                newsItems.AddRange(CreateErrorNewsItem(sourceName, feedUrl, ex.Message));
            }

            return newsItems;
        }

        private List<NewsItem> CreateErrorNewsItem(string sourceName, string feedUrl, string error)
        {
            return new List<NewsItem>
            {
                new NewsItem
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = "Ошибка загрузки RSS",
                    Summary = $"Не удалось загрузить новости из {sourceName}",
                    FullContent = $"Ошибка: {error}\n\nRSS URL: {feedUrl}",
                    Source = sourceName,
                    SourceUrl = feedUrl,
                    PublishedDate = DateTime.Now,
                    AIStatus = AIProcessingStatus.NotProcessed
                }
            };
        }

        private string CreateSummary(string content)
        {
            if (string.IsNullOrEmpty(content)) return "";

            var clean = CleanHtml(content);
            if (clean.Length <= 150) return clean;

            // Ищем конец предложения
            var dotIndex = clean.IndexOf('.');
            var exclamationIndex = clean.IndexOf('!');
            var questionIndex = clean.IndexOf('?');

            var endIndex = new[] { dotIndex, exclamationIndex, questionIndex }
                .Where(i => i > 0)
                .DefaultIfEmpty(-1)
                .Min();

            if (endIndex > 50 && endIndex < 200)
            {
                return clean.Substring(0, endIndex + 1);
            }

            return clean.Length > 150 ? clean.Substring(0, 147) + "..." : clean;
        }

        private string CleanHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";

            // Декодируем HTML entities
            var decoded = System.Net.WebUtility.HtmlDecode(html);
            // Удаляем HTML теги
            var clean = Regex.Replace(decoded, @"<[^>]+>", " ");
            // Удаляем лишние пробелы
            clean = Regex.Replace(clean, @"\s+", " ");

            return clean.Trim();
        }

        private string CleanText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var decoded = System.Net.WebUtility.HtmlDecode(text);
            return Regex.Replace(decoded, @"<.*?>", "").Trim();
        }

        private DateTime ParseDate(string dateString)
        {
            if (string.IsNullOrEmpty(dateString)) return DateTime.Now;

            try
            {
                // Пробуем разные форматы дат
                if (DateTime.TryParse(dateString, out var result))
                    return result;

                // Удаляем временную зону для упрощения парсинга
                var cleanDate = Regex.Replace(dateString, @"\(.*\)", "").Trim();
                if (DateTime.TryParse(cleanDate, out result))
                    return result;

                return DateTime.Now;
            }
            catch
            {
                return DateTime.Now;
            }
        }

        private string GetSourceName(string url)
        {
            try
            {
                var uri = new Uri(NormalizeUrl(url));
                var host = uri.Host.Replace("www.", "");

                var sourceMappings = new Dictionary<string, string>
                {
                    { "ria.ru", "РИА Новости" },
                    { "tass.ru", "ТАСС" },
                    { "rbc.ru", "РБК" },
                    { "lenta.ru", "Лента.ру" },
                    { "vedomosti.ru", "Ведомости" },
                    { "interfax.ru", "Интерфакс" },
                    { "kommersant.ru", "Коммерсант" },
                    { "news.yandex.ru", "Яндекс.Новости" },
                    { "yandex.ru", "Яндекс" },
                    { "news.google.com", "Google Новости" },
                };

                foreach (var mapping in sourceMappings)
                {
                    if (host.Contains(mapping.Key))
                        return mapping.Value;
                }

                // Возвращаем красивое имя из домена
                var parts = host.Split('.');
                if (parts.Length > 1)
                {
                    return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(parts[0]);
                }

                return host;
            }
            catch
            {
                return "Источник";
            }
        }

        // ДЛЯ ОБРАТНОЙ СОВМЕСТИМОСТИ
        public async Task<List<NewsItem>> ParseRssFeedAsync(string feedUrl, string sourceName)
        {
            return await ParseRssContentAsync(feedUrl, sourceName);
        }

        public async Task<List<NewsItem>> ParsePendingUrlsAsync(List<string> pendingUrls)
        {
            var results = new List<NewsItem>();

            foreach (var url in pendingUrls)
            {
                Console.WriteLine($"🔍 Глубокий поиск RSS для: {url}");

                // Пробуем стандартные пути RSS
                var standardPaths = new[] { "/rss", "/feed", "/rss.xml", "/atom.xml" };

                foreach (var path in standardPaths)
                {
                    var testUrl = url.TrimEnd('/') + path;
                    try
                    {
                        var news = await ParseRssContentAsync(testUrl, GetSourceName(url));
                        if (news.Any() && !news[0].Title.Contains("Ошибка"))
                        {
                            results.AddRange(news);
                            break;
                        }
                    }
                    catch
                    {
                        // Продолжаем пробовать другие пути
                    }
                }
            }

            return results;
        }
    }
}