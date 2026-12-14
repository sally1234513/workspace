using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Vending.Shared;

/// <summary>Локальный журнал диагностики API-клиентов. Не записывает тела запросов или заголовки авторизации.</summary>
public static class ApiDiagnostics
{
    private static readonly object Gate = new();
    private const long MaxLogBytes = 2 * 1024 * 1024;

    public static string LogFilePath
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = AppContext.BaseDirectory;
            return Path.Combine(root, "VendingSystem", "logs", "api-client.log");
        }
    }

    public static void RequestStarted(string client, HttpMethod method, string url) =>
        Write(client, $"-> {method.Method} {SafeUrl(url)}");

    public static void RequestCompleted(string client, HttpMethod method, string url, int statusCode, long elapsedMs) =>
        Write(client, $"<- {method.Method} {SafeUrl(url)} status={statusCode} elapsedMs={elapsedMs}");

    public static void RequestFailed(string client, HttpMethod method, string url, Exception exception, long elapsedMs)
    {
        var category = exception switch
        {
            OperationCanceledException => "timeout_or_canceled",
            HttpRequestException => "transport_error",
            _ => "client_error"
        };
        // Не выводим Message/ToString исключения: некоторые обработчики включают в них полный URL с query-параметрами.
        Write(client, $"!! {method.Method} {SafeUrl(url)} category={category} exception={exception.GetType().Name} hresult=0x{exception.HResult:X8} elapsedMs={elapsedMs}");
    }

    public static void Info(string client, string message) => Write(client, message);

    private static string SafeUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return value.Split('?', '#')[0];
        return uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath;
    }

    private static void Write(string client, string message)
    {
        var line = $"{DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)} [{client}] {message}{Environment.NewLine}";
        try
        {
            Console.Write(line);
        }
        catch
        {
            // A GUI/mobile process may not have an attached console.
        }

        try
        {
            lock (Gate)
            {
                var path = LogFilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length + Encoding.UTF8.GetByteCount(line) > MaxLogBytes)
                {
                    var previous = path + ".1";
                    if (File.Exists(previous)) File.Delete(previous);
                    File.Move(path, previous);
                }
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"VendingSystem diagnostics log unavailable ({ex.GetType().Name}). {line.TrimEnd()}");
        }
    }
}
