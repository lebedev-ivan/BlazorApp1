// Models/NewsItem.cs
namespace NewsAggregator.Models
{
    public class NewsItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Title { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string FullContent { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string SourceUrl { get; set; } = string.Empty;
        public DateTime PublishedDate { get; set; } = DateTime.Now;
        public string? ImageUrl { get; set; }

        // AI улучшения
        public bool IsEnhancedByAI { get; set; } = false;
        public DateTime? AIEnhancedDate { get; set; }
        public string? OriginalSummary { get; set; }

        // AI статус - ИСПРАВЛЕНО: используем enum вместо string
        public AIProcessingStatus AIStatus { get; set; } = AIProcessingStatus.NotProcessed;
        public bool WasRejectedByAI { get; set; } = false;
        public string AIRejectionReason { get; set; } = string.Empty;
        public string AISummaryType { get; set; } = "original";

        // Методы для работы с AI улучшениями
        public void MarkAsAIEnhanced(string enhancedSummary, string summaryType = "ai_enhanced")
        {
            if (!IsEnhancedByAI)
            {
                OriginalSummary = Summary;
            }

            Summary = enhancedSummary;
            IsEnhancedByAI = true;
            AIEnhancedDate = DateTime.Now;
            AIStatus = AIProcessingStatus.Processed;
            WasRejectedByAI = false;
            AISummaryType = summaryType;
            AIRejectionReason = string.Empty;
        }

        public void MarkAsAIRejected(string reason = "AI не смог обработать новость")
        {
            AIStatus = AIProcessingStatus.Rejected;
            WasRejectedByAI = true;
            AISummaryType = "ai_rejected";
            AIRejectionReason = reason;

            if (string.IsNullOrEmpty(Summary) || Summary == OriginalSummary)
            {
                Summary = "К сожалению, AI-агент не может выделить ключевую информацию в новости такого формата";
            }
        }

        public void MarkAsFallback(string fallbackSummary)
        {
            if (!IsEnhancedByAI)
            {
                OriginalSummary = Summary;
            }

            Summary = fallbackSummary;
            AIStatus = AIProcessingStatus.FallbackUsed;
            WasRejectedByAI = false;
            AISummaryType = "fallback";
            AIRejectionReason = string.Empty;
        }

        // Метод для получения статуса AI в виде строки для отображения
        public string GetAIStatusDisplay()
        {
            return AIStatus switch
            {
                AIProcessingStatus.Processed => "✓ Улучшено AI",
                AIProcessingStatus.Rejected => "⚠ AI не смог обработать",
                AIProcessingStatus.FallbackUsed => "🔄 Упрощенное описание",
                AIProcessingStatus.NotProcessed => "⏳ Не обработано",
                _ => "❓ Неизвестно"
            };
        }
    }

    public class NewsWithAlternatives
    {
        public NewsItem MainNews { get; set; } = new();
        public NewsItem? EarliestVersion { get; set; }
        public List<NewsItem> AlternativeSources { get; set; } = new();
        public int TotalInGroup { get; set; }
        public double SimilarityScore { get; set; }

        // AI статистика для всей группы
        public AIStats GroupAIStats
        {
            get
            {
                var allNews = GetAllNews();
                return new AIStats
                {
                    ai_processed = allNews.Count(n => n.AIStatus == AIProcessingStatus.Processed),
                    ai_rejected = allNews.Count(n => n.AIStatus == AIProcessingStatus.Rejected),
                    fallback_used = allNews.Count(n => n.AIStatus == AIProcessingStatus.FallbackUsed),
                    total_processed = allNews.Count(n => n.AIStatus != AIProcessingStatus.NotProcessed)
                };
            }
        }

        // Методы для работы с группой
        public void AddAlternative(NewsItem newsItem, double similarityScore = 0.8)
        {
            AlternativeSources.Add(newsItem);
            TotalInGroup++;
            SimilarityScore = Math.Max(SimilarityScore, similarityScore);

            // Обновляем самую раннюю версию если нужно
            if (EarliestVersion == null || newsItem.PublishedDate < EarliestVersion.PublishedDate)
            {
                EarliestVersion = newsItem;
            }
        }

        public bool HasAlternatives => AlternativeSources.Any();
        public int TotalSources => 1 + AlternativeSources.Count;

        // Получить все новости группы включая основную
        public List<NewsItem> GetAllNews()
        {
            var allNews = new List<NewsItem> { MainNews };
            allNews.AddRange(AlternativeSources);
            return allNews;
        }

        // Получить все источники группы
        public List<string> GetAllSources()
        {
            var sources = new List<string> { MainNews.Source };
            sources.AddRange(AlternativeSources.Select(n => n.Source));
            return sources.Distinct().ToList();
        }
    }

    // Перечисление для статусов AI обработки
    public enum AIProcessingStatus
    {
        NotProcessed = 0,
        Processed = 1,
        Rejected = 2,
        FallbackUsed = 3
    }

    public class AIStats
    {
        public int ai_processed { get; set; }
        public int ai_rejected { get; set; }
        public int fallback_used { get; set; }
        public int total_processed { get; set; }

        public int TotalNews => ai_processed + ai_rejected + fallback_used;

        public void Add(AIStats other)
        {
            ai_processed += other.ai_processed;
            ai_rejected += other.ai_rejected;
            fallback_used += other.fallback_used;
            total_processed += other.total_processed;
        }
    }
}