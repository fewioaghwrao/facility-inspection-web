using Avalonia.Media.Imaging;
using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Dialogs;

namespace FacilityInspection.Desktop.ViewModels.Common;

/// <summary>
/// 写真のサムネイル。画像は認可付き API（/photos/{id}/content）から Cookie 付きで取得して表示する。
/// クリックで拡大表示（保存もできる）。
/// </summary>
public sealed class PhotoThumbViewModel : ObservableObject
{
    private readonly Session _session;
    private readonly string _itemName;
    private Bitmap? _thumbnail;
    private string? _error;
    private bool _isLoading = true;

    public PhotoThumbViewModel(Session session, InspectionPhoto photo, string itemName, Func<PhotoThumbViewModel, Task>? delete)
    {
        _session = session;
        _itemName = itemName;
        Photo = photo;
        OpenCommand = new AsyncCommand(OpenAsync);
        CanDelete = delete is not null;
        DeleteCommand = new AsyncCommand(() => delete?.Invoke(this) ?? Task.CompletedTask, () => CanDelete);
        _ = LoadAsync();
    }

    public InspectionPhoto Photo { get; }

    public string Caption => Photo.Caption ?? $"{_itemName}の写真";

    public Bitmap? Thumbnail
    {
        get => _thumbnail;
        private set => SetProperty(ref _thumbnail, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => Error is not null;

    public bool CanDelete { get; }

    public AsyncCommand OpenCommand { get; }

    public AsyncCommand DeleteCommand { get; }

    private async Task LoadAsync()
    {
        try
        {
            var bytes = await _session.GetPhotoAsync(Photo);
            Thumbnail = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(stream, 240);
            });
        }
        catch (Exception e)
        {
            Error = e is ApiError { Status: 404 } ? "表示できません" : "読込失敗";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task OpenAsync()
    {
        try
        {
            var bytes = await _session.GetPhotoAsync(Photo);
            var image = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                return new Bitmap(stream);
            });
            await _session.ShowAsync(new PhotoViewerDialogViewModel(_session.Platform, Photo, _itemName, bytes, image));
        }
        catch (Exception e)
        {
            Error = ErrorMessages.For(e);
        }
    }
}

/// <summary>点検結果の閲覧用1行（管理者の点検詳細・承認）。開始時のスナップショット（項目名・単位・基準）で表示する。</summary>
public sealed class ResultRowViewModel
{
    public ResultRowViewModel(Session session, InspectionResult r)
    {
        ItemName = r.ItemName;
        IsAbnormal = r.IsAbnormal;
        var range = r.InputType == InputType.Numeric ? Format.Range(r.MinimumValue, r.MaximumValue, r.Unit) : null;
        Meta = (r.IsRequired ? "必須" : "任意") + (range is null ? string.Empty : $"・基準 {range}");
        ValueText = Labels.ResultValue(r);
        Comment = string.IsNullOrWhiteSpace(r.Comment) ? null : $"コメント：{r.Comment}";
        Photos = r.Photos.Select(p => new PhotoThumbViewModel(session, p, r.ItemName, null)).ToList();
    }

    public string ItemName { get; }

    public string Meta { get; }

    public string ValueText { get; }

    public bool IsAbnormal { get; }

    public string? Comment { get; }

    public bool HasComment => Comment is not null;

    public IReadOnlyList<PhotoThumbViewModel> Photos { get; }

    public bool HasPhotos => Photos.Count > 0;
}

/// <summary>対象（点検など）の操作履歴を古い順に出す。</summary>
public sealed class AuditTrailViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly Guid _entityId;
    private IReadOnlyList<AuditTrailRow> _rows = [];

    public AuditTrailViewModel(ApiClient api, Guid entityId)
    {
        _api = api;
        _entityId = entityId;
        Load = new LoadState(ReloadAsync);
        Load.Completed += () => OnPropertyChanged(nameof(IsEmpty));
    }

    public LoadState Load { get; }

    public IReadOnlyList<AuditTrailRow> Rows
    {
        get => _rows;
        private set
        {
            if (SetProperty(ref _rows, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public bool IsEmpty => Load.HasLoaded && Rows.Count == 0;

    public Task ReloadAsync() => Load.RunAsync(async ct =>
    {
        var page = await _api.Audit.SearchAsync(new AuditSearch(EntityId: _entityId, Sort: "occurredAsc", PageSize: 100), ct);
        ct.ThrowIfCancellationRequested();
        Rows = page.Items.Select(l => new AuditTrailRow(
            Format.DateTimeJa(l.OccurredAtUtc),
            Labels.AuditAction(l.ActionType),
            l.OperatorName ?? "—",
            string.IsNullOrWhiteSpace(l.Reason) ? null : $"理由：{l.Reason}")).ToList();
        OnPropertyChanged(nameof(IsEmpty));
    });
}

public sealed record AuditTrailRow(string When, string Action, string Operator, string? Reason)
{
    public bool HasReason => Reason is not null;
}
