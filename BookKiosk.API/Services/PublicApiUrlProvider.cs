namespace BookKiosk.API.Services;

public sealed class PublicApiUrlProvider
{
    public const string ConfigurationKey = "ApiSettings:PublicBaseUrl";

    private readonly Uri baseUri;

    public PublicApiUrlProvider(IConfiguration configuration)
    {
        baseUri = Parse(configuration[ConfigurationKey]);
    }

    public string BookCover(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
            throw new ArgumentException("Tên tệp ảnh bìa không hợp lệ.", nameof(fileName));

        return new Uri(baseUri, $"uploads/books/{Uri.EscapeDataString(fileName)}").AbsoluteUri;
    }

    private static Uri Parse(string? configuredValue)
    {
        if (string.IsNullOrWhiteSpace(configuredValue) ||
            !Uri.TryCreate(configuredValue.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            Uri.CheckHostName(uri.Host) == UriHostNameType.Unknown ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(
                $"{ConfigurationKey} phải là URL HTTP/HTTPS tuyệt đối, không chứa user-info, query hoặc fragment.");
        }

        var builder = new UriBuilder(uri)
        {
            Path = uri.AbsolutePath.TrimEnd('/') + "/",
            Query = string.Empty,
            Fragment = string.Empty
        };
        return builder.Uri;
    }
}
