using FacilityInspection.Client.Api;
using FacilityInspection.Client.Domain;
using FacilityInspection.Desktop.Infrastructure;
using FacilityInspection.Desktop.ViewModels.Common;

namespace FacilityInspection.Desktop.ViewModels.Member;

/// <summary>
/// 点検項目1件の入力（WEB-MEM-005～007）と、項目ごとの写真（WEB-MEM-008）。
/// 写真の追加・削除はその場で保存され、点検の Revision が進む。
/// </summary>
public sealed class ResultEditorViewModel : ObservableObject
{
    private readonly InspectionEntryViewModel _owner;
    private InspectionResult _result;
    private ItemValue _value;
    private bool _showComment;
    private string? _invalidMessage;
    private string? _photoMessage;
    private bool _isUploading;
    private IReadOnlyList<PhotoThumbViewModel> _photos = [];
    private bool _photosDeletable;

    public ResultEditorViewModel(InspectionEntryViewModel owner, InspectionResult result)
    {
        _owner = owner;
        _result = result;
        _value = ItemValue.From(result);
        _showComment = _value.Comment.Length > 0;
        ChooseYesCommand = new RelayCommand(() => Choose(true), () => IsEditable);
        ChooseNoCommand = new RelayCommand(() => Choose(false), () => IsEditable);
        ShowCommentCommand = new RelayCommand(() => ShowComment = true);
        AddPhotoCommand = new AsyncCommand(AddPhotoAsync, () => IsEditable && !IsUploading);
        BuildPhotos();
    }

    public InspectionResult Result => _result;

    public ItemValue Value => _value;

    /// <summary>保存済みの値から変わったか。</summary>
    public bool IsDirty => !_value.SameAs(ItemValue.From(_result));

    public bool IsEditable => _owner.IsEditable && _owner.IsIdle;

    public bool IsReadOnly => !IsEditable;

    public string ItemName => _result.ItemName;

    public bool IsRequired => _result.IsRequired;

    // ---- 入力種別 ----
    public bool IsChoice => _result.InputType is InputType.NormalAbnormal or InputType.DoneNotDone;

    public bool IsNumeric => _result.InputType == InputType.Numeric;

    public bool IsText => _result.InputType == InputType.Text;

    public string YesLabel => (_result.InputType == InputType.DoneNotDone ? "実施" : "正常") + (_value.Check == true ? " ✓" : string.Empty);

    public string NoLabel => (_result.InputType == InputType.DoneNotDone ? "未実施" : "異常") + (_value.Check == false ? " ✕" : string.Empty);

    public bool IsYes => _value.Check == true;

    public bool IsNo => _value.Check == false;

    public string NumericText
    {
        get => _value.Numeric;
        set => SetValue(_value with { Numeric = value ?? string.Empty });
    }

    public string TextValue
    {
        get => _value.Text;
        set => SetValue(_value with { Text = value ?? string.Empty });
    }

    public string CommentText
    {
        get => _value.Comment;
        set => SetValue(_value with { Comment = value ?? string.Empty });
    }

    public string? Unit => _result.Unit;

    public bool HasUnit => !string.IsNullOrEmpty(_result.Unit);

    // ---- 判定（画面表示用。確定はサーバーの IsAbnormal） ----
    private NumericInput Parsed => IsNumeric ? Judge.ParseNumericInput(_value.Numeric) : NumericInput.Empty;

    public bool IsNumericInvalid => IsNumeric && !Parsed.IsValid;

    public bool IsAbnormal => Judge.PreviewAbnormal(_result.InputType, _value.Check, Parsed.IsValid ? Parsed.Value : null, _result.MinimumValue, _result.MaximumValue);

    public bool HasRange => _result.MinimumValue is not null || _result.MaximumValue is not null;

    public bool HasNoRange => IsNumeric && !HasRange;

    public string RangeText => Format.Range(_result.MinimumValue, _result.MaximumValue, _result.Unit) ?? string.Empty;

    public double? GaugeMinimum => (double?)_result.MinimumValue;

    public double? GaugeMaximum => (double?)_result.MaximumValue;

    public double? GaugeValue => Parsed is { IsValid: true, Value: { } v } ? (double)v : null;

    /// <summary>送信前チェックのエラー（数値で読めないなど）。</summary>
    public string? InvalidMessage
    {
        get => _invalidMessage;
        set
        {
            if (SetProperty(ref _invalidMessage, value))
            {
                OnPropertyChanged(nameof(HasInvalidMessage));
            }
        }
    }

    public bool HasInvalidMessage => InvalidMessage is not null;

    // ---- コメント ----
    public bool ShowComment
    {
        get => _showComment || _value.Comment.Length > 0;
        set
        {
            if (SetProperty(ref _showComment, value))
            {
                OnPropertyChanged(nameof(ShowCommentButton));
            }
        }
    }

    public bool ShowCommentButton => !ShowComment && IsEditable;

    // ---- 写真 ----
    public IReadOnlyList<PhotoThumbViewModel> Photos
    {
        get => _photos;
        private set => SetProperty(ref _photos, value);
    }

