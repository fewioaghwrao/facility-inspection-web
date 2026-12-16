using System.Net;
using System.Net.Http.Json;
using System.Text;
using Avalonia.Media.Imaging;
using FacilityInspection.Client.Api;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels;
using FacilityInspection.Desktop.ViewModels.Dialogs;

// UI スレッド・タイマーの差し替えは静的なので、テストは1本ずつ実行する
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace FacilityInspection.Desktop.Tests;

/// <summary>ViewModel テストの基底。UI スレッドをその場で実行し、タイマーを手で進められるようにする。</summary>
public abstract class VmTest
{
    public static readonly DateOnly Today = new(2026, 12, 15);

    protected VmTest()
    {
        Ui.Thread = new InlineUiThread();
        ManualTimer.Reset();
        Ui.CreateTimer = interval => new ManualTimer(interval);
        Server = new FakeServer();
        Dialogs = new FakeDialogs();
        Files = new FakeFiles();
        Navigator = new RecordingNavigator();
    }

    protected FakeServer Server { get; }

    protected FakeDialogs Dialogs { get; }

    protected FakeFiles Files { get; }

    protected RecordingNavigator Navigator { get; }

    protected Session Manager() => CreateSession(Role.MaintenanceManager);

    protected Session Inspector() => CreateSession(Role.Inspector);

    protected Session CreateSession(Role role)
    {
        var api = new ApiClient(new Uri("https://facility-api.example.com/"), Server);
        var me = new Me(T.MeId, role == Role.Inspector ? "inspector1" : "admin", role == Role.Inspector ? "点検 一郎" : "保全 管理", role);
        return new Session(Dialogs, api, me, Files, new NullImages(), () => Today) { Navigator = Navigator };
    }

    /// <summary>JSON を構造で比べる（日本語が \uXXXX でエスケープされていても同じとみなす）。</summary>
    protected static void AssertJson(string expected, string? actual)
        => Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(expected), System.Text.Json.Nodes.JsonNode.Parse(actual ?? "null")), $"JSON が違う：{actual}");

    /// <summary>投げっぱなしの処理（<c>_ = ReloadAsync()</c>）が終わるのを待つ。</summary>
    protected static async Task Eventually(Func<bool> condition, string? because = null)
    {
        for (var i = 0; i < 200; i++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.True(condition(), because ?? "条件が満たされませんでした");
    }
}

public sealed class InlineUiThread : IUiThread
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();
}

/// <summary>手で進めるタイマー。</summary>
public sealed class ManualTimer(TimeSpan interval) : IUiTimer
{
    private static readonly List<ManualTimer> Timers = [];

    public event EventHandler? Tick;

    public TimeSpan Interval { get; } = interval;

    public bool IsRunning { get; private set; }

    public static IReadOnlyList<ManualTimer> All => Timers;

    public static void Reset() => Timers.Clear();

    /// <summary>動いているタイマーをすべて1回進める。</summary>
    public static void FireAll()
    {
        foreach (var t in Timers.Where(t => t.IsRunning).ToList())
        {
            t.Tick?.Invoke(t, EventArgs.Empty);
        }
    }

    public void Start()
    {
        IsRunning = true;
        if (!Timers.Contains(this))
        {
            Timers.Add(this);
        }
    }

    public void Stop() => IsRunning = false;
}

public sealed class NullImages : IImageDecoder
{
    public Task<Bitmap?> DecodeThumbnailAsync(byte[] content, int width) => Task.FromResult<Bitmap?>(null);

    public Task<Bitmap?> DecodeAsync(byte[] content) => Task.FromResult<Bitmap?>(null);
}

public sealed class FakeFiles : IFileDialogs
{
    public PickedFile? Next { get; set; }

    public Exception? Throw { get; set; }

    public Task<PickedFile?> PickImageAsync(long maxBytes)
        => Throw is { } e ? Task.FromException<PickedFile?>(e) : Task.FromResult(Next);

    public Task<bool> SaveAsync(string suggestedName, byte[] content) => Task.FromResult(true);
}

public sealed class RecordingNavigator : INavigator
{
    public List<PageViewModel> Pages { get; } = [];

    public PageViewModel? Last => Pages.LastOrDefault();

    public Task<bool> NavigateAsync(PageViewModel page)
    {
        Pages.Add(page);
        return Task.FromResult(true);
    }
}

/// <summary>
/// 偽のダイアログ。表示されたダイアログを記録し、<see cref="Handler"/> で応答する。
/// 既定は確認ダイアログを「はい」で閉じる。応答しなかったダイアログは「やめる」扱いで閉じる（テストが止まらないように）。
/// </summary>
public sealed class FakeDialogs : IDialogHost
{
    public List<DialogViewModel> Shown { get; } = [];

    public Func<DialogViewModel, Task> Handler { get; set; } = d =>
    {
        if (d is ConfirmDialogViewModel or LogoutDialogViewModel)
        {
            d.Close(true);
        }

        return Task.CompletedTask;
    };

    public T Last<T>()
        where T : DialogViewModel
        => Shown.OfType<T>().Last();

