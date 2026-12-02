using System.Text.Json.Serialization;
using FacilityInspection.Api.Errors;
using FacilityInspection.Api.Middleware;
using FacilityInspection.Api.Security;
using FacilityInspection.Application;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Application.Common;
using FacilityInspection.Infrastructure;
using FacilityInspection.Infrastructure.Identity;
using FacilityInspection.Infrastructure.Persistence;
using FacilityInspection.Infrastructure.Seed;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    // 構造化ログ（JSON）。パスワード・Cookie・写真本体は出力しない
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o =>
    {
        o.IncludeScopes = true;
        o.UseUtcTimestamp = true;
    });
}

var services = builder.Services;
var config = builder.Configuration;

services.AddApplication();
services.AddInfrastructure(config, builder.Environment);
services.AddHttpContextAccessor();
services.AddScoped<ICurrentUser, CurrentUser>();

// ---- 認証 Cookie（詳細設計書 10.2）----
services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = config.GetValue("Authentication:CookieName", "fi.auth");
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = config.GetValue("Authentication:RequireSecureCookie", true)
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(config.GetValue("Authentication:ExpireMinutes", 480));
    o.SlidingExpiration = true;

    // API なので 302 リダイレクトではなく 401/403 を返す
    o.Events.OnRedirectToLogin = ctx => ApiProblem.WriteAsync(
        ctx.HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.Unauthenticated, "ログインが必要です。");
    o.Events.OnRedirectToAccessDenied = ctx => ApiProblem.WriteAsync(
        ctx.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "この操作を行う権限がありません。");

    // SecurityStamp 検証（ロール変更の反映）＋ 毎リクエストのセッション有効性（ログアウト済みでないか）と担当者有効状態の確認（要件定義書 5.5）
    o.Events.OnValidatePrincipal = async ctx =>
    {
        await SecurityStampValidator.ValidatePrincipalAsync(ctx);
        if (ctx.Principal is null)
        {
            return;
        }

        var services = ctx.HttpContext.RequestServices;
        var ct = ctx.HttpContext.RequestAborted;
        var operatorIdValue = ctx.Principal.FindFirst(AppClaimTypes.OperatorId)?.Value;
        var userIdValue = ctx.Principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var db = services.GetRequiredService<InspectionDbContext>();
        var active = Guid.TryParse(userIdValue, out var userId)
            && await services.GetRequiredService<AuthSessionStore>().IsActiveAsync(userId, AuthSessionStore.SessionIdOf(ctx.Properties), ct)
            && Guid.TryParse(operatorIdValue, out var operatorId)
            && await db.Operators.AsNoTracking().AnyAsync(op => op.Id == operatorId && op.IsActive, ct);
        if (!active)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };
});

services.AddAntiforgery(o =>
{
    o.HeaderName = CsrfValidationFilter.HeaderName;
    o.Cookie.Name = config.GetValue("Authentication:CsrfCookieName", "fi.csrf");
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = config.GetValue("Authentication:RequireSecureCookie", true)
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
});

// Cookie 暗号化キーをコンテナ再作成でも消えない場所に保存（詳細設計書 14.3）
services.AddDataProtection()
    .SetApplicationName("facility-inspection-web")
    .PersistKeysToFileSystem(new DirectoryInfo(
        Path.GetFullPath(config.GetValue("DataProtection:KeyRingPath", "keys")!, builder.Environment.ContentRootPath)));

services.AddAppAuthorization();
services.AddAppRateLimiting(config);

services.AddControllers(o => o.Filters.Add<CsrfValidationFilter>())
    .AddJsonOptions(o =>
    {
        // API には列挙型の文字列名を返し、数値での受信は拒否する（詳細設計書 3.2）
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    });

services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx => ApiProblem.Enrich(ctx.HttpContext, ctx.ProblemDetails));
services.AddExceptionHandler<ApiExceptionHandler>();

services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
services.AddOpenApi();

services.Configure<ForwardedHeadersOptions>(o =>
{
    // Nginx の背後で動かす前提。本番では KnownProxies / KnownNetworks を設定する
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var knownProxy = config["ForwardedHeaders:KnownProxy"];
    if (!string.IsNullOrWhiteSpace(knownProxy))
    {
        o.KnownProxies.Add(System.Net.IPAddress.Parse(knownProxy));
    }
});

var app = builder.Build();

// ---- 明示実行コマンド：デモデータ投入（通常起動では実行しない）----
if (args.Contains("--seed-demo"))
{
    if (!config.GetValue("DemoSeed:Enabled", false))
    {
        Console.Error.WriteLine("DemoSeed:Enabled が false のため実行できません（本番での誤投入防止）。");
        return 1;
    }

    var managerPassword = config["DemoSeed:ManagerPassword"];
    var inspectorPassword = config["DemoSeed:InspectorPassword"];
    if (string.IsNullOrWhiteSpace(managerPassword) || string.IsNullOrWhiteSpace(inspectorPassword))
    {
        Console.Error.WriteLine("DemoSeed:ManagerPassword と DemoSeed:InspectorPassword を設定してください。");
        return 1;
    }

    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>()
        .SeedAsync(new DemoSeedPasswords(managerPassword, inspectorPassword));
    return 0;
}

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // 認可（FallbackPolicy）より前に置き、UI の静的ファイルは未ログインでも開けるようにする
    // Swagger UI（開発時のみ）: http://localhost:5080/swagger
    // 認証は Cookie なので、ログイン後は同じブラウザでそのまま保護APIを試せる。
    // POST/PUT/PATCH/DELETE の直前に CSRF トークンを自動取得して X-CSRF-TOKEN を付ける。
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "Facility Inspection API v1");
        o.RoutePrefix = "swagger";
        o.DocumentTitle = "Facility Inspection API";
        o.UseRequestInterceptor("""
            (req) => {
              const method = (req.method || 'GET').toUpperCase();
              if (['GET', 'HEAD', 'OPTIONS'].includes(method)) return req;
              return fetch('/api/v1/auth/csrf', { credentials: 'same-origin' })
                .then(r => r.json())
                .then(j => { req.headers['X-CSRF-TOKEN'] = j.token; return req; });
            }
            """);
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

// /health/live はプロセス生存のみ、/health/ready は DB 接続まで確認（基本設計書 9.4）
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") }).AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous(); // /openapi/v1.json
}

await app.RunAsync();
return 0;

/// <summary>WebApplicationFactory（統合テスト）から参照するため公開する。</summary>
public partial class Program;
