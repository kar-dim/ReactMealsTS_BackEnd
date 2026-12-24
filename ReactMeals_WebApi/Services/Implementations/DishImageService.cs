using ReactMeals_WebApi.Services.Interfaces;

namespace ReactMeals_WebApi.Services.Implementations;

// The folder where we keep the dish images (full path)
public record ImageDirectory(string Path);

public class DishImageService(ILogger<DishImageService> logger, ImageDirectory imageDirectory) : IDishImageService
{
    private const int MinImageLength = 32;
    private static readonly (byte[] Magic, string Extension)[] KnownMagicBytes =
    [
        ([0xFF, 0xD8, 0xFF], "jpg"),
        ([0x89, 0x50, 0x4E, 0x47], "png"),
        ([0x47, 0x49, 0x46, 0x38], "gif"),
        ([0x42, 0x4D], "bmp")
    ];

    // Gives back the file extension, or null if we don't support this kind of image
    public string ValidateImage(byte[] imageData) =>
        imageData.Length < MinImageLength
            ? null
            : KnownMagicBytes.FirstOrDefault(known => imageData.AsSpan().StartsWith(known.Magic)).Extension;

    public void DeleteImage(string fileName)
    {
        if (!TryGetFullPath(fileName, out var path))
            return;
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not delete image {FileName}", fileName);
        }
    }

    public void SaveImage(string fileName, byte[] data)
    {
        if (!TryGetFullPath(fileName, out var path))
            throw new ArgumentException("Invalid image filename", nameof(fileName));
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        stream.Write(data);
    }

    // Only plain file names are allowed. This keeps everyone inside our image folder
    private bool TryGetFullPath(string fileName, out string path)
    {
        var isPlainName = !string.IsNullOrWhiteSpace(fileName) && Path.GetFileName(fileName) == fileName &&
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        path = isPlainName ? Path.Combine(imageDirectory.Path, fileName) : null;
        return isPlainName;
    }
}
