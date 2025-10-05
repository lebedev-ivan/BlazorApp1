// Services/PythonSummarizer.cs
using System.Net.Http;
using System.Text.Json;
using NewsAggregator.Models;

namespace NewsAggregator.Services
{
    public class PythonSummarizer
    {
        private readonly HttpClient _httpClient;
        private readonly string _pythonServiceUrl = "http://localhost:8000";

        public PythonSummarizer()
        {
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        }

        // Основной метод для пакетной обработки
        public async Task<List<string>> SummarizeNewsBatchAsync(List<(string content, string title)> newsItems)
        {
            var results = new List<string>();
            var batchSize = 5;

            for (int i = 0; i < newsItems.Count; i += batchSize)
            {
                var batch = newsItems.Skip(i).Take(batchSize).ToList();
                Console.WriteLine($"🧠 AI: Обрабатываю пачку {i / batchSize + 1}/{(newsItems.Count + batchSize - 1) / batchSize}");

                try
                {
                    var batchRequest = batch.Select(item => new
                    {
                        text = item.content,
                        title = item.title
                    }).ToList();

                    var response = await _httpClient.PostAsJsonAsync($"{_pythonServiceUrl}/batch_summarize", batchRequest);

                    if (response.IsSuccessStatusCode)
                    {
                        var result = await response.Content.ReadFromJsonAsync<BatchSummaryResponse>();
                        if (result?.results != null)
                        {
                            results.AddRange(result.results.Select(r => r.summary));
                            Console.WriteLine($"✅ AI: Обработано {result.results.Count} новостей в пачке");
                        }
                        else
                        {
                            results.AddRange(batch.Select(item => GetFallbackSummary(item.content)));
                        }
                    }
                    else
                    {
                        results.AddRange(batch.Select(item => GetFallbackSummary(item.content)));
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка пакетной обработки: {ex.Message}");
                    results.AddRange(batch.Select(item => GetFallbackSummary(item.content)));
                }

                if (i + batchSize < newsItems.Count)
                {
                    await Task.Delay(500);
                }
            }

            return results;
        }

        // Новый метод со статистикой
        public async Task<(List<(string summary, string ai_status)>, AIStats)> SummarizeNewsBatchWithStatsAsync(
            List<(string content, string title)> newsItems)
        {
            var results = new List<(string summary, string ai_status)>();
            var batchSize = 3; // Уменьшаем размер батча
            var totalStats = new AIStats();

            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5)); // Ограничение времени

            for (int i = 0; i < newsItems.Count; i += batchSize)
            {
                if (cts.Token.IsCancellationRequested) break;

                var batch = newsItems.Skip(i).Take(batchSize).ToList();
                Console.WriteLine($"🧠 AI: Обрабатываю пачку {i / batchSize + 1}/{(newsItems.Count + batchSize - 1) / batchSize}");

                try
                {
                    var batchRequest = batch.Select(item => new
                    {
                        text = item.content?.Length > 2000 ? item.content.Substring(0, 2000) : item.content,
                        title = item.title
                    }).ToList();

                    var response = await _httpClient.PostAsJsonAsync($"{_pythonServiceUrl}/batch_summarize", batchRequest, cts.Token);

                    if (response.IsSuccessStatusCode)
                    {
                        var result = await response.Content.ReadFromJsonAsync<BatchSummaryResponse>(cancellationToken: cts.Token);
                        if (result?.results != null && result.statistics != null)
                        {
                            results.AddRange(result.results.Select(r => (r.summary, r.ai_status ?? "fallback")));
                        }
                        else
                        {
                            results.AddRange(batch.Select(item => (GetFallbackSummary(item.content), "fallback")));
                            totalStats.fallback_used += batch.Count;
                        }
                    }
                    else
                    {
                        results.AddRange(batch.Select(item => (GetFallbackSummary(item.content), "fallback")));
                        totalStats.fallback_used += batch.Count;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка пакетной обработки: {ex.Message}");
                    results.AddRange(batch.Select(item => (GetFallbackSummary(item.content), "fallback")));
                    totalStats.fallback_used += batch.Count;
                }

                if (i + batchSize < newsItems.Count)
                {
                    await Task.Delay(500);
                }
            }

            totalStats.total_processed = results.Count;
            return (results, totalStats);
        }

        public async Task<string> SummarizeNewsAsync(string content, string title)
        {
            if (string.IsNullOrWhiteSpace(content) || content.Length < 80)
            {
                return GetFallbackSummary(content);
            }

            try
            {
                var request = new { text = content, title = title };
                var response = await _httpClient.PostAsJsonAsync($"{_pythonServiceUrl}/summarize", request);

                if (response.IsSuccessStatusCode)
                {
                    var result = await response.Content.ReadFromJsonAsync<PythonSummaryResponse>();
                    var summary = result?.summary ?? GetFallbackSummary(content);

                    if (IsGoodSummary(summary, content))
                    {
                        return summary;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Ошибка Python сервиса: {ex.Message}");
            }

            return GetFallbackSummary(content);
        }

        private string GetFallbackSummary(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return "Описание недоступно";

            var sentences = content.Split('.', '!', '?')
                                  .Where(s => !string.IsNullOrWhiteSpace(s))
                                  .Take(2)
                                  .ToArray();
            return string.Join(". ", sentences) + ".";
        }

        private bool IsGoodSummary(string summary, string original)
        {
            if (string.IsNullOrWhiteSpace(summary)) return false;
            if (summary.Length < 20) return false;
            if (summary.ToLower().Contains("summary generation failed")) return false;
            if (summary.Contains('�')) return false;
            if (summary.Length >= original.Length * 0.8) return false;
            return true;
        }

        public async Task<bool> IsServiceAvailableAsync()
        {
            try
            {
                var response = await _httpClient.GetAsync($"{_pythonServiceUrl}/");
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }
    }

    public class PythonSummaryResponse
    {
        public string summary { get; set; } = string.Empty;
    }

    public class BatchSummaryResponse
    {
        public List<BatchResult> results { get; set; } = new();
        public double total_time { get; set; }
        public double avg_time_per_text { get; set; }
        public int total_processed { get; set; }
        public AIStats statistics { get; set; } = new();
    }

    public class BatchResult
    {
        public int index { get; set; }
        public string summary { get; set; } = string.Empty;
        public bool success { get; set; }
        public string ai_status { get; set; } = "fallback";
    }
}