    public bool ShowPhotoPanel => IsEditable || _result.Photos.Count > 0;

    public string PhotoCountText => _result.Photos.Count > 0 ? $"{_result.Photos.Count}枚" : string.Empty;

    public bool IsUploading
    {
        get => _isUploading;
        private set
        {
            if (SetProperty(ref _isUploading, value))
            {
                OnPropertyChanged(nameof(AddPhotoText));
                AddPhotoCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string AddPhotoText => IsUploading ? "送信しています…" : "写真を追加";

    public string? PhotoMessage
    {
        get => _photoMessage;
        private set
        {
            if (SetProperty(ref _photoMessage, value))
            {
                OnPropertyChanged(nameof(HasPhotoMessage));
            }
        }
    }

    public bool HasPhotoMessage => PhotoMessage is not null;

    public RelayCommand ChooseYesCommand { get; }

    public RelayCommand ChooseNoCommand { get; }

    public RelayCommand ShowCommentCommand { get; }

    public AsyncCommand AddPhotoCommand { get; }

    /// <summary>詳細を読み直したとき。resetValue=false なら入力途中の値を保つ。</summary>
    public void Update(InspectionResult result, bool resetValue)
    {
        var photosChanged = !_result.Photos.Select(p => p.Id).SequenceEqual(result.Photos.Select(p => p.Id));
        _result = result;
        if (resetValue)
        {
            _value = ItemValue.From(result);
            InvalidMessage = null;
        }

        if (photosChanged)
        {
            BuildPhotos();
        }

        RaiseAll();
    }

    /// <summary>親の状態（実施中か・送信中か）が変わった。</summary>
    public void RefreshEditable()
    {
        if (_photosDeletable != _owner.IsEditable)
        {
            BuildPhotos();
        }

        OnPropertiesChanged(nameof(IsEditable), nameof(IsReadOnly), nameof(ShowCommentButton), nameof(ShowPhotoPanel));
        ChooseYesCommand.NotifyCanExecuteChanged();
        ChooseNoCommand.NotifyCanExecuteChanged();
        AddPhotoCommand.NotifyCanExecuteChanged();
    }

    private void Choose(bool choice)
    {
        // 選択中のものをもう一度押すと未選択に戻す
        SetValue(_value with { Check = _value.Check == choice ? null : choice });
    }

    private void SetValue(ItemValue next)
    {
        if (next == _value)
        {
            return;
        }

        _value = next;
        InvalidMessage = null;
        RaiseAll();
        _owner.OnValueChanged();
    }

    private void RaiseAll() => OnPropertiesChanged(
        nameof(Result), nameof(Value), nameof(IsDirty), nameof(YesLabel), nameof(NoLabel), nameof(IsYes), nameof(IsNo),
        nameof(NumericText), nameof(TextValue), nameof(CommentText), nameof(IsNumericInvalid), nameof(IsAbnormal),
        nameof(GaugeValue), nameof(ShowComment), nameof(ShowCommentButton), nameof(ShowPhotoPanel), nameof(PhotoCountText));

    private void BuildPhotos()
    {
        _photosDeletable = _owner.IsEditable;
        var delete = _photosDeletable ? (Func<PhotoThumbViewModel, Task>)DeletePhotoAsync : null;
        Photos = _result.Photos.Select(p => new PhotoThumbViewModel(_owner.Session, p, _result.ItemName, delete)).ToList();
    }

    private async Task AddPhotoAsync()
    {
        PhotoMessage = null;
        PickedFile? file;
        try
        {
            file = await _owner.Session.Platform.PickImageAsync(PhotoApi.MaxUploadBytes);
        }
        catch (FileTooLargeException e)
        {
            PhotoMessage = e.Message;
            return;
        }

        if (file is null)
        {
            return;
        }

        if (!PhotoApi.ContentTypes.ContainsKey(Path.GetExtension(file.Name)))
        {
            PhotoMessage = "JPEG・PNG・WebP の写真を選んでください。";
            return;
        }

        IsUploading = true;
        try
        {
            var uploaded = await _owner.Session.Api.Photos.UploadAsync(_owner.Detail!.Id, _result.Id, file.Content, file.Name, _owner.CurrentRevision);
            PhotoMessage = uploaded.StorageState == PhotoStorageState.Ready ? null : "写真を保存処理中です。しばらくすると表示されます。";
            await _owner.OnPhotosChangedAsync();
        }
        catch (Exception e)
        {
            PhotoMessage = ErrorMessages.For(e);
        }
        finally
        {
            IsUploading = false;
        }
    }

    private async Task DeletePhotoAsync(PhotoThumbViewModel photo)
    {
        var ok = await _owner.Session.ConfirmAsync("写真を削除しますか？", "削除した写真は点検結果から外れます。", "削除する", danger: true);
        if (!ok)
        {
            return;
        }

        PhotoMessage = null;
        try
        {
            await _owner.Session.Api.Photos.RemoveAsync(photo.Photo.Id, _owner.CurrentRevision);
            await _owner.OnPhotosChangedAsync();
        }
        catch (Exception e)
        {
            PhotoMessage = ErrorMessages.For(e);
        }
    }
}
