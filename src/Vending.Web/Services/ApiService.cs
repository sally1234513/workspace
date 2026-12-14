using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Vending.Shared;
using Vending.Web.Models;

namespace Vending.Web.Services;

/// <summary>Клиент REST API (JWT-токен хранится в защищённой cookie сессии).</summary>
public class ApiService(HttpClient http, IHttpContextAccessor accessor)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private string? Token => accessor.HttpContext?.User.FindFirst("access_token")?.Value;

    private HttpRequestMessage Create(HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        if (Token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body is not null)
            req.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        return req;
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null)
    {
        using var resp = await http.SendAsync(Create(method, url, body));
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            string message;
            try
            {
                using var doc = JsonDocument.Parse(text);
                message = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() ?? "Ошибка" : "Ошибка";
            }
            catch { message = text.Length > 200 ? text[..200] : text; }
            throw new ApiException(message, (int)resp.StatusCode);
        }
        return string.IsNullOrWhiteSpace(text) ? default! : JsonSerializer.Deserialize<T>(text, Json)!;
    }

    public Task<T> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url);
    public Task<T> PostAsync<T>(string url, object? body = null) => SendAsync<T>(HttpMethod.Post, url, body);
    public Task<T> PutAsync<T>(string url, object? body = null) => SendAsync<T>(HttpMethod.Put, url, body);

    // ------------------------------- Авторизация -----------------------------------
    public async Task<LoginResponse?> LoginAsync(string email, string password)
    {
        using var resp = await http.SendAsync(Create(HttpMethod.Post, "/api/auth/login", new LoginRequest(email, password)));
        if (!resp.IsSuccessStatusCode) return null;
        return JsonSerializer.Deserialize<LoginResponse>(await resp.Content.ReadAsStringAsync(), Json);
    }

    public async Task LogoutAsync()
    {
        var refresh = accessor.HttpContext?.User.FindFirst("refresh_token")?.Value;
        if (refresh is null) return;
        try { await SendAsync<object>(HttpMethod.Post, "/api/auth/logout", new RefreshRequest(refresh)); } catch { /* ignore */ }
    }

    // ------------------------------- Торговые автоматы ----------------------------
    public Task<PagedResult<MachineDto>> GetMachinesAsync(string? search = null) =>
        GetAsync<PagedResult<MachineDto>>("/api/machines?pageSize=200" + (string.IsNullOrWhiteSpace(search) ? "" : "&search=" + Uri.EscapeDataString(search)));

    public async Task<ImportResultDto> ImportAsync(IFormFile file, bool commit)
    {
        using var form = new MultipartFormDataContent();
        var stream = file.OpenReadStream();
        form.Add(new StreamContent(stream), "file", file.FileName);
        using var req = Create(HttpMethod.Post, "/api/machines/import?commit=" + (commit ? "true" : "false"));
        req.Content = form;
        using var resp = await http.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new ApiException(text.Length > 300 ? text[..300] : text, (int)resp.StatusCode);
        return JsonSerializer.Deserialize<ImportResultDto>(text, Json)!;
    }

    // ------------------------------- Календарь -------------------------------------
    public Task<CalendarResponse> GetCalendarAsync(DateTime from, DateTime to, int? machineId)
    {
        var q = $"/api/maintenance/calendar?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        if (machineId is > 0) q += "&machineId=" + machineId;
        return GetAsync<CalendarResponse>(q);
    }

    // ------------------------------- График работ ---------------------------------
    public Task<ScheduleDto> GetScheduleAsync(DateTime from, DateTime to) =>
        GetAsync<ScheduleDto>($"/api/schedule?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    public Task<List<WorkOrderDto>> GetOrdersAsync(DateTime from, DateTime to) =>
        GetAsync<List<WorkOrderDto>>($"/api/work-orders?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    public Task<GenerateResult> GenerateAsync(DateTime date) => PostAsync<GenerateResult>($"/api/work-orders/generate?date={date:yyyy-MM-dd}");
    public Task<AssignResultDto> AssignDayAsync(DateTime date) => PostAsync<AssignResultDto>($"/api/work-orders/assign?date={date:yyyy-MM-dd}");
    public Task<AssignResultDto> AssignWeekAsync(DateTime date) => PostAsync<AssignResultDto>($"/api/work-orders/assign-week?startDate={date:yyyy-MM-dd}");
    public Task<CommitResult> CommitAsync(DateTime date) => PostAsync<CommitResult>($"/api/work-orders/commit?date={date:yyyy-MM-dd}");
    public Task<CreateOrderResult> CreateOrderAsync(WorkOrderCreateDto dto) => PostAsync<CreateOrderResult>("/api/work-orders", dto);
    public Task<AssignOrderResult> AssignOrderAsync(int id, WorkOrderAssignDto dto) => PutAsync<AssignOrderResult>($"/api/work-orders/{id}/assign", dto);
    public Task<WorkOrderDto> SetStatusAsync(int id, string code, string? comment) => PostAsync<WorkOrderDto>($"/api/work-orders/{id}/status", new WorkOrderStatusDto(code, comment));
    public Task<List<LookupItem>> GetTypesAsync() => GetAsync<List<LookupItem>>("/api/work-orders/types");
}

public class ApiException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
