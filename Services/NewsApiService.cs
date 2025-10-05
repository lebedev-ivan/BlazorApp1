using NewsAPI;
using NewsAPI.Models;
using NewsAPI.Constants;
using NewsAggregator.Models;
using System.Text.RegularExpressions;
using System.Net;
using System.Text.RegularExpressions;

namespace NewsAggregator.Services
{
    public class NewsApiService
    {
        private readonly NewsApiClient _newsApiClient;
        private readonly IConfiguration _configuration;

        public NewsApiService(IConfiguration configuration)
        {
            _configuration = configuration;
            var apiKey = _configuration["NewsApi:Key"] ?? throw new ArgumentException("NewsAPI key not found");
            _newsApiClient = new NewsApiClient(apiKey);
        }

        public async Task<List<NewsItem>> GetTopHeadlinesAsync(string country = "us", int pageSize = 100)
        {
            try
            {
                Console.WriteLine($"📡 NewsAPI: Загрузка топ-новостей ({country}, {pageSize} шт)");

                var request = new TopHeadlinesRequest
                {
                    Country = GetCountry(country),
                    PageSize = pageSize,
                    Language = Languages.EN // Используем английский вместо русского
                };

                var response = await _newsApiClient.GetTopHeadlinesAsync(request);

                // Используем правильное сравнение статуса
                if (response.Status.ToString().ToLower() == "ok")
                {
                    var newsItems = response.Articles
                        .Where(article => !string.IsNullOrWhiteSpace(article.Title))
                        .Select(article => new NewsItem
                        {
                            Id = $"newsapi_{Guid.NewGuid()}",
                            Title = article.Title.Trim(),
                            Summary = article.Description?.Trim() ?? "",
                            FullContent = (article.Content?.Trim() ?? article.Description?.Trim() ?? "")
                                        .Replace("[+", ""),
                            Source = article.Source.Name ?? "NewsAPI",
                            SourceUrl = article.Url ?? "#",
                            PublishedDate = article.PublishedAt ?? DateTime.Now,
                            ImageUrl = article.UrlToImage
                        })
                        .ToList();

                    Console.WriteLine($"✅ NewsAPI: Успешно загружено {newsItems.Count} новостей");
                    return newsItems;
                }
                else
                {
                    Console.WriteLine($"❌ NewsAPI ошибка: {response.Status} - {response.Error?.Message}");
                    return new List<NewsItem>();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка NewsAPI: {ex.Message}");
                return new List<NewsItem>();
            }
        }

        public async Task<List<ExtendedNewsSource>> GetAvailableSourcesAsync(string country = "us")
        {
            try
            {
                Console.WriteLine($"🔍 NewsAPI: Запрос источников для {country}...");

                // Вместо анализа статей, используем фиксированный список популярных источников
                var popularSources = new List<(string id, string name)>
        {
            ("abc-news", "ABC News"),
            ("associated-press", "Associated Press"),
            ("bbc-news", "BBC News"),
            ("cbs-news", "CBS News"),
            ("cnn", "CNN"),
            ("fox-news", "Fox News"),
            ("nbc-news", "NBC News"),
            ("reuters", "Reuters"),
            ("the-washington-post", "Washington Post"),
            ("the-wall-street-journal", "Wall Street Journal"),
            ("bloomberg", "Bloomberg"),
            ("politico", "Politico"),
            ("ars-technica", "Ars Technica"),
            ("wired", "Wired"),
            ("the-verge", "The Verge"),
            ("techcrunch", "TechCrunch"),
            ("npr", "NPR"),
            ("axios", "Axios"),
            ("usa-today", "USA Today"),
            ("time", "Time")
        };

                var sources = popularSources.Select(source => new ExtendedNewsSource
                {
                    Id = $"newsapi_{source.id}",
                    Name = $"{source.name} 📡",
                    Url = $"newsapi://{source.id}",
                    Provider = SourceProvider.NewsAPI,
                    OriginalId = source.id,
                    IsEnabled = true
                }).ToList();

                Console.WriteLine($"✅ NewsAPI: Создано {sources.Count} популярных источников");
                return sources;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка получения источников NewsAPI: {ex.Message}");
                return GetFallbackNewsApiSources();
            }
        }

        public async Task<List<NewsItem>> GetEverythingAsync(string query, int pageSize = 50)
        {
            try
            {
                Console.WriteLine($"🔍 NewsAPI: Поиск по запросу '{query}'");

                var request = new EverythingRequest
                {
                    Q = query,
                    PageSize = pageSize,
                    Language = Languages.EN, // Используем английский
                    SortBy = SortBys.PublishedAt
                };

                var response = await _newsApiClient.GetEverythingAsync(request);

                if (response.Status.ToString().ToLower() == "ok")
                {
                    var newsItems = response.Articles
                        .Where(article => !string.IsNullOrWhiteSpace(article.Title))
                        .Select(article => new NewsItem
                        {
                            Id = $"newsapi_{Guid.NewGuid()}",
                            Title = article.Title.Trim(),
                            Summary = article.Description?.Trim() ?? "",
                            FullContent = (article.Content?.Trim() ?? article.Description?.Trim() ?? "")
                                        .Replace("[+", ""),
                            Source = article.Source.Name ?? "NewsAPI",
                            SourceUrl = article.Url ?? "#",
                            PublishedDate = article.PublishedAt ?? DateTime.Now,
                            ImageUrl = article.UrlToImage
                        })
                        .ToList();

                    Console.WriteLine($"✅ NewsAPI Everything: {newsItems.Count} новостей по запросу '{query}'");
                    return newsItems;
                }
                else
                {
                    Console.WriteLine($"❌ NewsAPI Everything ошибка: {response.Status}");
                    return new List<NewsItem>();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка NewsAPI Everything: {ex.Message}");
                return new List<NewsItem>();
            }
        }

        public async Task<bool> CheckApiKeyAsync()
        {
            try
            {
                var request = new TopHeadlinesRequest
                {
                    Country = Countries.US,
                    PageSize = 1
                };

                var response = await _newsApiClient.GetTopHeadlinesAsync(request);

                if (response.Status.ToString().ToLower() == "ok")
                {
                    Console.WriteLine("✅ NewsAPI ключ работает");
                    return true;
                }
                else if (response.Status.ToString().ToLower() == "unauthorized")
                {
                    Console.WriteLine("❌ NewsAPI: Неверный API ключ");
                    return false;
                }
                else
                {
                    Console.WriteLine($"⚠️ NewsAPI: {response.Status} - {response.Error?.Message}");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка проверки API ключа: {ex.Message}");
                return false;
            }
        }

        private Countries GetCountry(string country)
        {
            return country.ToLower() switch
            {
                "ru" => Countries.RU,
                "gb" => Countries.GB,
                "de" => Countries.DE,
                "fr" => Countries.FR,
                _ => Countries.US // По умолчанию США
            };
        }

        private async Task<string> GetFullContentAsync(string url)
        {
            if (string.IsNullOrEmpty(url) || url == "#")
                return string.Empty;

            try
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");
                client.Timeout = TimeSpan.FromSeconds(10);

                var response = await client.GetStringAsync(url);
                return CleanHtml(response);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка загрузки контента из {url}: {ex.Message}");
                return string.Empty;
            }
        }

        private string CleanHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return html;

            // Удаляем HTML теги
            var clean = Regex.Replace(html, @"<[^>]+>", " ");
            // Удаляем лишние пробелы
            clean = Regex.Replace(clean, @"\s+", " ");
            // Удаляем специальные символы NewsAPI
            clean = clean.Replace("[+", "").Replace("chars", "").Trim();

            return clean;
        }

        private List<ExtendedNewsSource> GetFallbackNewsApiSources()
        {
            Console.WriteLine("🔄 Используем fallback источники NewsAPI");
            return new List<ExtendedNewsSource>
    {
        new ExtendedNewsSource {
            Id = "newsapi_bbc-news",
            Name = "BBC News 📡",
            Url = "newsapi://bbc-news",
            Provider = SourceProvider.NewsAPI,
            OriginalId = "bbc-news",
            IsEnabled = true
        },
        new ExtendedNewsSource {
            Id = "newsapi_cnn",
            Name = "CNN 📡",
            Url = "newsapi://cnn",
            Provider = SourceProvider.NewsAPI,
            OriginalId = "cnn",
            IsEnabled = true
        },
        new ExtendedNewsSource {
            Id = "newsapi_reuters",
            Name = "Reuters 📡",
            Url = "newsapi://reuters",
            Provider = SourceProvider.NewsAPI,
            OriginalId = "reuters",
            IsEnabled = true
        },
        new ExtendedNewsSource {
            Id = "newsapi_associated-press",
            Name = "Associated Press 📡",
            Url = "newsapi://associated-press",
            Provider = SourceProvider.NewsAPI,
            OriginalId = "associated-press",
            IsEnabled = true
        }
    };
        }
    }
}