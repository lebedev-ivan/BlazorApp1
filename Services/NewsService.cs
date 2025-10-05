// NewsService.cs
using NewsAggregator.Models;
using System.Text.RegularExpressions;
using System.Collections.Concurrent;

namespace NewsAggregator.Services
{
    public class NewsService
    {
        private readonly List<NewsItem> _allNewsItems = new();
        private readonly List<ExtendedNewsSource> _userSources = new();
        private readonly List<string> _clickedNews = new();
        private readonly DataService _dataService;
        private readonly RssParserService _rssParserService;
        private readonly TelegramParserService _telegramParserService;
        private readonly NewsApiService _newsApiService;
        private bool _isInitialized = false;
        private readonly PythonSummarizer _pythonSummarizer;

        // Настройки пагинации
        private const int PageSize = 50;
        private int _currentPage = 0;

        // Кэши для оптимизации
        private readonly ConcurrentDictionary<string, string> _titleCache = new();
        private Dictionary<string, List<NewsItem>> _newsGroupsCache;

        // Делегат для прогресса
        public delegate Task ProgressHandler(int current, int total, string sourceName);

        public NewsService(DataService dataService,
                         RssParserService rssParserService,
                         TelegramParserService telegramParserService,
                         NewsApiService newsApiService,
                         PythonSummarizer pythonSummarizer)
        {
            _dataService = dataService;
            _rssParserService = rssParserService;
            _telegramParserService = telegramParserService;
            _newsApiService = newsApiService;
            _pythonSummarizer = pythonSummarizer;
        }

        public async Task LoadNewsFromRssUrlsAsync(List<string> rssUrls)
        {
            _allNewsItems.Clear();
            _currentPage = 0;

            foreach (var rssUrl in rssUrls)
            {
                try
                {
                    Console.WriteLine($"📥 Загрузка из: {rssUrl}");
                    var news = await _rssParserService.ParseRssFeedAsync(rssUrl, GetSourceNameFromUrl(rssUrl));
                    _allNewsItems.AddRange(news);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка загрузки {rssUrl}: {ex.Message}");
                }
            }

            // Убираем дубликаты
            var uniqueNews = _allNewsItems
                .GroupBy(n => n.Title)
                .Select(g => g.First())
                .OrderByDescending(n => n.PublishedDate)
                .ToList();

            _allNewsItems.Clear();
            _allNewsItems.AddRange(uniqueNews);

            Console.WriteLine($"✅ Всего загружено: {_allNewsItems.Count} уникальных новостей");
        }

        private string GetSourceNameFromUrl(string url)
        {
            var sourceMappings = new Dictionary<string, string>
    {
        { "ria.ru", "РИА Новости" },
        { "tass.ru", "ТАСС" },
        { "rbc.ru", "РБК" },
        { "lenta.ru", "Лента.ру" },
        { "vedomosti.ru", "Ведомости" },
        { "interfax.ru", "Интерфакс" },
        { "kommersant.ru", "Коммерсант" },
        { "fontanka.ru", "Фонтанка" },
        { "bbc.co.uk", "BBC" },
        { "dw.com", "Deutsche Welle" },
        { "meduza.io", "Медуза" },
        { "yandex.ru", "Яндекс" },
        { "google.com", "Google" },
        { "vc.ru", "VC.ru" },
        { "habr.com", "Хабр" }
    };

            foreach (var mapping in sourceMappings)
            {
                if (url.Contains(mapping.Key))
                    return mapping.Value;
            }

            return "Источник";
        }

