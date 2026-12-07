using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

#nullable enable

namespace Private_universalis_v1
{
    public class ApiClient
    {
        private readonly HttpClient _client;

        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public ApiClient(HttpClient client)
        {
            _client = client;
        }

        public async Task<T?> GetAsync<T>(string url)
        {
            try
            {
                HttpResponseMessage response =
                    await _client.GetAsync(url, HttpCompletionOption.ResponseContentRead);

                response.EnsureSuccessStatusCode();

                string json = await response.Content.ReadAsStringAsync();

                return JsonSerializer.Deserialize<T>(
                    json,
                    _jsonOptions
                );
            }
            catch (TaskCanceledException ex)
            {
                Console.WriteLine($"Request timed out or was cancelled: {ex.Message}");
                return default;
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"HTTP error: {ex.Message}");
                return default;
            }
            catch (JsonException ex)
            {
                Console.WriteLine($"JSON parsing error: {ex.Message}");
                return default;
            }
        }
    }


}
