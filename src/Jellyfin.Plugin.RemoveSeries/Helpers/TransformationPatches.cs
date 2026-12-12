using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.RemoveSeries.Helpers;

public static partial class TransformationPatches
{
    private const string Marker = "data-remove-series-loader";

    public static string IndexHtml(PatchRequestPayload payload)
    {
        string contents = payload.Contents ?? string.Empty;
        if (contents.Length == 0 || contents.Contains(Marker, StringComparison.Ordinal))
        {
            return contents;
        }

        string loader = $"<script {Marker}>{WebLoader.Script}</script>";
        return HeadRegex().Replace(contents, $"$1{loader}", 1);
    }

    [GeneratedRegex("(<head[^>]*>)", RegexOptions.IgnoreCase)]
    private static partial Regex HeadRegex();
}