        // В NewsService.cs
        // Services/NewsService.cs (только измененные методы)
        public async Task<(List<NewsItem> enhancedNews, AIStats stats)> EnhanceNewsWithAIAsync()
        {
            Console.WriteLine("🧠 AI: Начинаю улучшение новостей...");

            var isAiAvailable = await _pythonSummarizer.IsServiceAvailableAsync();
            if (!isAiAvailable)
            {
                Console.WriteLine("⚠️ Python AI сервис недоступен");
                return (new List<NewsItem>(), new AIStats());
            }

            // Подготавливаем новости для пакетной обработки
            var newsToProcess = _allNewsItems
                .Where(news => !string.IsNullOrWhiteSpace(news.FullContent) &&
                               news.FullContent.Length > 100)
                .Select((news, index) => new
                {
                    Content = news.FullContent,
                    Title = news.Title,
                    Index = index,
                    NewsItem = news
                })
                .ToList();

            if (!newsToProcess.Any())
            {
                Console.WriteLine("ℹ️ Нет новостей для обработки AI");
                return (new List<NewsItem>(), new AIStats());
            }

            Console.WriteLine($"🧠 AI: Обрабатываю {newsToProcess.Count} новостей пакетами...");

            // Получаем суммаризации пачками с AI статусом
            var (summaries, aiStats) = await _pythonSummarizer.SummarizeNewsBatchWithStatsAsync(
                newsToProcess.Select(x => (x.Content, x.Title)).ToList()
            );

            // Обновляем новости и собираем улучшенные
            var enhancedNews = new List<NewsItem>();

            for (int i = 0; i < Math.Min(summaries.Count, newsToProcess.Count); i++)
            {
                var newsItem = newsToProcess[i].NewsItem;
                var (summary, aiStatus) = summaries[i];

                if (!string.IsNullOrWhiteSpace(summary) && summary != newsItem.Summary)
                {
                    // Обновляем статус в зависимости от результата AI
                    if (aiStatus == "processed")
                    {
                        newsItem.MarkAsAIEnhanced(summary);
                    }
                    else if (aiStatus == "rejected")
                    {
                        newsItem.MarkAsAIRejected();
                        newsItem.Summary = summary; // Все равно устанавливаем summary
                    }
                    else // fallback
                    {
                        newsItem.MarkAsFallback(summary);
                    }

                    enhancedNews.Add(newsItem);
                }
            }

            Console.WriteLine($"🎉 AI: Улучшено {enhancedNews.Count} из {newsToProcess.Count} новостей!");
            BuildNewsGroupsCache();

            return (enhancedNews, aiStats);
        }

        public AIStats GetAIStats()
        {
            var processedNews = _allNewsItems.Where(n => n.AIStatus != AIProcessingStatus.NotProcessed).ToList();

            return new AIStats
            {
                ai_processed = processedNews.Count(n => n.AIStatus == AIProcessingStatus.Processed),
                ai_rejected = processedNews.Count(n => n.AIStatus == AIProcessingStatus.Rejected),
                fallback_used = processedNews.Count(n => n.AIStatus == AIProcessingStatus.FallbackUsed),
                total_processed = processedNews.Count
            };
        }

        // В NewsService.cs
        public async Task LoadAllNewsWithAIAsync(ProgressHandler progressHandler = null)
        {
            // Сначала загружаем новости как обычно
            await LoadAllNewsAsync(progressHandler);

            // Затем улучшаем их с помощью AI
            await EnhanceNewsWithAIAsync(); // Теперь это тоже async Task
        }

        public async Task InitializeAsync()
        {
            if (_isInitialized) return;

            var savedSources = await _dataService.LoadSourcesAsync();

            if (savedSources.Any())
            {
                _userSources.Clear();
                _userSources.AddRange(savedSources.Cast<ExtendedNewsSource>());

                // ✅ ДОБАВЛЯЕМ NewsAPI источники, даже если есть сохраненные
                await AddNewsApiSourcesAsync();
            }
            else
            {
                // ✅ Первый запуск - загружаем все источники
                await LoadDefaultSourcesAsync();
            }

            _isInitialized = true;
        }

        private async Task LoadDefaultSourcesAsync()
        {
            _userSources.Clear();

            // 1. Загружаем NewsAPI источники
            await AddNewsApiSourcesAsync();

            // 2. Добавляем основные RSS источники с корректными URL
            var rssSources = new List<ExtendedNewsSource>
    {
        new ExtendedNewsSource {
            Name = "РИА Новости 📰",
            Url = "https://ria.ru/export/rss2/index.xml",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "ТАСС 📰",
            Url = "https://tass.ru/rss/v2.xml",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "Интерфакс 📰",
            Url = "https://www.interfax.ru/rss.asp",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "Коммерсантъ 📰",
            Url = "https://www.kommersant.ru/RSS/news.xml",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "РБК 📰",
            Url = "https://rssexport.rbc.ru/rbcnews/news/30/full.rss",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "Лента.ру 📰",
            Url = "https://lenta.ru/rss",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "Ведомости 📰",
            Url = "https://www.vedomosti.ru/rss/news",
            Provider = SourceProvider.RSS
        },
        new ExtendedNewsSource {
            Name = "VC.ru 📰",
            Url = "https://vc.ru/rss",
            Provider = SourceProvider.RSS
        }
    };

            _userSources.AddRange(rssSources);
            await SaveSourcesAsync();
        }

