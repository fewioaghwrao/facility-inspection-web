using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace FacilityInspection.Desktop.Infrastructure;

/// <summary>選ばれたファイル（写真）。</summary>
public sealed record PickedFile(string Name, byte[] Content);

/// <summary>OS のファイル選択・保存ダイアログ（Windows / macOS / Linux の標準ダイアログを使う）。</summary>
public sealed class PlatformDialogs : IFileDialogs
{
    private static readonly FilePickerFileType Images = new("写真（JPEG / PNG / WebP）")
    {
        Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp"],
        MimeTypes = ["image/jpeg", "image/png", "image/webp"],
        AppleUniformTypeIdentifiers = ["public.jpeg", "public.png", "org.webmproject.webp"],
    };

    private TopLevel? _topLevel;

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    /// <summary>写真を1枚選ぶ。大きすぎるファイルは読み込まずに例外にする。</summary>
    public async Task<PickedFile?> PickImageAsync(long maxBytes)
    {
        if (_topLevel is null)
        {
            return null;
        }

        var files = await _topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "写真を選ぶ",
            AllowMultiple = false,
            FileTypeFilter = [Images],
        });
        if (files.Count == 0)
        {
            return null;
        }

        var file = files[0];
        var props = await file.GetBasicPropertiesAsync();
        if (props.Size is { } size && (long)size > maxBytes)
        {
            throw new FileTooLargeException((long)size, maxBytes);
        }

        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        if (buffer.Length > maxBytes)
        {
            throw new FileTooLargeException(buffer.Length, maxBytes);
        }

        return new PickedFile(file.Name, buffer.ToArray());
    }

    /// <summary>バイナリをファイルに保存する（写真の書き出し）。保存したら true。</summary>
    public async Task<bool> SaveAsync(string suggestedName, byte[] content)
    {
        if (_topLevel is null)
        {
            return false;
        }

        var extension = Path.GetExtension(suggestedName).TrimStart('.');
        var file = await _topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "写真を保存",
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            ShowOverwritePrompt = true,
        });
        if (file is null)
        {
            return false;
        }

        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(content);
        return true;
    }
}

public sealed class FileTooLargeException(long size, long max)
    : Exception($"写真のサイズが大きすぎます（{Client.Domain.Format.Bytes(size)}）。{Client.Domain.Format.Bytes(max)}以下のファイルを選んでください。");
