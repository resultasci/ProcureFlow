using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProcureFlow.Business.Ai;

/// <summary>Google Gemini REST API (generateContent) istemcisi.</summary>
public sealed class GeminiTextGenerator : IAiTextGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly AiOptions _options;

    public GeminiTextGenerator(HttpClient http, AiOptions options)
    {
        _http = http;
        _options = options;
    }

    public string ProviderName => $"Google Gemini ({_options.Model})";
    public bool IsConfigured => _options.IsConfigured;

    public async Task<string> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new AiNotConfiguredException();

        var url = $"{_options.Endpoint.TrimEnd('/')}/models/{Uri.EscapeDataString(_options.Model)}:generateContent";
        var body = new GeminiRequest(
            new GeminiContent(null, new[] { new GeminiPart(prompt.SystemInstruction) }),
            new[] { new GeminiContent("user", new[] { new GeminiPart(prompt.UserText) }) },
            new GeminiGenerationConfig(prompt.Temperature, prompt.JsonResponse ? "application/json" : null));

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        // Anahtar URL yerine başlıkta gönderilir; böylece günlüklerde/adres çubuğunda görünmez.
        request.Headers.Add("x-goog-api-key", _options.ApiKey);
        request.Content = JsonContent.Create(body, options: JsonOptions);

        HttpResponseMessage response;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds)));
            response = await _http.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiServiceException("Yapay zeka servisi zamanında yanıt vermedi. Lütfen tekrar deneyin.");
        }
        catch (HttpRequestException ex)
        {
            throw new AiServiceException("Yapay zeka servisine bağlanılamadı. İnternet bağlantınızı kontrol edin.\n\nAyrıntı: " + ex.Message);
        }

        using (response)
        {
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new AiServiceException(DescribeError(response.StatusCode, json));
            return ExtractText(json);
        }
    }

    /// <summary>Gemini yanıtından model metnini çıkarır (düşünce/thought parçaları atlanır).</summary>
    internal static string ExtractText(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
        {
            var reason = root.TryGetProperty("promptFeedback", out var fb) && fb.TryGetProperty("blockReason", out var br)
                ? br.GetString() : "bilinmiyor";
            throw new AiServiceException($"Yapay zeka bu isteğe yanıt üretmedi (neden: {reason}).");
        }

        var candidate = candidates[0];
        var text = new StringBuilder();
        if (candidate.TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
        {
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True) continue;
                if (part.TryGetProperty("text", out var t)) text.Append(t.GetString());
            }
        }

        if (text.Length == 0)
        {
            var finish = candidate.TryGetProperty("finishReason", out var fr) ? fr.GetString() : "bilinmiyor";
            throw new AiServiceException($"Yapay zeka boş yanıt döndürdü (bitiş nedeni: {finish}).");
        }

        return text.ToString().Trim();
    }

    private static string DescribeError(HttpStatusCode status, string body)
    {
        string? message = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var m))
                message = m.GetString();
        }
        catch (JsonException)
        {
            // Hata gövdesi JSON değilse durum koduyla yetinilir.
        }

        var summary = status switch
        {
            HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                => "API anahtarı geçersiz veya bu model için yetkisi yok.",
            HttpStatusCode.NotFound => "Model bulunamadı. appsettings.json içindeki \"Ai:Model\" değerini kontrol edin.",
            HttpStatusCode.TooManyRequests => "Yapay zeka kullanım kotası doldu. Biraz bekleyip tekrar deneyin.",
            _ when (int)status >= 500 => "Yapay zeka servisi geçici olarak yanıt veremiyor. Tekrar deneyin.",
            _ => $"Yapay zeka servisi hata döndürdü ({(int)status})."
        };
        return message is null ? summary : $"{summary}\n\nAyrıntı: {message}";
    }

    private sealed record GeminiRequest(GeminiContent SystemInstruction, GeminiContent[] Contents, GeminiGenerationConfig GenerationConfig);
    private sealed record GeminiContent(string? Role, GeminiPart[] Parts);
    private sealed record GeminiPart(string Text);
    private sealed record GeminiGenerationConfig(double Temperature, string? ResponseMimeType);
}