        private async Task AddNewsApiSourcesAsync()
        {
            Console.WriteLine("🔄 Загрузка источников NewsAPI...");
            var newsApiSources = await _newsApiService.GetAvailableSourcesAsync("us");

            if (newsApiSources.Any())
            {
                // Фильтруем только российские источники и убираем дубликаты
                var newNewsApiSources = newsApiSources
                    .Where(source => !_userSources.Any(existing => existing.OriginalId == source.OriginalId))
                    .Take(20) // Ограничиваем количество
                    .ToList();

                if (newNewsApiSources.Any())
                {
                    _userSources.AddRange(newNewsApiSources);
                    Console.WriteLine($"✅ NewsAPI: Добавлено {newNewsApiSources.Count} источников");
                }
            }
            else
            {
                // Fallback - основные российские СМИ
                var fallbackSources = new List<ExtendedNewsSource>
        {
            new ExtendedNewsSource {
                Id = "newsapi_ria-ru",
                Name = "РИА Новости 📡",
                Url = "newsapi://ria-ru",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "ria-ru",
                IsEnabled = true
            },
            new ExtendedNewsSource {
                Id = "newsapi_tass",
                Name = "ТАСС 📡",
                Url = "newsapi://tass",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "tass",
                IsEnabled = true
            },
            new ExtendedNewsSource {
                Id = "newsapi_interfax",
                Name = "Интерфакс 📡",
                Url = "newsapi://interfax",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "interfax",
                IsEnabled = true
            },
            new ExtendedNewsSource {
                Id = "newsapi_kommersant",
                Name = "Коммерсантъ 📡",
                Url = "newsapi://kommersant",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "kommersant",
                IsEnabled = true
            },
            new ExtendedNewsSource {
                Id = "newsapi_rbc",
                Name = "РБК 📡",
                Url = "newsapi://rbc",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "rbc",
                IsEnabled = true
            },
            new ExtendedNewsSource {
                Id = "newsapi_lenta",
                Name = "Лента.ру 📡",
                Url = "newsapi://lenta",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "lenta",
                IsEnabled = true
            },
            new ExtendedNewsSource {
                Id = "newsapi_gazeta",
                Name = "Газета.Ru 📡",
                Url = "newsapi://gazeta-ru",
                Provider = SourceProvider.NewsAPI,
                OriginalId = "gazeta-ru",
                IsEnabled = true
            }
        };

                var newFallbackSources = fallbackSources
                    .Where(source => !_userSources.Any(existing => existing.OriginalId == source.OriginalId))
                    .ToList();

                if (newFallbackSources.Any())
                {
                    _userSources.AddRange(newFallbackSources);
                    Console.WriteLine($"✅ NewsAPI Fallback: Добавлено {newFallbackSources.Count} источников");
                }
            }
        }

