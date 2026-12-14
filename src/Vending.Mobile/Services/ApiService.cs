using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Vending.Shared;

namespace Vending.Mobile.Services;

/// <summary>Клиент REST API: JWT-авторизация, заказы (наряды), протоколы, заметки.</summary>
public class ApiService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(40) };

    public ApiService()
    {
        BaseUrl = Preferences.Get("api_url", "http://10.0.2.2:5080");
        ApiDiagnostics.Info("Mobile.Network", $"API client initialized; networkAccess={Connectivity.Current.NetworkAccess}");
        Connectivity.Current.ConnectivityChanged += (_, args) =>
            ApiDiagnostics.Info("Mobile.Network", $"Connectivity changed networkAccess={args.NetworkAccess} profiles={string.Join(",", args.ConnectionProfiles)}");
    }

    public string BaseUrl { get; private set; }
    public string? AccessToken { get; private set; }
    public UserDto? CurrentUser { get; private set; }
    public bool IsAuthenticated => !string.IsNullOrEmpty(AccessToken);

    public void SetBaseUrl(string url)
    {
        BaseUrl = url.TrimEnd('/');
        Preferences.Set("api_url", BaseUrl);
    }

    private HttpRequestMessage Create(HttpMethod method, string url, object? body = null)
    {
        var req = new HttpRequestMessage(method, BaseUrl + url);
        if (AccessToken is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        if (body is not null)
            req.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        return req;
    }

    private async Task<HttpResponseMessage> SendWithDiagnosticsAsync(HttpRequestMessage request)
    {
        var method = request.Method;
        var target = request.RequestUri?.ToString() ?? BaseUrl;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        ApiDiagnostics.RequestStarted("Mobile", method, target);
        try
        {
            var response = await _http.SendAsync(request);
            ApiDiagnostics.RequestCompleted("Mobile", method, target, (int)response.StatusCode, timer.ElapsedMilliseconds);
            return response;
        }
        catch (Exception ex)
        {
            ApiDiagnostics.RequestFailed("Mobile", method, target, ex, timer.ElapsedMilliseconds);
            throw;
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null)
    {
        using var resp = await SendWithDiagnosticsAsync(Create(method, url, body));
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            string message;
            try
            {
                using var doc = JsonDocument.Parse(text);
                message = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() ?? "Ошибка" : "Ошибка";
            }
            catch { message = text.Length > 150 ? text[..150] : text; }
            throw new ApiException(message, (int)resp.StatusCode);
        }
        return string.IsNullOrWhiteSpace(text) ? default! : JsonSerializer.Deserialize<T>(text, Json)!;
    }

    // ------------------------------- Авторизация -----------------------------------
    public async Task<LoginResponse> LoginAsync(string login, string password)
    {
        var resp = await SendAsync<LoginResponse>(HttpMethod.Post, "/api/auth/login", new LoginRequest(login, password));
        AccessToken = resp.AccessToken;
        CurrentUser = resp.User;
        await SecureStorage.SetAsync("access_token", resp.AccessToken);
        await SecureStorage.SetAsync("refresh_token", resp.RefreshToken);
        await SecureStorage.SetAsync("user", JsonSerializer.Serialize(resp.User, Json));
        return resp;
    }

    public async Task<bool> RestoreSessionAsync()
    {
        try
        {
            var token = await SecureStorage.GetAsync("access_token");
            var user = await SecureStorage.GetAsync("user");
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(user)) return false;
            AccessToken = token;
            CurrentUser = JsonSerializer.Deserialize<UserDto>(user, Json);
            return true;
        }
        catch { return false; }
    }

    public async Task LogoutAsync()
    {
        try
        {
            var refresh = await SecureStorage.GetAsync("refresh_token");
            if (refresh is not null)
                await SendAsync<object>(HttpMethod.Post, "/api/auth/logout", new RefreshRequest(refresh));
        }
        catch { /* offline */ }
        AccessToken = null;
        CurrentUser = null;
        SecureStorage.Remove("access_token");
        SecureStorage.Remove("refresh_token");
        SecureStorage.Remove("user");
    }

    // ------------------------------- Наряды ----------------------------------------
    public Task<List<WorkOrderDto>> GetOrdersAsync(int engineerId) =>
        GetAsync<List<WorkOrderDto>>($"/api/work-orders?engineerId={engineerId}&from={DateTime.Today.AddDays(-30):yyyy-MM-dd}&to={DateTime.Today.AddDays(60):yyyy-MM-dd}");

    public Task<MachineDetailsDto> GetMachineAsync(int machineId) => GetAsync<MachineDetailsDto>($"/api/machines/{machineId}");

    public Task<WorkOrderDto> AcceptOrderAsync(int id) =>
        PostAsync<WorkOrderDto>($"/api/work-orders/{id}/status", new WorkOrderStatusDto("in_progress", "Принят инженером"));

    public Task<WorkOrderDto> RejectOrderAsync(int id, string reason) =>
        PostAsync<WorkOrderDto>($"/api/work-orders/{id}/status", new WorkOrderStatusDto("cancelled", reason));

    // ------------------------------- Протоколы и заметки --------------------------
    public Task<ProtocolDto> SaveProtocolAsync(ProtocolCreateDto dto) => PostAsync<ProtocolDto>("/api/protocols", dto);
    public Task<List<ProtocolDto>> GetProtocolsAsync() => GetAsync<List<ProtocolDto>>("/api/protocols");
    public Task<byte[]> DownloadProtocolPdfAsync(int protocolId) => GetBytesAsync($"/api/protocols/{protocolId}/pdf");
    public Task<List<NoteDto>> GetNotesAsync() => GetAsync<List<NoteDto>>("/api/notes");
    public Task<NoteDto> CreateNoteAsync(NoteCreateDto dto) => PostAsync<NoteDto>("/api/notes", dto);

    private Task<T> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url);
    private Task<T> PostAsync<T>(string url, object? body = null) => SendAsync<T>(HttpMethod.Post, url, body);

    private async Task<byte[]> GetBytesAsync(string url)
    {
        using var resp = await SendWithDiagnosticsAsync(Create(HttpMethod.Get, url));
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsByteArrayAsync();
    }
}

public class ApiException(string message, int statusCode = 0) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
