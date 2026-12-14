using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vending.Api.Data;
using Vending.Api.Services;
using Vending.Shared;

namespace Vending.Api.Endpoints;

public static class ApiResults
{
    /// <summary>Разбор необязательного числового параметра запроса (пустое значение не является ошибкой).</summary>
    public static int? ParseId(string? value) => int.TryParse(value, out var id) ? id : null;

    public static IResult Error(string message, int status = 400) => Results.Json(new ApiError(message), statusCode: status);

    // Понятные сообщения по ограничениям БД
    public static string ConstraintMessage(string? constraint, string fallback) => constraint switch
    {
        "uq_machine_serial" => "ТА с таким серийным номером уже существует",
        "uq_machine_inventory" => "ТА с таким инвентарным номером уже существует",
        "uq_machine_modem" => "Этот модем уже привязан к другому ТА",
        "chk_machine_commissioned" => "Дата ввода в эксплуатацию не может быть раньше даты изготовления и позже даты внесения ТА в систему",
        "chk_machine_verification_date" => "Дата последней поверки не может быть раньше даты изготовления и позже текущей даты",
        "chk_machine_inventory_date" => "Дата инвентаризации не может быть раньше даты изготовления и позже текущей даты",
        "chk_machine_resource" => "Ресурс ТА должен быть положительным числом",
        "chk_machine_worked_limit" => "Наработка не может превышать ресурс ТА",
        "chk_machine_service_hours" => "Время обслуживания должно быть от 1 до 20 часов",
        "chk_machine_next_service" => "Дата следующего ремонта/обслуживания должна быть позже даты внесения ТА в систему",
        "chk_machine_interval" => "Межповерочный интервал должен быть положительным числом",
        "chk_machine_created_date" => "Дата внесения ТА в систему не может быть изменена",
        "chk_machine_cash" => "Сумма на счету не может быть отрицательной",
        "uq_company_name" => "Компания с таким названием уже существует",
        "uq_company_inn" => "Компания с таким ИНН уже существует",
        "uq_modem_imei" => "Модем с таким IMEI уже существует",
        "chk_modem_imei" => "IMEI должен состоять из 15 цифр",
        "uq_app_user_email" => "Пользователь с таким email уже существует",
        "uq_app_user_tabnum" => "Пользователь с таким табельным номером уже существует",
        "chk_app_user_email" => "Некорректный формат email",
        "uq_product_name" => "Товар с таким названием уже существует",
        "chk_product_price" => "Цена товара должна быть больше нуля",
        "uq_tmc_item_name" => "ТМЦ с таким названием уже существует",
        "chk_tmc_quantity" => "Недостаточно ТМЦ на складе для списания",
        "uq_work_order_number" => "Заявка с таким номером уже существует",
        "uq_protocol_work_order" => "Протокол по этой заявке уже создан",
        _ => fallback
    };

    public static IResult FromDb(Exception ex)
    {
        var pg = ex as PostgresException ?? ex.InnerException as PostgresException;
        return pg is null ? Error("Ошибка сохранения данных: " + ex.Message, 500) : FromPostgres(pg);
    }

    public static IResult FromPostgres(PostgresException ex)
    {
        var msg = ConstraintMessage(ex.ConstraintName, ex.MessageText);
        var status = ex.SqlState is "23505" or "23514" or "23503" or "23502" ? 400 : 500;
        if (ex.SqlState == "23505") status = 409;
        return Error(msg, status);
    }
}

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").WithTags("Авторизация");

        g.MapPost("/login", async (LoginRequest req, AppDbContext db, JwtService jwt) =>
        {
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
                return ApiResults.Error("Введите логин и пароль");
            var login = req.Email.Trim().ToLower();
            var user = await db.Users.Include(u => u.Role).Include(u => u.Company).Include(u => u.Skills)
                .FirstOrDefaultAsync(u => u.Email.ToLower() == login || (u.EmployeeNumber != null && u.EmployeeNumber.ToLower() == login));
            if (user is null || !user.IsActive || !PasswordHasher.Verify(req.Password, user.PasswordHash))
                return ApiResults.Error("Неверный логин или пароль", 401);
            var (token, expires) = jwt.CreateAccessToken(user);
            var refresh = await jwt.CreateRefreshTokenAsync(db, user.UserId);
            return Results.Ok(new LoginResponse(token, refresh, expires, Map.User(user)));
        }).WithSummary("Авторизация (JWT)");

        g.MapPost("/refresh-token", async (RefreshRequest req, AppDbContext db, JwtService jwt) =>
        {
            var rt = await db.RefreshTokens.Include(t => t.User).ThenInclude(u => u!.Role)
                .FirstOrDefaultAsync(t => t.Token == req.RefreshToken);
            if (rt is null || rt.RevokedAt is not null || rt.ExpiresAt < DateTime.UtcNow || rt.User is null || !rt.User.IsActive)
                return ApiResults.Error("Токен обновления недействителен", 401);
            rt.RevokedAt = DateTime.UtcNow;
            var (token, expires) = jwt.CreateAccessToken(rt.User);
            var refresh = await jwt.CreateRefreshTokenAsync(db, rt.UserId);
            return Results.Ok(new LoginResponse(token, refresh, expires, Map.User(rt.User)));
        }).WithSummary("Обновление токена");

        g.MapPost("/logout", async (RefreshRequest req, AppDbContext db) =>
        {
            var rt = await db.RefreshTokens.FirstOrDefaultAsync(t => t.Token == req.RefreshToken);
            if (rt is not null && rt.RevokedAt is null)
            {
                rt.RevokedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return Results.Ok(new { message = "Сессия завершена" });
        }).WithSummary("Выход (инвалидация токена)");

        g.MapGet("/me", async (HttpContext ctx, AppDbContext db) =>
        {
            var id = ctx.UserId();
            var user = await db.Users.Include(u => u.Role).Include(u => u.Company).Include(u => u.Skills)
                .FirstOrDefaultAsync(u => u.UserId == id);
            return user is null ? ApiResults.Error("Пользователь не найден", 404) : Results.Ok(Map.User(user));
        }).RequireAuthorization().WithSummary("Текущий пользователь");
    }
}