        // В NewsService.cs обновляем метод LoadAllNewsAsync
        public async Task LoadAllNewsAsync(ProgressHandler progressHandler = null)
        {
            _allNewsItems.Clear();
            _titleCache.Clear();
            _newsGroupsCache = null;

            var activeSources = GetActiveSources();
            Console.WriteLine($"🎯 Активных источников: {activeSources.Count}");

            // 📡 1. ОДИН запрос к NewsAPI для ВСЕХ NewsAPI источников
            var newsApiSources = activeSources.Where(s => s.Provider == SourceProvider.NewsAPI).ToList();
            if (newsApiSources.Any())
            {
                Console.WriteLine($"📡 NewsAPI: Загрузка новостей для {newsApiSources.Count} источников...");
                var newsApiResults = await _newsApiService.GetTopHeadlinesAsync("us", pageSize: 100);
                _allNewsItems.AddRange(newsApiResults);
                Console.WriteLine($"✅ NewsAPI: {newsApiResults.Count} новостей");

                if (progressHandler != null)
                {
                    await progressHandler(1, activeSources.Count + 1, $"NewsAPI ({newsApiResults.Count} новостей)");
                }
            }

            // 📰 2. Загрузка RSS и Telegram источников с ВАШИМ улучшенным парсером
            var otherSources = activeSources.Where(s => s.Provider != SourceProvider.NewsAPI).ToList();
            int current = 0;
            int total = otherSources.Count;

            foreach (var source in otherSources)
            {
                current++;
                try
                {
                    List<NewsItem> newsFromSource;

                    if (IsTelegramSource(source.Url))
                    {
                        newsFromSource = await _telegramParserService.ParseTelegramChannelAsync(source.Url);
                    }
                    else
                    {
                        // ИСПОЛЬЗУЕМ ВАШ УЛУЧШЕННЫЙ ПАРСЕР
                        newsFromSource = await LoadRssWithFallbackAsync(source.Url, source.Name);
                    }

                    _allNewsItems.AddRange(newsFromSource);
                    Console.WriteLine($"✅ {source.Name}: {newsFromSource.Count} новостей");

                    if (progressHandler != null)
                    {
                        await progressHandler(current + 1, activeSources.Count + 1, source.Name);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка загрузки {source.Name}: {ex.Message}");

                    if (progressHandler != null)
                    {
                        await progressHandler(current + 1, activeSources.Count + 1, $"{source.Name} (ошибка)");
                    }
                }

                await Task.Delay(100); // Пауза между запросами
            }

            // Статистика
            var newsApiCount = _allNewsItems.Count(n => n.Source != "NewsAPI" && !n.Source.Contains("📰") && !n.Source.Contains("📲"));
            var rssCount = _allNewsItems.Count(n => n.Source.Contains("📰"));
            var telegramCount = _allNewsItems.Count(n => n.Source.Contains("📲"));

            Console.WriteLine($"📊 NewsAPI: {newsApiCount} новостей");
            Console.WriteLine($"📊 RSS: {rssCount} новостей");
            Console.WriteLine($"📊 Telegram: {telegramCount} новостей");

            // Сортируем по дате
            _allNewsItems.Sort((a, b) => b.PublishedDate.CompareTo(a.PublishedDate));
            _currentPage = 0;
            BuildNewsGroupsCache();

            Console.WriteLine($"🎉 ВСЕГО ЗАГРУЖЕНО: {_allNewsItems.Count} новостей из {activeSources.Count} источников");
        }

        // Дополнительный метод в NewsService для надежной загрузки RSS
        // Дополнительный метод в NewsService для надежной загрузки RSS
        // В методе LoadRssWithFallbackAsync добавляем очистку контента
        private async Task<List<NewsItem>> LoadRssWithFallbackAsync(string url, string name)
        {
            try
            {
                Console.WriteLine($"🔍 Загрузка RSS для: {name} ({url})");

                // Прямой парсинг RSS без лишних проверок
                var news = await _rssParserService.ParseRssFeedAsync(url, name);

                if (news.Any() && !news.All(n => n.Title.Contains("Ошибка RSS")))
                {
                    // ОЧИЩАЕМ КОНТЕНТ КАЖДОЙ НОВОСТИ
                    foreach (var newsItem in news)
                    {
                        if (!string.IsNullOrEmpty(newsItem.FullContent))
                        {
                            newsItem.FullContent = CleanNewsContent(newsItem.FullContent);
                        }
                    }

                    Console.WriteLine($"✅ Успешно загружено {news.Count} новостей из {name}");
                    return news;
                }

                // Если RSS не сработал, пробуем альтернативные URL
                var alternativeUrls = GetAlternativeRssUrls(url);
                foreach (var alternativeUrl in alternativeUrls)
                {
                    Console.WriteLine($"🔄 Попытка альтернативного URL: {alternativeUrl}");
                    news = await _rssParserService.ParseRssFeedAsync(alternativeUrl, name);

                    if (news.Any() && !news.All(n => n.Title.Contains("Ошибка RSS")))
                    {
                        // ОЧИЩАЕМ КОНТЕНТ КАЖДОЙ НОВОСТИ
                        foreach (var newsItem in news)
                        {
                            if (!string.IsNullOrEmpty(newsItem.FullContent))
                            {
                                Console.WriteLine($"ДО очистки: {newsItem.Title}");
                                Console.WriteLine($"FullContent до: {newsItem.FullContent?.Substring(0, Math.Min(200, newsItem.FullContent.Length))}");

                                newsItem.FullContent = CleanNewsContent(newsItem.FullContent);

                                Console.WriteLine($"FullContent после: {newsItem.FullContent}");
                                Console.WriteLine("---");
                            }
                        }

                        Console.WriteLine($"✅ Успешно загружено {news.Count} новостей с альтернативного URL");
                        return news;
                    }
                }

                // Fallback - возвращаем сообщение об ошибке
                Console.WriteLine($"❌ Все попытки загрузки RSS для {name} провалились");
                return new List<NewsItem>
        {
            new NewsItem
            {
                Id = Guid.NewGuid().ToString(),
                Title = "Не удалось загрузить новости",
                Summary = $"Проблема с RSS лентой {name}",
                FullContent = $"URL: {url}\nПроверьте доступность RSS ленты.\n\n" +
                            $"Попробованные URL:\n- {url}\n" +
                            string.Join("\n- ", alternativeUrls),
                Source = name,
                SourceUrl = url,
                PublishedDate = DateTime.Now
            }
        };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Критическая ошибка RSS {name}: {ex.Message}");
                return new List<NewsItem>
        {
            new NewsItem
            {
                Id = Guid.NewGuid().ToString(),
                Title = "Ошибка загрузки",
                Summary = $"Исключение при загрузке {name}",
                FullContent = $"Ошибка: {ex.Message}\n\nURL: {url}",
                Source = name,
                SourceUrl = url,
                PublishedDate = DateTime.Now
            }
        };
            }
        }
        private List<string> GetAlternativeRssUrls(string originalUrl)
        {
            var alternatives = new Dictionary<string, List<string>>
    {
        {
            "https://vc.ru/rss",
            new List<string>
            {
                "https://vc.ru/rss/all",
                "https://vc.ru/feed",
                "https://vc.ru/rss/news"
            }
        },
        {
            "https://ria.ru/export/rss2/index.xml",
            new List<string>
            {
                "https://ria.ru/export/rss2/index.xml",
                "https://ria.ru/lenta"
            }
        },
        {
            "https://www.interfax.ru/rss.asp",
            new List<string>
            {
                "https://www.interfax.ru/rss.asp",
                "https://www.interfax.ru/rss/news.xml"
            }
        },
        {
            "https://rssexport.rbc.ru/rbcnews/news/30/full.rss",
            new List<string>
            {
                "https://rssexport.rbc.ru/rbcnews/news/30/full.rss",
                "https://rssexport.rbc.ru/rbcnews/news"
            }
        }
    };

            // Находим подходящие альтернативы для данного URL
            var normalizedOriginal = NormalizeUrl(originalUrl);

            foreach (var key in alternatives.Keys)
            {
                if (NormalizeUrl(key) == normalizedOriginal)
                {
                    return alternatives[key];
                }
            }

            // Если URL нет в списке, возвращаем несколько вариантов на основе домена
            try
            {
                var uri = new Uri(originalUrl);
                var domain = uri.Host.ToLower();

                if (domain.Contains("vc.ru"))
                {
                    return new List<string>
            {
                "https://vc.ru/rss/all",
                "https://vc.ru/feed"
            };
                }

                // Общие альтернативные пути для любых сайтов
                return new List<string>
        {
            originalUrl.TrimEnd('/') + "/rss",
            originalUrl.TrimEnd('/') + "/feed",
            originalUrl.TrimEnd('/') + "/rss.xml"
        };
            }
            catch
            {
                return new List<string>();
            }
        }

        private string GetKnownRssFeed(string siteUrl)
        {
            try
            {
                var normalizedUrl = NormalizeUrl(siteUrl);
                var domain = new Uri(normalizedUrl).Host.ToLower();

                var knownFeeds = new Dictionary<string, string>
        {
            { "vc.ru", "https://vc.ru/rss" },
            { "ria.ru", "https://ria.ru/export/rss2/index.xml" },
            { "tass.ru", "https://tass.ru/rss/v2.xml" },
            { "interfax.ru", "https://www.interfax.ru/rss.asp" },
            { "kommersant.ru", "https://www.kommersant.ru/RSS/news.xml" },
            { "rbc.ru", "https://rssexport.rbc.ru/rbcnews/news/30/full.rss" },
            { "lenta.ru", "https://lenta.ru/rss" },
            { "vedomosti.ru", "https://www.vedomosti.ru/rss/news" }
        };

                // Проверяем точное совпадение домена
                if (knownFeeds.ContainsKey(domain))
                {
                    return knownFeeds[domain];
                }

                // Проверяем частичное совпадение
                foreach (var knownDomain in knownFeeds.Keys)
                {
                    if (domain.Contains(knownDomain))
                    {
                        return knownFeeds[knownDomain];
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка в GetKnownRssFeed для {siteUrl}: {ex.Message}");
            }

            return null;
        }

        private string GetAlternativeRssUrl(string originalUrl)
        {
            var alternatives = new Dictionary<string, string>
    {
        { "https://vc.ru/rss", "https://vc.ru/feed" },
        { "https://www.interfax.ru/rss.asp", "https://www.interfax.ru/rss.asp?sec=1465" },
        { "https://rssexport.rbc.ru/rbcnews/news/30/full.rss", "https://rssexport.rbc.ru/rbcnews/news" }
    };

            return alternatives.GetValueOrDefault(originalUrl);
        }

        // 🔧 Остальные методы остаются практически без изменений, но с поддержкой ExtendedNewsSource

        public List<ExtendedNewsSource> GetSources() => _userSources.OrderBy(s => s.Name).ToList();

        public async Task AddSourceAsync(ExtendedNewsSource source)
        {
            source.Url = NormalizeUrl(source.Url);
            if (!_userSources.Any(s => NormalizeUrl(s.Url) == source.Url))
            {
                _userSources.Add(source);
                await SaveSourcesAsync();
            }
        }

        public async Task RemoveSourceAsync(string sourceId)
        {
            var source = _userSources.FirstOrDefault(s => s.Id == sourceId);
            if (source != null)
            {
                _userSources.Remove(source);
                await SaveSourcesAsync();
            }
        }

        public async Task ToggleSourceAsync(string sourceId)
        {
            var source = _userSources.FirstOrDefault(s => s.Id == sourceId);
            if (source != null)
            {
                source.IsEnabled = !source.IsEnabled;
                await SaveSourcesAsync();
            }
        }

        public List<ExtendedNewsSource> GetActiveSources() => _userSources.Where(s => s.IsEnabled).ToList();

        public bool IsDuplicateSource(string url)
        {
            var normalizedUrl = NormalizeUrl(url);
            return _userSources.Any(s => NormalizeUrl(s.Url) == normalizedUrl);
        }

        // 📊 Методы для статистики
        public (int newsApiCount, int rssCount, int telegramCount) GetSourcesStats()
        {
            var active = GetActiveSources();
            return (
                active.Count(s => s.Provider == SourceProvider.NewsAPI),
                active.Count(s => s.Provider == SourceProvider.RSS),
                active.Count(s => s.Provider == SourceProvider.Telegram)
            );
        }

        public (int newsApiNews, int rssNews) GetNewsStats()
        {
            return (
                _allNewsItems.Count(n => n.Source.Contains("📡") || n.Source == "NewsAPI"),
                _allNewsItems.Count(n => !n.Source.Contains("📡") && n.Source != "NewsAPI")
            );
        }

        // 🔧 Вспомогательные методы (остаются как были)
        public void TrackNewsClick(string newsId) => _clickedNews.Add(newsId);

        public bool IsTelegramSource(string url)
        {
            var normalizedUrl = NormalizeUrl(url);
            return normalizedUrl.Contains("t.me/") ||
                   normalizedUrl.Contains("telegram.org/") ||
                   normalizedUrl.Contains("telegram.me/") ||
                   Regex.IsMatch(normalizedUrl, @"^[a-zA-Z0-9_]+$");
        }

        private string NormalizeUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            try
            {
                url = url.ToLowerInvariant().Trim();
                url = Regex.Replace(url, "^https?://", "");
                url = Regex.Replace(url, "^www\\.", "");
                url = url.TrimEnd('/');
                return url;
            }
            catch
            {
                return url.ToLowerInvariant().Trim();
            }
        }

        private async Task SaveSourcesAsync()
        {
            await _dataService.SaveSourcesAsync(_userSources.Cast<NewsSource>().ToList());
        }

        // 📄 Методы пагинации и работы с новостями (остаются без изменений)
        public List<NewsItem> GetNewsPage()
        {
            var uniqueNews = GetUniqueNews();
            var startIndex = _currentPage * PageSize;

            if (startIndex >= uniqueNews.Count)
                return new List<NewsItem>();

            return uniqueNews
                .Skip(startIndex)
                .Take(PageSize)
                .ToList();
        }

        public List<NewsItem> LoadNextPage()
        {
            _currentPage++;
            return GetNewsPage();
        }

        public bool HasMoreNews()
        {
            var uniqueNews = GetUniqueNews();
            return (_currentPage + 1) * PageSize < uniqueNews.Count;
        }

        private List<NewsItem> GetUniqueNews()
        {
            if (_newsGroupsCache == null)
                BuildNewsGroupsCache();

            return _newsGroupsCache.Values
                .Select(group => group.First())
                .OrderByDescending(n => n.PublishedDate)
                .ToList();
        }

        public int GetTotalNewsCount() => GetUniqueNews().Count;

        public int GetRemainingNewsCount()
        {
            var uniqueNews = GetUniqueNews();
            var displayedCount = (_currentPage + 1) * PageSize;
            return Math.Max(0, uniqueNews.Count - displayedCount);
        }

        private void BuildNewsGroupsCache()
        {
            _newsGroupsCache = _allNewsItems
                .AsParallel()
                .GroupBy(n => GetFastNormalizedTitle(n.Title))
                .ToDictionary(g => g.Key, g => g.OrderBy(n => n.PublishedDate).ToList());
        }

        private string GetFastNormalizedTitle(string title)
        {
            return _titleCache.GetOrAdd(title, t =>
            {
                if (string.IsNullOrWhiteSpace(t)) return "";
                return t.ToLowerInvariant()
                    .Replace(",", "").Replace(".", "").Replace("!", "").Replace("?", "")
                    .Replace(":", "").Replace(";", "").Replace("-", " ")
                    .Replace("  ", " ").Trim();
            });
        }

        public NewsWithAlternatives? FindNewsAlternatives(string newsId)
        {
            if (_newsGroupsCache == null)
                BuildNewsGroupsCache();

            var mainNews = _allNewsItems.FirstOrDefault(n => n.Id == newsId);
            if (mainNews == null) return null;

            var mainNormalized = GetFastNormalizedTitle(mainNews.Title);

            if (_newsGroupsCache.TryGetValue(mainNormalized, out var group))
            {
                var earliestNews = group.First();
                var alternatives = group.Where(n => n.Id != newsId).ToList();

                return new NewsWithAlternatives
                {
                    MainNews = mainNews,
                    EarliestVersion = earliestNews,
                    AlternativeSources = alternatives,
                    TotalInGroup = group.Count
                };
            }

            return new NewsWithAlternatives { MainNews = mainNews, AlternativeSources = new List<NewsItem>() };
        }

        public bool HasAnyDuplicates(string newsId)
        {
            if (_newsGroupsCache == null)
                BuildNewsGroupsCache();

            var news = _allNewsItems.FirstOrDefault(n => n.Id == newsId);
            if (news == null) return false;

            var normalizedTitle = GetFastNormalizedTitle(news.Title);
            return _newsGroupsCache.TryGetValue(normalizedTitle, out var group) && group.Count > 1;
        }

        // В NewsService.cs добавляем метод
        public async Task<string> LoadFullArticleContent(string articleUrl)
        {
            if (string.IsNullOrEmpty(articleUrl) || articleUrl == "#")
                return "Полный текст недоступен";

            try
            {
                using var client = new HttpClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");
                client.Timeout = TimeSpan.FromSeconds(10);

                var html = await client.GetStringAsync(articleUrl);
                return ExtractArticleContent(html);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка загрузки контента из {articleUrl}: {ex.Message}");
                return "Не удалось загрузить полный текст статьи";
            }
        }

        private string ExtractArticleContent(string html)
        {
            try
            {
                // Упрощенный парсинг HTML для Ведомостей
                // Ищем основной контент статьи
                var contentStart = html.IndexOf("<article") > 0 ? html.IndexOf("<article") : html.IndexOf("<div class=\"article-content\"");
                if (contentStart == -1) contentStart = html.IndexOf("<div class=\"content\"");

                if (contentStart > 0)
                {
                    var contentEnd = html.IndexOf("</article>", contentStart);
                    if (contentEnd == -1) contentEnd = html.IndexOf("<div class=\"article-footer\"", contentStart);
                    if (contentEnd == -1) contentEnd = html.IndexOf("</div><!-- end content -->", contentStart);

                    if (contentEnd > contentStart)
                    {
                        var content = html.Substring(contentStart, contentEnd - contentStart);

                        // Очищаем HTML теги
                        content = Regex.Replace(content, @"<[^>]+>", " ");
                        content = Regex.Replace(content, @"\s+", " ");

                        return content.Trim();
                    }
                }

                // Fallback: ищем по ключевым фразам
                var phrases = new[] { "Одного из организаторов", "На курорте", "Тело было обнаружено", "В результате" };
                foreach (var phrase in phrases)
                {
                    var phraseIndex = html.IndexOf(phrase);
                    if (phraseIndex > 0)
                    {
                        var endIndex = html.IndexOf("</div>", phraseIndex);
                        if (endIndex > phraseIndex)
                        {
                            var content = html.Substring(phraseIndex, endIndex - phraseIndex);
                            content = Regex.Replace(content, @"<[^>]+>", " ");
                            content = Regex.Replace(content, @"\s+", " ");
                            return content.Trim();
                        }
                    }
                }

                return "Не удалось извлечь содержимое статьи";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка парсинга HTML: {ex.Message}");
                return "Ошибка при обработке содержимого статьи";
            }
        }

        public int GetTotalDuplicatesCount(string newsId)
        {
            if (_newsGroupsCache == null)
                BuildNewsGroupsCache();

            var news = _allNewsItems.FirstOrDefault(n => n.Id == newsId);
            if (news == null) return 0;

            var normalizedTitle = GetFastNormalizedTitle(news.Title);
            return _newsGroupsCache.TryGetValue(normalizedTitle, out var group) ? group.Count - 1 : 0;
        }

        private string CleanNewsContent(string htmlContent)
        {
            if (string.IsNullOrEmpty(htmlContent)) return htmlContent;

            // Удаляем HTML теги
            var clean = Regex.Replace(htmlContent, @"<[^>]+>", " ");

            // Удаляем специфичные для Ведомостей технические блоки
            var patternsToRemove = new[]
            {
        @"Ведомости\s+Газета\s+Газета\s+Телеграм\s+Телеграм.*?Войти",
        @"Бизнес\s+Экономика\s+Финансы\s+Инвестиции.*?Мнения",
        @"Главная\s*/\s*[^/]+\s*/\s*\d+\s+час(а|ов)\s+назад",
        @"Ведомости\s+Чтобы дочитать статью.*?сохраните ee",
        @"Скопировать ссылку\s+Читайте нас в Telegram",
        @"Хотите скрыть рекламу\?.*?Оформите подписку",
        @"\{.*?\}", // JSON-LD данные
        @"Подписка\s+Реклама.*?Обратная связь",
        @"127018.*?info@vedomosti\.ru",
        @"Нажимая кнопку.*?персональных данных",
        @"Скачать для iOS\s+Скачать для Android",
        @"Любое использование материалов.*?Российской Федерации",
        @"Новости, аналитика, прогнозы.*",
        @"Ведомости&amp;.*",
        @"\b(RU|EN)\b.*?\d{2}:\d{2}",
        @"published_imestamp.*?\d+",
        @"Вадимистр:.*?\d{2}:\d{2}",
        @"aug-vedom.*",
        @"ВФ\d+.*",
        // Удаляем списки других новостей
        @"/\s*(Политика|Общество|Спорт|Экономика)\s*[^/]+/\s*[^.]+\..*?(?=\s{2,}|$)",
        // Удаляем технические части заголовков
        @" - Фотогалереи Идеи управления Город.*",
        @" - Ведомости.*",
    };

            foreach (var pattern in patternsToRemove)
            {
                clean = Regex.Replace(clean, pattern, "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            }

            // Удаляем множественные пробелы и переносы
            clean = Regex.Replace(clean, @"\s+", " ").Trim();

            // Ищем начало реального контента по ключевым фразам
            var startPhrases = new[]
            {
        "Одного из организаторов",
        "На курорте",
        "Тело было обнаружено",
        "Ее тело было обнаружено",
        "В результате",
        "По данным",
        "Сообщается",
        "Как стало известно"
    };

            foreach (var phrase in startPhrases)
            {
                var startIndex = clean.IndexOf(phrase);
                if (startIndex > 0)
                {
                    clean = clean.Substring(startIndex);
                    break;
                }
            }

            // Если нашли реальный контент, берем первые 3-4 предложения
            var sentences = clean.Split('.', '!', '?')
                                .Where(s => !string.IsNullOrWhiteSpace(s.Trim()) && s.Trim().Length > 20)
                                .Take(4)
                                .ToArray();

            var result = string.Join(". ", sentences).Trim();

            // Если получился хороший результат, возвращаем его
            if (result.Length >= 50)
            {
                return result + ".";
            }

            // Если очистка слишком агрессивная, возвращаем оригинал с ограничением
            return clean.Length > 500 ? clean.Substring(0, 500) + "..." : clean;
        }
    }
}