using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ostrovok;

/// <summary>Своя нейросеть для помощника. Ключ вписывает сам человек, хранится он зашифрованным средствами Windows и уходит только тому сервису, чей он.</summary>
static class Ai
{
    public record Kind(string Id, string Name, string Model, string Url);
    public static readonly Kind[] Kinds =
    [
        new("claude", "Claude", "claude-opus-5-6", "https://api.anthropic.com/v1/messages"), new("openai", "ChatGPT", "gpt-5-mini", "https://api.openai.com/v1/chat/completions"),
        new("gemini", "Gemini", "gemini-flash-latest", "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions"), new("deepseek", "DeepSeek", "deepseek-chat", "https://api.deepseek.com/chat/completions"),
        new("openrouter", "OpenRouter", "openrouter/auto", "https://openrouter.ai/api/v1/chat/completions"), new("groq", "Groq", "llama-3.3-70b-versatile", "https://api.groq.com/openai/v1/chat/completions")
    ];
    static Settings S => Settings.S; static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(60) };
    static readonly byte[] salt = Encoding.UTF8.GetBytes("Ostrovok.Ai");
    public static string Key
    {
        get { try { return string.IsNullOrEmpty(S.AiKey) ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(S.AiKey), salt, DataProtectionScope.CurrentUser)); } catch { return ""; } }
        set { value = value.Trim(); S.AiKey = value == "" ? null : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), salt, DataProtectionScope.CurrentUser)); if (value != "") S.AiKind = Guess(value) ?? S.AiKind; S.AiModel = null; Settings.Save(); history.Clear(); }
    }
    public static bool On => !string.IsNullOrEmpty(S.AiKey); public static Kind Now => Kinds.FirstOrDefault(k => k.Id == S.AiKind) ?? Kinds[0]; public static string Model => string.IsNullOrWhiteSpace(S.AiModel) ? Now.Model : S.AiModel.Trim();
    /// <summary>Сервис узнаётся по началу ключа. У ChatGPT и DeepSeek они похожи, там можно выбрать руками.</summary>
    public static string Guess(string k) => k.StartsWith("sk-ant-") ? "claude" : k.StartsWith("AIza") || k.StartsWith("AQ.") ? "gemini" : k.StartsWith("sk-or-") ? "openrouter" : k.StartsWith("gsk_") ? "groq" : k.StartsWith("sk-proj-") ? "openai" : null;

    static readonly List<(string Role, string Text)> history = new(); static DateTime last;
    /// <summary>Спрашивает нейросеть. Последние вопросы помнит десять минут, чтобы понимать «а почему?».</summary>
    public static async Task<(string Text, string Error)> Ask(string q, bool chat = true)
    {
        var key = Key; if (key == "") return (null, "Ключ не читается. Впишите его заново"); var k = Now; if ((DateTime.Now - last).TotalMinutes > 10) history.Clear(); last = DateTime.Now; var msgs = (chat ? history : []).Append((Role: "user", Text: q)).Select(m => new { role = m.Role, content = m.Text }).ToArray();
        var lang = Voice.Langs.FirstOrDefault(l => l.Code == S.AsstLang).Name ?? "Русский"; var sys = $"Ты голосовой помощник программы «Островок» на компьютере с Windows. Сегодня {DateTime.Now:dd.MM.yyyy}. Отвечай на языке: {lang}. Отвечай коротко, одним-тремя предложениями, обычным текстом без разметки и списков: ответ прочитают вслух. Если не знаешь, так и скажи.";
        try
        {
            using var r = new HttpRequestMessage(HttpMethod.Post, k.Url); object body;
            if (k.Id == "claude") { r.Headers.Add("x-api-key", key); r.Headers.Add("anthropic-version", "2023-06-01"); r.Headers.Add("anthropic-beta", "server-side-fallback-2026-07-01"); body = new { model = Model, max_tokens = 16000, system = sys, messages = msgs, output_config = new { effort = "low" }, fallbacks = "default" }; }
            else { r.Headers.Authorization = new("Bearer", key); body = new { model = Model, messages = msgs.Prepend(new { role = "system", content = sys }).ToArray() }; }
            r.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"); using var a = await http.SendAsync(r); var text = await a.Content.ReadAsStringAsync();
            if (!a.IsSuccessStatusCode) { Program.Log($"нейросеть {k.Id}: {(int)a.StatusCode}"); return (null, (int)a.StatusCode switch { 401 or 403 => $"{k.Name} не принял ключ", 402 => $"На счету {k.Name} кончились деньги", 404 => $"У {k.Name} нет модели «{Model}». Впишите другую", 429 => $"{k.Name} просит подождать: слишком много вопросов или кончился лимит", >= 500 => $"{k.Name} сейчас не отвечает", _ => text.Contains("credit balance") ? $"На счету {k.Name} кончились деньги" : $"{k.Name} ответил ошибкой {(int)a.StatusCode}" }); }
            var ans = Parse(k.Id, text, out var refused); if (string.IsNullOrWhiteSpace(ans)) return (null, refused ? "Нейросеть не стала отвечать на этот вопрос" : "Пустой ответ. Спросите ещё раз");
            ans = ans.Replace("**", "").Trim(); if (chat) { history.Add(("user", q)); history.Add(("assistant", ans)); if (history.Count > 12) history.RemoveRange(0, 2); } return (ans, null);
        }
        catch (TaskCanceledException) { return (null, "Нейросеть думает слишком долго"); }
        catch (HttpRequestException) { return (null, "Нет связи с нейросетью. Проверьте интернет"); }
        catch (Exception e) { Program.Log("нейросеть: " + e.Message); return (null, "Не получилось спросить нейросеть"); }
    }
    public static string Parse(string kind, string json, out bool refused)
    {
        refused = false; using var d = JsonDocument.Parse(json); var e = d.RootElement;
        if (kind == "claude") { refused = e.TryGetProperty("stop_reason", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() == "refusal"; return refused ? null : string.Concat(e.GetProperty("content").EnumerateArray().Where(c => c.GetProperty("type").GetString() == "text").Select(c => c.GetProperty("text").GetString())); }
        return e.GetProperty("choices")[0].GetProperty("message").GetProperty("content") is { ValueKind: JsonValueKind.String } c2 ? c2.GetString() : null;
    }
}
