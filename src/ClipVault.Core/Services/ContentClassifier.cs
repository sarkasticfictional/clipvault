using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClipVault.Core.Models;

namespace ClipVault.Core.Services;

public static partial class ContentClassifier
{
    public static (ClipboardContentType Type, string? LanguageHint) ClassifyText(string text, string? htmlContent = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return !string.IsNullOrWhiteSpace(htmlContent)
                ? (ClipboardContentType.Html, "HTML")
                : (ClipboardContentType.PlainText, null);
        }

        var trimmed = text.Trim();

        // 1. Single-line URL check
        if (!trimmed.Contains('\n') && !trimmed.Contains('\r') && trimmed.Length <= 2048)
        {
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
                (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals("ftp", StringComparison.OrdinalIgnoreCase)))
            {
                return (ClipboardContentType.Url, null);
            }
        }

        // 2. Code snippet heuristics
        var language = DetectCodeLanguage(trimmed);
        if (language != null)
        {
            return (ClipboardContentType.CodeSnippet, language);
        }

        // 3. HTML clipboard format when explicitly rich HTML with tags
        if (!string.IsNullOrWhiteSpace(htmlContent) && LooksLikeRichHtml(htmlContent))
        {
            return (ClipboardContentType.Html, "HTML");
        }

        return (ClipboardContentType.PlainText, null);
    }

    public static string? DetectCodeLanguage(string text)
    {
        if (text.Length < 10) return null;

        // JSON object or array
        if ((text.StartsWith('{') && text.EndsWith('}')) || (text.StartsWith('[') && text.EndsWith(']')))
        {
            if (text.Contains("\":") && (text.Contains('\n') || text.Length > 25))
                return "JSON";
        }

        // XML / HTML source
        if (text.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
        {
            return "HTML/XML";
        }

        int codeSignals = 0;
        if (text.Contains(";\n") || text.Contains(";\r\n") || text.EndsWith(';')) codeSignals++;
        if (text.Contains("=>") || text.Contains("->") || text.Contains("::")) codeSignals++;
        if (text.Contains("public class ") || text.Contains("private ") || text.Contains("namespace ") || text.Contains("using System")) return "C#";
        if (text.Contains("def ") && text.Contains(':') && (text.Contains("import ") || text.Contains("return ") || text.Contains("self"))) return "Python";
        if (text.Contains("function ") || text.Contains("const ") || text.Contains("let ") || text.Contains("export default") || text.Contains("import {")) return "JavaScript/TS";
        if (SqlRegex().IsMatch(text)) return "SQL";
        if (text.Contains("Get-ChildItem") || text.Contains("Write-Output") || text.Contains("param(") || text.Contains("$env:")) return "PowerShell";
        if (text.StartsWith("#!/bin/") || text.Contains("sudo ") || text.Contains("chmod ")) return "Shell";
        if (text.Contains("{") && text.Contains("}") && (text.Contains("margin:") || text.Contains("padding:") || text.Contains("display:"))) return "CSS";

        if (codeSignals >= 2 && text.Contains('{') && text.Contains('}'))
            return "Code";

        return null;
    }

    private static bool LooksLikeRichHtml(string html)
    {
        return html.Contains("<table", StringComparison.OrdinalIgnoreCase) ||
               html.Contains("<a ", StringComparison.OrdinalIgnoreCase) ||
               html.Contains("<h1", StringComparison.OrdinalIgnoreCase) ||
               html.Contains("<h2", StringComparison.OrdinalIgnoreCase) ||
               html.Contains("<ul", StringComparison.OrdinalIgnoreCase) ||
               html.Contains("<ol", StringComparison.OrdinalIgnoreCase) ||
               html.Contains("<strong", StringComparison.OrdinalIgnoreCase);
    }

    public static string BuildTitle(ClipboardItem item)
    {
        switch (item.ContentType)
        {
            case ClipboardContentType.Image:
                return item.ImageWidth > 0 && item.ImageHeight > 0
                    ? $"Image ({item.ImageWidth} × {item.ImageHeight})"
                    : "Copied Image";

            case ClipboardContentType.Files:
                if (item.FilePaths.Count == 1)
                    return Path.GetFileName(item.FilePaths[0]);
                if (item.FilePaths.Count > 1)
                    return $"{Path.GetFileName(item.FilePaths[0])} (+{item.FilePaths.Count - 1} more)";
                return "Copied Files";

            case ClipboardContentType.Url:
                if (!string.IsNullOrWhiteSpace(item.TextContent) &&
                    Uri.TryCreate(item.TextContent.Trim(), UriKind.Absolute, out var uri))
                {
                    return uri.Host;
                }
                return "Link";

            default:
                var firstLine = (item.TextContent ?? string.Empty)
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault()?.Trim() ?? "Clipboard Item";
                return firstLine.Length > 72 ? firstLine[..72] + "…" : firstLine;
        }
    }

    public static string BuildPreview(string? text, int maxLength = 240)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var normalized = WhitespaceRegex().Replace(text.Trim(), " ");
        return normalized.Length > maxLength ? normalized[..maxLength] + "…" : normalized;
    }

    public static string ComputeHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    public static string ComputeHash(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    [GeneratedRegex(@"\b(SELECT|INSERT\s+INTO|UPDATE|DELETE\s+FROM|CREATE\s+TABLE)\b.*\b(FROM|VALUES|SET|TABLE)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex SqlRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