    public void Decline() => Handler = d =>
    {
        d.Close(false);
        return Task.CompletedTask;
    };

    /// <summary>フォームのダイアログに値を入れて送信する。</summary>
    public void Submit<T>(Action<T> fill)
        where T : FormDialogViewModel
        => Handler = async d =>
        {
            if (d is T form)
            {
                fill(form);
                await form.SubmitCommand.ExecuteAsync();
                if (form.Result.IsCompleted)
                {
                    return;
                }

                // 送信に失敗してダイアログが開いたまま：テストから中身を見られるように、ここでは閉じない
                return;
            }

            d.Close(d is ConfirmDialogViewModel);
        };

    /// <summary>選択肢の読込などを待ってから、フォームに値を入れて送信する。</summary>
    public void SubmitAfter<T>(Func<T, Task> fill)
        where T : FormDialogViewModel
        => Handler = async d =>
        {
            if (d is T form)
            {
                await fill(form);
                await form.SubmitCommand.ExecuteAsync();
                return;
            }

            d.Close(d is ConfirmDialogViewModel);
        };

    public async Task<bool> ShowDialogAsync(DialogViewModel dialog)
    {
        Shown.Add(dialog);
        await Handler(dialog);
        if (!dialog.Result.IsCompleted && dialog is not FormDialogViewModel)
        {
            dialog.Close(false);
        }

        if (!dialog.Result.IsCompleted)
        {
            // フォームが送信失敗で開いたまま：画面側から見ると「まだ閉じていない」。テストでは false として返す
            return false;
        }

        return await dialog.Result;
    }
}

/// <summary>偽の API サーバー。パスごとに応答を決め、受けた要求を記録する。CSRF は自動で応答する。</summary>
public sealed class FakeServer : HttpMessageHandler
{
    private readonly List<(string Method, string Path, Func<Request, HttpResponseMessage> Respond)> _routes = [];

    public sealed record Request(string Method, string Path, string Query, string? Body)
    {
        public string Q(string key)
            => System.Web.HttpUtility.ParseQueryString(Query)[key] ?? string.Empty;

        public bool HasQ(string key) => System.Web.HttpUtility.ParseQueryString(Query)[key] is not null;
    }

    public List<Request> Requests { get; } = [];

    /// <summary>CSRF の取得を除いた要求。</summary>
    public IEnumerable<Request> Calls => Requests.Where(r => !r.Path.EndsWith("/auth/csrf", StringComparison.Ordinal));

    public IEnumerable<Request> To(string method, string path) => Calls.Where(r => r.Method == method && r.Path == "/api/v1" + path);

    public Request Single(string method, string path)
    {
        var hits = To(method, path).ToList();
        Assert.True(hits.Count == 1, $"{method} {path} は1回のはず（{hits.Count}回）");
        return hits[0];
    }

    /// <summary>応答を登録する（後から登録したものが優先）。path は /api/v1 より後ろ。</summary>
    public FakeServer On(string method, string path, object? body, HttpStatusCode status = HttpStatusCode.OK)
        => On(method, path, _ => Json(body, status));

    public FakeServer On(string method, string path, Func<Request, HttpResponseMessage> respond)
    {
        _routes.Insert(0, (method, "/api/v1" + path, respond));
        return this;
    }

    /// <summary>problem+json のエラーを返す。</summary>
    public FakeServer Fail(string method, string path, int status, string code, string? detail = null, object? errors = null)
        => On(method, path, _ => Json(new { status, code, detail, errors }, (HttpStatusCode)status));

    public static HttpResponseMessage Json(object? body, HttpStatusCode status = HttpStatusCode.OK)
        => body is null
            ? new HttpResponseMessage(status == HttpStatusCode.OK ? HttpStatusCode.NoContent : status)
            : new HttpResponseMessage(status) { Content = JsonContent.Create(body, body.GetType(), options: ApiClient.Json) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var path = request.RequestUri!.AbsolutePath;
        var r = new Request(request.Method.Method, path, request.RequestUri.Query.TrimStart('?'), body);
        Requests.Add(r);
        if (path.EndsWith("/auth/csrf", StringComparison.Ordinal))
        {
            return Json(new { token = "token", headerName = "X-CSRF-TOKEN" });
        }

        foreach (var (method, p, respond) in _routes)
        {
            if (method == r.Method && p == path)
            {
                return respond(r);
            }
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent($$"""{"status":404,"code":"not_found","detail":"未登録：{{r.Method}} {{path}}"}""", Encoding.UTF8, "application/problem+json"),
        };
    }
}

/// <summary>テストデータ。</summary>
public static class T
{
    public static readonly Guid MeId = Guid.Parse("00000000-0000-0000-0000-0000000000aa");
    public static readonly Guid SiteId = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    public static readonly DateTimeOffset Now = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    public static Paged<TItem> Page<TItem>(params TItem[] items) => new(items, 1, Math.Max(5, items.Length), items.Length, "x");

    public static Paged<TItem> Page<TItem>(int page, int pageSize, int total, params TItem[] items) => new(items, page, pageSize, total, "x");

