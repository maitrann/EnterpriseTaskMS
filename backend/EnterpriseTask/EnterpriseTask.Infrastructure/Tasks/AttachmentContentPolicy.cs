using System.Text;
using EnterpriseTask.Application.Tasks;
namespace EnterpriseTask.Infrastructure.Tasks;

internal static class AttachmentContentPolicy
{
    internal static readonly string[] Extensions = [".pdf", ".png", ".jpg", ".jpeg", ".txt"];
    internal static string Validate(string fileName, string contentType, byte[] bytes)
    {
        // Strip both kinds of path separators on every OS; names are display metadata only.
        var name = fileName.Replace('\\', '/').Split('/').Last();
        name = new string(name.Where(c => !char.IsControl(c) && c is not '\u202e' and not '\u202d' and not '\u2066' and not '\u2067' and not '\u2068' and not '\u2069').ToArray()).Trim();
        if (name.Length is < 1 or > 255) throw new AttachmentRequestException(400, "Tên tệp phải có từ 1 đến 255 ký tự.");
        var ext = Path.GetExtension(name).ToLowerInvariant();
        var type = contentType.Trim().ToLowerInvariant();
        bool valid = ext switch
        {
            ".pdf" => type == "application/pdf" && bytes.AsSpan().StartsWith("%PDF-"u8) && bytes.AsSpan().LastIndexOf("%%EOF"u8) >= Math.Max(0, bytes.Length - 1024),
            ".png" => type == "image/png" && bytes.AsSpan().StartsWith(new byte[] {137,80,78,71,13,10,26,10}) && bytes.Length >= 33 && bytes.AsSpan(12,4).SequenceEqual("IHDR"u8),
            ".jpg" or ".jpeg" => type == "image/jpeg" && bytes.Length >= 4 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255 && bytes[^2] == 255 && bytes[^1] == 217,
            ".txt" => type == "text/plain" && IsText(bytes),
            _ => false
        };
        if (!valid) throw new AttachmentRequestException(415, "Loại hoặc nội dung tệp không hợp lệ. Chỉ nhận PDF, PNG, JPEG và văn bản UTF-8.");
        return name;
    }
    private static bool IsText(byte[] bytes)
    {
        try { var text = new UTF8Encoding(false, true).GetString(bytes); return text.All(c => !char.IsControl(c) || c is '\r' or '\n' or '\t'); }
        catch (DecoderFallbackException) { return false; }
    }
}
