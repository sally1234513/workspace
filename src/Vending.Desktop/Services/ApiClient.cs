using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vending.Shared;

namespace Vending.Desktop.Services;

public class ApiException(string message, int statusCode = 0) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Клиент REST API с JWT-авторизацией и обновлением токена.</summary>
public class ApiClient
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly string _sessionFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VendingDesktop", "session.json");

    public string BaseUrl { get; set; } = Environment.GetEnvironmentVariable("VENDING_API_URL") ?? "http://localhost:5080";
    public string? AccessToken { get; private set; }
    public string? RefreshToken { get; private set; }
    public UserDto? CurrentUser { get; private set; }

    private string Full(string url) => url.StartsWith("http") ? url : BaseUrl.TrimEnd('/') + url;

    // ------------------------------- Авторизация -----------------------------------
    public async Task<LoginResponse> LoginAsync(string login, string password)
    {
        var resp = await SendAsync<LoginResponse>(HttpMethod.Post, "/api/auth/login", new LoginRequest(login, password), false);
        AccessToken = resp.AccessToken;
        RefreshToken = resp.RefreshToken;
        CurrentUser = resp.User;
        SaveSession();
        return resp;
    }

    public async Task<bool> TryAutoLoginAsync()
    {
        try
        {
            if (!File.Exists(_sessionFile)) return false;
            var saved = JsonSerializer.Deserialize<LoginResponse>(await File.ReadAllTextAsync(_sessionFile), Json);
            if (saved is null || string.IsNullOrWhiteSpace(saved.RefreshToken)) return false;
            RefreshToken = saved.RefreshToken;
            if (!await RefreshAsync()) return false;
            return true;
        }
        catch { return false; }
    }

    public async Task LogoutAsync()
    {
        try
        {
            if (RefreshToken is not null)
                await SendAsync<object>(HttpMethod.Post, "/api/auth/logout", new RefreshRequest(RefreshToken), false);
        }
        catch { /* ignore */ }
        AccessToken = null; RefreshToken = null; CurrentUser = null;
        try { if (File.Exists(_sessionFile)) File.Delete(_sessionFile); } catch { /* ignore */ }
    }

    private async Task<bool> RefreshAsync()
    {
        try
        {
            var resp = await SendAsync<LoginResponse>(HttpMethod.Post, "/api/auth/refresh-token", new RefreshRequest(RefreshToken!), false);
            AccessToken = resp.AccessToken; RefreshToken = resp.RefreshToken; CurrentUser = resp.User;
            SaveSession();
            return true;
        }
        catch { return false; }
    }

    private void SaveSession()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_sessionFile)!);
            File.WriteAllText(_sessionFile, JsonSerializer.Serialize(new LoginResponse(AccessToken ?? "", RefreshToken ?? "", 0, CurrentUser!)));
        }
        catch { /* ignore */ }
    }

    // ------------------------------- Общие вызовы ---------------------------------
    public Task<T> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url);
    public Task<T> PostAsync<T>(string url, object? body = null) => SendAsync<T>(HttpMethod.Post, url, body);
    public Task<T> PutAsync<T>(string url, object? body = null) => SendAsync<T>(HttpMethod.Put, url, body);
    public Task<T> DeleteAsync<T>(string url) => SendAsync<T>(HttpMethod.Delete, url);

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null, bool retry = true)
    {
        using var req = new HttpRequestMessage(method, Full(url));
        if (AccessToken is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        if (body is not null)
            req.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        using var resp = await SendWithDiagnosticsAsync(req);
        if (resp.StatusCode == HttpStatusCode.Unauthorized && retry && RefreshToken is not null && await RefreshAsync())
            return await SendAsync<T>(method, url, body, false);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new ApiException(ParseError(text, resp.StatusCode), (int)resp.StatusCode);
        return string.IsNullOrWhiteSpace(text) ? default! : JsonSerializer.Deserialize<T>(text, Json)!;
    }

    private async Task<HttpResponseMessage> SendWithDiagnosticsAsync(HttpRequestMessage request)
    {
        var method = request.Method;
        var url = request.RequestUri?.ToString() ?? BaseUrl;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        ApiDiagnostics.RequestStarted("Desktop", method, url);
        try
        {
            var response = await _http.SendAsync(request);
            ApiDiagnostics.RequestCompleted("Desktop", method, url, (int)response.StatusCode, timer.ElapsedMilliseconds);
            return response;
        }
        catch (Exception ex)
        {
            ApiDiagnostics.RequestFailed("Desktop", method, url, ex, timer.ElapsedMilliseconds);
            throw;
        }
    }

    private static string ParseError(string text, HttpStatusCode status)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("message", out var m)) return m.GetString() ?? "Ошибка";
            if (doc.RootElement.TryGetProperty("title", out var t)) return t.GetString() ?? "Ошибка";
        }
        catch { /* not json */ }
        return status switch
        {
            HttpStatusCode.Unauthorized => "Сессия истекла. Войдите заново.",
            HttpStatusCode.NotFound => "Объект не найден",
            _ => string.IsNullOrWhiteSpace(text) ? $"Ошибка запроса ({(int)status})" : text.Length > 200 ? text[..200] + "…" : text
        };
    }

    public async Task<(byte[] Data, string FileName)> DownloadAsync(string url)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Full(url));
        if (AccessToken is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var resp = await SendWithDiagnosticsAsync(req);
        if (!resp.IsSuccessStatusCode) throw new ApiException($"Ошибка экспорта ({(int)resp.StatusCode})");
        var name = resp.Content.Headers.ContentDisposition?.FileNameStar
                   ?? resp.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "export.dat";
        return (await resp.Content.ReadAsByteArrayAsync(), name);
    }

    public async Task<System.IO.Stream> GetStreamAsync(string url)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Full(url));
        if (AccessToken is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        var resp = await SendWithDiagnosticsAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            var status = (int)resp.StatusCode;
            resp.Dispose();
            throw new ApiException($"Ошибка загрузки ({status})", status);
        }
        return await resp.Content.ReadAsStreamAsync();
    }

    // ------------------------------- Торговые автоматы ----------------------------
    public Task<PagedResult<MachineDto>> GetMachinesAsync(string? search = null, int? companyId = null, int page = 1, int pageSize = 10, string sort = "")
    {
        var q = $"/api/machines?page={page}&pageSize={pageSize}&sort={sort}";
        if (!string.IsNullOrWhiteSpace(search)) q += "&search=" + Uri.EscapeDataString(search);
        if (companyId is > 0) q += "&companyId=" + companyId;
        return GetAsync<PagedResult<MachineDto>>(q);
    }

    public Task<MachineDetailsDto> GetMachineDetailsAsync(int id) => GetAsync<MachineDetailsDto>($"/api/machines/{id}");
    public Task<MachineDto> CreateMachineAsync(MachineEditDto dto) => PostAsync<MachineDto>("/api/machines", dto);
    public Task<MachineDto> UpdateMachineAsync(int id, MachineEditDto dto) => PutAsync<MachineDto>($"/api/machines/{id}", dto);
    public Task DeleteMachineAsync(int id) => DeleteAsync<object>($"/api/machines/{id}");
    public Task<MachineDto> UnbindModemAsync(int id) => PostAsync<MachineDto>($"/api/machines/{id}/unbind-modem");
    public Task<DictionariesDto> GetDictionariesAsync() => GetAsync<DictionariesDto>("/api/machines/dictionaries");

    // ------------------------------- Главная / монитор / отчёты --------------------
    public Task<DashboardDto> GetDashboardAsync() => GetAsync<DashboardDto>("/api/dashboard");
    public Task<List<NewsDto>> GetNewsAsync() => GetAsync<List<NewsDto>>("/api/news");
    public Task<NewsDto> CreateNewsAsync(NewsEditDto dto) => PostAsync<NewsDto>("/api/news", dto);
    public Task<NewsDto> UpdateNewsAsync(int id, NewsEditDto dto) => PutAsync<NewsDto>($"/api/news/{id}", dto);
    public Task DeleteNewsAsync(int id) => DeleteAsync<object>($"/api/news/{id}");

    public Task<MonitorResponse> GetMonitorAsync(string? state, int? connectionTypeId, string? extraStatus)
    {
        var q = "/api/monitor/machines?";
        if (!string.IsNullOrWhiteSpace(state)) q += "state=" + state + "&";
        if (connectionTypeId is > 0) q += "connectionTypeId=" + connectionTypeId + "&";
        if (!string.IsNullOrWhiteSpace(extraStatus)) q += "extraStatus=" + extraStatus;
        return GetAsync<MonitorResponse>(q);
    }

    public Task<ReportsDto> GetReportsAsync(DateTime from, DateTime to, int? companyId)
    {
        var q = $"/api/reports?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
        if (companyId is > 0) q += "&companyId=" + companyId;
        return GetAsync<ReportsDto>(q);
    }

    // ------------------------------- Справочники ----------------------------------
    public Task<List<CompanyDto>> GetCompaniesAsync() => GetAsync<List<CompanyDto>>("/api/companies");
    public Task<CompanyDto> CreateCompanyAsync(CompanyEditDto dto) => PostAsync<CompanyDto>("/api/companies", dto);
    public Task<CompanyDto> UpdateCompanyAsync(int id, CompanyEditDto dto) => PutAsync<CompanyDto>($"/api/companies/{id}", dto);
    public Task DeleteCompanyAsync(int id) => DeleteAsync<object>($"/api/companies/{id}");

    public Task<List<UserDto>> GetUsersAsync() => GetAsync<List<UserDto>>("/api/users");
    public Task<UserDto> CreateUserAsync(UserEditDto dto) => PostAsync<UserDto>("/api/users", dto);
    public Task<UserDto> UpdateUserAsync(int id, UserEditDto dto) => PutAsync<UserDto>($"/api/users/{id}", dto);
    public Task DeleteUserAsync(int id) => DeleteAsync<object>($"/api/users/{id}");

    public Task<List<ModemDto>> GetModemsAsync() => GetAsync<List<ModemDto>>("/api/modems");
    public Task<ModemDto> CreateModemAsync(ModemEditDto dto) => PostAsync<ModemDto>("/api/modems", dto);
    public Task<ModemDto> UpdateModemAsync(int id, ModemEditDto dto) => PutAsync<ModemDto>($"/api/modems/{id}", dto);
    public Task DeleteModemAsync(int id) => DeleteAsync<object>($"/api/modems/{id}");
    public Task<List<LookupItem>> GetProvidersAsync() => GetAsync<List<LookupItem>>("/api/providers");

    public Task<List<MachineModelItem>> GetModelsAsync() => GetAsync<List<MachineModelItem>>("/api/models");
    public Task<MachineModelItem> CreateModelAsync(MachineModelEdit dto) => PostAsync<MachineModelItem>("/api/models", dto);
    public Task<MachineModelItem> UpdateModelAsync(int id, MachineModelEdit dto) => PutAsync<MachineModelItem>($"/api/models/{id}", dto);
    public Task DeleteModelAsync(int id) => DeleteAsync<object>($"/api/models/{id}");

    // ------------------------------- ТМЦ ------------------------------------------
    public Task<List<TmcItemDto>> GetTmcItemsAsync() => GetAsync<List<TmcItemDto>>("/api/tmc/items");
    public Task<List<TmcMovementDto>> GetTmcMovementsAsync() => GetAsync<List<TmcMovementDto>>("/api/tmc/movements");
    public Task<List<LookupItem>> GetTmcCategoriesAsync() => GetAsync<List<LookupItem>>("/api/tmc/categories");
    public Task<TmcMovementDto> AddTmcMovementAsync(TmcMovementCreateDto dto) => PostAsync<TmcMovementDto>("/api/tmc/movements", dto);

    // ------------------------------- Уведомления ----------------------------------
    public Task<NotificationDto> SendNotificationAsync(NotificationCreateDto dto) => PostAsync<NotificationDto>("/api/notifications", dto);
    public Task<List<NotificationDto>> GetNotificationsAsync() => GetAsync<List<NotificationDto>>("/api/notifications");
}

public record MachineModelItem(int ModelId, string Name, int ManufacturerId, string? ManufacturerName, int CountryId, string? CountryName,
    int MachineTypeId, string? MachineTypeName, string Category, int MachineCount);
public record MachineModelEdit(string Name, int ManufacturerId, int CountryId, int MachineTypeId, string Category);
