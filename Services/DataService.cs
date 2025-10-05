using System.Text.Json;
using NewsAggregator.Models;

namespace NewsAggregator.Services
{
    public class DataService
    {
        private const string DataFile = "appdata.json";

        public async Task SaveSourcesAsync(List<NewsSource> sources)
        {
            try
            {
                // Сохраняем как ExtendedNewsSource для поддержки новых полей
                var extendedSources = sources.Select(s =>
                {
                    if (s is ExtendedNewsSource extended)
                        return extended;

                    return new ExtendedNewsSource
                    {
                        Id = s.Id,
                        Name = s.Name,
                        Url = s.Url,
                        IsEnabled = s.IsEnabled,
                        AddedDate = s.AddedDate,
                        Provider = SourceProvider.RSS // По умолчанию для старых источников
                    };
                }).ToList();

                var data = new ExtendedAppData { Sources = extendedSources };
                var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(DataFile, json);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка сохранения: {ex.Message}");
            }
        }

        public async Task<List<NewsSource>> LoadSourcesAsync()
        {
            try
            {
                if (File.Exists(DataFile))
                {
                    var json = await File.ReadAllTextAsync(DataFile);

                    // Сначала пробуем десериализовать как ExtendedAppData
                    try
                    {
                        var data = JsonSerializer.Deserialize<ExtendedAppData>(json);
                        if (data?.Sources != null)
                        {
                            return data.Sources.Cast<NewsSource>().ToList();
                        }
                    }
                    catch
                    {
                        // Если не получилось, пробуем старый формат
                        var data = JsonSerializer.Deserialize<LegacyAppData>(json);
                        if (data?.Sources != null)
                        {
                            // Конвертируем старые источники в ExtendedNewsSource
                            return data.Sources.Select(s => new ExtendedNewsSource
                            {
                                Id = s.Id,
                                Name = s.Name,
                                Url = s.Url,
                                IsEnabled = s.IsEnabled,
                                AddedDate = s.AddedDate,
                                Provider = SourceProvider.RSS
                            }).Cast<NewsSource>().ToList();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка загрузки: {ex.Message}");
            }

            return new List<NewsSource>();
        }

        // Новый класс для хранения ExtendedNewsSource
        private class ExtendedAppData
        {
            public List<ExtendedNewsSource> Sources { get; set; } = new();
        }

        // Старый класс для обратной совместимости
        private class LegacyAppData
        {
            public List<NewsSource> Sources { get; set; } = new();
        }
    }
}