    public static InspectionResult Result(
        InputType type = InputType.NormalAbnormal, string name = "外観", bool required = true, bool? check = null, decimal? numeric = null, string? text = null,
        decimal? min = null, decimal? max = null, string? comment = null, IReadOnlyList<InspectionPhoto>? photos = null, Guid? itemId = null)
        => new(Guid.NewGuid(), itemId ?? Guid.NewGuid(), 0, name, type, type == InputType.Numeric ? "MPa" : null, min, max, required, check, numeric, text, false, comment, photos ?? []);

    public static InspectionPhoto Photo(int order = 0)
    {
        var id = Guid.NewGuid();
        return new InspectionPhoto(id, null, "image/jpeg", 1000, order, Now, $"/api/v1/photos/{id}/content");
    }

    public static InspectionDetail Detail(Guid id, InspectionStatus status = InspectionStatus.InProgress, long revision = 3, params InspectionResult[] results)
        => new(id, Guid.NewGuid(), new DateOnly(2026, 12, 15), false, Guid.NewGuid(), "AC-01", "エアコンプレッサー1号", EquipmentType.AirCompressor, "機械室", "第1工場",
            Guid.NewGuid(), "AIR-W", "週次点検", 1, MeId, "点検 一郎", null, null, status, revision,
            status == InspectionStatus.NotStarted ? null : Now, status is InspectionStatus.Completed or InspectionStatus.Approved ? Now : null, null,
            status == InspectionStatus.Returned ? "再測定してください" : null, 0, results);

    public static InspectionState State(Guid id, InspectionStatus status, long revision)
        => new(id, status, revision, Now);

    public static Schedule Schedule(
        InspectionStatus status = InspectionStatus.NotStarted, Guid? inspectionId = null, long? revision = null, DateOnly? date = null, bool cancelled = false,
        EquipmentType type = EquipmentType.AirCompressor, Guid? equipmentId = null, Guid? templateId = null, Guid? operatorId = null)
        => new(Guid.NewGuid(), date ?? new DateOnly(2026, 12, 15), equipmentId ?? Guid.NewGuid(), "AC-01", "エアコンプレッサー1号", type, Guid.NewGuid(), "機械室", SiteId, "第1工場",
            templateId ?? Guid.NewGuid(), "AIR-W", "週次点検", 1, operatorId ?? MeId, "点検 一郎", null, cancelled, inspectionId, status, revision, Now, null);

    public static InspectionListItem Item(Guid? inspectionId = null, InspectionStatus status = InspectionStatus.Completed, int abnormal = 0)
        => new(inspectionId, Guid.NewGuid(), new DateOnly(2026, 12, 14), Guid.NewGuid(), "AC-01", "エアコンプレッサー1号", "機械室", "第1工場", "週次点検", 1,
            MeId, "点検 一郎", "点検 一郎", status, inspectionId is null ? null : 4, Now, Now, null, abnormal);

    public static FactorySite Site(string code = "F1", bool active = true, Guid? id = null)
        => new(id ?? Guid.NewGuid(), code, $"工場{code}", null, active, Now, null);

    public static Equipment Equipment(EquipmentType type = EquipmentType.AirCompressor, EquipmentStatus status = EquipmentStatus.InService, Guid? id = null)
        => new(id ?? Guid.NewGuid(), Guid.NewGuid(), "L1", "機械室", SiteId, "F1", "第1工場", "AC-01", "コンプレッサー", type, null, null, null, null, status, null, Now, null);

    public static TemplateSummary Template(EquipmentType type = EquipmentType.AirCompressor, Guid? id = null, bool published = true, bool active = true, int version = 1)
        => new(id ?? Guid.NewGuid(), "AIR-W", "週次点検", type, version, active, published, published ? Now : null, 3, Now, null);

    public static TemplateDetail TemplateDetail(Guid id, bool published = false, bool active = false, params TemplateItem[] items)
        => new(id, "AIR-W", "週次点検", EquipmentType.AirCompressor, 2, active, published, published ? Now : null, Now, null, items);

    public static TemplateItem TemplateItem(string name, InputType type = InputType.NormalAbnormal, int order = 0, decimal? min = null, decimal? max = null)
        => new(Guid.NewGuid(), name, type, type == InputType.Numeric ? "MPa" : null, min, max, order, true, true, null);

    public static Operator Operator(Role role = Role.Inspector, bool active = true, Guid? id = null, string login = "inspector2")
        => new(id ?? Guid.NewGuid(), login, "点検 二郎", role, active, false, null, Now, null);

    public static Dashboard Dashboard(DateOnly date, int notStarted = 2, int approved = 1, int abnormal = 0)
        => new(date, new DaySummary(notStarted + approved, notStarted, 0, 0, 0, approved, approved / (decimal)Math.Max(1, notStarted + approved)),
            1, 0, 0, 0, new AbnormalSummary(date.AddDays(-6), date, abnormal, abnormal), [new TrendDay(date, notStarted + approved, approved)], [], [], Now);
}
